namespace Fmannotations.Tests;

using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

/// <summary>
/// The analyzer tests are only as good as the attributes they compile against. These pin that the
/// helper uses the shipped <c>Fmverify.Annotations</c> assembly, so a change to an attribute's name,
/// namespace, constructor or targets reaches the analyzer tests instead of hiding behind a copy.
/// </summary>
public class AnalyzerTestHelperTests
{
    [Fact]
    public void Attributes_resolve_to_the_shipped_assembly_exactly_once()
    {
        var compilation = AnalyzerTestHelper.CreateCompilation("");

        var shipped = typeof(Fmverify.Annotations.RequiresAttribute).Assembly.GetName().Name;
        foreach (var name in new[] { "Requires", "Ensures", "Invariant", "Measure", "Step", "Deterministic" })
        {
            var type = compilation.GetTypeByMetadataName($"Fmverify.Annotations.{name}Attribute");
            Assert.True(type is not null, $"{name}Attribute did not resolve to exactly one type");
            Assert.Equal(shipped, type!.ContainingAssembly.Name);
        }
    }

    [Fact]
    public void Every_attribute_on_its_declared_targets_compiles()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Count >= 0")]
            [Measure("Count")]
            public class Seam
            {
                public int Count;

                [Step("advance")]
                [Deterministic]
                [Requires("Count > 0")]
                [Ensures("Count == old(Count) - 1")]
                public void Advance() => Count--;
            }
            """;

        var errors = AnalyzerTestHelper.CreateCompilation(source)
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString())
            .ToList();

        Assert.True(errors.Count == 0, string.Join(System.Environment.NewLine, errors));
    }
}
