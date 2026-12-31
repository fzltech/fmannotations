namespace Fmannotations.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Fmverify.Annotations.Analyzers.Parsing;
using Microsoft.CodeAnalysis;
using Xunit;

/// <summary>
/// <c>docs/grammar.md</c> is what adopters read instead of the parser. Every predicate it shows as
/// valid is run through the real analyzer here, against a fixture that declares the members the
/// examples name, and the limits it states are held against the parser, so the page cannot drift
/// away from the code.
/// </summary>
public class GrammarDocumentationTests
{
    private static readonly Regex AttributeExample = new(
        @"\[(?<attr>Requires|Ensures|Invariant|Measure)\(""(?<predicate>[^""]*)""\)\](?<rest>.*)");

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "fmverify.slnx")))
                return dir.FullName;
        }

        throw new InvalidOperationException($"No fmverify.slnx above {AppContext.BaseDirectory}.");
    }

    private static string GrammarPage() =>
        File.ReadAllText(Path.Combine(FindRepoRoot(), "docs", "grammar.md"));

    /// <summary>
    /// The attribute examples the page presents as valid: those not followed, on the same line or
    /// the next, by a comment naming the diagnostic they produce.
    /// </summary>
    private static List<(string Attribute, string Predicate)> ValidExamples()
    {
        var lines = GrammarPage().Split('\n');
        var examples = new List<(string, string)>();
        for (var i = 0; i < lines.Length; i++)
        {
            var match = AttributeExample.Match(lines[i]);
            if (!match.Success) continue;

            var next = i + 1 < lines.Length ? lines[i + 1] : "";
            if (match.Groups["rest"].Value.Contains("// FMV") || next.TrimStart().StartsWith("// FMV"))
                continue;

            examples.Add((match.Groups["attr"].Value, match.Groups["predicate"].Value));
        }

        return examples;
    }

    [Fact]
    public void Page_ShowsExamplesOfEveryConstruct()
    {
        var predicates = ValidExamples().Select(e => e.Predicate).ToList();

        Assert.True(predicates.Count >= 10, $"Only {predicates.Count} examples were found in docs/grammar.md.");
        foreach (var construct in new[] { "old(", "int.MaxValue", "-1", " in ", "all(", "any(", "forall ", "exists ", "==>", "[" })
            Assert.Contains(predicates, p => p.Contains(construct));
    }

    [Fact]
    public void Grammar_IsLinkedFromTheReadmeAndTheDiagnosticsIndex()
    {
        var root = FindRepoRoot();

        Assert.Contains("docs/grammar.md", File.ReadAllText(Path.Combine(root, "README.md")));
        Assert.Contains("../grammar.md", File.ReadAllText(Path.Combine(root, "docs", "diagnostics", "README.md")));
    }

    /// <summary>
    /// Declares every member, type and helper the page's examples name, and carries each example
    /// on the attribute it is shown with: method contracts on the fixture, and each type-level
    /// example on a type of its own (an invariant is single-use), deriving the fixture's members. A clean analyzer run means every example is valid as
    /// documented, not merely parseable.
    /// </summary>
    [Fact]
    public async Task EveryValidExample_PassesTheAnalyzer()
    {
        var classLevel = string.Join(
            Environment.NewLine,
            ValidExamples()
                .Where(e => e.Attribute is "Invariant" or "Measure")
                .Select((e, i) => $"[{e.Attribute}(\"{e.Predicate}\")] public class Example{i} : Fixture {{ }}"));
        var methodLevel = string.Join(
            Environment.NewLine,
            ValidExamples()
                .Where(e => e.Attribute is "Requires" or "Ensures")
                .Select((e, i) => $"    [{e.Attribute}(\"{e.Predicate}\")] public void M{i}() {{ }}"));

        var source = $$"""
            using System.Collections.Generic;
            using Fmverify.Annotations;

            public enum TaskState { Pending, Running, Done, Cancelled }

            public static class Limits
            {
                [Ensures("true")]
                public static int Max(int n) => n * 2;
            }

            public class Node { public Node Next = null!; public int Value; }
            public class Order { public int Quantity; public int Price; }
            public class Worker { public bool IsIdle; }

            public class Fixture
            {
                public int Count;
                public int Capacity;
                public bool IsOpen;
                public Node Head = null!;
                public TaskState State;
                public int Retries;
                public int Priority;
                public int[] AllowedPriorities = null!;
                public List<int> Items = null!;
                public List<Order> Orders = null!;
                public List<Worker> Workers = null!;
                public double Price;
                public double Discount;
                public float Rate;

            {{methodLevel}}
            }

            {{classLevel}}
            """;

        var compilation = AnalyzerTestHelper.CreateCompilation(source);
        var compileErrors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.Empty(compileErrors);

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);
        Assert.True(
            diagnostics.IsEmpty,
            "Examples docs/grammar.md shows as valid are reported:" + Environment.NewLine +
            string.Join(Environment.NewLine, diagnostics.Select(d => $"{d.Id}: {d.GetMessage()}")));
    }

    [Theory]
    [InlineData("0 < Count < 10")]           // comparisons do not chain
    [InlineData("Count * 2 > 0")]            // no multiplication
    [InlineData("Count < 2147483648")]       // literals are ints
    [InlineData("old(old(Count)) > 0")]      // old does not nest
    [InlineData("all(Items, old(Count) > 0)")]
    [InlineData("forall i: int :: Items[i] > old(Count)")]
    [InlineData("Next()[0] > 0")]            // a call result cannot be indexed
    [InlineData("Price > 1.")]               // a decimal point needs a digit
    [InlineData("Price < 1e999")]            // too large for a double
    [InlineData("Rate < 1e39f")]             // too large for a float
    public void LimitsThePageStates_DoNotParse(string predicate)
    {
        Assert.False(PredicateParser.TryParse(predicate, out _, out _), $"'{predicate}' parsed.");
    }

    [Fact]
    public void Implication_IsRightAssociative()
    {
        Assert.True(PredicateParser.TryParse("a ==> b ==> c", out var root, out _));

        var outer = Assert.IsType<PredicateNode.Binary>(root);
        Assert.Equal("==>", outer.Op);
        Assert.IsType<PredicateNode.Member>(outer.Left);
        Assert.Equal("==>", Assert.IsType<PredicateNode.Binary>(outer.Right).Op);
    }

    [Fact]
    public void QuantifierBody_ReachesAsFarRightAsItCan()
    {
        Assert.True(PredicateParser.TryParse("forall i: int :: P && Q", out var unbracketed, out _));
        var binder = Assert.IsType<PredicateNode.BinderQuantifier>(unbracketed);
        Assert.Equal("&&", Assert.IsType<PredicateNode.Binary>(binder.Body).Op);

        Assert.True(PredicateParser.TryParse("(forall i: int :: P) && Q", out var bracketed, out _));
        var and = Assert.IsType<PredicateNode.Binary>(bracketed);
        Assert.IsType<PredicateNode.BinderQuantifier>(and.Left);
    }
}
