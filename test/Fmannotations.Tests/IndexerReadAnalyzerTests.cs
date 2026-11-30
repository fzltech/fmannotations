namespace Fmannotations.Tests;

using System.Threading.Tasks;
using Xunit;

/// <summary>
/// FMV0007: an index read whose target is not a collection the runtime reads by position, or whose
/// index is not an int.
/// </summary>
public class IndexerReadAnalyzerTests
{
    private static string WithMember(string memberType, string expression) => $$"""
        using System.Collections;
        using System.Collections.Generic;
        using Fmverify.Annotations;

        [Invariant("{{expression}}")]
        public class Seam
        {
            public {{memberType}} Target = default!;
            public int[] Xs = new int[0];
            public bool Flag;
            public Kind Which;
        }

        public enum Kind { A, B }

        public class Counted
        {
            public int this[int i] => i;
            public int Count => 0;
        }

        public class Uncounted
        {
            public int this[int i] => i;
        }
        """;

    [Fact]
    public async Task Invariant_StringTarget_Emits_FMV0007()
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(WithMember("string", "Target[0] == 0"));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0007", diag.Id);
        Assert.Equal(
            "Indexer read 'Target' is a string; a string is not an indexable collection in this language",
            diag.GetMessage());
    }

    [Theory]
    [InlineData("Dictionary<int, int>")]
    [InlineData("IDictionary<int, int>")]
    [InlineData("IReadOnlyDictionary<int, int>")]
    [InlineData("SortedList<int, int>")]
    [InlineData("Hashtable")]
    public async Task Invariant_DictionaryTarget_Emits_FMV0007(string memberType)
    {
        // Refused by interface, so a concrete type that implements one is caught as well.
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(WithMember(memberType, "Target[0] == 0"));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0007", diag.Id);
        Assert.Equal(
            "Indexer read 'Target' is a dictionary; its indexer reads by key, not by position",
            diag.GetMessage());
    }

    [Theory]
    [InlineData("int")]
    [InlineData("Uncounted")]
    [InlineData("IEnumerable<int>")]
    public async Task Invariant_NonIndexableTarget_Emits_FMV0007(string memberType)
    {
        // An int indexer alone is not enough: without an int Count or Length the runtime has no range.
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(WithMember(memberType, "Target[0] == 0"));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0007", diag.Id);
        Assert.Equal("Indexer read 'Target' is not an indexable collection", diag.GetMessage());
    }

    [Fact]
    public async Task Invariant_NonIntIndex_Emits_FMV0007()
    {
        var source = WithMember("int", "Xs[Flag] == 0");

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0007", diag.Id);
        Assert.Equal("Indexer read 'Xs' needs an int index, and 'bool' is not one", diag.GetMessage());

        // The index is underlined, since that is what has to change.
        var flag = source.IndexOf("Xs[Flag]") + "Xs[".Length;
        Assert.Equal(flag, diag.Location.SourceSpan.Start);
    }

    [Fact]
    public async Task Invariant_NonGenericIList_IsNotAnIndexerProblem()
    {
        // A non-generic IList has no type argument to read an element type from, and its Count is
        // inherited from ICollection. It must neither throw inside the analyzer nor be refused as
        // an indexer problem: it is admitted with an object element, which then fails to compare
        // as an int — a type mismatch, not an indexer one.
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(WithMember("IList", "Target[0] == 0"));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0004", diag.Id);
    }

    [Theory]
    [InlineData("int[]")]
    [InlineData("List<int>")]
    [InlineData("IList<int>")]
    [InlineData("IReadOnlyList<int>")]
    [InlineData("Counted")]
    public async Task Invariant_IndexableTarget_Emits_NoDiagnostics(string memberType)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(WithMember(memberType, "Target[0] >= 0"));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Xs[Which] >= 0")]
    [InlineData("Xs[Xs[0] + 1] >= 0")]
    public async Task Invariant_EnumOrComputedIntIndex_Emits_NoDiagnostics(string expression)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(WithMember("int", expression));

        Assert.Empty(diagnostics);
    }
}
