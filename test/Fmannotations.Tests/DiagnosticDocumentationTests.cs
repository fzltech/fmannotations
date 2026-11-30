namespace Fmannotations.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Fmverify.Annotations.Analyzers;
using Microsoft.CodeAnalysis;
using Xunit;

/// <summary>
/// Every diagnostic the analyzer can report has a help link, the page it links to exists in the
/// repository, and its release is recorded. The help links are absolute GitHub URLs, so a page that
/// is renamed or never written would otherwise only surface as a 404 in an adopter's IDE.
/// </summary>
public class DiagnosticDocumentationTests
{
    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "fmverify.slnx")))
                return dir.FullName;
        }

        throw new InvalidOperationException($"No fmverify.slnx above {AppContext.BaseDirectory}.");
    }

    public static TheoryData<string> DiagnosticIds()
    {
        var data = new TheoryData<string>();
        foreach (var descriptor in Descriptors())
            data.Add(descriptor.Id);
        return data;
    }

    private static IEnumerable<DiagnosticDescriptor> Descriptors() =>
        new PredicateExpressionAnalyzer().SupportedDiagnostics;

    private static DiagnosticDescriptor Descriptor(string id) => Descriptors().Single(d => d.Id == id);

    [Theory]
    [MemberData(nameof(DiagnosticIds))]
    public void HelpLink_PointsAtTheDiagnosticsPage(string id)
    {
        Assert.Equal(Diagnostics.HelpLinkBase + id + ".md", Descriptor(id).HelpLinkUri);
    }

    [Fact]
    public void HelpLinkBase_IsThisRepositorysDocsFolder()
    {
        Assert.Equal(
            "https://github.com/fzltech/fmannotations/blob/main/docs/diagnostics/",
            Diagnostics.HelpLinkBase);
    }

    [Theory]
    [MemberData(nameof(DiagnosticIds))]
    public void HelpLink_ResolvesToAPageForThatDiagnostic(string id)
    {
        var relative = Descriptor(id).HelpLinkUri.Substring(
            "https://github.com/fzltech/fmannotations/blob/main/".Length);
        var page = Path.Combine(FindRepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar));

        Assert.True(File.Exists(page), $"{id} links to {relative}, which does not exist.");
        Assert.StartsWith($"# {id}: ", File.ReadLines(page).First());
    }

    [Theory]
    [MemberData(nameof(DiagnosticIds))]
    public void DiagnosticsIndex_ListsTheDiagnostic(string id)
    {
        var index = File.ReadAllText(Path.Combine(FindRepoRoot(), "docs", "diagnostics", "README.md"));

        Assert.Contains($"[{id}]({id}.md)", index);
    }

    [Theory]
    [MemberData(nameof(DiagnosticIds))]
    public void ReleaseTracking_RecordsTheDiagnosticExactlyOnce(string id)
    {
        var analyzerDir = Path.Combine(FindRepoRoot(), "src", "Fmverify.Annotations.Analyzers");
        var rows = new[] { "AnalyzerReleases.Shipped.md", "AnalyzerReleases.Unshipped.md" }
            .SelectMany(file => File.ReadLines(Path.Combine(analyzerDir, file)))
            .Where(line => Regex.IsMatch(line, $@"^{id}\s*\|"))
            .ToList();

        var row = Assert.Single(rows);
        var severity = row.Split('|')[2].Trim();
        Assert.Equal(Descriptor(id).DefaultSeverity.ToString(), severity);
    }
}
