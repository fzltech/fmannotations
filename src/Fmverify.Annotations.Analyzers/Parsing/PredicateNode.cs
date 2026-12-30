using System.Collections.Generic;

namespace Fmverify.Annotations.Analyzers.Parsing;

public abstract class PredicateNode
{
    public sealed class IntLiteral : PredicateNode
    {
        public IntLiteral(int value, int position)
        {
            Value = value;
            Position = position;
        }

        public int Value { get; }
        public int Position { get; }
    }

    /// <summary>
    /// A <c>double</c> or <c>float</c> literal or constant (#1), such as <c>0.5</c>, <c>1e-3</c>,
    /// <c>2.5f</c> or <c>double.NaN</c>. For a <c>float</c>, <see cref="Value"/> is the <c>float</c>
    /// widened to <c>double</c>, which is exact.
    /// </summary>
    public sealed class FloatLiteral : PredicateNode
    {
        public FloatLiteral(double value, bool isSingle, int position)
        {
            Value = value;
            IsSingle = isSingle;
            Position = position;
        }

        public double Value { get; }
        public bool IsSingle { get; }
        public int Position { get; }
    }

    public sealed class BoolLiteral : PredicateNode
    {
        public BoolLiteral(bool value, int position)
        {
            Value = value;
            Position = position;
        }

        public bool Value { get; }
        public int Position { get; }
    }

    /// <summary>
    /// <c>null</c>. The parser admits it only as one side of <c>==</c> or <c>!=</c>, so every
    /// <c>NullLiteral</c> in a tree is the operand of such a comparison and the other side is not
    /// another <c>null</c>.
    /// </summary>
    public sealed class NullLiteral : PredicateNode
    {
        public NullLiteral(int position)
        {
            Position = position;
        }

        public int Position { get; }
    }

    /// <summary>
    /// A string literal, <c>"open"</c>. <see cref="Value"/> is the text between the quotes; the
    /// grammar has no escape sequences, so it is exactly what was written.
    /// </summary>
    public sealed class StringLiteral : PredicateNode
    {
        public StringLiteral(string value, int position)
        {
            Value = value;
            Position = position;
        }

        public string Value { get; }
        public int Position { get; }
    }

    public sealed class Member : PredicateNode
    {
        public Member(IReadOnlyList<string> path, int position)
        {
            Path = path;
            Position = position;
        }

        public IReadOnlyList<string> Path { get; }
        public int Position { get; }
        public string Shown => string.Join(".", Path);
    }

    public sealed class MemberAccess : PredicateNode
    {
        public MemberAccess(PredicateNode target, string name, int position)
        {
            Target = target;
            Name = name;
            Position = position;
        }

        public PredicateNode Target { get; }
        public string Name { get; }
        public int Position { get; }
    }

    /// <summary>
    /// A call with arguments. <see cref="Receiver"/> is null for a call on the annotation receiver;
    /// it is a <see cref="Member"/> for a static type or member path, and any expression for a call
    /// chained on a previous call/member access.
    /// </summary>
    public sealed class Call : PredicateNode
    {
        public Call(
            PredicateNode? receiver,
            string method,
            IReadOnlyList<PredicateNode> arguments,
            int position)
        {
            Receiver = receiver;
            Method = method;
            Arguments = arguments;
            Position = position;
        }

        public PredicateNode? Receiver { get; }
        public string Method { get; }
        public IReadOnlyList<PredicateNode> Arguments { get; }
        public int Position { get; }
        public string Shown =>
            (Receiver is Member m ? m.Shown + "." : "") + Method;
    }

    /// <summary>
    /// <c>Element in Collection</c>. The element is any value expression; the collection is a
    /// member path or a call result that yields an array, list or set.
    /// </summary>
    public sealed class Membership : PredicateNode
    {
        public Membership(PredicateNode element, PredicateNode collection, int position)
        {
            Element = element;
            Collection = collection;
            Position = position;
        }

        public PredicateNode Element { get; }
        public PredicateNode Collection { get; }
        public int Position { get; }
    }

