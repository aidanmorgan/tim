using System;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

public static partial class PhysicsGpuAbi
{
    public const int TensileSpanBytes = 160;
    public const int TensileRouteOffset = 8;
    public const int TensileOrderOffset = 16;
    public const int TensileBodyAOffset = 20;
    public const int TensileBodyBOffset = 24;
    public const int TensileLocalAOffset = 28;
    public const int TensileLocalBOffset = 40;
    public const int TensileMaximumOffset = 52;
    public const int TensileCompleteOffset = 56;
    public const int TensileIntegrityOffset = 60;
    public const int TensileCutSpanOffset = 64;
    public const int TensileImpulseOffset = 72;
    public const int TensileTravelOffset = 76;
    public const int TensileGuideIdentityOffset = 96;
    public const int TensileGuideRadiusOffset = 80;
    public const int TensileGuideOffsetOffset = 84;
    public const int TensileGuideGrooveOffset = 104;
    public const int TensileFrictionArmAOffset = 124;
    public const int TensileFrictionArmBOffset = 128;
    // How the rope lies on the span's guide now (RouteGuideState): running state, zero on a span without a guide.
    public const int TensileGuideNormalOffset = 132;
    public const int TensileGuideWayOffset = 144;
    public const int TensileGuideTurnOffset = 148;
    public const int TensileGuideTouchOffset = 152;

    private static void WriteTensileAdmission(Span<byte> data, IPhysicsSceneDeclaration scene)
    {
        for (var i = 0; i < scene.TensileSpans.Length; i++)
        {
            var value = scene.TensileSpans[i];
            var row = data.Slice(scene.World.TensileSpanOffset(i), TensileSpanBytes);
            U64(row, 0, value.Id.Value); U64(row, TensileRouteOffset, value.Route.Value);
            U32(row, TensileOrderOffset, value.Order);
            U32(row, TensileBodyAOffset, (uint)scene.Layout.GetBodySlot(value.BodyA));
            U32(row, TensileBodyBOffset, (uint)scene.Layout.GetBodySlot(value.BodyB));
            F32Vector(row, TensileLocalAOffset, value.LocalA.X, value.LocalA.Y, value.LocalA.Z);
            F32Vector(row, TensileLocalBOffset, value.LocalB.X, value.LocalB.Y, value.LocalB.Z);
            F32(row, TensileMaximumOffset, value.MaximumLength);
            U32(row, TensileCompleteOffset, value.Complete ? 1u : 0u);
            U32(row, TensileIntegrityOffset, (uint)RopeIntegrity.Intact);
            F32(row, TensileTravelOffset, 0f);
            U64(row, TensileGuideIdentityOffset, value.Guide.Value);
            F32(row, TensileGuideRadiusOffset, value.GuideRadius);
            F32Vector(row, TensileGuideOffsetOffset, value.GuideOffset.X, value.GuideOffset.Y, value.GuideOffset.Z);
            F32Vector(row, TensileGuideGrooveOffset, value.GuideGroove.Axle.X, value.GuideGroove.Axle.Y, value.GuideGroove.Axle.Z);
            F32(row, TensileGuideGrooveOffset + 12, value.GuideGroove.HalfWidth);
            F32(row, TensileGuideGrooveOffset + 16, value.GuideGroove.Height);
            F32(row, TensileFrictionArmAOffset, value.FrictionArmA);
            F32(row, TensileFrictionArmBOffset, value.FrictionArmB);
        }
        foreach (var route in scene.TensileSpans.ToArray().Select((span, slot) => (Span: span, Slot: slot)).GroupBy(row => row.Span.Route))
            LayRoute(data, scene, [.. route.OrderBy(row => row.Span.Order)]);
    }

    /// <summary>Lays a route over its guides as the parts stand at the start. A guide's mark is the attachment that its spans meet at.</summary>
    private static void LayRoute(Span<byte> data, IPhysicsSceneDeclaration scene, (TensileSpanDeclaration Span, int Slot)[] route)
    {
        var guides = new RouteGuide[route.Length - 1];
        var marks = new Vector3[guides.Length];
        for (var i = 0; i < guides.Length; i++)
        {
            var span = route[i].Span;
            guides[i] = new(StartPoint(data, scene, span.BodyB, span.GuideOffset), span.GuideRadius,
                span.GuideGroove.Turned(PresentationFrame(data.Slice(scene.Layout.GetBodyOffset(span.BodyB), BodyBytes)).Rotation));
            marks[i] = StartPoint(data, scene, span.BodyB, span.LocalB) - guides[i].Centre;
        }
        var states = new RouteGuideState[guides.Length];
        RopeGeometry.Start(StartPoint(data, scene, route[0].Span.BodyA, route[0].Span.LocalA),
            StartPoint(data, scene, route[^1].Span.BodyB, route[^1].Span.LocalB), guides, marks,
            RopeEnds.Of(scene, route[0].Span, route[^1].Span), states);
        for (var i = 0; i < states.Length; i++) WriteTensileGuideState(data, scene.World.TensileSpanOffset(route[i].Slot), states[i]);
    }

    private static Vector3 StartPoint(ReadOnlySpan<byte> data, IPhysicsSceneDeclaration scene, GpuBodyId body, Vector3 local)
    {
        var frame = PresentationFrame(data.Slice(scene.Layout.GetBodyOffset(body), BodyBytes));
        return frame.Position + Vector3.Transform(local, frame.Rotation);
    }

