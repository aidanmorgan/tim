namespace CuriousContraptions.Tests;

/// <summary>Every shipping source root, relative to the repository root: the one list the architecture guards that scan production
/// source read (<see cref="ClosedSetTests"/>, <see cref="TypedTransportCommandTests"/>), so no guard misses a root another covers.
/// Each root exists; a guard that enumerates one that does not fails rather than passing over it.</summary>
internal static class ProductionSourceRoots
{
    public static readonly string[] Directories =
    [
        "engine", "ui", "elements", "schemas",
        "CuriousContraptions.Abstractions", "CuriousContraptions.Abstractions.Electrical", "CuriousContraptions.Abstractions.Fluid",
        "CuriousContraptions.Abstractions.Mechanical", "CuriousContraptions.Abstractions.Signal",
        "CuriousContraptions.Animation", "CuriousContraptions.Animation.Worker", "CuriousContraptions.Bundle", "CuriousContraptions.Core",
        "CuriousContraptions.FlatBuffers", "CuriousContraptions.Simulation", "CuriousContraptions.web", "CuriousContraptions.2dog",
    ];

    /// <summary>Whether <paramref name="relativePath"/> lies in build, package or engine-cache output rather than in source.</summary>
    public static bool IsBuildOutput(string relativePath) => relativePath.Split(Path.DirectorySeparatorChar)
        .Any(segment => segment is "bin" or "obj" or "node_modules" or ".godot" or "AppBundle" or "_framework");
}
