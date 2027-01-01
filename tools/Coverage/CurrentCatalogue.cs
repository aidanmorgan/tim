using System.Text.Json;
using System.Text.RegularExpressions;

namespace CuriousContraptions.Coverage;

public readonly record struct PlannedMode(ModeDimension Dimension, ModeChoice Choice);
public sealed record PlannedCatalogue(WorkOrderId CatalogueId, WorkOrderId DeliveryOwner,
    SourceRequirement Source, SourceArtifact Declaration, PlannedMode[] Modes);
public sealed record PlannedFixture(WorkOrderId Id, RequirementId Instance, SourceKey Catalogue,
    bool Locked, WorkOrderId ProofCriterion);
public sealed record CurrentCatalogue(PlannedCatalogue[] Elements, PlannedFixture[] Fixtures)
{
    /// <summary>Each admitted part identity and the element package declaration that declares it (keyed by the declaration's own
    /// Id).</summary>
    public IReadOnlyDictionary<RequirementId, SourcePath> Admitted { get; init; } = new Dictionary<RequirementId, SourcePath>();
    public PlannedNamedPackage[] NamedPackages { get; init; } = [];
    public SourceArtifact[] AvailableResources { get; init; } = [];
    public static readonly SourcePath ConsumersPath = new("docs/planning/invest/current-consumers.md");
    /// <summary>The generated element bundle (a build output of tools/BundleElements): its element ids are the declared part
    /// identities (Story 9A.15).</summary>
    public static readonly SourcePath PartIdentityPath = new("elements/elements.bundle.json");
    private const string DeclarationDirectory = "docs/planning/elements";
    private const string ResourceDirectory = "elements";
    // Every elements/<Package>/*ElementDeclaration.cs declares one part identity (Story 9A.14: the packages, through the generated
    // bundle, are the only catalogue), and the generated bundle's element ids are the set of identities those declarations must
    // cover exactly, so a bundle that is stale against its packages fails here.
    private const string ResourceSearchPattern = "*ElementDeclaration.cs";

    public static CurrentCatalogue Read(DirectoryInfo root)
    {
        var requirements = File.ReadAllText(Path.Combine(root.FullName, RequirementDiscovery.RequirementsPath.Value));
        var ids = Regex.Matches(requirements, "<a id=\"current-cat-([0-9]{3})\"></a>")
            .Select(match => new WorkOrderId("CAT-" + match.Groups[1].Value)).ToArray();
        if (ids.Length == 0 || ids.Distinct().Count() != ids.Length)
            throw new InvalidDataException("Missing or duplicate current catalogue requirement identities.");
        var result = Parse(File.ReadAllText(Path.Combine(root.FullName, ConsumersPath.Value)), ids, id =>
        {
            var files = Directory.GetFiles(Path.Combine(root.FullName, DeclarationDirectory), id.Value + "-*.md");
            if (files.Length != 1) throw new InvalidDataException("Catalogue declaration is missing or ambiguous.");
            return (new SourcePath(Path.GetRelativePath(root.FullName, files[0])), File.ReadAllText(files[0]));
        });
        result = result.BindAcceptance(requirements) with { NamedPackages = NamedPackageSources.Read(root, requirements) };
        result.ValidateFixtures(File.ReadAllText(Path.Combine(root.FullName, "content/puzzles.json")));
        var bundle = Path.Combine(root.FullName, PartIdentityPath.Value);
        if (!File.Exists(bundle))
            throw new InvalidDataException($"The element bundle '{PartIdentityPath.Value}' is missing; build tools/BundleElements to generate it.");
        var declared = DeclaredPartIdentities(File.ReadAllText(bundle));
        var resources = Directory.GetDirectories(Path.Combine(root.FullName, ResourceDirectory))
            .SelectMany(package => Directory.GetFiles(package, ResourceSearchPattern, SearchOption.TopDirectoryOnly))
            .Select(path => new SourcePath(Path.GetRelativePath(root.FullName, path).Replace('\\', '/')))
            .OrderBy(path => path.Value, StringComparer.Ordinal).ToArray();
        var (artifacts, admitted) = result.ValidateResources(declared, resources, path =>
        {
            var full = Path.Combine(root.FullName, path.Value);
            return File.Exists(full) ? File.ReadAllText(full) : null;
        });
        return result with { AvailableResources = artifacts, Admitted = admitted };
    }

