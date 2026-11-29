namespace Fmannotations.Tests;

using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

/// <summary>
/// <c>fmverify add-annotations --source</c> copies <c>Annotations.cs</c> verbatim into the adopter's
/// project, so the file must compile under that project's language version, not ours. .NET
/// Framework projects default to C# 7.3, which is the floor this pins.
/// </summary>
public class SourceCopyCompatibilityTests
{
    private static string AnnotationsSourcePath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "fmverify.slnx")))
                return Path.Combine(dir.FullName, "src", "Fmverify.Annotations", "Annotations.cs");
        }

        throw new InvalidOperationException($"No fmverify.slnx above {AppContext.BaseDirectory}.");
    }

    [Fact]
    public void Annotations_source_compiles_at_CSharp_7_3()
    {
        var text = File.ReadAllText(AnnotationsSourcePath());
        var tree = CSharpSyntaxTree.ParseText(
            text, new CSharpParseOptions(LanguageVersion.CSharp7_3));

        var compilation = CSharpCompilation.Create(
            "SourceCopy_" + Guid.NewGuid().ToString("N"),
            new[] { tree },
            PlatformReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var errors = compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString())
            .ToList();

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    private static MetadataReference[] PlatformReferences() =>
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToArray();
}
