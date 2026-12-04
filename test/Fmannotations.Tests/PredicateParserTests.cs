using Fmverify.Annotations.Analyzers.Parsing;
using Xunit;

namespace Fmannotations.Tests;

public class PredicateParserTests
{
    [Theory]
    [InlineData("Count >= 0")]
    [InlineData("!Done || Success")]
    [InlineData("old(Count) - 1 == Count")]
    [InlineData("all(Items, Active)")]
    [InlineData("any(Values, Pending == 1)")]
    [InlineData("Target.Details.Status == 2")]
    [InlineData("Count <= int.MaxValue")]
    [InlineData("Count >= int.MinValue")]
    public void Valid_expressions_parse_successfully(string expr)
    {
        var ok = PredicateParser.TryParse(expr, out var root, out var error);
        Assert.True(ok, error?.Message);
        Assert.NotNull(root);
    }

    [Theory]
    [InlineData("Count >=", 8)]
    [InlineData("old()", 4)]
    [InlineData("old(Count", 9)]
    [InlineData("all(Items)", 9)]
    public void Invalid_expressions_return_error_and_position(string expr, int expectedPos)
    {
        var ok = PredicateParser.TryParse(expr, out var root, out var error);
        Assert.False(ok);
        Assert.Null(root);
        Assert.NotNull(error);
        Assert.Equal(expectedPos, error.Position);
    }

    [Theory]
    [InlineData("forall i: int :: xs[i] >= 0")]
    [InlineData("forall i :: xs[i] >= 0")]
    [InlineData("exists i :: xs[i] == 0")]
    [InlineData("forall i: Foo.Bar :: true")]
    [InlineData("forall i :: forall j :: xs[i] == xs[j]")]
    [InlineData("xs[i + 1] > xs[i]")]
    [InlineData("xs[i][j] >= 0")]
    [InlineData("!xs[i]")]
    [InlineData("a ==> b")]
    [InlineData("a ==> b ==> c")]
    [InlineData("!a ==> b")]
    [InlineData("!(a ==> b)")]
    [InlineData("(a ==> b)")]
    [InlineData("all(Items, forall j :: Self[j] > 0 ==> Flag)")]
    [InlineData("forall i :: xs[i] in ys")]
    [InlineData("(x)[i] >= 0")]
    public void Binder_grammar_parses(string expr)
    {
        var ok = PredicateParser.TryParse(expr, out var root, out var error);
        Assert.True(ok, error?.Message);
        Assert.NotNull(root);
    }

    [Fact]
    public void Binder_node_carries_its_parts()
    {
        PredicateParser.TryParse("forall i: int :: xs[i] >= 0", out var root, out _);
        var binder = Assert.IsType<PredicateNode.BinderQuantifier>(root);
        Assert.True(binder.IsForall);
        Assert.Equal("i", binder.Name);
        Assert.Equal("int", binder.DeclaredType);
        var comparison = Assert.IsType<PredicateNode.Binary>(binder.Body);
        Assert.Equal(">=", comparison.Op);
        Assert.IsType<PredicateNode.Index>(comparison.Left);
    }

    [Fact]
    public void Untyped_binder_carries_null_type_and_exists_carries_isForall_false()
    {
        PredicateParser.TryParse("exists i :: xs[i] == 0", out var root, out _);
        var binder = Assert.IsType<PredicateNode.BinderQuantifier>(root);
        Assert.False(binder.IsForall);
        Assert.Null(binder.DeclaredType);
    }

    [Fact]
    public void Dotted_type_name_is_kept_as_written()
    {
        PredicateParser.TryParse("forall i: Foo.Bar :: true", out var root, out _);
        Assert.Equal("Foo.Bar", Assert.IsType<PredicateNode.BinderQuantifier>(root).DeclaredType);
    }

    [Fact]
    public void Implication_is_right_associative()
    {
        PredicateParser.TryParse("a ==> b ==> c", out var root, out _);
        var outer = Assert.IsType<PredicateNode.Binary>(root);
        Assert.Equal("==>", outer.Op);
        Assert.IsType<PredicateNode.Member>(outer.Left);
        Assert.Equal("==>", Assert.IsType<PredicateNode.Binary>(outer.Right).Op);
    }

