using System.Text;
using System.Text.RegularExpressions;

namespace CuriousContraptions.BundleElements.Tests;

/// <summary>The game opens every package icon as a raw file. A file that an export leaves out or converts stops the
/// exported game at start-up, although every native run, which reads the repository's own files, still passes.</summary>
public sealed class ExportedCatalogueFileTests
{
    private const string Scheme = "res://";

    /// <summary>Architecture guard. Defect: an icon Godot imported as a texture is exported only as its converted texture, so the
    /// deployed game refuses the catalogue. Correct: every raw file a package names is marked keep and every preset exports it.</summary>
    [Fact]
    public void EveryRawFileAPackageNamesIsExportedUnconverted()
    {
        var discovered = PackageDiscovery.Discover(TestRepository.Root);
        Assert.Empty(discovered.Errors);
        var files = discovered.Packages.Select(package => package.Declaration)
            .Select(declaration => declaration.Metadata.IconPath)
            .Distinct(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(files);
        Assert.Equal([], files.Where(file => !IsKept(TestRepository.Read(file[Scheme.Length..] + ".import"))));

        var presets = TestRepository.Read("export_presets.cfg");
        var includes = Filters(presets, "include_filter");
        var excludes = Filters(presets, "exclude_filter");
        Assert.NotEmpty(includes);
        Assert.Equal(includes.Length, excludes.Length);
        for (var preset = 0; preset < includes.Length; preset++)
            Assert.Equal([], files.Where(file => !Matches(includes[preset], file) || Matches(excludes[preset], file)));

        // The rule reports the settings that broke the deployed game, and a filter that leaves the packages out.
        Assert.False(IsKept("[remap]\n\nimporter=\"texture\"\ntype=\"CompressedTexture2D\"\n"));
        Assert.False(Matches("assets/icons/*", files[0]));
    }

    /// <summary>Defect: a pack that lacks a file its catalogue names passes the publish check and is deployed, and no player can start
    /// it. Correct: the check names each such file. A converted icon leaves only its .import file, as the broken deployment had.</summary>
    [Theory]
    [InlineData("elements/Fixture/icon.svg", "elements/Fixture/icon.svg.import", "fixture.Metadata.IconPath")]
    [InlineData("elements/Fixture/fixture.tscn.remap", "elements/Fixture/other.tscn.remap", "fixture.Metadata.ScenePath")]
    [InlineData("elements/elements.bundle.json", "elements/other.json", "res://elements/elements.bundle.json")]
    public void APackLackingACatalogueFileIsReportedByName(string file, string shipped, string named)
    {
        var fixture = new Fixture { Ports = [Fixture.PowerIn] };
        var services = RuntimeProviders.Bundle();
        var files = new Dictionary<string, string>
        {
            ["elements/Fixture/fixture.tscn.remap"] = "[remap]",
            ["elements/Fixture/icon.svg"] = "<svg/>",
            ["elements/elements.bundle.json"] = services.WriteEntries([FixtureBake.Entry(fixture)])
        };
        using (var complete = Pack(files)) Assert.Empty(new ExportedPack(complete).MissingCatalogueFiles(services));

        Assert.True(files.Remove(file, out var content));
        files.Add(shipped, content);
        using var broken = Pack(files);
        Assert.StartsWith(named + ":", Assert.Single(new ExportedPack(broken).MissingCatalogueFiles(services)), StringComparison.Ordinal);
    }

    /// <summary>Architecture guard. Defect: the build installs npm packages in the repository root, and an export packs them into the
    /// game. Correct: every preset leaves them out.</summary>
    [Fact]
    public void EveryPresetLeavesNpmPackagesOut()
    {
        var excludes = Filters(TestRepository.Read("export_presets.cfg"), "exclude_filter");
        Assert.NotEmpty(excludes);
        Assert.All(excludes, filter => Assert.True(Matches(filter, "res://node_modules/@scope/tool/package.json")));
    }

    /// <summary>Defect: a pack that carries npm packages passes the publish check. Correct: the check names each of their files,
    /// and no file of the game.</summary>
    [Fact]
    public void NpmPackageFilesInAPackAreReportedByName()
    {
        using var pack = Pack(new Dictionary<string, string>
        {
            ["elements/Fixture/icon.svg"] = "<svg/>",
            ["node_modules/tool/package.json"] = "{}",
            ["package.json"] = "{}"
        });
        Assert.Equal(["node_modules/tool/package.json"], new ExportedPack(pack).NpmPackageFiles());
    }

    /// <summary>Defect: a file the check cannot read counts as complete. Correct: it is refused.</summary>
    [Fact]
    public void AFileThatIsNotAPackIsRefused()
    {
        using var file = new MemoryStream(new byte[256]);
        Assert.Throws<InvalidDataException>(() => new ExportedPack(file));
    }

    private static bool IsKept(string import) => import.Split('\n').Contains("importer=\"keep\"");

    private static string[] Filters(string presets, string name) =>
        [.. Regex.Matches(presets, "^" + name + "=\"([^\"]*)\"", RegexOptions.Multiline).Select(match => match.Groups[1].Value)];

    /// <summary>Godot matches each comma-separated filter against the whole path, and its * also crosses directories.</summary>
    private static bool Matches(string filters, string file) => filters.Split(',').Any(filter =>
        Regex.IsMatch(file[Scheme.Length..], "^" + Regex.Escape(filter.Trim()).Replace("\\*", ".*", StringComparison.Ordinal) + "$"));

    /// <summary>A pack as Godot 4.7 writes one: a header, each file's bytes from the file base, then the directory.</summary>
    private static MemoryStream Pack(IReadOnlyDictionary<string, string> files)
    {
        const int header = 112;
        var pack = new MemoryStream();
        using var writer = new BinaryWriter(pack, Encoding.UTF8, leaveOpen: true);
        writer.Write("GDPC"u8);
        foreach (var number in new uint[] { 4, 4, 7, 2, 2 }) writer.Write(number); // Pack format, engine 4.7.2, relative file base.
        writer.Write((long)header);
        writer.Write((long)header + files.Values.Sum(content => Encoding.UTF8.GetByteCount(content)));
        writer.Write(new byte[header - pack.Position]);
        foreach (var content in files.Values) writer.Write(Encoding.UTF8.GetBytes(content));
        writer.Write((uint)files.Count);
        var offset = 0L;
        foreach (var (path, content) in files)
        {
            var name = Encoding.UTF8.GetBytes(path);
            var padded = (name.Length + 3) / 4 * 4;
            var size = (long)Encoding.UTF8.GetByteCount(content);
            writer.Write((uint)padded);
            writer.Write(name);
            writer.Write(new byte[padded - name.Length]);
            writer.Write(offset);
            writer.Write(size);
            writer.Write(new byte[16]);
            writer.Write(0u);
            offset += size;
        }
        writer.Flush();
        pack.Position = 0;
        return pack;
    }
}
