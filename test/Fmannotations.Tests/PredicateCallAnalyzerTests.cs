namespace Fmannotations.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

/// <summary>
/// FMV0005: a call in a predicate must reach a method that says what it guarantees. Covers both
/// resolution paths — the full one <c>[Invariant]</c>/<c>[Measure]</c> take, and the static-only one
/// the receiver-independence rule leaves <c>[Requires]</c>/<c>[Ensures]</c> — and the argument rules
/// that decide whether a callee is a candidate at all.
/// </summary>
public class PredicateCallAnalyzerTests
{
    private static string Underlined(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.ToString().Substring(
            diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length);

    [Fact]
    public async Task Invariant_InstanceCallWithoutContract_Emits_FMV0005()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("IsReady()")]
            public class Seam
            {
                public bool IsReady() => true;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0005", diag.Id);
        Assert.Equal("Predicate call 'IsReady' has no [Requires] or [Ensures] contract", diag.GetMessage());
        Assert.Equal("IsReady()", Underlined(diag));
    }

    [Theory]
    [InlineData("Requires")]
    [InlineData("Ensures")]
    public async Task Invariant_InstanceCallWithContract_Emits_NoDiagnostics(string contract)
    {
        var source = $$"""
            using Fmverify.Annotations;

            [Invariant("IsReady()")]
            public class Seam
            {
                [{{contract}}("true")]
                public bool IsReady() => true;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Invariant_CallOnMemberWithoutContract_Emits_FMV0005()
    {
        var source = """
            using Fmverify.Annotations;

            public class Checker
            {
                public bool IsValid() => true;
            }

            [Invariant("Inner.IsValid()")]
            public class Seam
            {
                public Checker Inner = new Checker();
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0005", diag.Id);
        Assert.Equal("Predicate call 'Inner.IsValid' has no [Requires] or [Ensures] contract", diag.GetMessage());
    }

    [Fact]
    public async Task Invariant_CallOnMemberWithContract_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            public class Checker
            {
                [Ensures("true")]
                public bool IsValid() => true;
            }

            [Invariant("Inner.IsValid()")]
            public class Seam
            {
                public Checker Inner = new Checker();
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Invariant_StaticCallWithoutContract_Emits_FMV0005()
    {
        var source = """
            using Fmverify.Annotations;

            public static class Rules
            {
                public static bool Allowed(int n) => n > 0;
            }

            [Invariant("Rules.Allowed(Count)")]
            public class Seam
            {
                public int Count;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0005", diag.Id);
        Assert.Equal("Predicate call 'Rules.Allowed' has no [Requires] or [Ensures] contract", diag.GetMessage());
    }

    [Fact]
    public async Task Invariant_StaticCallWithContract_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            public static class Rules
            {
                [Requires("true")]
                public static bool Allowed(int n) => n > 0;
            }

            [Invariant("Rules.Allowed(Count)")]
            public class Seam
            {
                public int Count;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Requires")]
    [InlineData("Ensures")]
    public async Task ContractStaticCallWithoutContract_Emits_FMV0005(string attribute)
    {
        // [Requires]/[Ensures] resolve nothing on the receiver, but a type-qualified call names its
        // own type, so its callee contract is still checked.
        var source = $$"""
            using Fmverify.Annotations;

            public static class Rules
            {
                public static bool Allowed(int n) => n > 0;
            }

            public class Seam
            {
                [{{attribute}}("Rules.Allowed(1) && Ready")]
                public void Step() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0005", diag.Id);
        Assert.Equal("Predicate call 'Rules.Allowed' has no [Requires] or [Ensures] contract", diag.GetMessage());
    }

    [Theory]
    [InlineData("Requires")]
    [InlineData("Ensures")]
    public async Task ContractStaticCallWithContract_Emits_NoDiagnostics(string attribute)
    {
        var source = $$"""
            using Fmverify.Annotations;

            public static class Rules
            {
                [Ensures("true")]
                public static bool Allowed(int n) => n > 0;
            }

            public class Seam
            {
                [{{attribute}}("Rules.Allowed(1) && Ready")]
                public void Step() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Requires_InstanceCallWithoutContract_Emits_NoDiagnostics()
    {
        // Receiver independence: the receiver at gate time is not the declaring type, so an
        // unqualified call is not resolved against it — not even to report a missing contract.
        var source = """
            using Fmverify.Annotations;

            public class Seam
            {
                public bool IsReady() => true;

                [Requires("IsReady()")]
                public void Step() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Requires_StaticCallWithWrongArity_Emits_NoDiagnostics()
    {
        // No static method of that arity means the name more likely belongs to the runtime
        // receiver, which this pass must not judge.
        var source = """
            using Fmverify.Annotations;

            public static class Rules
            {
                public static bool Allowed(int n) => n > 0;
            }

            public class Seam
            {
                [Requires("Rules.Allowed(1, 2)")]
                public void Step() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Invariant_CallWithWrongArity_Emits_FMV0003_NotFMV0005()
    {
        // A callee whose arity does not match is no candidate at all, so the call names nothing
        // rather than an uncontracted method — even when the right-named method has a contract.
        var source = """
            using Fmverify.Annotations;

            [Invariant("Allowed(1, 2)")]
            public class Seam
            {
                [Requires("true")]
                public bool Allowed(int n) => n > 0;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Member 'Allowed' is not defined on type 'Seam'", diag.GetMessage());
    }

    [Fact]
    public async Task Invariant_CallWithIntArgumentToLongParameter_IsRefused()
    {
        // C# widens int to long, but the runtime binds by the boxed value's type and never makes
        // that call, so the analyzer must not admit it either.
        var source = """
            using Fmverify.Annotations;

            [Invariant("Within(Count)")]
            public class Seam
            {
                public int Count;

                [Requires("true")]
                public bool Within(long n) => n > 0;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Member 'Within' is not defined on type 'Seam'", diag.GetMessage());
    }

    [Theory]
    [InlineData("int")]
    [InlineData("object")]
    [InlineData("Kind")]
    public async Task Invariant_CallWithRuntimeBindableArgument_Emits_NoDiagnostics(string parameterType)
    {
        // Identity, boxing, and the enum-as-int rule are conversions the runtime reproduces.
        var source = $$"""
            using Fmverify.Annotations;

            public enum Kind { A, B }

            [Invariant("Within(Count)")]
            public class Seam
            {
                public int Count;

                [Requires("true")]
                public bool Within({{parameterType}} n) => true;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Invariant_ContractedOverloadChosenOverUncontracted_Emits_NoDiagnostics()
    {
        // Candidates are every overload the arguments bind to; one with a contract is enough.
        var source = """
            using Fmverify.Annotations;

            [Invariant("Within(Count)")]
            public class Seam
            {
                public int Count;

                public bool Within(int n) => true;

                [Ensures("true")]
                public bool Within(object n) => true;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }
}
