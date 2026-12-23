using System;
using System.Collections.Immutable;

namespace CuriousContraptions.Abstractions;

/// <summary>A package-declared target class (ENGINE-CAPABILITY-INSTANCES D13): a typed name a part carries and a selector names. The
/// engine attaches no meaning to it; two names are the same class only when they are equal ordinally.</summary>
public readonly record struct TargetClassId(string Value)
{
    /// <summary>The longest admitted name, in characters.</summary>
    public const int MaximumLength = 64;

    /// <summary>Whether the name is admitted: 1 to 64 lower-case letters, digits and single hyphens, starting with a letter and not
    /// ending with a hyphen.</summary>
    public bool IsValid
    {
        get
        {
            if (string.IsNullOrEmpty(Value) || Value.Length > MaximumLength || Value[0] is < 'a' or > 'z' || Value[^1] == '-') return false;
            for (var i = 1; i < Value.Length; i++)
            {
                var c = Value[i];
                var admitted = c is >= 'a' and <= 'z' or >= '0' and <= '9' || (c == '-' && Value[i - 1] != '-');
                if (!admitted) return false;
            }
            return true;
        }
    }
}

/// <summary>A body's or a target set's interned target classes (D13, the design's <c>TargetMask</c>): bit i of word i ÷ 32 is the
/// scene's i-th class in ordinal name order. Canonical: a mask with no bit set holds no words; otherwise it holds exactly the scene's
/// word count, ⌈classes ÷ 32⌉, so a scene of any class count fits.</summary>
public readonly struct TargetMask : IEquatable<TargetMask>
{
    private readonly ImmutableArray<uint> _words;

    /// <summary>The mask of these words, canonical: all-zero words make the empty mask.</summary>
    public TargetMask(ReadOnlySpan<uint> words)
    {
        var any = false;
        foreach (var word in words) any |= word != 0;
        _words = any ? [.. words] : default;
    }

    public static TargetMask Empty => default;

    /// <summary>The mask's words: none for the empty mask, otherwise the scene's word count.</summary>
    public ReadOnlySpan<uint> Words => _words.IsDefault ? default : _words.AsSpan();

    public bool IsEmpty => _words.IsDefaultOrEmpty;

    /// <summary>The words a scene of <paramref name="classes"/> classes gives each mask.</summary>
    public static int WordCount(int classes) => classes < 0 ? throw new ArgumentOutOfRangeException(nameof(classes)) : (classes + 31) / 32;

    /// <summary>The one class membership rule: two masks share a class when some word has a bit set in both. A missing word is zero,
    /// so the empty mask shares no class.</summary>
    public static bool Intersects(ReadOnlySpan<uint> first, ReadOnlySpan<uint> second)
    {
        var words = Math.Min(first.Length, second.Length);
        for (var i = 0; i < words; i++)
            if ((first[i] & second[i]) != 0) return true;
        return false;
    }

    public bool Intersects(TargetMask other) => Intersects(Words, other.Words);

    /// <summary>Refuses a mask that does not fit a scene of <paramref name="classes"/> classes: a word count other than the scene's, or
    /// a bit at or past the class count.</summary>
    public void Validate(int classes)
    {
        if (IsEmpty) return;
        var words = Words;
        var tail = classes % 32;
        if (words.Length != WordCount(classes) || (tail != 0 && (words[^1] >> tail) != 0))
            throw new ArgumentException("A target mask does not fit its scene's classes.");
    }

    public bool Equals(TargetMask other) => Words.SequenceEqual(other.Words);
    public override bool Equals(object? obj) => obj is TargetMask other && Equals(other);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var word in Words) hash.Add(word);
        return hash.ToHashCode();
    }
    public static bool operator ==(TargetMask left, TargetMask right) => left.Equals(right);
    public static bool operator !=(TargetMask left, TargetMask right) => !left.Equals(right);
}
