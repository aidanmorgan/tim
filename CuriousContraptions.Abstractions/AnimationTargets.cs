namespace CuriousContraptions.Presentation;

/// <summary>The one table of animation target identities the main thread and the Animation worker share. The fixed UI targets lie
/// below <see cref="DeclaredBase"/>; every target at or above it belongs to the compiled scene. A control or an output is routed by
/// that boundary alone, so a UI target may never lie at or above it.</summary>
public static class AnimationTargets
{
    public static AnimationTargetId Hint => new(1);
    public static AnimationTargetId Goal => new(2);
    /// <summary>The first package binding; the scene compiler numbers the bindings from here.</summary>
    public const ulong DeclaredBase = 5UL << 32;
}
