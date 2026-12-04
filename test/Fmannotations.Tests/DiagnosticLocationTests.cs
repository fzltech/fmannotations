namespace Fmannotations.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

/// <summary>
/// Where a diagnostic is underlined. A predicate position is an offset into the string's
/// <em>value</em>; the span must land on the same characters in the <em>source</em>, which differs
/// from the value wherever the literal has escapes or a longer opening delimiter.
/// </summary>
public class DiagnosticLocationTests
{
    private static string Underlined(Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        return diagnostic.Location.SourceTree!.ToString().Substring(span.Start, span.Length);
    }

    private const string FlagClass = """
        public class TestClass
        {
            public bool Flag { get; set; }
        }
        """;

    [Fact]
    public async Task Plain_string_underlines_the_unknown_member()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Flag && Missing")]
            """ + FlagClass;

        var diag = Assert.Single(await AnalyzerTestHelper.GetDiagnosticsAsync(source));

        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Missing", Underlined(diag));
    }

    [Fact]
    public async Task Escape_before_the_error_does_not_shift_the_underline()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Flag\t&& Missing")]
            """ + FlagClass;

        var diag = Assert.Single(await AnalyzerTestHelper.GetDiagnosticsAsync(source));

        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Missing", Underlined(diag));
    }

    [Fact]
    public async Task Hex_escape_at_a_syntax_error_is_underlined_whole()
    {
        // \x25 is '%', which is not part of the expression language.
        var source = """
            using Fmverify.Annotations;

            [Invariant("Flag \x25 Flag")]
            """ + FlagClass;

        var diag = Assert.Single(await AnalyzerTestHelper.GetDiagnosticsAsync(source));

        Assert.Equal("FMV0001", diag.Id);
        Assert.Equal(@"\x25", Underlined(diag));
    }

    [Fact]
    public async Task Verbatim_doubled_quote_at_a_syntax_error_is_underlined_whole()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant(@"Flag "" Flag")]
            """ + FlagClass;

        var diag = Assert.Single(await AnalyzerTestHelper.GetDiagnosticsAsync(source));

        Assert.Equal("FMV0001", diag.Id);
        Assert.Equal("\"\"", Underlined(diag));
    }

    [Fact]
    public async Task Single_line_raw_string_underlines_the_unknown_member()
    {
        var source = """"
            using Fmverify.Annotations;

            [Invariant("""Flag && Missing""")]
            """" + FlagClass;

        var diag = Assert.Single(await AnalyzerTestHelper.GetDiagnosticsAsync(source));

        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Missing", Underlined(diag));
    }

    [Fact]
    public async Task Misplaced_old_underlines_the_old_call()
    {
        var source = """
            using Fmverify.Annotations;

            public class TestClass
            {
                [Requires("Count > 0 && old(Count) > 0")]
                public void Step() { }
            }
            """;

        var diag = Assert.Single(await AnalyzerTestHelper.GetDiagnosticsAsync(source));

        Assert.Equal("FMV0002", diag.Id);
        Assert.Equal("old(Count)", Underlined(diag));
    }

    [Fact]
    public async Task Misplaced_old_of_an_expression_underlines_the_whole_call()
    {
        var source = """
            using Fmverify.Annotations;

            public class TestClass
            {
                [Requires("old(Queue.Count + (1)) > 0")]
                public void Step() { }
            }
            """;

        var diag = Assert.Single(await AnalyzerTestHelper.GetDiagnosticsAsync(source));

        Assert.Equal("FMV0002", diag.Id);
        Assert.Equal("old(Queue.Count + (1))", Underlined(diag));
        Assert.Equal(
            "old(Queue.Count + (1)) cannot be used in [Requires]; old(...) is only permitted in [Ensures]",
            diag.GetMessage());
    }
}
