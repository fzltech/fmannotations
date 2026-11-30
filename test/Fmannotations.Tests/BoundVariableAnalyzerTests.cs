namespace Fmannotations.Tests;

using System.Threading.Tasks;
using Xunit;

/// <summary>
/// FMV0006: a <c>forall</c>/<c>exists</c> binder that is bound twice, declared with a type other than
/// <c>int</c>, or left untyped with no index read to infer its type from.
/// </summary>
public class BoundVariableAnalyzerTests
{
    private static string Annotated(string attribute, string expression) => $$"""
        using Fmverify.Annotations;

        [{{attribute}}("{{expression}}")]
        public class Seam
        {
            public int[] Xs = new int[0];
            public int Count;
        }
        """;

    [Fact]
    public async Task Invariant_DoubleBinding_Emits_FMV0006()
    {
        var source = Annotated("Invariant", "forall i: int :: forall i: int :: Xs[i] >= 0");

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0006", diag.Id);
        Assert.Equal("Bound variable 'i' is already bound by an enclosing quantifier", diag.GetMessage());

        // The inner binding is the one underlined, not the outer one nor the 'i' in 'int'.
        var inner = source.IndexOf("forall i: int :: forall i") + "forall i: int :: forall ".Length;
        Assert.Equal(inner, diag.Location.SourceSpan.Start);
        Assert.Equal(1, diag.Location.SourceSpan.Length);
    }

    [Theory]
    [InlineData("Requires")]
    [InlineData("Ensures")]
    public async Task ContractDoubleBinding_Emits_FMV0006(string attribute)
    {
        // Scoping needs no type information, so it runs even where receiver independence keeps
        // every member unresolved.
        var source = $$"""
            using Fmverify.Annotations;

            public class Seam
            {
                [{{attribute}}("exists k :: forall k :: Ys[k] == 0")]
                public void Step() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0006", diag.Id);
        Assert.Equal("Bound variable 'k' is already bound by an enclosing quantifier", diag.GetMessage());
    }

    [Theory]
    [InlineData("(forall i :: Xs[i] >= 0) && (exists i :: Xs[i] == 0)")]
    [InlineData("forall i :: forall j :: Xs[i] <= Xs[j] + Count")]
    public async Task Invariant_DistinctOrSiblingBindings_Emit_NoDiagnostics(string expression)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Annotated("Invariant", expression));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("bool")]
    [InlineData("long")]
    [InlineData("System.Int32")]
    public async Task Invariant_NonIntDeclaredType_Emits_FMV0006(string declared)
    {
        // The admission rule is textual: `System.Int32` is refused exactly like `bool`.
        var source = Annotated("Invariant", $"forall i: {declared} :: Xs[0] >= 0");

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0006", diag.Id);
        Assert.Equal(
            $"Bound variable 'i' has declared type '{declared}', and only int binders are admitted in this slice",
            diag.GetMessage());
    }

    [Theory]
    [InlineData("forall i :: i >= 0")]
    [InlineData("exists i :: Xs[0] == i")]
    public async Task Invariant_UntypedBinderWithoutIndexRead_Emits_FMV0006(string expression)
    {
        // A bare binder in a comparison names a value, not an index, so it pins no type.
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Annotated("Invariant", expression));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0006", diag.Id);
        Assert.Equal(
            "Bound variable 'i' cannot have its type inferred from an index read; write the binder's type, like 'i: int'",
            diag.GetMessage());
    }

    [Theory]
    [InlineData("forall i :: Xs[i] >= 0")]
    [InlineData("exists i :: Xs[i + 1] > Xs[i]")]
    [InlineData("forall i: int :: i >= 0")]
    [InlineData("forall i: int :: Xs[i] >= 0")]
    public async Task Invariant_TypedOrIndexInferredBinder_Emits_NoDiagnostics(string expression)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Annotated("Invariant", expression));

        Assert.Empty(diagnostics);
    }
}
