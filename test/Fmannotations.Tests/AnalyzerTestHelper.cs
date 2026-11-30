namespace Fmannotations.Tests;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fmverify.Annotations.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

public static class AnalyzerTestHelper
{
    /// <summary>
    /// The shipped attribute assembly, not a stand-in written for the tests: an attribute renamed,
    /// moved to another namespace or given a different constructor in <c>Annotations.cs</c> is
    /// then seen by every analyzer test, instead of drifting unnoticed behind a hand-written copy.
    /// </summary>
    private static readonly string AnnotationsAssemblyPath =
        typeof(Fmverify.Annotations.RequiresAttribute).Assembly.Location;

    private static readonly MetadataReference[] DefaultReferences = CreateDefaultReferences();

    private static MetadataReference[] CreateDefaultReferences()
    {
        var refs = new List<MetadataReference>();

        var trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?.Split(Path.PathSeparator);
        if (trustedAssemblies != null)
        {
            foreach (var path in trustedAssemblies)
            {
                if (!IsAnnotationsAssembly(path))
                    refs.Add(MetadataReference.CreateFromFile(path));
            }
        }
        else
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!asm.IsDynamic && !string.IsNullOrWhiteSpace(asm.Location) &&
                    !IsAnnotationsAssembly(asm.Location))
                {
                    refs.Add(MetadataReference.CreateFromFile(asm.Location));
                }
            }
        }

        // Added once, explicitly, whether or not the host's assembly list already carried it, so
        // the attributes always resolve to exactly this file.
        refs.Add(MetadataReference.CreateFromFile(AnnotationsAssemblyPath));
        return refs.ToArray();
    }

    private static bool IsAnnotationsAssembly(string path) =>
        string.Equals(
            Path.GetFullPath(path), Path.GetFullPath(AnnotationsAssemblyPath),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>The compilation an analyzer test runs against: the source plus the shipped attributes.</summary>
    public static CSharpCompilation CreateCompilation(string source, params MetadataReference[] additionalReferences) =>
        CSharpCompilation.Create(
            "TestCompilation_" + Guid.NewGuid().ToString("N"),
            new[] { CSharpSyntaxTree.ParseText(source) },
            DefaultReferences.Concat(additionalReferences).ToArray(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    public static async Task<ImmutableArray<Diagnostic>> GetDiagnosticsAsync(string source, params MetadataReference[] additionalReferences)
    {
        var compilation = CreateCompilation(source, additionalReferences);

        var analyzer = new PredicateExpressionAnalyzer();
        var compilationWithAnalyzers = compilation.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(analyzer));

        return await compilationWithAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>
    /// A referenced assembly built from source, for cases where the analyzer must treat a symbol as
    /// coming from outside the annotated compilation.
    /// </summary>
    public static MetadataReference CompileReference(string source)
    {
        var compilation = CSharpCompilation.Create(
            "ExternalReference_" + Guid.NewGuid().ToString("N"),
            new[] { CSharpSyntaxTree.ParseText(source) },
            DefaultReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success)
        {
            throw new InvalidOperationException(
                "the referenced fixture did not compile: " +
                string.Join(Environment.NewLine, result.Diagnostics));
        }

        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
