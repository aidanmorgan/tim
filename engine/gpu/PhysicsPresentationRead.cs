using CuriousContraptions.Abstractions;
using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

public static class ActuatorObservations
{
    /// <summary>The game-grade envelope's at-rest linear speed, 0.01 m/s (its sleep threshold): slower axial motion is at rest.</summary>
    public const float RestSpeed = .01f;

    /// <summary>Something is in the way (CAT-051 Q3, coordinator decision 2, 22 Oct 2026): the moving body is in solver contact with
    /// another body, held at rest short of both stops. A slider resting in its interior with nothing touching it (an inverted or
    /// tilted mount at its spring-gravity equilibrium) is not blocked. A single state for both directions (Q4).</summary>
    public static bool IsBlocked(this ActuatorDriveRead drive) => drive.MovingContact &&
        drive.Coordinate > drive.Lower + PhysicalTolerance.ActuatorStopSlopMetres &&
        drive.Coordinate < drive.Upper - PhysicalTolerance.ActuatorStopSlopMetres && MathF.Abs(drive.Speed) < RestSpeed;
}

public static partial class PhysicsGpuAbi
{
    /// <summary>Projection of validated output plus the very inputs supplied to this tick; no supply reconstruction.</summary>
    private static ActuatorDriveRead[] ReadActuatorPresentation(ReadOnlySpan<byte> bytes, PhysicsTickInputs inputs, bool admission, PhysicsWorldLayout layout)
    {
        // One row per drive slot: every prismatic slot, then every revolute slot. A slot's supply is the very input of this tick.
        var actuators = new ActuatorDriveRead[layout.Prismatics + layout.Revolutes];
        Span<PrismaticRow> rows = stackalloc PrismaticRow[PrismaticRows.Count];
        for (var i = 0; i < layout.Prismatics; i++)
        {
            var joint = ReadPrismatic(bytes, layout, i);
            var record = bytes.Slice(layout.PrismaticOffset(i), PrismaticBytes);
            var a = bytes.Slice(layout.BodyOffset((int)R32(record, PrismaticBodyAOffset)), BodyBytes);
            var b = bytes.Slice(layout.BodyOffset((int)R32(record, PrismaticBodyBOffset)), BodyBytes);
            PrismaticRows.Prepare(PresentationFrame(a), PresentationFrame(b), joint.FrameA, joint.FrameB,
                joint.Lower, joint.Upper, rows);
            var axial = rows[(int)PrismaticRowKind.Spring];
            var speed = Vector3.Dot(axial.LinearA, PresentationVector(a, BodyVelocityOffset)) +
                Vector3.Dot(axial.LinearB, PresentationVector(b, BodyVelocityOffset)) +
                Vector3.Dot(axial.AngularA, PresentationVector(a, BodyAngularVelocityOffset)) +
                Vector3.Dot(axial.AngularB, PresentationVector(b, BodyAngularVelocityOffset));
            actuators[i] = new(SupplyConsumer.Prismatic(joint.Id), joint.BodyA, !admission && inputs.Supplied(i),
                ReadPrismaticMovingContact(bytes, layout, i), axial.Error, speed, joint.Lower, joint.Upper,
                ReadPrismaticDrive(bytes, layout, i).HasValue ? ReadPrismaticMotor(bytes, layout, i) : null);
        }
        Span<RevoluteRow> hinge = stackalloc RevoluteRow[RevoluteRows.Count];
        for (var i = 0; i < layout.Revolutes; i++)
        {
            var slot = layout.Prismatics + i;
            var joint = ReadRevolute(bytes, layout, i);
            var record = bytes.Slice(layout.RevoluteOffset(i), RevoluteBytes);
            var a = bytes.Slice(layout.BodyOffset((int)R32(record, RevoluteBodyAOffset)), BodyBytes);
            var b = bytes.Slice(layout.BodyOffset((int)R32(record, RevoluteBodyBOffset)), BodyBytes);
            RevoluteRows.Prepare(PresentationFrame(a), PresentationFrame(b), joint.FrameA, joint.FrameB, joint.Lower, joint.Upper, hinge);
            var axial = hinge[(int)RevoluteRowKind.Axial];
            var spin = Vector3.Dot(axial.AngularA, PresentationVector(a, BodyAngularVelocityOffset)) +
                Vector3.Dot(axial.AngularB, PresentationVector(b, BodyAngularVelocityOffset));
            actuators[slot] = new(SupplyConsumer.Revolute(joint.Id), joint.BodyA, !admission && inputs.Supplied(slot), false,
                ReadRevoluteState(bytes, layout, i).Travel, spin, joint.Lower, joint.Upper);
        }
        return actuators;
    }

