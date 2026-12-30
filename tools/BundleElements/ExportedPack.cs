using System.Text;
using System.Text.Json;
using CuriousContraptions.Bundle;

namespace CuriousContraptions.BundleElements;

/// <summary>The files of an exported Godot pack (<c>godot.pck</c>), read to prove that the catalogue it ships can load
/// and that it carries nothing from outside the game's folders. The game opens
/// each icon and port glyph as a raw file, but an export replaces an imported file with its converted form, so a pack can hold the
/// bundle and still lack a file the bundle names.</summary>
public sealed class ExportedPack
{
    private const uint Magic = 0x43504447; // "GDPC", little endian
    private const uint PackFormat = 4; // Godot 4.7
    private const uint RelativeFileBase = 2; // The only pack flag an unencrypted export sets.
    private const string BundleFile = "elements/elements.bundle.json";
    private const string Scheme = "res://";
    private const string ProjectFile = "project.binary";

    /// <summary>The folders the game's files are exported from. A new game folder is added here.</summary>
    private static readonly string[] GameFolders = [".godot", "assets", "elements", "engine", "scenes", "ui"];

    /// <summary>The folders that installed packages and builds write, wherever they are.</summary>
    private static readonly string[] ToolFolders = ["node_modules", "bin", "obj"];

    private readonly Dictionary<string, (long Offset, int Size)> _files = new(StringComparer.Ordinal);
    private readonly Stream _pack;

    /// <summary>Reads the pack's directory, or refuses a file that is not an unencrypted pack of the pinned Godot format.</summary>
    public ExportedPack(Stream pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        _pack = pack;
        using var reader = new BinaryReader(pack, Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != Magic) throw new InvalidDataException("it is not a Godot pack");
        var format = reader.ReadUInt32();
        if (format != PackFormat) throw new InvalidDataException($"its pack format is {format}, not {PackFormat}");
        for (var part = 0; part < 3; part++) reader.ReadUInt32(); // The engine's major, minor and patch numbers.
        var flags = reader.ReadUInt32();
        if (flags != RelativeFileBase) throw new InvalidDataException($"its pack flags are {flags}, not {RelativeFileBase}");
        var fileBase = reader.ReadInt64();
        pack.Position = reader.ReadInt64();
        var count = reader.ReadUInt32();
        for (var index = 0u; index < count; index++)
        {
            var path = Encoding.UTF8.GetString(reader.ReadBytes(checked((int)reader.ReadUInt32()))).TrimEnd('\0');
            var offset = checked(fileBase + reader.ReadInt64());
            var size = checked((int)reader.ReadInt64());
            pack.Position += 16; // The file's MD5, which Godot checks.
            if (reader.ReadUInt32() != 0) throw new InvalidDataException($"'{path}' is encrypted or removed");
            _files.Add(path, (offset, size));
        }
    }

    /// <summary>Everything that makes the pack unfit to publish: the files in it that are not the game's, and each file its catalogue
    /// needs and it lacks, with the field that names it.</summary>
    public IReadOnlyList<string> Faults(IBundleServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var strays = _files.Keys.Where(file => !IsGameFile(file)).Order(StringComparer.Ordinal).ToArray();
        string[] carried = strays.Length == 0 ? []
            : [$"{strays.Length} files in the pack are not the game's ({string.Join(", ", strays.Take(5))}); leave them out in export_presets.cfg. A new game folder is added to GameFolders in tools/BundleElements/ExportedPack.cs"];
        try { return [.. carried, .. MissingCatalogueFiles(services)]; }
        catch (JsonException error) { return [.. carried, $"{Scheme}{BundleFile}: {error.Message}"]; }
    }

    private static bool IsGameFile(string file)
    {
        var parts = file.Split('/');
        return file == ProjectFile || (parts.Length > 1 && GameFolders.Contains(parts[0]) && !parts[..^1].Intersect(ToolFolders).Any());
    }

    private List<string> MissingCatalogueFiles(IBundleServices services)
    {
        if (!_files.TryGetValue(BundleFile, out var bundle)) return [$"{Scheme}{BundleFile}: the element bundle is not in the pack"];
        var bytes = new byte[bundle.Size];
        _pack.Position = bundle.Offset;
        _pack.ReadExactly(bytes);
        var missing = new List<string>();
        foreach (var entry in services.Read(Encoding.UTF8.GetString(bytes)).Elements)
        {
            var metadata = entry.Metadata;
            // A scene is exported in binary form and opened through the remap file that keeps its authored path.
            if (!Holds(metadata.ScenePath) && !Holds(metadata.ScenePath + ".remap"))
                missing.Add($"{metadata.Id}.Metadata.ScenePath: '{metadata.ScenePath}' is not in the pack");
            if (!Holds(metadata.IconPath)) missing.Add($"{metadata.Id}.Metadata.IconPath: '{metadata.IconPath}' is not in the pack as a raw file");
        }
        return missing;
    }

    private bool Holds(string resource) => resource.StartsWith(Scheme, StringComparison.Ordinal) && _files.ContainsKey(resource[Scheme.Length..]);
}
