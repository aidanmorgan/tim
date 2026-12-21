namespace CuriousContraptions.Gpu;

/// <summary>The one validity check for a closed set: a value is defined only when it is exactly one of its enum's declared members
/// (a <see cref="FlagsAttribute"/> enum included, so an undeclared combination of declared flags is undefined). Each enum's members
/// are read once, when its table is first used, into a strongly held array; a check reads only that array, so it allocates nothing
/// and no collection can make it rebuild runtime reflection caches (<see cref="Enum.IsDefined{TEnum}(TEnum)"/> keeps its member table
/// in the type's weakly held runtime cache, so every full collection made the next check rebuild it, ENGINE-SUPPLY-DEMAND run log
/// E12).</summary>
public static class ClosedSet
{
    /// <summary>True when <paramref name="value"/> is exactly a declared member of <typeparamref name="TEnum"/>: an equality test
    /// against each member, so no member's position is read.</summary>
    public static bool IsDefined<TEnum>(TEnum value) where TEnum : struct, Enum
    {
        foreach (var member in Members<TEnum>.Declared)
            if (EqualityComparer<TEnum>.Default.Equals(member, value)) return true;
        return false;
    }

    /// <summary>The one by-name lookup of a closed set: true, with the member, only when <paramref name="name"/> is exactly a declared
    /// member's name (ordinal). A number, another case, surrounding space or a comma-joined flag list names no member.</summary>
    public static bool TryParseName<TEnum>(string? name, out TEnum value) where TEnum : struct, Enum
    {
        foreach (var member in Members<TEnum>.Declared)
            if (string.Equals(Enum.GetName(member), name, StringComparison.Ordinal))
            {
                value = member;
                return true;
            }
        value = default;
        return false;
    }

    private static class Members<TEnum> where TEnum : struct, Enum
    {
        public static readonly TEnum[] Declared = Enum.GetValues<TEnum>();
    }
}
