using System.Reflection;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

/// <summary>Architecture guards for ENGINE-CAPABILITY-INSTANCES Q4 and Q7: the product-named activation kinds, the latch request
/// type and the lettered rope roles are gone from the C# owners, the generated schema enums and every built game assembly, and the
/// capability names stand in their places.</summary>
public sealed class CapabilityNameGuardTests
{
    [Fact]
    public void ActivationNodeKindsCarryCapabilityNamesInTheOwnerAndTheSchema()
    {
        string[] capability = ["PulseCount", "Memory", "Level"];
        string[] deleted = ["Counter", "StateLatch", "LevelIndicator"];
        foreach (var names in new[] { Enum.GetNames<ActivationNodeKind>(), Enum.GetNames<Wire.ActivationNodeKind>() })
        {
            Assert.Subset(names.ToHashSet(StringComparer.Ordinal), capability.ToHashSet(StringComparer.Ordinal));
            Assert.Empty(names.Intersect(deleted, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void NoBuiltGameAssemblyDeclaresTheLatchRequestType()
    {
        var names = GameTypes().Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(nameof(ActivationNodeKind), names); // The scan reaches the assembly that declared it.
        Assert.DoesNotContain("StateLatchRequest", names);
    }

    [Fact]
    public void RopePortsShareTheOneTieRoleInTheOwnerAndTheSchema()
    {
        foreach (var names in new[] { Enum.GetNames<PortRole>(), Enum.GetNames<Wire.PortRole>() })
        {
            Assert.Contains("Tie", names);
            Assert.DoesNotContain("TieA", names);
            Assert.DoesNotContain("TieB", names);
        }
    }

    // Every type in the built game assemblies beside this test (CuriousContraptions.dll and CuriousContraptions.*.dll).
    private static IEnumerable<Type> GameTypes() =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "CuriousContraptions*.dll")
            .Where(path => !string.Equals(path, typeof(CapabilityNameGuardTests).Assembly.Location, StringComparison.Ordinal))
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .SelectMany(LoadableTypes);

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException partial) { return partial.Types.OfType<Type>(); }
    }
}
