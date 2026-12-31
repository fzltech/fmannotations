# Predicate language reference

`[Requires]`, `[Ensures]`, `[Invariant]` and `[Measure]` take a predicate written as a string. This
page is the whole language: what parses, what each construct means, and what the analyzer in the
`Fmverify.Annotations` package checks at compile time. Each check names the diagnostic it reports;
the [diagnostics index](diagnostics/README.md) has a page for each one.

```csharp
[Invariant("Count >= 0 && Count <= Capacity")]
public class Queue
{
    public int Count;
    public int Capacity;

    [Requires("Count < Capacity")]
    [Ensures("Count == old(Count) + 1")]
    public void Push(int item) { }
}
```

The name of a public parameterless `bool` member, such as `nameof(CanPush)`, is the one-identifier
case of the same language.

## Grammar

ISO-style EBNF. `{ x }` is zero or more, `[ x ]` is optional. Whitespace between tokens is ignored.

```ebnf
predicate   = implication ;

implication = disjunction , [ "==>" , implication ] ;           (* right-associative *)
disjunction = conjunction , { "||" , conjunction } ;
conjunction = comparison , { "&&" , comparison } ;
comparison  = additive , [ comp-op , additive ] ;                (* at most one: not chained *)
comp-op     = "<" | "<=" | ">" | ">=" | "==" | "!=" | "in" ;
additive    = unary , { ( "+" | "-" ) , unary } ;
unary       = ( "!" | "-" ) , unary | postfix ;

postfix     = atom , { member | index | arguments } ;
member      = "." , identifier ;
index       = "[" , implication , "]" ;
arguments   = "(" , [ implication , { "," , implication } ] , ")" ;

atom        = integer
            | real
            | "true" | "false"
            | "null"                    (* only as one side of "==" or "!=" *)
            | string
            | int-bound
            | float-constant
            | path
            | old
            | collection-quantifier
            | binder-quantifier
            | "(" , implication , ")" ;

int-bound   = "int" , "." , ( "MaxValue" | "MinValue" ) ;
float-constant
            = ( "double" | "float" ) , "." ,
              ( "MaxValue" | "MinValue" | "Epsilon" | "NaN" | "PositiveInfinity" | "NegativeInfinity" ) ;
path        = identifier , { "." , identifier } ;
old         = "old" , "(" , implication , ")" ;     (* no old inside *)
collection-quantifier
            = ( "all" | "any" ) , "(" , path , "," , implication , ")" ;
binder-quantifier
            = ( "forall" | "exists" ) , identifier , [ ":" , path ] , "::" , implication ;

identifier  = ( letter | "_" ) , { letter | digit | "_" } ;      (* not a keyword *)
integer     = digit , { digit } ;          (* fits in an int; 2147483648 only after "-" *)
real        = digit , { digit } ,
              ( "." , digit , { digit } , [ exponent ] , [ suffix ]
              | exponent , [ suffix ]
              | suffix ) ;                 (* "f" or "F" makes a float, read as one; else a double *)
exponent    = ( "e" | "E" ) , [ "+" | "-" ] , digit , { digit } ;
suffix      = "f" | "F" | "d" | "D" ;
string      = '"' , { character } , '"' ;  (* no '"', '\' or line break inside: no escapes *)
keyword     = "true" | "false" | "null" | "old" | "all" | "any" | "in" | "forall" | "exists" ;
```

### Precedence

From loosest to tightest:

| Level | Operators | Associativity |
|-------|-----------|---------------|
| 1 | `==>` | right: `a ==> b ==> c` is `a ==> (b ==> c)` |
| 2 | `\|\|` | left |
| 3 | `&&` | left |
| 4 | `<` `<=` `>` `>=` `==` `!=` `in` | none: `a < b < c` does not parse |
| 5 | `+` `-` | left |
| 6 | `!` `-` (prefix) | right |
| 7 | `.` member, `[...]` index, `(...)` call (postfix) | left |

### What the grammar leaves out

- **No `*`, `/`, `%`, `?:`, casts or character literals.** A character outside the language is
  reported where it stands (FMV0001).
- **No escapes in string literals.** A backslash, or a line break, inside `"..."` is FMV0001. A
  string that needs a quote or a backslash cannot be written yet.
- **Integer literals are `int`.** A literal larger than `int.MaxValue` is a syntax error, except
  that `-2147483648` (`int.MinValue`) is accepted when the minus is written directly before it.
- **Decimal literals are `double`, or `float` with `f`.** Their value is the one the C# compiler
  gives them; the tools that prove contracts read a `float` literal as a `float`, never through a
  `double`. The analyzer reads them in the invariant culture only to check them: on .NET Framework
  hosts its own reading of a literal right at the overflow limit may differ. A literal too large
  for its type, `1e999`, is a syntax error. Only the ASCII digits 0-9 are digits. A decimal point
  needs a digit after it: `1.` is a syntax error, and `1.Foo` stays a member path. There are no
  hex, binary, `m` (decimal) or `_`-separated literals.
