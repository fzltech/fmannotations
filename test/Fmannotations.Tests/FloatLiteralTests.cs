namespace Fmannotations.Tests;

using System;
using System.Globalization;
using Fmverify.Annotations.Analyzers.Parsing;
using Xunit;

/// <summary>
/// Decimal literals and the <c>double</c> and <c>float</c> constants in predicates (#1). A literal
/// keeps the exact value the C# compiler gives it; an <c>f</c> literal is parsed as a <c>float</c>
/// and never through <c>double</c>, which could round twice.
/// </summary>
public class FloatLiteralTests
{
    private static PredicateNode.FloatLiteral ParseRight(string literal)
    {
        var ok = PredicateParser.TryParse("x == " + literal, out var root, out var error);
        Assert.True(ok, error?.Message);
        var binary = Assert.IsType<PredicateNode.Binary>(root);
        return Assert.IsType<PredicateNode.FloatLiteral>(binary.Right);
    }

    private static void AssertBits(double expected, double actual) =>
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));

    [Theory]
    [InlineData("1.5")]
    [InlineData("1.5d")]
    [InlineData("1.5D")]
    [InlineData("15e-1")]
    [InlineData("0.15E+1")]
    public void Double_literals_parse_exactly(string text)
    {
        var literal = ParseRight(text);
        AssertBits(1.5, literal.Value);
        Assert.False(literal.IsSingle);
        Assert.Equal(5, literal.Position);
    }

    [Theory]
    [InlineData("0.1f")]
    [InlineData("0.1F")]
    public void Float_literals_are_parsed_as_float(string text)
    {
        var literal = ParseRight(text);
        AssertBits((double)0.1f, literal.Value);
        Assert.True(literal.IsSingle);
    }

    [Fact]
    public void A_float_literal_is_not_rounded_through_double()
    {
        // The decimal nearest the midpoint of two floats: rounding it to double first lands exactly
        // on the midpoint, which then rounds to even; the float parse rounds once and goes up.
        const string text = "1.00000005960464477550";
        var literal = ParseRight(text + "f");
        AssertBits((double)float.Parse(text, CultureInfo.InvariantCulture), literal.Value);
        Assert.NotEqual(
            BitConverter.DoubleToInt64Bits((double)(float)double.Parse(text, CultureInfo.InvariantCulture)),
            BitConverter.DoubleToInt64Bits(literal.Value));
    }

    [Fact]
    public void A_whole_number_with_f_is_a_float()
    {
        var literal = ParseRight("2f");
        AssertBits(2.0, literal.Value);
        Assert.True(literal.IsSingle);
    }

    [Fact]
    public void Negative_zero_keeps_its_sign()
    {
        var literal = ParseRight("-0.0");
        AssertBits(-0.0, literal.Value);
        Assert.Equal(5, literal.Position);
    }

    [Theory]
    [InlineData("double.MaxValue", double.MaxValue)]
    [InlineData("double.MinValue", double.MinValue)]
    [InlineData("double.Epsilon", double.Epsilon)]
    [InlineData("double.NaN", double.NaN)]
    [InlineData("double.PositiveInfinity", double.PositiveInfinity)]
    [InlineData("double.NegativeInfinity", double.NegativeInfinity)]
    public void Double_constants_have_their_dotnet_value(string text, double value)
    {
        var literal = ParseRight(text);
        AssertBits(value, literal.Value);
        Assert.False(literal.IsSingle);
    }

    [Theory]
    [InlineData("float.MaxValue", float.MaxValue)]
    [InlineData("float.MinValue", float.MinValue)]
    [InlineData("float.Epsilon", float.Epsilon)]
    [InlineData("float.NaN", float.NaN)]
    [InlineData("float.PositiveInfinity", float.PositiveInfinity)]
    [InlineData("float.NegativeInfinity", float.NegativeInfinity)]
    public void Float_constants_have_their_dotnet_value_widened(string text, float value)
    {
        var literal = ParseRight(text);
        AssertBits(value, literal.Value);
        Assert.True(literal.IsSingle);
    }

    [Theory]
    [InlineData("x == 1.", 5)]
    [InlineData("x == 1e", 5)]
    [InlineData("x == 1e+", 5)]
    [InlineData("x == 1.5m", 5)]
    [InlineData("x == 1e999", 5)]
    [InlineData("x == 1e39f", 5)]
    [InlineData("x == -1e999", 6)]
    public void Malformed_or_too_large_literals_are_syntax_errors_at_the_literal(string text, int position)
    {
        var ok = PredicateParser.TryParse(text, out var root, out var error);
        Assert.False(ok);
        Assert.Null(root);
        Assert.Equal(position, error!.Position);
    }

    /// <summary>Only ASCII digits are digits, as in C#: another Unicode digit is a syntax error, not an analyzer crash.</summary>
    [Theory]
    [InlineData("x == 1.٥")]
    [InlineData("x == ٥f")]
    [InlineData("x == ٥")]
    [InlineData("x == 1e٥")]
    [InlineData("x == ５.0")]
    public void Non_ascii_digits_are_syntax_errors(string text)
    {
        Assert.False(PredicateParser.TryParse(text, out var root, out var error));
        Assert.Null(root);
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("x == 1e999", "'1e999' does not fit in a double, at 5.")]
    [InlineData("x == 1e39f", "'1e39f' does not fit in a float, at 5.")]
    public void Too_large_literals_say_which_type(string text, string message)
    {
        Assert.False(PredicateParser.TryParse(text, out _, out var error));
        Assert.Equal(message, error!.Message);
    }

    [Theory]
    [InlineData("-1.Foo == 2")]
    [InlineData("xs[1].Foo == 2")]
    [InlineData("1.Foo == 2")]
    public void A_dot_before_a_name_is_still_member_access(string text)
    {
        var ok = PredicateParser.TryParse(text, out var root, out var error);
        Assert.True(ok, error?.Message);
        Assert.False(ContainsFloat(root!));
    }

    [Fact]
    public void Literals_parse_the_same_under_a_comma_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
            AssertBits(1.5, ParseRight("1.5").Value);
            AssertBits((double)2.5f, ParseRight("2.5f").Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Int_literals_stay_int_literals()
    {
        Assert.True(PredicateParser.TryParse("x == 15", out var root, out _));
        Assert.IsType<PredicateNode.IntLiteral>(Assert.IsType<PredicateNode.Binary>(root).Right);
        Assert.True(PredicateParser.TryParse("x == int.MaxValue", out root, out _));
        Assert.IsType<PredicateNode.IntLiteral>(Assert.IsType<PredicateNode.Binary>(root).Right);
    }

    private static bool ContainsFloat(PredicateNode node) => node switch
    {
        PredicateNode.FloatLiteral => true,
        PredicateNode.Binary b => ContainsFloat(b.Left) || ContainsFloat(b.Right),
        PredicateNode.Negate n => ContainsFloat(n.Operand),
        PredicateNode.Not n => ContainsFloat(n.Operand),
        PredicateNode.MemberAccess m => ContainsFloat(m.Target),
        PredicateNode.Index i => ContainsFloat(i.Target) || ContainsFloat(i.IndexExpression),
        _ => false,
    };

    // ---- types (Task 2) ----

    private static string Holder(string attribute) => $$"""
        using Fmverify.Annotations;

        public enum Color { Red, Green }

        public class Item { public double Weight; }

        {{attribute}}
        public class Order
        {
            public double Price;
            public float Rate;
            public int Count;
            public bool Done;
            public Color Kind;
            public double[] Values = null!;
            public Item[] Items = null!;

            [Ensures("old(Price) <= Price")]
            public void Raise() { Price = Price + 1; }
        }
        """;

    private static string Invariant(string predicate) => Holder($"[Invariant(\"{predicate}\")]");

    [Theory]
    [InlineData("Price >= 0")]
    [InlineData("Price <= 0.5")]
    [InlineData("Rate < 1f")]
    [InlineData("Rate == Price")]
    [InlineData("Price + 1 > -Price")]
    [InlineData("Price - Rate >= Count")]
    [InlineData("Price != double.NaN")]
    [InlineData("double.IsNaN(Price)")]
    [InlineData("!float.IsFinite(Rate)")]
    [InlineData("double.IsFinite(Rate)")]
    [InlineData("double.IsNaN(Count)")]
    [InlineData("all(Items, Weight >= 0.5f)")]
    [InlineData("Count == 1 && Kind == Color.Red")]
    public async Task Float_comparisons_Emit_NoDiagnostics(string predicate)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Invariant(predicate));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Price == Done", "bool", "int, float or double")]
    [InlineData("Price < Done", "bool", "int, float or double")]
    [InlineData("Done + Price > 0", "bool", "int, float or double")]
    [InlineData("Kind == 1.0", "double", "int")]
    [InlineData("Kind < 1.0", "Color", "int, float or double")]
    [InlineData("1.0 == Kind", "Color", "int, float or double")]
    [InlineData("Kind + 1 < 1.0", "Color", "int, float or double")]
    [InlineData("Price > Color.Red", "Color", "int, float or double")]
    [InlineData("Price", "double", "bool")]
    [InlineData("float.IsNaN(Price)", "double", "float")]
    [InlineData("double.IsNaN(Done)", "bool", "double")]
    [InlineData("double.IsNaN(Kind)", "Color", "double")]
    [InlineData("float.IsFinite(Color.Red)", "Color", "float")]
    [InlineData("-Done == 0", "bool", "int")]
    public async Task Float_type_errors_Emit_FMV0004(string predicate, string actual, string expected)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Invariant(predicate));

        var diag = diagnostics.First();
        Assert.Equal("FMV0004", diag.Id);
        Assert.Contains($"evaluates to '{actual}'", diag.GetMessage());
        Assert.Contains($"requires '{expected}'", diag.GetMessage());
    }

    [Fact]
    public async Task A_double_in_membership_Emits_FMV0004()
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Invariant("Price in Values"));

        Assert.Equal("FMV0004", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task A_double_measure_Emits_FMV0004()
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Holder("[Measure(\"Price\")]"));

        Assert.Equal("FMV0004", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task A_double_index_Emits_FMV0007()
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Invariant("Values[1.0] == 0"));

        Assert.Contains(diagnostics, diag => diag.Id == "FMV0007");
    }

    [Theory]
    [InlineData("Count == Done", "bool", "int")]
    [InlineData("Done == Count", "int", "bool")]
    [InlineData("Count + Done > 0", "bool", "int")]
    public async Task Int_and_bool_messages_do_not_change(string predicate, string actual, string expected)
    {
        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(Invariant(predicate));

        var diag = diagnostics.First();
        Assert.Equal("FMV0004", diag.Id);
        Assert.Contains($"evaluates to '{actual}'", diag.GetMessage());
        Assert.Contains($"requires '{expected}'", diag.GetMessage());
    }
}
