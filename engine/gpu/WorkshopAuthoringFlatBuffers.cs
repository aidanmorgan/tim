using CuriousContraptions.Bundle;
using CuriousContraptions.Abstractions;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Google.FlatBuffers;
using CuriousContraptions.Wire;

namespace CuriousContraptions.Gpu;

/// <summary>Main-owned authored content and save records.</summary>
public static class WorkshopAuthoringFlatBuffers
{
    /// <summary>Content uses the same current record constructor as wire input, after strict content/package admission.</summary>
    internal static IWorkshopInstance MapAuthoredInstance(AuthoredInstanceTemplate template, GpuBodyId id)
    {
        var builder = new FlatBufferBuilder(512);
        var part = builder.CreateString(template.Part.Value);
        var parameterOffsets = template.Parameters.Select(pair =>
            ParameterRecord.CreateParameterRecord(builder, builder.CreateString(pair.Key.Value), pair.Value)).ToArray();
        var parameters = InstanceRecord.CreateParametersVector(builder, parameterOffsets);
        InstanceRecord.StartInstanceRecord(builder);
        InstanceRecord.AddId(builder, id.Value);
        InstanceRecord.AddPartId(builder, part);
        InstanceRecord.AddLocked(builder, template.Locked);
        InstanceRecord.AddCell(builder, Vec3i.CreateVec3i(builder, template.Cell.X, template.Cell.Y, template.Cell.Z));
        InstanceRecord.AddLocal(builder, Vec3f.CreateVec3f(builder, template.Local.X, template.Local.Y, template.Local.Z));
        InstanceRecord.AddRotation(builder, Quat4f.CreateQuat4f(builder, template.Rotation.X, template.Rotation.Y, template.Rotation.Z, template.Rotation.W));
        InstanceRecord.AddParameters(builder, parameters);
        builder.Finish(InstanceRecord.EndInstanceRecord(builder).Value);
        return MapInstance(InstanceRecord.GetRootAsInstanceRecord(new ByteBuffer(builder.SizedByteArray())));
    }

    /// <summary>Encode the current authored construction for main-owned persistence and authored-record fixtures.</summary>
    private static Offset<PuzzleRecord>? EncodePuzzleRecord(FlatBufferBuilder builder, WorkshopPuzzle puzzle)
    {
        Offset<PuzzleRecord>? puzzleOffset = null;
        if (puzzle.Id.IsAuthored)
        {
            var puzzleIdOffset = builder.CreateString(puzzle.Id.Value);
            var inventoryRows = puzzle.Inventory.Select(row =>
                InventoryRecord.CreateInventoryRecord(builder, builder.CreateString(row.Part.Value), row.Count)).ToArray();
            var inventoryVector = PuzzleRecord.CreateInventoryVector(builder, inventoryRows);
            var assistVec = EncodeAssistance(builder, puzzle);

            var goalBody = puzzle.Goal.Body.Value;
            var sourceNode = puzzle.Goal.SourceNode != default ? builder.CreateString(puzzle.Goal.SourceNode.Value) : default;
            var targetNode = puzzle.Goal.TargetNode != default ? builder.CreateString(puzzle.Goal.TargetNode.Value) : default;
            var goalTarget = puzzle.Goal.Target.Value;

            PuzzleRecord.StartPuzzleRecord(builder);
            PuzzleRecord.AddId(builder, puzzleIdOffset);
            PuzzleRecord.AddPlacement(builder, (uint)puzzle.Placement);
            PuzzleRecord.AddPrecision(builder, puzzle.Precision.Value);
            PuzzleRecord.AddInventory(builder, inventoryVector);
            PuzzleRecord.AddGoalKind(builder, (uint)puzzle.Goal.Kind);
            if (puzzle.Goal.Integrity is { } integrity)
                PuzzleRecord.AddGoalIntegrity(builder, IntegrityGoalRecord.CreateIntegrityGoalRecord(builder,
                    integrity.Owner.Value, integrity.Observation.Value));
            PuzzleRecord.AddGoalBody(builder, goalBody);
            PuzzleRecord.AddGoalSourceNode(builder, sourceNode);
            PuzzleRecord.AddGoalTargetNode(builder, targetNode);
            PuzzleRecord.AddGoalTarget(builder, goalTarget);
            PuzzleRecord.AddGoalDelay(builder, puzzle.Goal.MinimumDuration.Value);
            PuzzleRecord.AddAssistance(builder, assistVec);
            PuzzleRecord.AddInteractionTarget(builder, puzzle.InteractionTarget.Value);
            puzzleOffset = PuzzleRecord.EndPuzzleRecord(builder);
        }

        return puzzleOffset;
    }

