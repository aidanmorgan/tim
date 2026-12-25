using System.Reflection;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>The page registers its own native callback only because 2dog's stops a compiled page (PluginsCallback in the web host).</summary>
public sealed class PluginsCallbackTests
{
    [Fact]
    public void TwoDogStillLetsTheCompilerMergeItsOwnCallbackSoThePageNeedsOurs()
    {
        var callback = typeof(twodog.Engine).Assembly.GetType("twodog.WebHost")
            ?.GetMethod("LoadFromExecutable", BindingFlags.Static | BindingFlags.NonPublic);

        Assert.True(callback is not null && !callback.MethodImplementationFlags.HasFlag(MethodImplAttributes.NoInlining),
            "2dog changed its plugins callback. Publish the page with Engine.RegisterWebPluginsInitializer alone: if it starts, delete PluginsCallback and this test.");
    }
}