    public static CurrentCatalogue Parse(string text, IReadOnlyCollection<WorkOrderId> required,
        Func<WorkOrderId, (SourcePath Path, string Text)> declaration)
    {
        var headings = Regex.Matches(text, @"^### (CAT-[0-9]{3})-I · ([a-z0-9_]+)\r?$", RegexOptions.Multiline);
        var fixtureStart = text.IndexOf("## Exact fixture proof children", StringComparison.Ordinal);
        if (headings.Count == 0 || fixtureStart < 0)
            throw new InvalidDataException("Current catalogue or fixture boundary is missing.");
        var elements = new List<PlannedCatalogue>();
        var seenIds = new HashSet<WorkOrderId>();
        var seenKeys = new HashSet<RequirementId>();
        for (var i = 0; i < headings.Count; i++)
        {
            var heading = headings[i];
            var id = new WorkOrderId(heading.Groups[1].Value);
            var key = new RequirementId(heading.Groups[2].Value);
            if (!seenIds.Add(id) || !seenKeys.Add(key))
                throw new InvalidDataException("Duplicate catalogue identity or key.");
            var end = i + 1 < headings.Count ? headings[i + 1].Index : fixtureStart;
            if (end <= heading.Index) throw new InvalidDataException("Catalogue section is outside its boundary.");
            var block = text[heading.Index..end].Trim();
            var acceptance = Regex.Matches(block, @"\[Exact D/I/V acceptance\]\(\.\./requirements\.md#current-cat-([0-9]{3})\)");
            if (acceptance.Count != 1 || "CAT-" + acceptance[0].Groups[1].Value != id.Value)
                throw new InvalidDataException("Catalogue acceptance identity differs.");
            var markers = Regex.Matches(block, Regex.Escape("**Mode records:**"));
            var sentence = Regex.Matches(block, @"\*\*Mode records:\*\* ([^.\r\n]+)\.");
            if (markers.Count != 1 || sentence.Count != 1)
                throw new InvalidDataException("Mode sentence is missing, duplicated or malformed.");
            var modes = ParseModes(sentence[0].Groups[1].Value);
            var source = declaration(id);
            if (!source.Text.StartsWith("# " + id.Value + " ·", StringComparison.Ordinal))
                throw new InvalidDataException("Declaration identity differs from catalogue.");
            elements.Add(new(id, new WorkOrderId(id.Value + "-I"),
                new(new(RequirementOrigin.Catalogue, key), ConsumersPath.Value + "#" + id.Value.ToLowerInvariant() + "-i",
                    key.Value, RequirementDiscovery.Hash(block + "\n" + source.Path.Value + "\n" + source.Text)),
                new(source.Path, RequirementDiscovery.Hash(source.Text)), modes));
        }
        if (required.Count == 0 || required.Distinct().Count() != required.Count || !seenIds.SetEquals(required))
            throw new InvalidDataException("Catalogue membership differs from current requirements.");
        return new(elements.ToArray(), ParseFixtures(text[fixtureStart..], elements));
    }

    private static PlannedFixture[] ParseFixtures(string text, IReadOnlyList<PlannedCatalogue> elements)
    {
        var byKey = elements.ToDictionary(element => element.Source.Key.Id);
        var fixtures = new List<PlannedFixture>();
        var fixtureIds = new HashSet<WorkOrderId>();
        var instances = new HashSet<RequirementId>();
        foreach (var line in text.Split('\n').Where(line => line.StartsWith("| <a", StringComparison.Ordinal)))
        {
            var row = Regex.Match(line.TrimEnd('\r'), "^\\| <a id=\"(fix-[0-9]{3}-[0-9]{3})\"></a>(FIX-[0-9]{3}-[0-9]{3}) \\| ([a-z0-9_]+/[a-z0-9_]+) \\| ([a-z0-9_]+) / (True|False) \\| (CAT-[0-9]{3}-V) \\| (FIX-[0-9]{3}-[0-9]{3}) \\|$");
            // The pattern fixes group 1 lower-case and group 2 upper-case, so a case-insensitive match is exact.
            if (!row.Success || !string.Equals(row.Groups[1].Value, row.Groups[2].Value, StringComparison.OrdinalIgnoreCase) || row.Groups[2].Value != row.Groups[7].Value)
                throw new InvalidDataException("Malformed fixture identity row.");
            var id = new WorkOrderId(row.Groups[2].Value);
            var instance = new RequirementId(row.Groups[3].Value);
            var key = new RequirementId(row.Groups[4].Value);
            if (!fixtureIds.Add(id) || !instances.Add(instance) || !byKey.TryGetValue(key, out var element))
                throw new InvalidDataException("Duplicate fixture or unknown catalogue key.");
            var criterion = new WorkOrderId(row.Groups[6].Value);
            if (criterion.Value != element.CatalogueId.Value + "-V")
                throw new InvalidDataException("Fixture proof criterion differs from its declared catalogue.");
            fixtures.Add(new(id, instance, element.Source.Key, row.Groups[5].Value == "True", criterion));
        }
        if (fixtures.Count == 0) throw new InvalidDataException("Fixture identity table is empty.");
        return fixtures.ToArray();
    }