    public static Offset<ConstructionRecord> EncodeConstructionRecord(ISupplyQueries supply, IBundleServices bundle, FlatBufferBuilder builder, WorkshopConstruction construction)
    {
        ArgumentNullException.ThrowIfNull(builder);
        construction.Validate(supply, bundle);

        var puzzleOffset = EncodePuzzleRecord(builder, construction.Puzzle);

        var instanceOffsets = new Offset<InstanceRecord>[construction.Instances.Count];
        for (var i = 0; i < construction.Instances.Count; i++)
        {
            var instance = construction.Instances[i];
            var partIdOffset = builder.CreateString(instance.PartId.Value);
            VectorOffset? parameterVector = null;
            if (instance is WorkshopGenericInstance generic)
            {
                var parameters = generic.Parameters.Select(pair =>
                    ParameterRecord.CreateParameterRecord(builder, builder.CreateString(pair.Key.Value), pair.Value)).ToArray();
                parameterVector = InstanceRecord.CreateParametersVector(builder, parameters);
            }

            InstanceRecord.StartInstanceRecord(builder);
            if (parameterVector.HasValue) InstanceRecord.AddParameters(builder, parameterVector.Value);
            InstanceRecord.AddId(builder, instance.Id.Value);
            InstanceRecord.AddPartId(builder, partIdOffset);
            InstanceRecord.AddLocked(builder, instance.Locked);
            InstanceRecord.AddCell(builder, Vec3i.CreateVec3i(builder, instance.Cell.X, instance.Cell.Y, instance.Cell.Z));
            InstanceRecord.AddLocal(builder, Vec3f.CreateVec3f(builder, instance.Local.X, instance.Local.Y, instance.Local.Z));
            InstanceRecord.AddRotation(builder, Quat4f.CreateQuat4f(builder, instance.Rotation.X, instance.Rotation.Y, instance.Rotation.Z, instance.Rotation.W));


            instanceOffsets[i] = InstanceRecord.EndInstanceRecord(builder);
        }
        var instancesVector = ConstructionRecord.CreateInstancesVector(builder, instanceOffsets);

        VectorOffset? connectionsVector = null;
        if (construction.Connections.Count > 0)
        {
            ConstructionRecord.StartConnectionsVector(builder, construction.Connections.Count);
            for (var i = construction.Connections.Count - 1; i >= 0; i--)
            {
                var link = construction.Connections[i];
                var sourceInstance = construction.Instances.FirstOrDefault(inst => inst.Id == link.Source);
                var targetInstance = construction.Instances.FirstOrDefault(inst => inst.Id == link.Target);
                if (sourceInstance is null || targetInstance is null)
                    throw new WireFaultException(WireFaultReason.OutOfRange, "Connection endpoint names an unowned instance.");
                var sourcePorts = DeclaredPorts.Current.Of(sourceInstance.PartId);
                var targetPorts = DeclaredPorts.Current.Of(targetInstance.PartId);
                var fromIndex = -1;
                for (var p = 0; p < sourcePorts.Length; p++)
                {
                    if (sourcePorts[p].Id == link.Output) { fromIndex = p; break; }
                }
                var toIndex = -1;
                for (var p = 0; p < targetPorts.Length; p++)
                {
                    if (targetPorts[p].Id == link.Input) { toIndex = p; break; }
                }
                if (fromIndex < 0 || toIndex < 0)
                    throw new WireFaultException(WireFaultReason.OutOfRange, "Connection endpoint names an undeclared port index.");
                var fromSocket = (uint)fromIndex;
                var toSocket = (uint)toIndex;
                ConnectionRecord.CreateConnectionRecord(builder, link.Source.Value, link.Target.Value, (uint)link.Domain, fromSocket, toSocket, link.RopeLength.HasValue, link.RopeLength.GetValueOrDefault());
            }
            connectionsVector = builder.EndVector();
        }

        ConstructionRecord.StartConstructionRecord(builder);
        ConstructionRecord.AddRevision(builder, construction.Revision.Value);
        ConstructionRecord.AddAtmosphere(builder, (uint)construction.Atmosphere);
        ConstructionRecord.AddRunLength(builder, construction.Settings.RunLength.Seconds);
        ConstructionRecord.AddSettings(builder, CadenceSettingsRecord.CreateCadenceSettingsRecord(builder,
            (uint)construction.Settings.Simulation, (uint)construction.Settings.Physical, (uint)construction.Settings.Animation,
            (uint)construction.Settings.Presentation, construction.Settings.PresentationRate.Numerator, construction.Settings.PresentationRate.Denominator));
        if (puzzleOffset.HasValue) ConstructionRecord.AddPuzzle(builder, puzzleOffset.Value);
        ConstructionRecord.AddInstances(builder, instancesVector);
        if (connectionsVector.HasValue) ConstructionRecord.AddConnections(builder, connectionsVector.Value);
        return ConstructionRecord.EndConstructionRecord(builder);
    }

