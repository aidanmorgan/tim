using EnumMirror;

// The build (tools/runtime/RuntimeTypeScript.targets) runs this before tsc with four paths: the C# source directory to read, the
// TypeScript module to write its marked enums to, flatc's TypeScript module directory for the schema, and the module to write the
// schema enums' name and value tables to. A refusal names the enum and writes nothing.
if (args.Length != 4)
{
    Console.Error.WriteLine("EnumMirror: supply the C# source directory, its TypeScript output, flatc's module directory and the schema table output.");
    return 2;
}
try
{
    var mirrored = MirroredEnumGenerator.Generate(Sources(args[0], "*.cs"));
    var tablesOutput = Path.GetFullPath(args[3]);
    var wireEntry = Path.GetRelativePath(Path.GetDirectoryName(tablesOutput)!, Path.Combine(Path.GetFullPath(args[2]), "..", "wire.js")).Replace('\\', '/');
    var tables = SchemaEnumTables.Generate(Sources(args[2], "*.ts"), wireEntry.StartsWith('.') ? wireEntry : "./" + wireEntry);
    Write(args[1], mirrored);
    Write(args[3], tables);
    return 0;
}
catch (MirrorRefusedException refusal)
{
    Console.Error.WriteLine("EnumMirror: " + refusal.Message);
    return 1;
}

static IEnumerable<MirrorSource> Sources(string directory, string pattern)
{
    var root = Path.GetFullPath(directory);
    return Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
        .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
        .Where(path => !path.StartsWith("bin/", StringComparison.Ordinal) && !path.StartsWith("obj/", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(path => new MirrorSource(path, File.ReadAllText(Path.Combine(root, path))))
        .ToArray();
}

static void Write(string path, string text)
{
    var output = Path.GetFullPath(path);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    File.WriteAllText(output, text);
}
