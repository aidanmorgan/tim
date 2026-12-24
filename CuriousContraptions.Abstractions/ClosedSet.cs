namespace CuriousContraptions.Gpu;

/// <summary>The one validity check and the one by-name lookup for a closed set: a value is defined only when it is exactly one of its
/// enum's declared members (a <see cref="FlagsAttribute"/> enum included, so an undeclared combination of declared flags is
/// undefined), and a name finds a member only when it is exactly that member's declared name. Each enum's members, and each member's
/// name, are read once, when its table is first used, into strongly held arrays; a check or a lookup reads only those arrays, so
/// neither allocates and no collection can make either rebuild runtime reflection caches (<see cref="Enum.IsDefined{TEnum}(TEnum)"/>
/// and <see cref="Enum.GetName{TEnum}(TEnum)"/> read the member table in the type's weakly held runtime cache, so every full collection
/// made the next call rebuild it, ENGINE-SUPPLY-DEMAND run log E12).</summary>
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

    /// <summary>Every declared member, read once.</summary>
    public static ReadOnlySpan<TEnum> Values<TEnum>() where TEnum : struct, Enum => Members<TEnum>.Declared;

    /// <summary>The one by-name lookup of a closed set: true, with the member, only when <paramref name="name"/> is exactly a declared
    /// member's name (ordinal). A number, another case, surrounding space or a comma-joined flag list names no member.</summary>
    public static bool TryParseName<TEnum>(string? name, out TEnum value) where TEnum : struct, Enum
    {
        foreach (var (member, memberName) in Members<TEnum>.Named)
            if (string.Equals(memberName, name, StringComparison.Ordinal))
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

        /// <summary>Each declared member with its name, read once from <see cref="Declared"/>.</summary>
        public static readonly (TEnum Member, string Name)[] Named = ReadNames();

        private static (TEnum Member, string Name)[] ReadNames()
        {
            var named = new List<(TEnum Member, string Name)>();
            foreach (var member in Declared)
                named.Add((member, Enum.GetName(member) ?? throw new InvalidOperationException($"A declared {typeof(TEnum).Name} member has no name.")));
            return [.. named];
        }
    }
}