    /// <summary>Decodes and validates a construction record (the Construct command's): the domain rules reject an inadmissible one.</summary>
    public static WorkshopConstruction DecodeConstructionRecord(ISupplyQueries supply, IBundleServices bundle, ConstructionRecord cr)
    {
        var construction = MapConstructionRecord(cr);
        construction.Validate(supply, bundle);
        return construction;
    }

    /// <summary>A puzzle record's assistance: the primary, target and placement profiles, three f32 knots each (Story 9A.44).</summary>
    internal const int KnotsPerProfile = 3;
    internal const int AssistanceKnotCount = 3 * KnotsPerProfile;

    private static VectorOffset EncodeAssistance(FlatBufferBuilder builder, WorkshopPuzzle puzzle)
    {
        AssistanceKnot[] knots =
        [
            puzzle.PrimaryAssistance.Forgiving, puzzle.PrimaryAssistance.Balanced, puzzle.PrimaryAssistance.Precise,
            puzzle.TargetAssistance.Forgiving, puzzle.TargetAssistance.Balanced, puzzle.TargetAssistance.Precise,
            puzzle.PlacementAssistance.Forgiving, puzzle.PlacementAssistance.Balanced, puzzle.PlacementAssistance.Precise,
        ];
        PuzzleRecord.StartAssistanceVector(builder, knots.Length);
        for (var i = knots.Length - 1; i >= 0; i--)
        {
            var k = knots[i];
            AssistanceKnotRecord.CreateAssistanceKnotRecord(builder, k.Precision, k.PositionWindow.Value, k.RotationWindowDegrees,
                k.MaximumPositionCorrection.Value, k.MaximumRotationCorrectionDegrees, k.Blend.Value, k.CaptureMargin.Value,
                k.CaptureSpeed.Value, k.CaptureDwell.Value, k.GuideAcceleration.Value, k.TriggerThreshold);
        }
        return builder.EndVector();
    }

    internal static WorkshopGoal MapGoal(PuzzleRecord record) =>
        new((WorkshopGoalKind)record.GoalKind, new(record.GoalBody), new(record.GoalTarget),
            record.GoalSourceNode is { } sourceNode ? new(sourceNode) : default,
            record.GoalTargetNode is { } targetNode ? new(targetNode) : default, new(record.GoalDelay),
            record.GoalIntegrity is { } integrity ? new IntegrityGoalSelector(new(integrity.Owner), new(integrity.Observation)) : null);

