using CuriousContraptions.Coverage;

namespace CuriousContraptions.CoverageTests;

/// <summary>The committed current-input documents the coverage tool's parser and rule tests read instead of the repository's own
/// documents (owner decision 24ac): <c>Fixtures/current-inputs</c> holds a minimal requirements document, the seven invest
/// documents, the named ledger, two catalogue declarations (ball admitted, laser planned), the named Baseball declaration, two
/// research containers (the gap audit and one <c>docs/*research.md</c> file) and one authored lesson. <see cref="Copy"/> adds the code-side inputs the tool reads (the generated bundle, the Ball and
/// Baseball package declarations with their scenes, and the three construction sources); they are written at test time, not
/// committed, so no fixture is compiled by a project or imported as a scene.</summary>
internal static class CurrentInputsFixture
{
    public static DirectoryInfo Source { get; } = new(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-inputs"));

    public static string Read(SourcePath path) => File.ReadAllText(Path.Combine(Source.FullName, path.Value));

    /// <summary>A fresh temporary copy of the fixture tree with its code-side inputs; the caller deletes it.</summary>
    public static DirectoryInfo Copy()
    {
        if (!Source.Exists) throw new DirectoryNotFoundException("Coverage test fixture tree missing: " + Source.FullName);
        var target = new DirectoryInfo(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        try
        {
            foreach (var file in Directory.EnumerateFiles(Source.FullName, "*", SearchOption.AllDirectories))
                Write(target, Path.GetRelativePath(Source.FullName, file), File.ReadAllText(file));
            Write(target, CurrentCatalogue.PartIdentityPath.Value,
                "{\"Elements\": [{\"Metadata\": {\"Id\": \"ball\"}}, {\"Metadata\": {\"Id\": \"baseball\"}}]}");
            Package(target, "Ball", "ball");
            Package(target, "Baseball", "baseball");
            foreach (var symbol in new[] { "PartRegistry", "MachinePart", "WorkshopResources" })
                Write(target, "engine/" + symbol + ".cs", "public class " + symbol + " {}");
            return target;
        }
        catch
        {
            if (target.Exists) target.Delete(true);
            throw;
        }
    }

    private static void Package(DirectoryInfo root, string directory, string id)
    {
        Write(root, $"elements/{directory}/{directory}ElementDeclaration.cs",
            $"Id: \"{id}\",\nScenePath: \"res://elements/{directory}/{id}.tscn\",");
        // A well-formed external resource and one native root: the positive case of the admitted-artwork rule.
        Write(root, $"elements/{directory}/{id}.tscn",
            $"[ext_resource type=\"Mesh\" path=\"res://elements/{directory}/{id}.obj\" id=\"1_mesh\"]\n[node name=\"{id}\" type=\"Node3D\"]");
    }

    private static void Write(DirectoryInfo root, string relative, string text)
    {
        var path = Path.Combine(root.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