    /// <summary>Writes how a rope lies on the guide of the span record at <paramref name="offset"/>.</summary>
    public static void WriteTensileGuideState(Span<byte> data, int offset, RouteGuideState state)
    {
        F32Vector(data, offset + TensileGuideNormalOffset, state.Normal.X, state.Normal.Y, state.Normal.Z);
        U32(data, offset + TensileGuideWayOffset, (uint)state.Way);
        U32(data, offset + TensileGuideTurnOffset, (uint)state.Turn);
        U32(data, offset + TensileGuideTouchOffset, (uint)state.Touch);
    }

    /// <summary>How a rope lies on the guide of the span record at <paramref name="offset"/>, which must have one.</summary>
    public static RouteGuideState ReadTensileGuideState(ReadOnlySpan<byte> data, int offset)
    {
        var row = data.Slice(offset, TensileSpanBytes);
        var state = new RouteGuideState(new(RF(row, TensileGuideNormalOffset), RF(row, TensileGuideNormalOffset + 4), RF(row, TensileGuideNormalOffset + 8)),
            (RopeWay)R32(row, TensileGuideWayOffset), (RopeTurn)R32(row, TensileGuideTurnOffset),
            (RopeTouch)R32(row, TensileGuideTouchOffset));
        // The normal is a direction: 1e-3 separates f32 rounding from a lane that holds anything else.
        if (!(MathF.Abs(state.Normal.Length() - 1f) < 1e-3f) || !ClosedSet.IsDefined(state.Way) || !ClosedSet.IsDefined(state.Turn) ||
            !ClosedSet.IsDefined(state.Touch))
            throw new ArgumentException("Invalid tensile guide state.");
        return state;
    }

    public static TensileSpanDeclaration ReadTensileSpan(ReadOnlySpan<byte> data, PhysicsWorldLayout layout, int index)
    {
        Header(data, layout);
        var row = data.Slice(layout.TensileSpanOffset(index), TensileSpanBytes);
        var a = R32(row, TensileBodyAOffset); var b = R32(row, TensileBodyBOffset);
        var integrity = (RopeIntegrity)R32(row, TensileIntegrityOffset);
        var impulse = RF(row, TensileImpulseOffset);
        var travel = RF(row, TensileTravelOffset);
        var cut = R64(row, TensileCutSpanOffset);
        var guideRadius = RF(row, TensileGuideRadiusOffset);
        var guideOffset = new Vector3(RF(row, TensileGuideOffsetOffset), RF(row, TensileGuideOffsetOffset + 4), RF(row, TensileGuideOffsetOffset + 8));
        var guideGroove = new GuideGroove(new(RF(row, TensileGuideGrooveOffset), RF(row, TensileGuideGrooveOffset + 4), RF(row, TensileGuideGrooveOffset + 8)),
            RF(row, TensileGuideGrooveOffset + 12), RF(row, TensileGuideGrooveOffset + 16));
        if (a >= layout.Bodies || b >= layout.Bodies || R32(row, TensileCompleteOffset) > 1 ||
            !ClosedSet.IsDefined(integrity) || (integrity == RopeIntegrity.Intact) != (cut == 0) ||
            !float.IsFinite(impulse) || impulse < 0f || (integrity == RopeIntegrity.Cut && impulse != 0f) ||
            !float.IsFinite(travel) || (!(guideRadius > 0f) && !AllZero(row[TensileGuideNormalOffset..])) ||
            !float.IsFinite(guideRadius) || guideRadius < 0f ||
            !float.IsFinite(guideOffset.X) || !float.IsFinite(guideOffset.Y) || !float.IsFinite(guideOffset.Z))
            throw new ArgumentException("Invalid tensile span.");
        if (guideRadius > 0f) _ = ReadTensileGuideState(row, 0);
        var value = new TensileSpanDeclaration(new(R64(row, 0)), new(R64(row, TensileRouteOffset)),
            R32(row, TensileOrderOffset), new(R64(data, layout.BodyOffset((int)a))),
            new(RF(row, TensileLocalAOffset), RF(row, TensileLocalAOffset + 4), RF(row, TensileLocalAOffset + 8)),
            new(R64(data, layout.BodyOffset((int)b))),
            new(RF(row, TensileLocalBOffset), RF(row, TensileLocalBOffset + 4), RF(row, TensileLocalBOffset + 8)),
            RF(row, TensileMaximumOffset), R32(row, TensileCompleteOffset) == 1,
            RF(row, TensileFrictionArmAOffset), RF(row, TensileFrictionArmBOffset),
            guideRadius, guideOffset, new(R64(row, TensileGuideIdentityOffset)), guideGroove);
        value.Validate();
        return value;
    }

    private static void ValidateTensileCandidate(ReadOnlySpan<byte> candidate, ReadOnlySpan<byte> source)
    {
        var layout = Layout(source);
        for (var i = 0; i < layout.TensileSpans; i++)
        {
            _ = ReadTensileSpan(candidate, layout, i);
            var offset = layout.TensileSpanOffset(i);
            if (!candidate.Slice(offset, TensileIntegrityOffset).SequenceEqual(source.Slice(offset, TensileIntegrityOffset)))
                throw new ArgumentException("Tensile declaration changed.");
            if (R32(source, offset + TensileIntegrityOffset) == (uint)RopeIntegrity.Cut &&
                (!candidate.Slice(offset + TensileIntegrityOffset, 12).SequenceEqual(source.Slice(offset + TensileIntegrityOffset, 12))))
                throw new ArgumentException("A committed cut cannot heal.");
            const int declared = TensileGuideNormalOffset - TensileGuideRadiusOffset;
            if (!candidate.Slice(offset + TensileGuideRadiusOffset, declared).SequenceEqual(source.Slice(offset + TensileGuideRadiusOffset, declared)))
                throw new ArgumentException("Tensile declaration changed.");
        }
    }
}