    public static PhysicsPresentationRead ReadPresentation(ReadOnlySpan<byte> bytes, PhysicsTickInputs inputs, bool admission)
    {
        var layout = Layout(bytes);
        var actuators = ReadActuatorPresentation(bytes, inputs, admission, layout);
        var loads = new ContactLoadSensorRead[layout.ContactLoads];
        for (var i = 0; i < loads.Length; i++) loads[i] = ReadContactLoadSensor(bytes, layout, i);
        var ropes = new RopeSpanRead[layout.TensileSpans];
        var guideMap = new Dictionary<RopeGuideId, (float Travel, float Angle)>();
        if (inputs.Guides is { Length: > 0 })
        {
            foreach (var g in inputs.Guides)
                guideMap.TryAdd(g.Id, (0f, 0f));
        }

        var rawSpans = new (TensileSpanDeclaration Span, Vector3 From, Vector3 To, float Length, RopeIntegrity Integrity, float Impulse, float Travel, RopeSpanId CutSpan, Vector3 FrameBPos, Quaternion FrameBRot)[layout.TensileSpans];
        for (var i = 0; i < layout.TensileSpans; i++)
        {
            var span = ReadTensileSpan(bytes, layout, i);
            var record = bytes.Slice(layout.TensileSpanOffset(i), TensileSpanBytes);
            var a = PresentationFrame(bytes.Slice(layout.BodyOffset((int)R32(record, TensileBodyAOffset)), BodyBytes));
            var b = PresentationFrame(bytes.Slice(layout.BodyOffset((int)R32(record, TensileBodyBOffset)), BodyBytes));
            var from = a.Position + Vector3.Transform(span.LocalA, a.Rotation);
            var to = b.Position + Vector3.Transform(span.LocalB, b.Rotation);
            var length = Vector3.Distance(from, to);
            var integrity = (RopeIntegrity)R32(record, TensileIntegrityOffset);
            var impulse = RF(record, TensileImpulseOffset);
            var travel = RF(record, TensileTravelOffset);
            var cutSpan = new RopeSpanId(R64(record, TensileCutSpanOffset));
            rawSpans[i] = (span, from, to, length, integrity, impulse, travel, cutSpan, b.Position, b.Rotation);
        }

        var routeGroups = rawSpans.Select((raw, index) => (raw, index))
            .GroupBy(x => x.raw.Span.Route);

        var geometry = new RopeRouteWorkspace();
        foreach (var group in routeGroups)
        {
            var ordered = group.OrderBy(x => x.raw.Span.Order).ToArray();
            var travel = ordered.Length > 0 ? ordered[0].raw.Travel : 0f;
            var impulse = ordered.Length > 0 ? ordered[0].raw.Impulse : 0f;

            var routeGuides = new RouteGuide[ordered.Length - 1];
            var states = new RouteGuideState[routeGuides.Length];
            for (var i = 0; i < ordered.Length - 1; i++)
            {
                var radius = ordered[i].raw.Span.GuideRadius;
                var offset = ordered[i].raw.Span.GuideOffset;
                if (ordered[i].raw.Span.BodyB == ordered[i + 1].raw.Span.BodyA)
                {
                    var angle = radius > 0f
                        ? ((travel / radius) % MathF.Tau + MathF.Tau) % MathF.Tau
                        : 0f;
                    guideMap[ordered[i].raw.Span.Guide] = (travel, angle);
                }
                routeGuides[i] = new(ordered[i].raw.FrameBPos + Vector3.Transform(offset, ordered[i].raw.FrameBRot), radius,
                    ordered[i].raw.Span.GuideGroove.Turned(ordered[i].raw.FrameBRot));
                states[i] = ReadTensileGuideState(bytes, layout.TensileSpanOffset(ordered[i].index));
            }

            var terminalA = ordered[0].raw.From;
            var terminalB = ordered[^1].raw.To;
            var evaluated = RopeGeometry.EvaluateRoute(terminalA, terminalB, routeGuides, states, geometry);
            var totalLength = evaluated.TotalLength;
            var totalMax = ordered.Sum(x => x.raw.Span.MaximumLength);
            var isCutOrIncomplete = ordered.Any(x => x.raw.Integrity == RopeIntegrity.Cut || !x.raw.Span.Complete);
            var routeState = isCutOrIncomplete
                ? RopeState.Open
                : (totalLength >= totalMax - 1e-3f || impulse > 0f ? RopeState.Taut : RopeState.Slack);

            var lays = new RopeLay[ordered.Length];
            if (!isCutOrIncomplete)
                RopeGeometry.LaySpans(terminalA, terminalB, routeGuides, evaluated, geometry, totalMax, routeState, lays);
            for (var i = 0; i < ordered.Length; i++)
            {
                var r = ordered[i].raw;
                // A cut or unfinished rope holds nothing and has no path: each span is shown between its two sockets.
                ropes[ordered[i].index] = new(r.Span.Id, r.Span.Route, r.Span.Order, r.Span.BodyA, r.Span.BodyB, r.From, r.To,
                    r.Span.MaximumLength, r.Length, r.Integrity, routeState, r.CutSpan, isCutOrIncomplete ? RopeLay.Straight(r.From, r.To) : lays[i]);
            }
        }

        // A sorted array, not a LINQ ordering and projection: a projection after OrderBy dispatches a generic virtual method, whose
        // runtime cache a full collection discards (ENGINE-SUPPLY-DEMAND run log E12).
        var guides = new RopeGuideRead[guideMap.Count];
        var nextGuide = 0;
        foreach (var (id, guide) in guideMap) guides[nextGuide++] = new(id, guide.Travel, guide.Angle);
        Array.Sort(guides, (a, b) => a.Guide.Value.CompareTo(b.Guide.Value));
        var surfaces = new CompliantSurfaceRead[layout.CompliantSurfaces];
        for (var i = 0; i < surfaces.Length; i++) surfaces[i] = ReadCompliantSurfaceDeflection(bytes, layout, i);
        Array.Sort(surfaces, (a, b) => a.Frame.Value.CompareTo(b.Frame.Value));
        return new(actuators, loads, inputs.Logic, ropes, guides, surfaces, ReadMechanicalTransmissionReads(bytes), ReadRetentions(bytes));
    }
    private static Vector3 PresentationVector(ReadOnlySpan<byte> body, int offset) =>
        new(RF(body, offset), RF(body, offset + 4), RF(body, offset + 8));
    private static ConstraintBodyFrame PresentationFrame(ReadOnlySpan<byte> body)
    {
        var value = ReadRotation(body, BodyRotationOffset);
        var rotation = new Quaternion(value.X, value.Y, value.Z, value.W);
        var position = PresentationPosition(body);
        var centre = ReadCentreOfMass(body);
        return new(position, rotation, position + Vector3.Transform(new((float)centre.X, (float)centre.Y, (float)centre.Z), rotation));
    }
    private static Vector3 PresentationPosition(ReadOnlySpan<byte> body)
    {
        var cell = ReadCell(body, BodyCellOffset); var local = ReadLocal(body, BodyLocalOffset);
        return new((cell.X + local.X) / 16f, (cell.Y + local.Y) / 16f, (cell.Z + local.Z) / 16f);
    }
}