    [Fact]
    public void The_binder_body_extends_over_an_implication()
    {
        PredicateParser.TryParse("forall i :: p ==> q", out var root, out _);
        var binder = Assert.IsType<PredicateNode.BinderQuantifier>(root);
        Assert.Equal("==>", Assert.IsType<PredicateNode.Binary>(binder.Body).Op);
    }

    [Fact]
    public void An_index_read_binds_tighter_than_a_comparison()
    {
        PredicateParser.TryParse("xs[i] >= 0", out var root, out _);
        var comparison = Assert.IsType<PredicateNode.Binary>(root);
        Assert.Equal(">=", comparison.Op);
        var index = Assert.IsType<PredicateNode.Index>(comparison.Left);
        Assert.IsType<PredicateNode.Member>(index.Target);
        Assert.IsType<PredicateNode.Member>(index.IndexExpression);
    }

    [Fact]
    public void Negation_applies_after_indexing()
    {
        PredicateParser.TryParse("!xs[i]", out var root, out _);
        var not = Assert.IsType<PredicateNode.Not>(root);
        Assert.IsType<PredicateNode.Index>(not.Operand);
    }

    [Theory]
    [InlineData("f(x)[i]", 4)]
    [InlineData("(1)[i]", 3)]
    [InlineData("forall", 6)]
    [InlineData("forall i", 8)]
    [InlineData("forall i ::", 11)]
    [InlineData("forall :: p", 7)]
    [InlineData("forall i: :: p", 10)]
    [InlineData("forall i int :: p", 9)]
    [InlineData("forall i: int p", 14)]
    [InlineData("xs[]", 3)]
    [InlineData("xs[i", 4)]
    [InlineData("forall.Count > 0", 6)]
    [InlineData("exists.Count > 0", 6)]
    [InlineData("forall i: int :: old(x) == 0", 17)]
    public void Binder_and_index_mistakes_are_refused(string expr, int expectedPos)
    {
        var ok = PredicateParser.TryParse(expr, out var root, out var error);
        Assert.False(ok);
        Assert.Null(root);
        Assert.NotNull(error);
        Assert.Equal(expectedPos, error.Position);
    }

    [Theory]
    [InlineData("Balance >= -100")]
    [InlineData("-Debt")]
    [InlineData("x == -2147483648")]
    [InlineData("x == - 5")]
    [InlineData("a - -1 > 0")]
    [InlineData("--x")]
    [InlineData("-(a + b)")]
    [InlineData("-xs[i] > 0")]
    [InlineData("-f(x) < 0")]
    [InlineData("-int.MaxValue == int.MinValue + 1")]
    [InlineData("xs[-1 + i] > 0")]
    public void Unary_minus_parses(string expr)
    {
        var ok = PredicateParser.TryParse(expr, out var root, out var error);
        Assert.True(ok, error?.Message);
        Assert.NotNull(root);
    }

    [Theory]
    [InlineData("-100", -100)]
    [InlineData("- 7", -7)]
    [InlineData("-0", 0)]
    [InlineData("-2147483648", int.MinValue)]
    public void Negated_integer_literal_folds_into_a_literal(string expr, int expected)
    {
        Assert.True(PredicateParser.TryParse(expr, out var root, out var error), error?.Message);
        var literal = Assert.IsType<PredicateNode.IntLiteral>(root);
        Assert.Equal(expected, literal.Value);
        Assert.Equal(0, literal.Position);
    }

    [Fact]
    public void Negated_member_is_a_negate_node_at_the_minus()
    {
        Assert.True(PredicateParser.TryParse("  -Debt", out var root, out var error), error?.Message);
        var negate = Assert.IsType<PredicateNode.Negate>(root);
        Assert.Equal(2, negate.Position);
        Assert.Equal("Debt", Assert.IsType<PredicateNode.Member>(negate.Operand).Shown);
    }

    [Fact]
    public void Unary_minus_binds_tighter_than_binary_minus_and_looser_than_postfix()
    {
        Assert.True(PredicateParser.TryParse("-a - b", out var root, out _));
        var minus = Assert.IsType<PredicateNode.Binary>(root);
        Assert.Equal("-", minus.Op);
        Assert.IsType<PredicateNode.Negate>(minus.Left);
        Assert.IsType<PredicateNode.Member>(minus.Right);

        Assert.True(PredicateParser.TryParse("-xs[i]", out var indexed, out _));
        Assert.IsType<PredicateNode.Index>(Assert.IsType<PredicateNode.Negate>(indexed).Operand);
    }