    /// <summary>
    /// <c>old(Operand)</c>: the value <see cref="Operand"/> had when the seam was entered. The
    /// operand is any expression, and the whole value is captured at entry, so
    /// <c>old(Queue.Count)</c> is the entry-time count even when the call replaces <c>Queue</c>.
    /// <see cref="End"/> is the offset just past the closing parenthesis, so a diagnostic can
    /// underline, and quote, the call as written.
    /// </summary>
    public sealed class Old : PredicateNode
    {
        public Old(PredicateNode operand, int position, int end)
        {
            Operand = operand;
            Position = position;
            End = end;
        }

        public PredicateNode Operand { get; }
        public int Position { get; }
        public int End { get; }
    }

    public sealed class Not : PredicateNode
    {
        public Not(PredicateNode operand, int position)
        {
            Operand = operand;
            Position = position;
        }

        public PredicateNode Operand { get; }
        public int Position { get; }
    }

    /// <summary>
    /// Unary minus, <c>-Operand</c>. A minus directly before an integer literal is folded into the
    /// literal instead (that is how <c>-2147483648</c> fits in an int), so this node only wraps an
    /// operand that is not a bare literal. It is a node of its own rather than <c>0 - x</c>: the two
    /// differ for floating point, where <c>-0.0</c> is not <c>0.0 - 0.0</c>.
    /// </summary>
    public sealed class Negate : PredicateNode
    {
        public Negate(PredicateNode operand, int position)
        {
            Operand = operand;
            Position = position;
        }

        public PredicateNode Operand { get; }
        public int Position { get; }
    }

    public sealed class Binary : PredicateNode
    {
        public Binary(string op, PredicateNode left, PredicateNode right, int position)
        {
            Op = op;
            Left = left;
            Right = right;
            Position = position;
        }

        public string Op { get; }
        public PredicateNode Left { get; }
        public PredicateNode Right { get; }
        public int Position { get; }
    }

    public sealed class Quantifier : PredicateNode
    {
        public Quantifier(bool requiresAll, Member source, PredicateNode body, int position)
        {
            RequiresAll = requiresAll;
            Source = source;
            Body = body;
            Position = position;
        }

        public bool RequiresAll { get; }
        public Member Source { get; }
        public PredicateNode Body { get; }
        public int Position { get; }
    }

    /// <summary>
    /// An element read in predicate position: <c>xs[i]</c>. The target is a dotted path or a
    /// member-access chain (the parser refuses anything else); the index is a full expression the
    /// semantic checker holds to be an int.
    /// </summary>
    public sealed class Index : PredicateNode
    {
        public Index(PredicateNode target, PredicateNode indexExpression, int position)
        {
            Target = target;
            IndexExpression = indexExpression;
            Position = position;
        }

        public PredicateNode Target { get; }
        public PredicateNode IndexExpression { get; }
        public int Position { get; }
    }

    /// <summary>
    /// A binder quantifier: <c>forall i: int :: body</c> or <c>exists i :: body</c>. The declared
    /// type is the dotted name exactly as written — the parser admits any type name generically,
    /// and admission of particular types is a semantic question — and is null when the binder is
    /// untyped. <see cref="NamePosition"/> is where the bound variable's name starts, so a
    /// diagnostic underlines the name the reader has to change rather than the keyword it
    /// accidentally matches inside (<c>exists</c> contains an <c>i</c>).
    /// </summary>
    public sealed class BinderQuantifier : PredicateNode
    {
        public BinderQuantifier(
            bool isForall, string name, int namePosition, string? declaredType, PredicateNode body, int position)
        {
            IsForall = isForall;
            Name = name;
            NamePosition = namePosition;
            DeclaredType = declaredType;
            Body = body;
            Position = position;
        }

        public bool IsForall { get; }
        public string Name { get; }
        public int NamePosition { get; }
        public string? DeclaredType { get; }
        public PredicateNode Body { get; }
        public int Position { get; }
    }
}