    public CurrentCatalogue BindAcceptance(string requirements)
    {
        var anchors = Regex.Matches(requirements, "<a id=\"([^\"]+)\"></a>");
        var elements = Elements.Select(element =>
        {
            var id = "current-cat-" + element.CatalogueId.Value[4..];
            var body = Block(id);
            var targets = Regex.Matches(body, @"\]\(#([^)]+)\)").Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
            foreach (var target in targets) body += "\n" + Block(target);
            return element with { Source = element.Source with { Hash = RequirementDiscovery.Hash(element.Source.Hash.Value + "\n" + body) } };
        }).ToArray();
        return this with { Elements = elements };

        string Block(string id)
        {
            var matches = anchors.Cast<Match>().Where(anchor => anchor.Groups[1].Value == id).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("Missing or duplicate catalogue acceptance body.");
            var start = matches[0].Index;
            var contentStart = start + matches[0].Length;
            var next = anchors.Cast<Match>().FirstOrDefault(anchor => anchor.Index > start);
            while (next is not null && string.IsNullOrWhiteSpace(requirements[contentStart..next.Index]))
            {
                contentStart = next.Index + next.Length;
                next = anchors.Cast<Match>().FirstOrDefault(anchor => anchor.Index >= contentStart);
            }
            var body = requirements[start..(next?.Index ?? requirements.Length)];
            if (string.IsNullOrWhiteSpace(requirements[contentStart..(next?.Index ?? requirements.Length)]))
                throw new InvalidDataException("Empty catalogue acceptance body.");
            return body;
        }
    }

    public static PlannedMode[] ParseModes(string text)
    {
        var modes = text.Split(", ", StringSplitOptions.None).Select(ParseMode).ToArray();
        if (modes.Distinct().Count() != modes.Length || modes.Count(mode => mode.Dimension == ModeDimension.Configuration) != 1)
            throw new InvalidDataException("Missing or ambiguous configuration mode, or duplicate planned mode.");
        return modes;
    }

    private static PlannedMode ParseMode(string text)
    {
        var fields = text.Split('=');
        if (fields.Length != 2 || !EnumNames<ModeDimension>.All.TryGetValue(fields[0], out var dimension) ||
            !EnumNames<ModeChoice>.All.TryGetValue(fields[1], out var choice))
            throw new InvalidDataException("Unknown planned mode discriminant.");
        var valid = dimension switch
        {
            ModeDimension.Configuration => choice is ModeChoice.Fixed or ModeChoice.Adjustable,
            ModeDimension.Logic => choice is ModeChoice.And or ModeChoice.Or or ModeChoice.Xor or ModeChoice.Nor or ModeChoice.Nand,
            ModeDimension.OpticalChannel => choice is ModeChoice.Broadband or ModeChoice.Red or ModeChoice.Green or ModeChoice.Blue or ModeChoice.Yellow or ModeChoice.Cyan or ModeChoice.Magenta or ModeChoice.White,
            ModeDimension.AcousticTone => choice is ModeChoice.Low or ModeChoice.Mid or ModeChoice.High,
            ModeDimension.TubeAngle => choice is ModeChoice.Degrees45 or ModeChoice.Degrees90,
            ModeDimension.Lifecycle => false, // No planned mode names a lifecycle choice.
            _ => throw new InvalidDataException($"Undefined planned mode dimension {dimension}.")
        };
        if (!valid) throw new InvalidDataException("Planned mode value belongs to another dimension.");
        return new(dimension, choice);
    }

