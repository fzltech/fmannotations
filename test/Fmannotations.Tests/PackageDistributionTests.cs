using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Xml.Linq;
using Xunit;

namespace Fmannotations.Tests;

/// <summary>
/// What the published package contains. Each test packs a private copy of <c>src/</c>,
/// <c>VERSION</c> and <c>README.md</c>, so it sees exactly what a fresh checkout would pack and
/// never shares <c>bin/</c> or <c>obj/</c> with the build that is running the tests.
/// </summary>
public class PackageDistributionTests
{
    private const string AnalyzerEntry = "analyzers/dotnet/cs/Fmverify.Annotations.Analyzers.dll";

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "fmverify.slnx")))
                return dir.FullName;
        }
        throw new InvalidOperationException($"No fmverify.slnx above {AppContext.BaseDirectory}.");
    }

    private static string PackageVersion() =>
        File.ReadAllText(Path.Combine(FindRepoRoot(), "VERSION")).Trim();

    /// <summary>
    /// A scratch copy of the sources the package is built from, without any build output.
    /// </summary>
    private sealed class PackWorkspace : IDisposable
    {
        public PackWorkspace()
        {
            Root = Path.Combine(Path.GetTempPath(), "fmverify-pack-test-" + Guid.NewGuid().ToString("N"));
            var repoRoot = FindRepoRoot();
            CopySources(Path.Combine(repoRoot, "src"), Path.Combine(Root, "src"));
            File.Copy(Path.Combine(repoRoot, "VERSION"), Path.Combine(Root, "VERSION"));
            File.Copy(Path.Combine(repoRoot, "README.md"), Path.Combine(Root, "README.md"));
        }

        public string Root { get; }

        public string AnalyzerProjectDirectory => Path.Combine(Root, "src", "Fmverify.Annotations.Analyzers");

        /// <summary>Runs <c>dotnet pack</c> on the annotations project and opens the package.</summary>
        public ZipArchive Pack(string extraArguments = "")
        {
            var projectPath = Path.Combine(Root, "src", "Fmverify.Annotations", "Fmverify.Annotations.csproj");
            var outputDir = Path.Combine(Root, "out");
            // -nodeReuse:false: reused MSBuild worker nodes outlive the pack and inherit the
            // redirected stdout, so ReadToEnd below would wait on them forever.
            var psi = new System.Diagnostics.ProcessStartInfo(
                "dotnet", $"pack \"{projectPath}\" -c Release -o \"{outputDir}\" -nodeReuse:false {extraArguments}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            var proc = System.Diagnostics.Process.Start(psi)!;
            var stderr = proc.StandardError.ReadToEndAsync();
            var stdout = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            Assert.True(proc.ExitCode == 0, "dotnet pack failed:" + Environment.NewLine + stdout + stderr.Result);

            var nupkg = Path.Combine(outputDir, $"Fmverify.Annotations.{PackageVersion()}.nupkg");
            Assert.True(File.Exists(nupkg), "Expected package was not produced");
            return ZipFile.OpenRead(nupkg);
        }

        public void Dispose()
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }

        private static void CopySources(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));

            foreach (var dir in Directory.GetDirectories(from))
            {
                var name = Path.GetFileName(dir);
                if (name is "bin" or "obj") continue;
                CopySources(dir, Path.Combine(to, name));
            }
        }
    }

    private static byte[] ReadEntry(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name);
        Assert.True(entry is not null, $"The package has no {name}.");
        using var stream = entry!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [Fact]
    public void Annotations_project_packs_for_expected_target_frameworks()
    {
        using var workspace = new PackWorkspace();
        using var zip = workspace.Pack();
        var libEntries = zip.Entries.Where(e => e.FullName.StartsWith("lib/")).Select(e => e.FullName).ToList();

        Assert.Contains(libEntries, e => e.Contains("netstandard2.0/Fmverify.Annotations.dll"));
        Assert.Contains(libEntries, e => e.Contains("net8.0/Fmverify.Annotations.dll"));
        Assert.Contains(libEntries, e => e.Contains("net9.0/Fmverify.Annotations.dll"));
        Assert.Contains(libEntries, e => e.Contains("net10.0/Fmverify.Annotations.dll"));
    }

    [Fact]
    public void Package_contains_the_analyzer_built_by_this_pack()
    {
        using var workspace = new PackWorkspace();
        using var zip = workspace.Pack();

        var built = Path.Combine(workspace.AnalyzerProjectDirectory, "bin", "Release", "netstandard2.0", "Fmverify.Annotations.Analyzers.dll");
        Assert.Single(zip.Entries, e => e.FullName == AnalyzerEntry);
        Assert.Equal(File.ReadAllBytes(built), ReadEntry(zip, AnalyzerEntry));
    }

    [Fact]
    public void Redirected_build_output_packs_the_fresh_analyzer_not_a_leftover_in_bin()
    {
        // A CI layout, artifacts output or Directory.Build.props can move build output away from
        // bin/. The package must carry the analyzer its own project built in this pack — never a
        // copy an earlier build left in the default bin/ folder, which is planted here.
        using var workspace = new PackWorkspace();
        var leftover = Path.Combine(workspace.AnalyzerProjectDirectory, "bin", "Release", "netstandard2.0");
        Directory.CreateDirectory(leftover);
        var leftoverBytes = Encoding.ASCII.GetBytes("leftover analyzer from an earlier build");
        File.WriteAllBytes(Path.Combine(leftover, "Fmverify.Annotations.Analyzers.dll"), leftoverBytes);

        // A trailing '/' rather than '\': on Windows, '\"' would escape the closing quote of the
        // command-line argument.
        var redirected = Path.Combine(workspace.Root, "build") + "/";
        using var zip = workspace.Pack($"-p:BaseOutputPath=\"{redirected}\"");

        var packed = ReadEntry(zip, AnalyzerEntry);
        Assert.NotEqual(leftoverBytes, packed);
        var built = Path.Combine(redirected, "Release", "netstandard2.0", "Fmverify.Annotations.Analyzers.dll");
        Assert.Equal(File.ReadAllBytes(built), packed);
    }
    private static XElement NuspecMetadata(ZipArchive zip)
    {
        var nuspec = Assert.Single(zip.Entries, e => e.FullName == "Fmverify.Annotations.nuspec");
        using var stream = nuspec.Open();
        var document = XDocument.Load(stream);
        return document.Root!.Elements().Single(e => e.Name.LocalName == "metadata");
    }

    private static XElement? Child(XElement parent, string name) =>
        parent.Elements().SingleOrDefault(e => e.Name.LocalName == name);

    [Fact]
    public void Package_shows_the_readme_and_links_back_to_the_repository()
    {
        using var workspace = new PackWorkspace();
        using var zip = workspace.Pack();
        var metadata = NuspecMetadata(zip);

        Assert.Equal("README.md", Child(metadata, "readme")?.Value);
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(FindRepoRoot(), "README.md")),
            ReadEntry(zip, "README.md"));

        Assert.Equal(RepositoryUrl, Child(metadata, "projectUrl")?.Value);
        var repository = Child(metadata, "repository");
        Assert.NotNull(repository);
        Assert.Equal("git", repository!.Attribute("type")?.Value);
        Assert.Equal(RepositoryUrl, repository.Attribute("url")?.Value);

        Assert.Equal("MIT", Child(metadata, "license")?.Value);
    }

    [Fact]
    public void Packed_assemblies_carry_their_pdb()
    {
        // The feed is GitHub Packages, which takes no .snupkg, so the PDB has to travel inside the
        // DLL for a debugger to step into the library.
        using var workspace = new PackWorkspace();
        using var zip = workspace.Pack();

        var assemblies = zip.Entries.Where(e => e.FullName.EndsWith(".dll")).ToList();
        Assert.NotEmpty(assemblies);
        foreach (var assembly in assemblies)
        {
            using var pe = new PEReader(new MemoryStream(ReadEntry(zip, assembly.FullName)));
            Assert.True(
                pe.ReadDebugDirectory().Any(d => d.Type == DebugDirectoryEntryType.EmbeddedPortablePdb),
                $"{assembly.FullName} has no embedded PDB.");
        }

        Assert.DoesNotContain(zip.Entries, e => e.FullName.EndsWith(".pdb"));
    }

    /// <summary>
    /// The library these tests reference was built inside this git checkout, so its PDB must map
    /// its sources to this repository on GitHub. The packed copies above are built from a scratch
    /// directory with no git metadata, which is why this reads the in-repository build instead.
    /// </summary>
    [Fact]
    public void Built_library_maps_its_sources_to_the_repository()
    {
        var location = typeof(Fmverify.Annotations.RequiresAttribute).Assembly.Location;
        using var pe = new PEReader(File.OpenRead(location));
        var embedded = pe.ReadDebugDirectory().Single(d => d.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
        using var provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData(embedded);
        var pdb = provider.GetMetadataReader();

        var sourceLinkKind = new Guid("CC110556-A091-4D38-9FEC-25AB9A351A6A");
        var sourceLink = pdb.CustomDebugInformation
            .Select(pdb.GetCustomDebugInformation)
            .Where(info => pdb.GetGuid(info.Kind) == sourceLinkKind)
            .Select(info => Encoding.UTF8.GetString(pdb.GetBlobBytes(info.Value)))
            .SingleOrDefault();

        Assert.NotNull(sourceLink);
        Assert.Contains("https://raw.githubusercontent.com/fzltech/fmannotations/", sourceLink);
    }

    private const string RepositoryUrl = "https://github.com/fzltech/fmannotations";
}
