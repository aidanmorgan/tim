using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Engine = twodog.Engine;

namespace CuriousContraptions.Web;

/// <summary>Gives Godot the game's plugin initializer in a page whose C# is compiled ahead of time. Godot asks for it through a native
/// callback, and 2dog's own callback stops the compiled page. That is measured; the reason is read from Mono's source: the compiler merges
/// its one-line body into the wrapper that native code calls, and that wrapper runs without the set-up the body needs. This callback
/// is never merged, and the page starts.
/// 2dog's callback hands Godot a method of its own around the game's initializer. That method catches exceptions and resets Godot's C# side
/// when an engine starts a second time. Ours hands over the initializer itself. Neither is missed: the generated initializer catches its
/// own exceptions, and a page starts one engine and is loaded anew for another.</summary>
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

    // The page has libgodot linked in and searches no folder for it. The attribute says so to the build, which refuses an open search.
    [DllImport("libgodot"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void set_load_from_executable_fn(nint callback);

    [UnmanagedCallersOnly]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static nint Initializer() => _initializer;
}
