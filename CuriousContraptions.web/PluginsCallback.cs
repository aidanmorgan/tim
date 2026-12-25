using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Engine = twodog.Engine;

namespace CuriousContraptions.Web;

/// <summary>Gives Godot the game's plugin initializer in a page whose C# is compiled ahead of time. Godot asks for it through a native
/// callback, and 2dog's own callback stops the compiled page. That is measured; the reason is read from Mono's source: the compiler merges
/// its one-line body into the wrapper that native code calls, and that wrapper runs without the set-up the body needs. This callback
/// is never merged, and the page starts.</summary>
internal static unsafe class PluginsCallback
{
    private static nint _initializer;

    /// <summary>Call before the engine starts.</summary>
    public static void Register(nint initializer)
    {
        Engine.RegisterWebPluginsInitializer(initializer);
        _initializer = initializer;
        set_load_from_executable_fn((nint)(delegate* unmanaged<nint>)&Initializer);
    }

    [DllImport("libgodot")]
    private static extern void set_load_from_executable_fn(nint callback);

    [UnmanagedCallersOnly]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static nint Initializer() => _initializer;
}