    public void ValidateFixtures(string json)
    {
        var expected = Fixtures.ToDictionary(fixture => fixture.Instance);
        var seen = new HashSet<RequirementId>();
        foreach (var authored in CuriousContraptions.Content.LessonFixtures.Read(json))
        {
            var instance = new RequirementId(authored.Lesson + "/" + authored.Fixture);
            var key = new SourceKey(RequirementOrigin.Catalogue, new RequirementId(authored.Part));
            if (!seen.Add(instance) || !expected.TryGetValue(instance, out var fixture) || fixture.Catalogue != key ||
                fixture.Locked != authored.Locked)
                throw new InvalidDataException("Fixture content differs from current declared identity, kind or locked state.");
        }
        if (!seen.SetEquals(expected.Keys)) throw new InvalidDataException("Authored fixture membership differs.");
    }

    /// <summary>The part identities the generated element bundle declares: every <c>Elements[].Metadata.Id</c>, in bundle order.</summary>
    public static RequirementId[] DeclaredPartIdentities(string bundle)
    {
        using var document = ParseBundle(bundle);
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("Elements"u8, out var elements) ||
            elements.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"'{PartIdentityPath.Value}' has no Elements list.");
        var ids = elements.EnumerateArray().Select(element =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty("Metadata"u8, out var metadata) &&
            metadata.ValueKind == JsonValueKind.Object && metadata.TryGetProperty("Id"u8, out var id) &&
            id.ValueKind == JsonValueKind.String && id.GetString() is { Length: > 0 } value
                ? new RequirementId(value)
                : throw new InvalidDataException($"'{PartIdentityPath.Value}' declares an element without a Metadata.Id.")).ToArray();
        if (ids.Length == 0 || ids.Distinct().Count() != ids.Length)
            throw new InvalidDataException($"'{PartIdentityPath.Value}' declares a missing or duplicate part identity.");
        return ids;
    }

    private static JsonDocument ParseBundle(string bundle)
    {
        try { return JsonDocument.Parse(bundle); }
        catch (JsonException error) { throw new InvalidDataException($"'{PartIdentityPath.Value}' is not JSON: {error.Message}", error); }
    }

    /// <summary>
    /// Binds every element package declaration to the part identity its own <c>Id:</c> argument declares. The declarations must
    /// cover the declared identities exactly: an unreadable declaration, a declaration without exactly one Id, an Id outside the
    /// declared set or the current catalogue, an Id claimed by two declarations and a declared identity without a declaration
    /// each reject, naming the declaration and identity.
    /// </summary>
    public (SourceArtifact[] Artifacts, IReadOnlyDictionary<RequirementId, SourcePath> Admitted) ValidateResources(
        IReadOnlyCollection<RequirementId> declared, IReadOnlyCollection<SourcePath> resources, Func<SourcePath, string?> read)
    {
        if (declared.Count == 0 || declared.Distinct().Count() != declared.Count)
            throw new InvalidDataException("Missing or duplicate declared part identity.");
        var keys = Elements.Select(element => element.Source.Key.Id).Concat(NamedPackages.Select(source => source.Package)).ToArray();
        var known = keys.ToHashSet();
        if (known.Count != keys.Length) throw new InvalidDataException("Duplicate package source binding across catalogue and named contracts.");
        var admitted = new Dictionary<RequirementId, SourcePath>();
        var artifacts = new List<SourceArtifact>();
        foreach (var path in resources)
        {
            var content = read(path) ?? throw new InvalidDataException($"Element declaration '{path.Value}' is missing.");
            var ids = Regex.Matches(content, "\\bId: \"([^\"]+)\"");
            if (ids.Count != 1)
                throw new InvalidDataException($"Element declaration '{path.Value}' declares {ids.Count} Ids; exactly one is required.");
            var key = new RequirementId(ids[0].Groups[1].Value);
            if (!declared.Contains(key))
                throw new InvalidDataException($"Element declaration '{path.Value}' Id '{key.Value}' is not a declared part identity.");
            if (!known.Contains(key))
                throw new InvalidDataException($"Element declaration '{path.Value}' Id '{key.Value}' has no current catalogue declaration.");
            if (!admitted.TryAdd(key, path))
                throw new InvalidDataException($"Part identity '{key.Value}' is declared by both '{admitted[key].Value}' and '{path.Value}'.");
            artifacts.Add(new(path, RequirementDiscovery.Hash(content)));
        }
        var absent = declared.Where(key => !admitted.ContainsKey(key)).Select(key => key.Value).ToArray();
        if (absent.Length != 0)
            throw new InvalidDataException($"Declared part identities have no element declaration: {string.Join(", ", absent)}.");
        return (artifacts.ToArray(), admitted);
    }
}
