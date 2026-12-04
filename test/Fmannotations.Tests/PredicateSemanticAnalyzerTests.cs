namespace Fmannotations.Tests;

using System.Threading.Tasks;
using Xunit;

public class PredicateSemanticAnalyzerTests
{
    [Fact]
    public async Task Invariant_UnresolvedMember_Emits_FMV0003()
    {
        var source = """
            using Fmverify.Annotations;

            public class MyClass
            {
                [Invariant("Count >= 0")]
                int Total;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Member 'Count' is not defined on type 'MyClass'", diag.GetMessage());
    }

    [Fact]
    public async Task Invariant_TypeMismatch_Emits_FMV0004()
    {
        var source = """
            using Fmverify.Annotations;

            public class MyClass
            {
                [Invariant("IsActive")]
                int IsActive;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0004", diag.Id);
        Assert.Equal("Predicate expression evaluates to 'int', but [Invariant] requires 'bool'", diag.GetMessage());
    }

    [Fact]
    public async Task Measure_TypeMismatch_Emits_FMV0004()
    {
        var source = """
            using Fmverify.Annotations;

            public class MyClass
            {
                [Measure("IsActive")]
                bool IsActive;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0004", diag.Id);
        Assert.Equal("Predicate expression evaluates to 'bool', but [Measure] requires 'int'", diag.GetMessage());
    }

    [Fact]
    public async Task Measure_ValidInt_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            public class MyClass
            {
                [Measure("Remaining")]
                public int Remaining => 5;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Invariant_IntBound_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            public class MyClass
            {
                [Invariant("Count <= int.MaxValue")]
                public int Count => 5;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Invariant_ValidBool_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            public class MyClass
            {
                [Invariant("IsValid")]
                public bool IsValid => true;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Requires_ReceiverIndependence_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            public class SeamOwner
            {
                [Requires("Unplaced < Capacity")]
                public void Step() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Ensures_ReceiverIndependence_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            public class SeamOwner
            {
                [Ensures("ResultCount == Expected")]
                public void Step() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    // Two enums share the simple name `Status`. Both declare `Done`, so picking either one would
    // type-check: the test pins that the analyzer refuses to pick rather than guessing silently.
    private const string TwoStatusEnums = """
        namespace Ns1 { public enum Status { Open, Done } }
        namespace Ns2 { public enum Status { Done, Archived } }
        """;

    [Fact]
    public async Task Invariant_AmbiguousEnumTypeName_Emits_FMV0008()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("State == Status.Done")]
            public class MyClass
            {
                public Ns1.Status State;
            }
            """ + TwoStatusEnums;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0008", diag.Id);
        Assert.Equal(
            "Type name 'Status' is ambiguous between 'Ns1.Status' and 'Ns2.Status'; qualify it with its namespace",
            diag.GetMessage());
        Assert.Equal("Status", diag.Location.SourceTree!.ToString().Substring(diag.Location.SourceSpan.Start, diag.Location.SourceSpan.Length));
    }

    [Fact]
    public async Task Invariant_QualifiedEnumTypeName_Emits_NoDiagnostics()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("State == Ns1.Status.Done")]
            public class MyClass
            {
                public Ns1.Status State;
            }
            """ + TwoStatusEnums;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Invariant", "Balance >= -100")]
    [InlineData("Measure", "-Debt")]
    [InlineData("Invariant", "Balance == -2147483648")]
    [InlineData("Measure", "-State")]
    [InlineData("Invariant", "-State < -Debt")]
    [InlineData("Invariant", "Items[-Debt + 1] > -1")]
    [InlineData("Invariant", "forall i: int :: 0 <= i && i < 3 ==> -Items[i] <= 0")]
    public async Task UnaryMinus_OnIntOrEnum_Emits_NoDiagnostics(string attribute, string predicate)
    {
        var source = $$"""
            using Fmverify.Annotations;

            public enum Level { Low, High }

            [{{attribute}}("{{predicate}}")]
            public class Account
            {
                public int Balance;
                public int Debt;
                public Level State;
                public int[] Items = null!;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task UnaryMinus_OnBool_Emits_FMV0004_AtTheOperand()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("-true == 0")]
            public class Account { }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0004", diag.Id);
        Assert.Equal("Predicate expression evaluates to 'bool', but [Invariant] requires 'int'", diag.GetMessage());
        var span = diag.Location.SourceSpan;
        Assert.StartsWith("true", diag.Location.SourceTree!.ToString().Substring(span.Start));
    }

    [Fact]
    public async Task UnaryMinus_Result_IsInt()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("-Debt")]
            public class Account { public int Debt; }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0004", diag.Id);
        Assert.Equal("Predicate expression evaluates to 'int', but [Invariant] requires 'bool'", diag.GetMessage());
    }

    [Fact]
    public async Task UnaryMinus_StaticCallOperand_IsStillContractChecked_InRequires()
    {
        var source = """
            using Fmverify.Annotations;

            public static class Limits { public static int Max(int n) => n; }

            public class Account
            {
                [Requires("-Limits.Max(1) < 0")]
                public void Withdraw() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Equal("FMV0005", Assert.Single(diagnostics).Id);
    }

    [Theory]
    [InlineData("Queue.Count == old(Queue.Count) + 1")]
    [InlineData("old(Count + 1) == Count")]
    [InlineData("old(Items[0]) == Items[0]")]
    public async Task Old_OfAnyExpression_InEnsures_Emits_NoDiagnostics(string predicate)
    {
        var source = $$"""
            using Fmverify.Annotations;

            public class Account
            {
                [Ensures("{{predicate}}")]
                public void Withdraw() { }
            }
            """;

        Assert.Empty(await AnalyzerTestHelper.GetDiagnosticsAsync(source));
    }

    [Fact]
    public async Task Old_StaticCallOperand_IsStillContractChecked_InEnsures()
    {
        var source = """
            using Fmverify.Annotations;

            public static class Limits { public static int Max(int n) => n; }

            public class Account
            {
                [Ensures("old(Limits.Max(1)) < 0")]
                public void Withdraw() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Equal("FMV0005", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Old_BinderInsideOld_IsStillScopeChecked()
    {
        var source = """
            using Fmverify.Annotations;

            public class Account
            {
                [Ensures("old(forall i: int :: forall i: int :: Items[i] > 0)")]
                public void Withdraw() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Equal("FMV0006", Assert.Single(diagnostics).Id);
    }
}