    private static AssistanceProfile Profile(PuzzleRecord record, int first) =>
        new(Knot(record, first), Knot(record, first + 1), Knot(record, first + 2));

    private static AssistanceKnot Knot(PuzzleRecord record, int index)
    {
        var k = record.Assistance(index)!.Value;
        return new(k.Precision, new(k.PositionWindow), k.RotationWindowDegrees, new(k.MaximumPositionCorrection),
            k.MaximumRotationCorrectionDegrees, new(k.Blend), new(k.CaptureMargin), new(k.CaptureSpeed), new(k.CaptureDwell),
            new(k.GuideAcceleration), k.TriggerThreshold);
    }

    /// <summary>The record's values as a construction, without validating them (a save's pre-validation has already admitted them;
    /// a command's are validated by <see cref="DecodeConstructionRecord"/>). An absent required record or field is a
    /// <see cref="WireFaultException"/>; nothing is defaulted.</summary>
    internal static WorkshopConstruction MapConstructionRecord(ConstructionRecord cr)
    {
        var atmosphere = cr.Atmosphere is { } pressure ? (AtmospherePreset)pressure :
            throw new WireFaultException(WireFaultReason.MissingField, "A construction requires its atmosphere selection.");
        if (!ClosedSet.IsDefined(atmosphere)) throw new WireFaultException(WireFaultReason.OutOfRange, "Unknown atmosphere selection.");
        var s = cr.Settings ?? throw new WireFaultException(WireFaultReason.MissingField, "A construction record requires its cadence settings.");
        var runLength = cr.RunLength ?? throw new WireFaultException(WireFaultReason.MissingField, "A construction record requires its Run length.");
        var settings = new WorkshopCadenceSettings((SimulationCadence)s.Simulation, (PhysicalStepProfile)s.Physical,
            (AnimationCadence)s.Animation, (PresentationCadence)s.Presentation,
            new PulseRate(s.PresentationRateNumerator, s.PresentationRateDenominator), new RunLength(runLength));

        WorkshopPuzzle puzzle = default;
        if (cr.Puzzle is { } p)
        {
            var goal = MapGoal(p);
            if (p.AssistanceLength != AssistanceKnotCount)
                throw new WireFaultException(WireFaultReason.MissingField, "An authored puzzle requires its nine assistance knots.");
            AssistanceProfile[] profiles = [Profile(p, 0), Profile(p, KnotsPerProfile), Profile(p, 2 * KnotsPerProfile)];
            // The authored knot rule (finite, non-negative, knots at 0, 0.45 and 1): a saved record is pre-validated against it.
            if (profiles.Any(profile => !profile.HasAuthoredShape()))
                throw new WireFaultException(WireFaultReason.OutOfRange,
                    "An authored puzzle's assistance knots must be finite, non-negative, with capture margin at least 1/64 m and capture speed at least 1.125 m/s, and at precisions 0, 0.45 and 1.");
            var puzzleId = new PuzzleId(p.Id ?? throw new WireFaultException(WireFaultReason.MissingField, "Missing puzzle identity."));
            GpuBodyId interactionTarget = new(p.InteractionTarget);
            var inventory = new PuzzleInventory(Enumerable.Range(0, p.InventoryLength).Select(index => p.Inventory(index)!.Value)
                .Select(row => new PuzzleInventoryRow(new PartId(row.Part), row.Count)));
            puzzle = new WorkshopPuzzle(puzzleId, (WorkshopPlacementMode)p.Placement, new(p.Precision),
                inventory, goal,
                profiles[0], profiles[1], profiles[2],
                InteractionTarget: interactionTarget);
        }

        // No instance or connection limit (Story 9R.5b): the record's own vectors are the population.
        var instances = new IWorkshopInstance[cr.InstancesLength];
        for (var i = 0; i < instances.Length; i++) instances[i] = MapInstance(cr.Instances(i)!.Value);

        var instanceMap = new Dictionary<GpuBodyId, IWorkshopInstance>(instances.Length);
        foreach (var inst in instances)
        {
            if (!instanceMap.TryAdd(inst.Id, inst))
                throw new ArgumentException("Duplicate instance identity in construction.");
        }
        var links = new WorkshopConnection[cr.ConnectionsLength];
        for (var i = 0; i < links.Length; i++)
        {
            var conn = cr.Connections(i)!.Value;
            if (!conn.HasRopeLength && conn.RopeLength != 0f)
                throw new WireFaultException(WireFaultReason.OutOfRange, "Unowned rope length.");
            var sourceId = new GpuBodyId(conn.Source);
            var targetId = new GpuBodyId(conn.Target);
            if (!instanceMap.TryGetValue(sourceId, out var sourceInst) || !instanceMap.TryGetValue(targetId, out var targetInst))
                throw new WireFaultException(WireFaultReason.OutOfRange, "Connection names unknown instance.");
            var sourcePorts = DeclaredPorts.Current.Of(sourceInst.PartId);
            var targetPorts = DeclaredPorts.Current.Of(targetInst.PartId);
            if (conn.FromSocket >= (uint)sourcePorts.Length || conn.ToSocket >= (uint)targetPorts.Length)
                throw new WireFaultException(WireFaultReason.OutOfRange, "Connection port index out of range.");
            var outputPort = sourcePorts[(int)conn.FromSocket].Id;
            var inputPort = targetPorts[(int)conn.ToSocket].Id;
            links[i] = new(sourceId, outputPort, targetId, inputPort, (WorkshopConnectionDomain)conn.Domain,
                conn.HasRopeLength ? conn.RopeLength : null);
        }

        return new WorkshopConstruction(new(cr.Revision), settings, new(instances), puzzle, new(links), atmosphere);
    }

