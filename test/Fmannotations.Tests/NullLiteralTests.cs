namespace Fmannotations.Tests;

using System.Threading.Tasks;
using Fmverify.Annotations.Analyzers.Parsing;
using Xunit;

/// <summary>
/// The <c>null</c> literal (#40): admitted only as one side of <c>==</c> or <c>!=</c>, against an
/// operand that can be null.
/// </summary>
public class NullLiteralTests
{
    [Theory]
    [InlineData("Head != null")]
    [InlineData("Head == null")]
    [InlineData("null == Head")]
    [InlineData("Head.Next != null")]
    [InlineData("Find(1) != null")]
    [InlineData("old(Head) == null")]
    [InlineData("Head != null ==> Head.Value >= 0")]
    [InlineData("!(Head == null)")]
    [InlineData("(null) == Head")]
    [InlineData("all(Nodes, Next != null)")]
    [InlineData("forall i: int :: Items[i] != null")]
    public void Null_beside_equality_parses(string expr)
    {
        var ok = PredicateParser.TryParse(expr, out var root, out var error);
        Assert.True(ok, error?.Message);
        Assert.NotNull(root);
    }

    [Fact]
    public void Null_parses_to_a_null_literal_operand()
    {
        Assert.True(PredicateParser.TryParse("Head != null", out var root, out _));

        var binary = Assert.IsType<PredicateNode.Binary>(root);
        Assert.Equal("!=", binary.Op);
        Assert.IsType<PredicateNode.Member>(binary.Left);
        Assert.Equal(8, Assert.IsType<PredicateNode.NullLiteral>(binary.Right).Position);
    }

    [Theory]
    [InlineData("null", 0)]
    [InlineData("null + 1 == 2", 0)]
    [InlineData("Head < null", 7)]
    [InlineData("old(null) == Head", 4)]
    [InlineData("null.Value == 0", 0)]
    [InlineData("Contains(null)", 9)]
    [InlineData("null in Items", 0)]
    [InlineData("!null", 1)]
    [InlineData("null == null", 8)]
    public void Null_anywhere_else_is_a_syntax_error_at_the_null(string expr, int position)
    {
        var ok = PredicateParser.TryParse(expr, out var root, out var error);

        Assert.False(ok);
        Assert.Null(root);
        Assert.Equal(position, error!.Position);
    }

    [Fact]
    public void Null_misplaced_message_says_how_to_use_it()
    {
        PredicateParser.TryParse("Head < null", out _, out var error);

        Assert.Equal("null at 7 can only be compared with == or !=, like 'Head != null'.", error!.Message);
    }

    [Fact]
    public async Task Misplaced_null_in_Requires_Emits_FMV0001()
    {
        // [Requires] operands are not typed by the analyzer, so the parser's rule is what holds here.
        var source = """
            using Fmverify.Annotations;

            public class Box
            {
                public object Value = null!;

                [Requires("Value < null")]
                public void Take() { }
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Equal("FMV0001", Assert.Single(diagnostics).Id);
    }

    private const string Members = """
        public class Node { public Node Next = null!; public int Value; }
        public enum Mode { Off, On }
        """;

    [Theory]
    [InlineData("Head != null")]
    [InlineData("null == Head")]
    [InlineData("Name != null")]
    [InlineData("Limit != null")]
    [InlineData("Choice == null")]
    [InlineData("Head.Next != null")]
    [InlineData("Head != null ==> Head.Value >= 0")]
    [InlineData("Items != null && Items[0] != null")]
    public async Task Invariant_nullable_operand_Emits_NoDiagnostics(string predicate)
    {
        var source = $$"""
            using Fmverify.Annotations;

            [Invariant("{{predicate}}")]
            public class Holder
            {
                public Node Head = null!;
                public string Name = "";
                public int? Limit;
                public Mode? Choice;
                public Node[] Items = null!;
            }
            """ + Members;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Count != null", "int")]
    [InlineData("null == IsOpen", "bool")]
    [InlineData("Setting == null", "int")]
    [InlineData("Size != null", "Point")]
    public async Task Invariant_operand_that_cannot_be_null_Emits_FMV0004(string predicate, string shown)
    {
        var source = $$"""
            using Fmverify.Annotations;

            [Invariant("{{predicate}}")]
            public class Holder
            {
                public int Count;
                public bool IsOpen;
                public Mode Setting;
                public Point Size;
            }

            public struct Point { public int X; }
            """ + Members;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0004", diag.Id);
        Assert.Equal(
            $"Predicate expression evaluates to '{shown}', but [Invariant] requires 'a reference or nullable type'",
            diag.GetMessage());
    }

    [Fact]
    public async Task Invariant_type_parameter_operands_follow_CSharp()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Any != null && Ref != null")]
            public class Open<TAny, TRef> where TRef : class
            {
                public TAny Any = default!;
                public TRef Ref = default!;
            }

            [Invariant("Value != null")]
            public class Struct<T> where T : struct
            {
                public T Value;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0004", diag.Id);
        Assert.Contains("evaluates to 'T'", diag.GetMessage());
    }
}