    [Fact]
    public void Literal_followed_by_postfix_is_not_folded()
    {
        // `-1.Foo` reads as `-(1.Foo)`: postfix binds tighter, so the minus is not part of the literal.
        Assert.True(PredicateParser.TryParse("-1.Foo", out var root, out var error), error?.Message);
        var negate = Assert.IsType<PredicateNode.Negate>(root);
        Assert.IsType<PredicateNode.MemberAccess>(negate.Operand);
    }

    [Fact]
    public void Old_under_unary_minus_is_found()
    {
        Assert.True(PredicateParser.TryParse("Count == -old(Count)", out var root, out _));
        Assert.True(PredicateParser.UsesOldIn(root!));
        Assert.Single(PredicateParser.FindOldNodes(root!));

        Assert.False(PredicateParser.TryParse("forall i :: xs[i] > -old(Count)", out _, out var error));
        Assert.Equal(21, error!.Position);
    }

    [Theory]
    [InlineData("x == 2147483648", 5)]       // only the negated form fits in an int
    [InlineData("x - 2147483648 > 0", 4)]
    [InlineData("x == -2147483649", 6)]
    [InlineData("x == -", 6)]
    [InlineData("-(2147483648)", 2)]
    public void Out_of_range_or_incomplete_negation_does_not_parse(string expr, int expectedPos)
    {
        Assert.False(PredicateParser.TryParse(expr, out _, out var error));
        Assert.Equal(expectedPos, error!.Position);
    }

    [Theory]
    [InlineData("Queue.Count == old(Queue.Count) + 1")]
    [InlineData("old(Count + 1) == Count")]
    [InlineData("old(xs[i]) == xs[i]")]
    [InlineData("old(Items.First()) == Items.First()")]
    [InlineData("old(-Balance) > 0")]
    [InlineData("old(Done) ==> Done")]
    [InlineData("old(forall i: int :: xs[i] > 0) ==> Count > 0")]
    [InlineData("old(all(Items, Active)) == all(Items, Active)")]
    [InlineData("old(Id in Ids)")]
    public void Old_takes_any_expression(string expr)
    {
        Assert.True(PredicateParser.TryParse(expr, out var root, out var error), error?.Message);
        Assert.Single(PredicateParser.FindOldNodes(root!));
    }

    [Fact]
    public void Old_wraps_the_whole_member_path()
    {
        const string expr = "Queue.Count == old(Queue.Count) + 1";
        Assert.True(PredicateParser.TryParse(expr, out var root, out _));

        var plus = Assert.IsType<PredicateNode.Binary>(Assert.IsType<PredicateNode.Binary>(root).Right);
        var old = Assert.IsType<PredicateNode.Old>(plus.Left);
        Assert.Equal(new[] { "Queue", "Count" }, Assert.IsType<PredicateNode.Member>(old.Operand).Path);
        Assert.Equal(15, old.Position);
        Assert.Equal("old(Queue.Count)", expr.Substring(old.Position, old.End - old.Position));
    }

    [Fact]
    public void Postfix_after_old_applies_to_the_entry_value()
    {
        // old(Queue).Count reads Count on the entry-time Queue, a different thing from
        // old(Queue.Count) when the call mutates Queue in place.
        Assert.True(PredicateParser.TryParse("old(Queue).Count == 0", out var root, out _));
        var access = Assert.IsType<PredicateNode.MemberAccess>(Assert.IsType<PredicateNode.Binary>(root).Left);
        Assert.IsType<PredicateNode.Old>(access.Target);
    }

    [Theory]
    [InlineData("old(old(Count)) == 0", 4)]
    [InlineData("old(Count + old(Count)) == 0", 12)]
    [InlineData("old(f(old(x))) == 0", 6)]
    public void Old_inside_old_is_refused_at_the_inner_old(string expr, int expectedPos)
    {
        Assert.False(PredicateParser.TryParse(expr, out _, out var error));
        Assert.Equal(expectedPos, error!.Position);
    }

    [Fact]
    public void Old_with_an_expression_is_still_refused_inside_a_binder()
    {
        Assert.False(PredicateParser.TryParse("forall i: int :: xs[i] > old(xs[i])", out _, out var error));
        Assert.Equal(25, error!.Position);
    }
}
