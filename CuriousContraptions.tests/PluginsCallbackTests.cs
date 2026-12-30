using System.Reflection;
using Godot.NativeInterop;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>Architecture guard. The page registers its own native callback only because 2dog's stops a compiled page (PluginsCallback in
/// the web host). An update of 2dog that changes what ours replaces fails here.</summary>
public sealed class PluginsCallbackTests
{
    private const string Changed = "2dog changed its plugins callback. Publish the page with Engine.RegisterWebPluginsInitializer alone: " +
        "if it starts, delete PluginsCallback and this test. If not, read what 2dog's callback does now and let ours do the same.";

    private static MethodInfo? Method(string name) => typeof(twodog.Engine).Assembly.GetType("twodog.WebHost")
        ?.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);

    [Fact]
    public void TwoDogStillLetsTheCompilerMergeItsOwnCallbackSoThePageNeedsOurs() =>
        Assert.True(Method("LoadFromExecutable") is { } callback && !callback.MethodImplementationFlags.HasFlag(MethodImplAttributes.NoInlining), Changed);

    [Fact]
    public void TwoDogsCallbackStillOnlyHandsGodotTheInitializerThatOursReplaces()
    {
        var callback = Method("LoadFromExecutable");
        var initializer = Method("InitializePlugins");
        Assert.True(callback is not null && initializer is not null, Changed);
        Assert.True(callback.ReturnType == typeof(nint) && callback.GetParameters().Length == 0, Changed);
        Assert.True(initializer.ReturnType == typeof(godot_bool) && initializer.GetParameters().Select(parameter => parameter.ParameterType)
            .SequenceEqual([typeof(nint), typeof(nint), typeof(nint), typeof(int)]), Changed);

        // The whole body: load the address of a method (0xFE 0x06 and its token) and return it (0x2A).
        var body = callback.GetMethodBody()!.GetILAsByteArray()!;
        Assert.True(body is [0xFE, 0x06, _, _, _, _, 0x2A] && callback.Module.ResolveMethod(BitConverter.ToInt32(body, 2)) == initializer, Changed);
    }
}
