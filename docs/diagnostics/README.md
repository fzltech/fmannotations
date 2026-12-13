# Fmverify.Annotations analyzer diagnostics

The Roslyn analyzer shipped in the `Fmverify.Annotations` package checks the predicate strings in
`[Requires]`, `[Ensures]`, `[Invariant]` and `[Measure]`. Every diagnostic is an error by default.
The predicate language itself is described in the [grammar reference](../grammar.md).

| ID | Title | First shipped |
|----|-------|---------------|
| [FMV0001](FMV0001.md) | Predicate expression syntax error | 0.5.0 |
| [FMV0002](FMV0002.md) | Illegal `old(...)` placement | 0.5.0 |
| [FMV0003](FMV0003.md) | Member not defined on type | 0.5.0 |
| [FMV0004](FMV0004.md) | Predicate expression type mismatch | 0.5.0 |
| [FMV0005](FMV0005.md) | Predicate call has no callee contract | 0.5.0 |
| [FMV0006](FMV0006.md) | Bound variable problem | 0.5.0 |
| [FMV0007](FMV0007.md) | Indexer read problem | 0.5.0 |
| [FMV0008](FMV0008.md) | Ambiguous type name | unreleased |
| [FMV0009](FMV0009.md) | String member not admitted | unreleased |

Which rule shipped in which version, and any later change to a rule's severity, is recorded in
[`AnalyzerReleases.Shipped.md`](../../src/Fmverify.Annotations.Analyzers/AnalyzerReleases.Shipped.md)
and [`AnalyzerReleases.Unshipped.md`](../../src/Fmverify.Annotations.Analyzers/AnalyzerReleases.Unshipped.md).

## Where member checks apply

`[Invariant]` and `[Measure]` are checked against the type they are declared on, so member names,
result types and indexer reads are all resolved there.

`[Requires]` and `[Ensures]` are not. At gate time their receiver is not necessarily the declaring
type (the receiver-independence rule), so their member names are left unresolved. They are still
checked for syntax, `old(...)` placement, binder scoping, and the contracts of static calls, because
a static call names its own type.