    internal static T Required<T>(T? value, string field) where T : struct =>
        value ?? throw new WireFaultException(WireFaultReason.MissingField, $"An instance record requires its {field}.");

    internal static IWorkshopInstance MapInstance(InstanceRecord inst)
    {
        if (string.IsNullOrEmpty(inst.PartId)) throw new WireFaultException(WireFaultReason.MissingField, "An instance record requires its element.");
        var c = inst.Cell ?? throw new WireFaultException(WireFaultReason.MissingField, "An instance record requires its cell.");
        var l = Required(inst.Local, "local position");
        var r = inst.Rotation ?? throw new WireFaultException(WireFaultReason.MissingField, "An instance record requires its rotation.");
        var id = new GpuBodyId(inst.Id);
        var partId = new PartId(inst.PartId);
        var locked = inst.Locked;
        var cell = new CellOrigin(c.X, c.Y, c.Z);
        var local = new LocalPosition(l.X, l.Y, l.Z);
        var rotation = new CanonicalRotation(r.X, r.Y, r.Z, r.W);

        if (!DeclaredPhysics.Contains(partId))
            throw new WireFaultException(WireFaultReason.UnknownElement, $"Instance {inst.Id} names unknown element '{partId}'.");
        return new WorkshopGenericInstance(partId, id, cell, local, rotation, locked)
            { Parameters = DecodeParameters(inst, partId) };
    }

    internal static InstanceParameterCollection DecodeParameters(InstanceRecord record, PartId part)
    {
        try
        {
            var values = new List<KeyValuePair<ParameterId, float>>(4);
            for (var i = 0; i < record.ParametersLength; i++)
            {
                var parameter = record.Parameters(i) ?? throw new WireFaultException(WireFaultReason.MissingField, "Missing parameter.");
                values.Add(new(new(parameter.Key), parameter.Value));
            }
            var result = new InstanceParameterCollection(values);
            result.Validate(part);
            return result;
        }
        catch (ArgumentException error)
        { throw new WireFaultException(WireFaultReason.OutOfRange, "Invalid declared parameters.", error); }
    }

}