- **A quantifier body reaches as far right as it can.** `forall i: int :: P && Q` quantifies over
  `P && Q`. Parenthesize the quantifier to end it early: `(forall i: int :: P) && Q`.

## Values and types

The language has two value types, `int` and `bool`, compares a third, `string`, for equality, and
adds and compares `float` and `double` (see [Decimals](#decimals)). Members of any other type can be
navigated through with `.`, but only these can be added or combined.

| Construct | Operands | Result |
|-----------|----------|--------|
| `!a`, `a && b`, `a \|\| b`, `a ==> b` | `bool` | `bool` |
| `-a`, `a + b`, `a - b` | `int` | `int` |
| `-a`, `a + b`, `a - b` | `int`, `float` or `double`, at least one of them `float` or `double` | `double` if either is `double`, else `float` |
| `a < b`, `a <= b`, `a > b`, `a >= b` | `int`, `float` or `double` | `bool` |
| `a == b`, `a != b` | both numbers (`int`, `float`, `double`), both `bool`, or both `string` (ordinal) | `bool` |
| `double.IsNaN(a)`, `double.IsFinite(a)` | `a` is `int`, `float` or `double` | `bool` |
| `float.IsNaN(a)`, `float.IsFinite(a)` | `a` is `int` or `float` | `bool` |
| `s.Length` | `s` is `string` | `int` |
| `a == null`, `a != null` | `a` is a reference type, a `Nullable<T>`, or a type parameter not constrained to a value type | `bool` |
| `x in xs` | `x` is `int` or `bool`; `xs` is a collection of that type | `bool` |

**Enums are ints.** An enum-typed member, an enum member such as `TaskState.Done`, and an
enum-returning call all have type `int`, so they compare with each other and with integer literals.
An enum beside a `float` or `double` is FMV0004, as it is in C#.

A mismatch is FMV0004:

```csharp
[Invariant("Count + IsOpen > 0")]
// FMV0004: Predicate expression evaluates to 'bool', but [Invariant] requires 'int'
```

## Constructs

### Literals and bounds

`0`, `42`, `true`, `false`. The two `int` bounds are written the C# way and are constants, not
member reads:

```csharp
[Invariant("Count < int.MaxValue")]
```

A minus negates the value after it, so negative literals are written as in C#. `-Retries` and
`-(Count + 1)` negate an expression; a `bool` operand is FMV0004:

```csharp
[Invariant("Retries >= -100 && -Retries <= Capacity")]
```

### Decimals

`1.5`, `15e-1`, `1.5d` and `-0.0` are `double`; `0.25f` is a `float`. The constants of both types
are written the C# way: `double.NaN`, `double.PositiveInfinity`, `float.MaxValue`, `double.Epsilon`.
An `int` beside a `double` or `float` is promoted as in C#, and the promotion can round: an `int`
above 2^24 beside a `float` becomes the nearest `float` (`16777217 == Rate` holds for
`Rate == 16777216f`), and `Rate < 0.1` compares with the `double` 0.1, not `0.1f`:

```csharp
[Invariant("Price >= 0 && Price - Discount <= 1e6")]
[Invariant("Rate < 1f && Rate == Price")]
```

Comparisons follow C#, not real numbers:

- **NaN compares false.** Every `<`, `<=`, `>`, `>=` and `==` with NaN is false, so
  `Price >= 0` is false when `Price` is NaN, and `!(Price < 0)` is true. Write `Price >= 0` to
  exclude NaN.
- **`Price != double.NaN` is always true**, NaN included, because `!=` with NaN is true. Use
  `double.IsNaN(Price)` or `!double.IsNaN(Price)`. `double.IsFinite` excludes NaN and both
  infinities.
- **`0.0 == -0.0`** is true.
- **`in` is refused** for a `float` or `double` element (FMV0004): C#'s `Contains` would find NaN
  where `==` does not. A `[Measure]` stays `int`, so a decimal measure is FMV0004 too.

There is no `*` or `/` in the language, for decimals as for integers.

The analyzer checks these types in `[Invariant]` and `[Measure]` (see
[What each attribute checks at compile time](#what-each-attribute-checks-at-compile-time)). In
`[Requires]` and `[Ensures]` the same rules hold, but the tools that prove the contract enforce
them, not the analyzer.

### `null`

`null` is admitted in one place: as one side of `==` or `!=`, with any expression the other side
can be null on. It is the only way to talk about a reference value, which the language otherwise
only navigates through:

```csharp
[Invariant("Head != null ==> Head.Value >= 0")]
```

```csharp
[Requires("Head != null")]
```

Anywhere else, `null` is FMV0001: `null` alone, `null + 1`, `old(null)`, `Head < null`, `null.X`,
a call argument such as `Contains(null)`, and `null == null`. The rule is the parser's, so it holds
in every attribute.

In `[Invariant]` and `[Measure]` the analyzer also checks the other side. It must be a reference
type, a `Nullable<T>`, or a type parameter not constrained to `struct` or `unmanaged`, the same
set C# accepts. Anything else is FMV0004; an enum member counts as `int` here as everywhere:

```csharp
[Invariant("Count != null")]
// FMV0004: Predicate expression evaluates to 'int', but [Invariant] requires 'a reference or nullable type'
```

### String literals

`"open"` is a `string`. Two strings compare with `==` and `!=` only, and the comparison is
**ordinal**: character by character, case-sensitive, with no culture. `.Length` is the number of
UTF-16 characters. In C#, the quotes inside the attribute's own string are escaped:

```csharp
[Requires("Status != \"closed\" && Status.Length > 0")]
```

Nothing else is admitted on a string. `<` and `+` are FMV0004 like any other non-`int` operand, a
string is not a collection for `in`, `all`, `any` or an index read, and reading any member but
`Length` is FMV0009. That last rule matters because a parameterless method reads like a member
here, and `Status.ToUpper` would compare by culture:

```csharp
[Invariant("Status.ToUpper == Status")]
// FMV0009: 'ToUpper' cannot be read on a string; a predicate compares strings with ordinal == and != and reads only .Length
```

### Member paths

A name reads a field or property of the **receiver**, the object the predicate is about. A dotted
path reads through nested members:

```csharp
[Invariant("Head.Next.Value >= 0")]
```

Lookup includes inherited members. A name that is not a member is FMV0003.

### Enum members

`TypeName.Member` names an enum constant when the receiver has no member called `TypeName`:

```csharp
[Invariant("State != TaskState.Cancelled || Retries == 0")]
```

The enum is looked for in two places, and only there:

- the annotated assembly;
- the closed generic arguments of the receiver, of its containing types and of its base types,
  and of those arguments in turn. `class Phone : StateMachine<CallState, Trigger>` can name
  `CallState.Ringing` even when `CallState` is declared in another assembly. Only the argument
  types themselves count, not the rest of their assembly.

Any other enum from a referenced assembly is FMV0003, because the gate would not find it either.

`TypeName` is any whole-segment suffix of the enum's qualified name, with a nested type joined to
its container by `.`. `State`, `PhoneCall.State` and `MyApp.PhoneCall.State` all name the enum
`State` nested in `MyApp.PhoneCall`; `Call.State` names nothing.

When two enums match, the reference is refused rather than guessed (FMV0008). Qualify it further.
A name that is some enum's full qualified name always picks that enum over the ones it is merely a
suffix of, so the full name, `MyApp.Scheduling.TaskState.Cancelled`, always works.

A member wins over an enum of the same name. In `State == State.Ringing` both `State`s are the
member, and `State.Ringing` reads the constant through the member's enum type, as C# does. On a
generic receiver whose member is typed by a type parameter, the analyzer cannot know the enum until
the parameter is closed, so it leaves `Member.Constant` to the gate, which resolves it through the
closed argument:

```csharp
public class StateMachine<TState, TTrigger>
{
    public TState State { get; }

    [Requires("State == State.Ringing")]
    public void Answer() { }
}
```

### `old(...)`

`old(e)` is the value the expression `e` had when the seam was entered. `e` is any expression:
a member, a member path, arithmetic, an index read, a call or a quantifier.

```csharp
[Ensures("Count == old(Count) - 1")]
```

```csharp
[Ensures("Queue.Count == old(Queue.Count) + 1")]
```

The whole value is captured at entry. `old(Queue.Count)` is the count when the seam was entered,
even if the call replaces `Queue` with a different object. Postfix operators written after the
parenthesis act on the entry value, so `old(Queue).Count` reads `Count` on the entry-time `Queue`
object after the call. That differs from `old(Queue.Count)` when the call changes that object in
place. Write the form you mean.

`old(...)` has the type of its operand. It is permitted in `[Ensures]` only (FMV0002 elsewhere).
It cannot be nested, since everything inside it is already an entry value, and it cannot be used
inside a quantifier body, because an element the run produced has no earlier value to name. Both
are syntax errors (FMV0001). A quantifier *inside* `old(...)` is fine:
`old(forall i: int :: xs[i] > 0)` is whether the property held at entry.

### Calls

A call evaluates a method and uses its return value.

| Written | Called on |
|---------|-----------|
| `IsFull()` | the receiver |
| `Buffer.IsFull()` | the receiver's `Buffer` member, when it has one |
| `Limits.Max(Count)` | the static type `Limits`, when the receiver has no member `Limits` |
| `Next().IsFull()` | the result of the previous call |

The callee must:

- be an ordinary method that returns a value, with by-value parameters only;
- **carry a `[Requires]` or `[Ensures]` contract** of its own (FMV0005). A call with no contract
  would be a predicate that passes without saying anything;
- for a static call, be declared on a non-generic class, struct or interface in the annotated
  assembly, under a name no other type there shares.

Arguments bind by identity, reference or boxing conversion only. `Foo(1)` does not bind to
`Foo(long)`, because the runtime does not widen numbers. An `int` binds to an enum parameter and an
enum to an `int` parameter.

```csharp
public static class Limits
{
    [Ensures("true")]
    public static int Max(int n) => n * 2;
}

[Invariant("Count <= Limits.Max(Capacity)")]
```

### Membership: `in`

`x in xs` is true when `xs` contains `x`. `xs` is a member path or call result of a collection type
(an array, or anything implementing `IEnumerable<T>`, but not `string`). `x` is an `int` or a `bool`
of exactly the element type, or an `int` against enum elements (FMV0004 otherwise).

```csharp
[Invariant("Priority in AllowedPriorities")]
```

### Index reads

`xs[i]` reads one element by position. The target is a path, a member chain, or another index read
(`Grid[r][c]`), never a call result or a literal. The analyzer admits:

- arrays;
- members typed as, or implementing, `IList<T>` or `IReadOnlyList<T>`;
- types with an `int` indexer and an `int` `Count` or `Length` property.

A `string` (indexes characters) and a dictionary (indexes by key) are refused by name, and the index
must be an `int` (FMV0007).

```csharp
[Invariant("Items[0] <= Items[Count - 1]")]
```

### Collection quantifiers: `all` and `any`

`all(xs, body)` holds when `body` holds for every element of `xs`; `any(xs, body)` when it holds
for at least one. `xs` is a member path of a collection type. **Inside the body the receiver is the
element**, so bare names read the element's members:

```csharp
[Invariant("all(Orders, Quantity > 0 && Price >= 0)")]
[Invariant("any(Workers, IsIdle)")]
```

The body must be a `bool`. An `old(...)` inside it is a syntax error.

### Binder quantifiers: `forall` and `exists`

`forall i: int :: body` holds when `body` holds for every `i`; `exists i: int :: body` when it holds
for at least one. The receiver stays the same inside the body, and `i` names the bound value:

```csharp
[Invariant("forall i: int :: 0 <= i && i < Count - 1 ==> Items[i] <= Items[i + 1]")]
[Invariant("exists i :: Items[i] == 0")]
```

A bound variable is an `int`:

- Written with a type, the type must be exactly `int`. `bool`, and also `System.Int32`, are
  refused (FMV0006).
- Written without one, the body must use the variable in an index read (`Items[i]`, `Items[i + 1]`)
  so its type can be inferred from that read (FMV0006 otherwise).
- A name already bound by an enclosing quantifier cannot be bound again (FMV0006).

A bound variable takes precedence over a receiver member of the same name. An `old(...)` inside the
body is a syntax error.

### Implication: `==>`

`a ==> b` is `!a || b`. It is mostly used to guard a quantifier body, as in the `forall` example
above.

## What each attribute checks at compile time

Every attribute gets the syntax check (FMV0001), the `old(...)` placement check (FMV0002) and the
binder scoping check (FMV0006, double binding). Beyond that:

| Check | `[Invariant]` / `[Measure]` | `[Requires]` / `[Ensures]` |
|-------|-----------------------------|----------------------------|
| Member names resolve (FMV0003) | yes, on the declaring type | no |
| Operand and result types (FMV0004) | yes | no |
| Callee contracts (FMV0005) | every call | static calls only |
| Binder types (FMV0006) | yes | no |
| Index reads (FMV0007) | yes | no |
| Ambiguous enum names (FMV0008) | yes | no |
| String members other than `Length` (FMV0009) | yes | no |
| Whole predicate is | `bool` for `[Invariant]`, `int` for `[Measure]` | not checked |

`[Requires]` and `[Ensures]` are resolved on whichever object the seam's shape supplies when the
checker runs, which is not necessarily the type that declares the method (the receiver-independence
rule). A diagnostic about a member name there could be about the wrong object, so the analyzer
leaves those names alone. A static call names its own type, which is why its contract is still
checked. What the analyzer leaves unchecked is left to the fmverify gate, which resolves the
predicate against the real receiver when it runs.

An `[Invariant]` or `[Measure]` predicate is resolved against the type it is declared on, or, on a
member, the type that contains it.
