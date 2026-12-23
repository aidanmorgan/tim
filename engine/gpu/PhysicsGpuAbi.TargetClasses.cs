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
        for (var body = 0; body < layout.Bodies; body++)
            ValidateClassWords(world, layout, layout.BodyClassesOffset(body), BodyMotion(world, (uint)body) == RigidMotionKind.Static);
        for (var set = 0; set < layout.TargetClassSets; set++)
            ValidateClassWords(world, layout, layout.TargetClassSetOffset(set), false);
    }

    private static void ValidateClassWords(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, int offset, bool empty)
    {
        var words = layout.TargetClassWords;
        var tail = layout.TargetClasses % 32;
        for (var i = 0; i < words; i++)
        {
            var word = R32(world, offset + i * sizeof(uint));
            if ((empty && word != 0) || (i == words - 1 && tail != 0 && (word >> tail) != 0))
                throw new ArgumentException("A target class mask exceeds its scene's classes or sits on a static body.");
        }
    }
}

/// <summary>The engine's decoded target class region (D13), read once a tick into reused storage: each body slot's class mask and
/// each class target set's, for the one membership rule (<see cref="PhysicsGpuAbi.TargetAdmits"/>).</summary>
public sealed class TargetClassRegion
{
    private uint[] _words = [];
    private int _wordsPerMask;
    private int _bodies;

    public void Read(ReadOnlySpan<byte> world, in PhysicsWorldLayout layout)
    {
        _wordsPerMask = layout.TargetClassWords;
        _bodies = layout.Bodies;
        var count = checked((layout.Bodies + layout.TargetClassSets) * _wordsPerMask);
        if (_words.Length < count) _words = new uint[count];
        for (var i = 0; i < count; i++)
            _words[i] = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(world[(layout.TargetClassesOffset + i * sizeof(uint))..]);
    }

    public ReadOnlySpan<uint> Body(uint slot) => _words.AsSpan(checked((int)slot * _wordsPerMask), _wordsPerMask);

    public ReadOnlySpan<uint> Set(uint set) => _words.AsSpan(checked((_bodies + (int)set) * _wordsPerMask), _wordsPerMask);
}
