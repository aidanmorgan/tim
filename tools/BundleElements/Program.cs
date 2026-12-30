using System.Text;
using CuriousContraptions.BundleElements;

// Build-time generator (Story 9A.4): BundleElements --root <repository> --out <file> [--out <file>]. Each failure is written in
// MSBuild's canonical error form, so the build that runs it fails naming the package and the field.
// Publish check: BundleElements --check-pack <godot.pck> fails naming every file the exported catalogue needs and the pack lacks,
// and the files in the pack that are not the game's.
const string Usage = "use --root <dir> --out <file>, or --check-pack <file>";
string? root = null;
string? pack = null;
var outputs = new List<string>();
for (var i = 0; i < args.Length; i++)
{
    var value = i + 1 < args.Length ? args[i + 1] : null;
    switch (args[i])
    {
        case "--root" when value is not null: root = Path.GetFullPath(value); i++; break;
        case "--out" when value is not null: outputs.Add(Path.GetFullPath(value)); i++; break;
        case "--check-pack" when value is not null: pack = Path.GetFullPath(value); i++; break;
        default:
            Console.Error.WriteLine($"BundleElements : error BUNDLE000 : unsupported argument '{args[i]}'; {Usage}");
            return 2;
    }
}
if (pack is null ? root is null || outputs.Count == 0 : root is not null || outputs.Count != 0)
{
    Console.Error.WriteLine($"BundleElements : error BUNDLE000 : {Usage}");
    return 2;
}

CuriousContraptions.Bundle.IBundleServices services;
try { services = RuntimeProviders.Bundle(); }
catch (CuriousContraptions.Abstractions.EngineProviderException error)
{
    Console.Error.WriteLine($"BundleElements : error BUNDLE000 : {error.Message}");
    return 1;
}
if (pack is not null)
{
    IReadOnlyList<string> faults;
    try
    {
        using var file = File.OpenRead(pack);
        faults = new ExportedPack(file).Faults(services);
    }
    catch (Exception error) when (error is IOException or InvalidDataException or OverflowException)
    {
        Console.Error.WriteLine($"BundleElements : error BUNDLE000 : cannot check '{pack}': {error.Message}");
        return 1;
    }
    foreach (var detail in faults) Console.Error.WriteLine($"BundleElements : error BUNDLE000 : {detail}");
    if (faults.Count > 0) return 1;
    Console.WriteLine($"Exported pack: {pack} holds every file its catalogue names and nothing from outside the game's folders");
    return 0;
}
var generated = BundleGenerator.Generate(services, root!);
if (generated.Errors.Count > 0)
{
    foreach (var error in generated.Errors) Console.Error.WriteLine($"BundleElements : error {error.Text} : {error.Detail}");
    return 1;
}
var isolation = new ElementIsolation(root!, services.Read(generated.Json!).Elements);
var violations = isolation.ScanTree();
if (violations.Count != 0)
{
    foreach (var violation in violations)
        Console.Error.WriteLine($"{violation.File}({violation.Line}): error ISOLATION001: {violation.Rule}: {violation.Token} ({violation.Symbol})");
    return 1;
}
var bytes = Encoding.UTF8.GetBytes(generated.Json!);
foreach (var output in outputs)
{
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    // Unchanged bytes are not rewritten, so an incremental build sees no new input.
    if (!File.Exists(output) || !File.ReadAllBytes(output).AsSpan().SequenceEqual(bytes)) File.WriteAllBytes(output, bytes);
    Console.WriteLine($"Element bundle: {output} ({generated.Count} elements)");
}
return 0;
