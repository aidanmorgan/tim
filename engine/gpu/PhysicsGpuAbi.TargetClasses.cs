using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>The world's target class region (ENGINE-CAPABILITY-INSTANCES D13): each body's class mask, then each class target set's,
/// written at admission and fixed after it. A class-selecting row names its set by slot.</summary>
public static partial class PhysicsGpuAbi
{
    private static void AdmitTargetClasses(Span<byte> data, IPhysicsSceneDeclaration scene)
    {
        var layout = PhysicsWorldLayout.Read(data);
        foreach (var body in scene.Bodies) WriteClassWords(data, layout.BodyClassesOffset((int)BodySlot(scene, body.Id)), body.Classes);
        var sets = scene.TargetClassSets;
        for (var set = 0; set < sets.Length; set++) WriteClassWords(data, layout.TargetClassSetOffset(set), sets[set]);
    }

    /// <summary>An empty mask leaves its zero words.</summary>
    private static void WriteClassWords(Span<byte> data, int offset, TargetMask mask)
    {
        var words = mask.Words;
        for (var i = 0; i < words.Length; i++) U32(data, offset + i * sizeof(uint), words[i]);
    }

    /// <summary>The region is a declaration: no tick changes it.</summary>
    private static void ValidateTargetClassCandidate(ReadOnlySpan<byte> candidate, ReadOnlySpan<byte> source, PhysicsWorldLayout layout)
    {
        if (!candidate[layout.TargetClassesOffset..layout.ByteLength].SequenceEqual(source[layout.TargetClassesOffset..layout.ByteLength]))
            throw new ArgumentException("Target class region changed.");
    }

    /// <summary>Every mask fits the scene's class count, and a static body carries no class (as its declaration requires).</summary>
    private static void ValidateTargetClassRegion(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        Span<uint> words = new uint[layout.TargetClassWords];
        for (var body = 0; body < layout.Bodies; body++)
        {
            TargetClassRegion.ReadBody(world, layout, (uint)body, words);
            ValidateClassWords(layout, words, BodyMotion(world, (uint)body) == RigidMotionKind.Static);
        }
        for (var set = 0; set < layout.TargetClassSets; set++)
        {
            TargetClassRegion.ReadSet(world, layout, (uint)set, words);
            ValidateClassWords(layout, words, false);
        }
    }

    private static void ValidateClassWords(PhysicsWorldLayout layout, ReadOnlySpan<uint> words, bool empty)
    {
        var tail = layout.TargetClasses % 32;
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i];
            if ((empty && word != 0) || (i == words.Length - 1 && tail != 0 && (word >> tail) != 0))
                throw new ArgumentException("A target class mask exceeds its scene's classes or sits on a static body.");
        }
    }
}

/// <summary>The one reader of the world's target class region (D13): each body slot's class mask and each class target set's. The
/// engine reads the whole region once a tick into reused storage; the world reader and region validation read single masks
/// (<see cref="ReadBody"/>, <see cref="ReadSet"/>) by the same word read. Every membership test applies the one rule
/// (<see cref="PhysicsGpuAbi.TargetAdmits"/>) to what it reads.</summary>
public sealed class TargetClassRegion
{
    private uint[] _words = [];
    private int _wordsPerMask;
    private int _bodies;

    /// <summary>Body slot <paramref name="slot"/>'s class mask, read into <paramref name="words"/> (the scene's mask width).</summary>
    public static void ReadBody(ReadOnlySpan<byte> world, in PhysicsWorldLayout layout, uint slot, Span<uint> words) =>
        ReadWords(world, layout.BodyClassesOffset(checked((int)slot)), words);

    /// <summary>Class target set <paramref name="set"/>'s mask, read into <paramref name="words"/> (the scene's mask width).</summary>
    public static void ReadSet(ReadOnlySpan<byte> world, in PhysicsWorldLayout layout, uint set, Span<uint> words) =>
        ReadWords(world, layout.TargetClassSetOffset(checked((int)set)), words);

    private static void ReadWords(ReadOnlySpan<byte> world, int offset, Span<uint> words)
    {
        for (var i = 0; i < words.Length; i++)
            words[i] = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(world[(offset + i * sizeof(uint))..]);
    }

    public void Read(ReadOnlySpan<byte> world, in PhysicsWorldLayout layout)
    {
        _wordsPerMask = layout.TargetClassWords;
        _bodies = layout.Bodies;
        var count = checked((layout.Bodies + layout.TargetClassSets) * _wordsPerMask);
        if (_words.Length < count) _words = new uint[count];
        ReadWords(world, layout.TargetClassesOffset, _words.AsSpan(0, count));
    }

    public ReadOnlySpan<uint> Body(uint slot) => _words.AsSpan(checked((int)slot * _wordsPerMask), _wordsPerMask);

    public ReadOnlySpan<uint> Set(uint set) => _words.AsSpan(checked((_bodies + (int)set) * _wordsPerMask), _wordsPerMask);
}
