namespace Fmannotations.Tests;

using System.Linq;
using System.Threading.Tasks;
using Fmverify.Annotations.Analyzers.Parsing;
using Xunit;

/// <summary>
/// String literals (#41): ordinal <c>==</c>/<c>!=</c> and <c>.Length</c>, nothing else.
/// </summary>
public class StringLiteralTests
{
    [Theory]
    [InlineData("Status == \"open\"", "open")]
    [InlineData("Status == \"\"", "")]
    [InlineData("Status == \"two words, and: symbols < > ( )\"", "two words, and: symbols < > ( )")]
    [InlineData("Status == \"null\"", "null")]
    public void String_literal_parses_to_its_exact_text(string expr, string value)
    {
        Assert.True(PredicateParser.TryParse(expr, out var root, out var error), error?.Message);

        var binary = Assert.IsType<PredicateNode.Binary>(root);
        var literal = Assert.IsType<PredicateNode.StringLiteral>(binary.Right);
        Assert.Equal(value, literal.Value);
        Assert.Equal(expr.IndexOf('"'), literal.Position);
    }

    [Theory]
    [InlineData("\"open\" != Status")]
    [InlineData("\"open\".Length == 4")]
    [InlineData("Status != \"a\" && Status != \"b\"")]
    [InlineData("Status != null ==> Status != \"x\"")]
    public void String_literal_in_expressions_parses(string expr)
    {
        Assert.True(PredicateParser.TryParse(expr, out _, out var error), error?.Message);
    }

    [Theory]
    [InlineData("Status == \"open", 10, "the string literal opened at 10 is not closed.")]
    [InlineData("Status == \"a\\\"b\"", 12, "a string literal cannot contain a backslash, at 12: the grammar has no escape sequences.")]
    [InlineData("Status == \"a\nb\"", 10, "the string literal opened at 10 is not closed on its line.")]
    [InlineData("Status == 'a'", 10, "''' is not part of the expression language, at 10.")]
    public void Malformed_string_literal_is_a_syntax_error(string expr, int position, string message)
    {
        Assert.False(PredicateParser.TryParse(expr, out var root, out var error));
        Assert.Null(root);
        Assert.Equal(position, error!.Position);
        Assert.Equal(message, error.Message);
    }

    private static string Holder(string predicate) => $$"""
        using Fmverify.Annotations;

        [Invariant("{{predicate}}")]
        public class Ticket
        {
            public string Status = "";
            public string Owner = "";
            public int Count;
            public string[] Tags = null!;
        }
        """;

    [Theory]
    [InlineData("Status == \\\"open\\\"")]
    [InlineData("\\\"open\\\" != Status")]
    [InlineData("Status == Owner")]
    [InlineData("Status.Length > 0")]
    [InlineData("Status.Length == Count")]
    [InlineData("\\\"abc\\\".Length == 3")]
    [InlineData("Status != null && Status != \\\"\\\"")]
    [InlineData("Tags[0] == \\\"x\\\"")]
    public async Task Invariant_admitted_string_forms_Emit_NoDiagnostics(string predicate)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Holder(predicate));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Status.ToUpper == Status", "ToUpper")]
    [InlineData("Status.Trim == \\\"x\\\"", "Trim")]
    [InlineData("\\\"x\\\".ToLower == Status", "ToLower")]
    [InlineData("Status.GetHashCode == 0", "GetHashCode")]
    public async Task Invariant_other_string_members_Emit_FMV0009(string predicate, string member)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Holder(predicate));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0009", diag.Id);
        Assert.Equal(
            $"'{member}' cannot be read on a string; a predicate compares strings with ordinal == and != and reads only .Length",
            diag.GetMessage());
        Assert.Equal(member, diag.Location.SourceTree!.ToString().Substring(diag.Location.SourceSpan.Start, diag.Location.SourceSpan.Length));
    }

    [Theory]
    [InlineData("Status == 1", "int", "string")]
    [InlineData("Count == \\\"1\\\"", "string", "int")]
    [InlineData("Status < Owner", "string", "int")]
    [InlineData("Status + Owner == Status", "string", "int")]
    [InlineData("Status", "string", "bool")]
    public async Task Invariant_strings_outside_equality_Emit_FMV0004(string predicate, string actual, string expected)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Holder(predicate));

        var diag = diagnostics.First();
        Assert.Equal("FMV0004", diag.Id);
        Assert.Contains($"evaluates to '{actual}'", diag.GetMessage());
        Assert.Contains($"requires '{expected}'", diag.GetMessage());
    }

    [Fact]
    public async Task Invariant_string_in_membership_Emits_FMV0004()
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Holder("Status in Tags"));

        Assert.Equal("FMV0004", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Requires_string_literal_Emits_NoDiagnostics_and_squiggles_map_past_escapes()
    {
        // [Requires] members are not resolved, so only syntax is checked; the misplaced null after
        // two escaped quotes must still be underlined at the null itself.
        var source = """
            using Fmverify.Annotations;

            public class Ticket
            {
                public string Status = "";

                [Requires("Status != \"closed\"")]
                public void Close() { }

                [Requires("Status != \"x\" && null")]
                public void Reopen() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0001", diag.Id);
        // FMV0001 underlines the one character the parser stopped at: the n of null.
        Assert.Equal(source.IndexOf("&& null") + 3, diag.Location.SourceSpan.Start);
    }
}
