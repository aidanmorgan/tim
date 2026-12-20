using EnumMirror;

// The build (tools/runtime/RuntimeTypeScript.targets) runs this before tsc: the C# source directory to read and the one
// TypeScript module to write. A refusal names the enum and member and writes nothing.
if (args.Length != 2)
{
    Console.Error.WriteLine("EnumMirror: supply the C# source directory and the TypeScript output file.");
    return 2;
}
var root = Path.GetFullPath(args[0]);
var sources = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
    .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
    .Where(path => !path.StartsWith("bin/", StringComparison.Ordinal) && !path.StartsWith("obj/", StringComparison.Ordinal))
    .Order(StringComparer.Ordinal)
    .Select(path => new MirrorSource(path, File.ReadAllText(Path.Combine(root, path))));
try
{
    var text = MirroredEnumGenerator.Generate(sources);
    var output = Path.GetFullPath(args[1]);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    File.WriteAllText(output, text);
    return 0;
}
catch (MirrorRefusedException refusal)
{
    Console.Error.WriteLine("EnumMirror: " + refusal.Message);
    return 1;
}
