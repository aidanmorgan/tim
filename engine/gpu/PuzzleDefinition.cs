using CuriousContraptions.Bundle;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>From where the camera looks at the bench, in radians: turned to the right of the front, and up from level.</summary>
public readonly record struct CameraAngle(float Azimuth, float Elevation)
{
    /// <summary>How low and how high the player can turn the camera; a lesson opens within the same limits.</summary>
    public const float Lowest = .2f, Highest = 1.2f;

    /// <summary>The angled view of the Free workshop and of each lesson that names no other.</summary>
    public static CameraAngle Usual { get; } = new(.6f, .48f);
}

/// <summary>What a player reads of a lesson: its title, what to do, and how to go about it.</summary>
public sealed record PuzzlePresentation(int Order, string Title, string Task, string Hint, CameraAngle View);

internal sealed record AuthoredPlacement(AuthoredSlot Slot, AuthoredInstanceTemplate Instance);
internal readonly record struct AuthoredConnection(AuthoredSlot Source, PortId Output,
    AuthoredSlot Target, PortId Input, WorkshopConnectionDomain Domain);
internal sealed record AuthoredInventory(PartId Part, int Count, AssistanceProfile Assistance,
    bool GoalTarget, AuthoredInstanceTemplate? Configuration)
{
    internal IWorkshopInstance Configure(IBundleServices bundle, IWorkshopInstance instance, PuzzlePrecision precision) =>
        Configuration is { } template ? (template with
        { Cell = instance.Cell, Local = instance.Local, Rotation = instance.Rotation, Locked = instance.Locked }).Create(bundle, instance.Id, precision) : instance;
}
internal readonly record struct AuthoredGoal(WorkshopGoalKind Kind, AuthoredSlot Source,
    AuthoredSlot Target, float MinimumSeconds, SignalNodeId SourceNode, SignalNodeId TargetNode,
    LocalIntegrityObservationId Integrity = default);
internal enum AuthoredInventoryUse : byte { Ordinary, GoalOwner, MarkedSpare }

internal readonly record struct AuthoredGoalTarget(PartId Part, bool IsFixed, PartId? FirstMarkedPart)
{
    public AuthoredInventoryUse Use(AuthoredInventory row) => !row.GoalTarget ? AuthoredInventoryUse.Ordinary
        : IsFixed ? AuthoredInventoryUse.MarkedSpare : AuthoredInventoryUse.GoalOwner;

    public bool AdmitsSolutionSlot(AuthoredInventory row, bool isGoalSlot) => Use(row) switch
    {
        AuthoredInventoryUse.Ordinary => IsFixed || !isGoalSlot,
        AuthoredInventoryUse.GoalOwner => isGoalSlot,
        AuthoredInventoryUse.MarkedSpare => false,
        _ => throw new ArgumentOutOfRangeException(nameof(row), Use(row), null)
    };
}

internal readonly record struct AuthoredGoalRead(AuthoredGoal Goal, AuthoredGoalTarget Target);

internal sealed record PuzzleDefinition(PuzzleContentEntry Entry,
    ImmutableArray<AuthoredPlacement> Placements, ImmutableArray<AuthoredPlacement> Solution,
    ImmutableArray<AuthoredConnection> SolutionConnections, ImmutableArray<AuthoredInventory> Inventory,
    AuthoredGoal Goal, AuthoredGoalTarget GoalTarget, bool ConnectionsAllowed, PuzzlePresentation Presentation, AssistanceProfile Primary,
    AssistanceProfile Target, AssistanceProfile Placement, AssistanceProfile Secondary, RunLength RunLength, AtmospherePreset Atmosphere,
    AuthoredSlot? InteractionTarget = null)
{
    internal ImmutableArray<IWorkshopInstance> CreateInstances(IBundleServices bundle, GpuBodyId first, PuzzlePrecision precision)
    {
        if (first.Value == 0) throw new ArgumentException("An authored identity range must start above zero.");
        var result = ImmutableArray.CreateBuilder<IWorkshopInstance>(Placements.Length);
        for (var i = 0; i < Placements.Length; i++)
            result.Add(Placements[i].Instance.Create(bundle, new(checked(first.Value + (uint)i)), precision));
        return result.ToImmutable();
    }

    internal WorkshopGoal CreateGoal(IReadOnlyDictionary<AuthoredSlot, GpuBodyId> identities)
    {
        if (!identities.TryGetValue(Goal.Source, out var source) ||
            !identities.TryGetValue(Goal.Target, out var target))
            throw PuzzleContentReader.Invalid(Entry.Id.Value, "goal", "missing or overlapping owner identities");
        if (!GoalRoute.TryGet(Goal.Kind, out var route) || route.Create is not { } create)
            throw PuzzleContentReader.Invalid(Entry.Id.Value, "goal.kind", "unsupported authored goal");
        var goal = create(Goal, source, target);
        goal.Validate();
        return goal;
    }

    internal WorkshopConstruction CreateSolution(IBundleServices bundle, ConstructionRevision revision, WorkshopCadenceSettings settings,
        GpuBodyId first, PuzzlePrecision precision)
    {
        var rows = Placements.Concat(Solution).ToArray();
        var instances = rows.Select((row, index) => row.Instance.Create(bundle, new(checked(first.Value + (ulong)index)), precision)).ToArray();
        var ids = rows.Select((row, index) => KeyValuePair.Create(row.Slot, instances[index].Id)).ToDictionary();
        var interactionBody = InteractionTarget is { } targetSlot && ids.TryGetValue(targetSlot, out var targetBody)
            ? targetBody : default;
        var puzzle = new WorkshopPuzzle(Entry.Id, WorkshopPlacementMode.Manual, precision, CarriedInventory(), CreateGoal(ids), Primary, Target, Placement,
            InteractionTarget: interactionBody);
        var connections = new WorkshopConnections(SolutionConnections.Select(row =>
            new WorkshopConnection(ids[row.Source], row.Output, ids[row.Target], row.Input, row.Domain)).ToArray());
        return new(revision, settings with { RunLength = RunLength }, new(instances), puzzle, connections, Atmosphere: Atmosphere);
    }

    internal PartInventoryDictionary InventoryRows() =>
        new(Inventory.Select(row => (row.Part, PartAllowance.Counted(row.Count))).ToArray());

    /// <summary>The inventory a construction of this puzzle carries: every authored row, in declared order.</summary>
    internal PuzzleInventory CarriedInventory() =>
        new(Inventory.Select(row => new PuzzleInventoryRow(row.Part, checked((uint)row.Count))));
}

internal static class PuzzleDefinitionReader
{
    private static void ValidateGoalSignals(AuthoredGoal goal, IReadOnlyList<AuthoredPlacement> placements,
        PartId target, string where)
    {
        var source = placements.Single(row => row.Slot == goal.Source).Instance.Part;
        if (!Declares(source, goal.SourceNode) || !Declares(target, goal.TargetNode))
            throw PuzzleContentReader.Invalid(where, "goal", "missing local signal node");
    }

    private static bool Declares(PartId part, SignalNodeId node) =>
        DeclaredPhysics.Of(part).Signal?.Nodes.Any(row => row.Id == node) == true;

    /// <summary>The level's declared Run length. A level that names none reads as zero, as on the wire, and is refused.</summary>
    private static RunLength ParseRunLength(Dictionary<string, JsonElement> fields, string where)
    {
        var length = new RunLength(fields.TryGetValue("run_seconds", out var declared)
            ? AuthoredInstanceReader.Number(declared, where + ".run_seconds") : 0f);
        return length.Refusal is { } refusal
            ? throw PuzzleContentReader.Invalid(where, "run_seconds", "unsupported Run length", new AdmissionRefusedException(refusal))
            : length;
    }

    /// <summary>The lesson's own angled view, in radians. One that is level or straight from the front would not show the depth.</summary>
    private static CameraAngle ParseView(JsonElement declared, string where)
    {
        var fields = PuzzleContentReader.Fields(declared, where);
        AuthoredInstanceReader.Require(fields, where, "azimuth", "elevation");
        var view = new CameraAngle(AuthoredInstanceReader.Number(fields["azimuth"], where + ".azimuth"),
            AuthoredInstanceReader.Number(fields["elevation"], where + ".elevation"));
        return view.Azimuth != 0 && MathF.Abs(view.Azimuth) <= MathF.PI && view.Elevation is >= CameraAngle.Lowest and <= CameraAngle.Highest
            ? view : throw PuzzleContentReader.Invalid(where, "view", "not an angled view that the player can turn to");
    }

    internal static PuzzleDefinition Parse(ICoreServices core, IBundleServices bundle, PuzzleContentEntry entry)
    {
        if (entry.Availability != PuzzleAvailability.Playable)
            throw PuzzleContentReader.Invalid(entry.Id.Value, "availability", "puzzle is not playable");
        var where = entry.Id.Value;
        var fields = PuzzleContentReader.Fields(entry.Declaration, where);
        var runLength = ParseRunLength(fields, where);
        string[] optional = ["interaction_target"];
        AuthoredInstanceReader.Require(fields, where, ["id", "availability", "run_seconds", "atmosphere", "subtitle",
            "inventory", "solution", "solution_connections", "placements", "goal", "connections_allowed", "profiles", "presentation",
            .. optional.Where(fields.ContainsKey)]);
        AuthoredSlot? interactionTarget = fields.ContainsKey("interaction_target")
            ? new AuthoredSlot(PuzzleContentReader.Text(fields, "interaction_target", where)) : null;
        var placements = ImmutableArray.CreateBuilder<AuthoredPlacement>();
        var slots = new HashSet<AuthoredSlot>(16);
        foreach (var row in AuthoredInstanceReader.Rows(fields["placements"], where + ".placements"))
        {
            var values = PuzzleContentReader.Fields(row, where);
            AuthoredInstanceReader.Require(values, where, "slot", "instance");
            var slot = new AuthoredSlot(PuzzleContentReader.Text(values, "slot", where));
            if (!slots.Add(slot)) throw PuzzleContentReader.Invalid(where, "slot", "duplicate placement slot");
            placements.Add(new(slot, AuthoredInstanceReader.Parse(bundle, values["instance"], where + "." + slot.Value)));
        }
        if (placements.Count == 0) throw PuzzleContentReader.Invalid(where, "placements", "empty fixed layout");
        if (interactionTarget is { } authoredTarget && !slots.Contains(authoredTarget))
            throw PuzzleContentReader.Invalid(where, "interaction_target", "unknown placement slot");
        var inventory = ParseInventory(bundle, fields["inventory"], where);
        var authored = ParseGoal(fields["goal"], slots, placements, inventory, where);
        if (!runLength.AdmitsHold(new(authored.Goal.MinimumSeconds)))
            throw PuzzleContentReader.Invalid(where, "goal.minimum_seconds", "the goal must hold for at least the whole Run",
                new AdmissionRefusedException(AdmissionRefusal.GoalHoldNotShorterThanRun));
        var solution = ParseSolution(bundle, fields["solution"], slots, inventory, authored, where);
        var connections = ImmutableArray.CreateBuilder<AuthoredConnection>();
        foreach (var row in AuthoredInstanceReader.Rows(fields["solution_connections"], where))
        {
            var values = PuzzleContentReader.Fields(row, where);
            AuthoredInstanceReader.Require(values, where, "source", "output", "target", "input", "domain");
            var source = new AuthoredSlot(PuzzleContentReader.Text(values, "source", where));
            var target = new AuthoredSlot(PuzzleContentReader.Text(values, "target", where));
            if (!slots.Contains(source) || !slots.Contains(target))
                throw PuzzleContentReader.Invalid(where, "solution_connections", "unknown explicit slot");
            connections.Add(new(source,
                new PortId(PuzzleContentReader.Text(values, "output", where)),
                target, new PortId(PuzzleContentReader.Text(values, "input", where)),
                AuthoredInstanceReader.Closed<WorkshopConnectionDomain>(PuzzleContentReader.Text(values, "domain", where), where)));
        }
        if (connections.Count != 0 && !AuthoredInstanceReader.Boolean(fields["connections_allowed"], where))
            throw PuzzleContentReader.Invalid(where, "solution_connections", "connections forbidden");
        var profiles = PuzzleContentReader.Fields(fields["profiles"], where);
        AuthoredInstanceReader.Require(profiles, where, "primary", "target", "placement", "secondary");
        var presentation = PuzzleContentReader.Fields(fields["presentation"], where);
        string[] ownView = ["view"];
        AuthoredInstanceReader.Require(presentation, where, ["order", "title", "task", "hint", .. ownView.Where(presentation.ContainsKey)]);
        var order = AuthoredInstanceReader.Integer(presentation["order"], where + ".presentation.order");
        if (order < 0) throw PuzzleContentReader.Invalid(where, "presentation.order", "negative order");
        var display = new PuzzlePresentation(order, PuzzleContentReader.Text(presentation, "title", where),
            PuzzleContentReader.Text(presentation, "task", where), PuzzleContentReader.Text(presentation, "hint", where),
            presentation.TryGetValue("view", out var view) ? ParseView(view, where + ".presentation.view") : CameraAngle.Usual);
        var definition = new PuzzleDefinition(entry, placements.ToImmutable(), solution.ToImmutable(), connections.ToImmutable(), inventory.ToImmutable(), authored.Goal, authored.Target,
            AuthoredInstanceReader.Boolean(fields["connections_allowed"], where + ".connections_allowed"), display,
            AuthoredInstanceReader.Profile(profiles["primary"], where),
            AuthoredInstanceReader.Profile(profiles["target"], where),
            AuthoredInstanceReader.Profile(profiles["placement"], where),
            AuthoredInstanceReader.Profile(profiles["secondary"], where),
            runLength, AuthoredInstanceReader.Closed<AtmospherePreset>(PuzzleContentReader.Text(fields, "atmosphere", where), where + ".atmosphere"), interactionTarget);
        var complete = definition.CreateSolution(bundle, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        complete.Instances.Validate(bundle);
        complete.Connections.Validate(core.Supply, complete.Instances);
        GoalRoute.Get(authored.Goal.Kind).ValidateCompiled(core, bundle, complete, definition, where);
        return definition;
    }

    /// <summary>The authored Captured goal must be installed on its compiled solution (the one capture installation rule,
    /// <see cref="WorkshopGoalEvaluator.Installation"/>), refused like this reader's other goal checks.</summary>
    internal static void CheckCapture(WorkshopConstruction complete, IPhysicsSceneDeclaration scene, string where)
    {
        var installation = WorkshopGoalEvaluator.Installation(complete.Puzzle.Goal, complete.Instances.Identities, scene, out _);
        var reason = installation switch
        {
            CaptureInstallation.Installed => null,
            CaptureInstallation.NoSensor => "the goal owner declares no capture sensor",
            CaptureInstallation.AmbiguousSensor => "the goal owner declares more than one capture sensor, and a goal names none",
            CaptureInstallation.FrameIsNotTarget => "the goal owner's capture sensor rides another of its bodies, not the goal's target",
            CaptureInstallation.BodyNotAdmitted => "owners do not declare capture of this payload",
            _ => throw new ArgumentOutOfRangeException(nameof(scene), "Undefined capture installation."),
        };
        if (reason is not null)
            throw PuzzleContentReader.Invalid(where, "goal", reason,
                WorkshopGoalEvaluator.Refusal(installation) is { } refused ? new AdmissionRefusedException(refused) : null);
    }

    internal static void CheckIntegrity(WorkshopConstruction complete, string where)
    {
        if (complete.Puzzle.Goal.Integrity is not { } selector ||
            !complete.Instances.Identities.TryIntegrity(selector, out _))
            throw PuzzleContentReader.Invalid(where, "goal", "owner does not declare the selected integrity observation");
    }

    internal static void CheckActivation(ICoreServices core, IBundleServices bundle, WorkshopConstruction complete,
        PuzzleDefinition definition, string where)
    {
        var nodes = WorkshopActivationCompiler.Compile(core, bundle, complete, definition).Nodes.ToArray();
        var goal = complete.Puzzle.Goal;
        var identities = complete.Instances.Identities;
        if (!nodes.Any(node => node.Id == identities[goal.Body].Signals[goal.SourceNode].Node) ||
            !nodes.Any(node => node.Id == identities[goal.Target].Signals[goal.TargetNode].Node))
            throw PuzzleContentReader.Invalid(where, "goal", "owners do not declare activation nodes");
    }

    private static ImmutableArray<AuthoredInventory>.Builder ParseInventory(IBundleServices bundle, JsonElement rows, string where)
    {
        var inventory = ImmutableArray.CreateBuilder<AuthoredInventory>();
        var parts = new HashSet<PartId>(16);
        foreach (var row in AuthoredInstanceReader.Rows(rows, where + ".inventory"))
        {
            var values = PuzzleContentReader.Fields(row, where);
            AuthoredInstanceReader.Require(values, where, "part", "count", "assistance", "goal_target", "configuration");
            var part = new PartId(PuzzleContentReader.Text(values, "part", where));
            var count = AuthoredInstanceReader.Integer(values["count"], where + ".inventory.count");
            if (!DeclaredPhysics.Contains(part) || !parts.Add(part) || count <= 0)
                throw PuzzleContentReader.Invalid(where, "inventory", "unknown, duplicate or nonpositive allowance");
            var configuration = values["configuration"].ValueKind == JsonValueKind.Null ? null :
                AuthoredInstanceReader.Parse(bundle, values["configuration"], where + ".inventory.configuration");
            if (configuration is not null && (configuration.Part != part || configuration.Locked))
                throw PuzzleContentReader.Invalid(where, "inventory.configuration", "foreign or locked inventory template");
            inventory.Add(new(part, count, AuthoredInstanceReader.Profile(values["assistance"], where),
                AuthoredInstanceReader.Boolean(values["goal_target"], where + ".inventory.goal_target"), configuration));
        }
        if (inventory.Count == 0) throw PuzzleContentReader.Invalid(where, "inventory", "empty authored inventory");
        return inventory;
    }

    private static AuthoredGoalRead ParseGoal(JsonElement declaration, HashSet<AuthoredSlot> slots,
        IReadOnlyList<AuthoredPlacement> placements, IReadOnlyList<AuthoredInventory> inventory, string where)
    {
        var goalFields = PuzzleContentReader.Fields(declaration, where);
        var kind = AuthoredInstanceReader.Closed<WorkshopGoalKind>(PuzzleContentReader.Text(goalFields, "kind", where), where);
        var route = GoalRoute.Get(kind);
        AuthoredInstanceReader.Require(goalFields, where, route.AuthoredFields);
        return route.Read(kind, route, goalFields, slots, placements, inventory, where);
    }

    internal static AuthoredGoalRead ParseOwnerGoal(WorkshopGoalKind kind, GoalRoute route, Dictionary<string, JsonElement> fields,
        HashSet<AuthoredSlot> slots, IReadOnlyList<AuthoredPlacement> placements, IReadOnlyList<AuthoredInventory> inventory, string where)
    {
        var goal = new AuthoredGoal(kind, new(PuzzleContentReader.Text(fields, "source", where)),
            new(PuzzleContentReader.Text(fields, "target", where)),
            AuthoredInstanceReader.Number(fields["minimum_seconds"], where),
            route.HasSignals ? new(PuzzleContentReader.Text(fields, "source_node", where)) : default,
            route.HasSignals ? new(PuzzleContentReader.Text(fields, "target_node", where)) : default);
        if (!slots.Contains(goal.Source) || !route.AdmitsOwnerPair(goal.Source != goal.Target, goal.SourceNode != goal.TargetNode) ||
            !TryResolveAuthoredTarget(goal.Target, placements, inventory, out var target) || !AdmitsAuthoredDuration(goal.MinimumSeconds, route))
            throw PuzzleContentReader.Invalid(where, "goal", "invalid authored references or duration");
        if (route.HasSignals) ValidateGoalSignals(goal, placements, target.Part, where);
        return new(goal, target);
    }

    private static bool TryResolveAuthoredTarget(AuthoredSlot target, IReadOnlyList<AuthoredPlacement> placements,
        IReadOnlyList<AuthoredInventory> inventory, out AuthoredGoalTarget selected)
    {
        foreach (var row in placements)
        {
            if (row.Slot != target) continue;
            selected = new(row.Instance.Part, IsFixed: true, inventory.FirstOrDefault(candidate => candidate.GoalTarget)?.Part);
            return true;
        }
        AuthoredInventory? marked = null;
        selected = default;
        foreach (var row in inventory)
        {
            if (!row.GoalTarget) continue;
            if (marked is not null) return false;
            marked = row;
        }
        if (marked is null) return false;
        selected = new(marked.Part, IsFixed: false, marked.Part);
        return true;
    }

    private static bool AdmitsAuthoredDuration(float seconds, GoalRoute route) =>
        route.Create is not null && GoalRoute.AdmitsMinimumDuration(new(seconds)) && route.AdmitsDelay(new(seconds));

    internal static AuthoredGoalRead ParseIntegrityGoal(WorkshopGoalKind kind, Dictionary<string, JsonElement> fields,
        HashSet<AuthoredSlot> _, IReadOnlyList<AuthoredPlacement> placements, IReadOnlyList<AuthoredInventory> inventory, string where)
    {
        var owner = new AuthoredSlot(PuzzleContentReader.Text(fields, "owner", where));
        var raw = fields["observation"];
        if (raw.ValueKind != JsonValueKind.Number || !raw.TryGetUInt32(out var number) || number == 0 ||
            placements.Count == 0 || !TryResolveAuthoredTarget(owner, placements, inventory, out var target))
            throw PuzzleContentReader.Invalid(where, "goal", "invalid integrity owner or observation");
        var observation = new LocalIntegrityObservationId(number);
        if (DeclaredPhysics.Of(target.Part).Mechanical?.IntegrityObservers.Any(row => row.Id == observation) != true)
            throw PuzzleContentReader.Invalid(where, "goal", "missing local integrity observation");
        // The existing lesson model retains its first fixed fixture as the authored identity-range anchor.
        return new(new(kind, placements[0].Slot, owner, 0, default, default, observation), target);
    }

    private static ImmutableArray<AuthoredPlacement>.Builder ParseSolution(IBundleServices bundle, JsonElement rows, HashSet<AuthoredSlot> slots,
        IReadOnlyList<AuthoredInventory> inventory, AuthoredGoalRead authored, string where)
    {
        var solution = ImmutableArray.CreateBuilder<AuthoredPlacement>();
        var uses = new Dictionary<PartId, int>();
        foreach (var row in AuthoredInstanceReader.Rows(rows, where + ".solution"))
        {
            var values = PuzzleContentReader.Fields(row, where);
            AuthoredInstanceReader.Require(values, where, "slot", "instance");
            var slot = new AuthoredSlot(PuzzleContentReader.Text(values, "slot", where));
            if (!slots.Add(slot)) throw PuzzleContentReader.Invalid(where, "slot", "duplicate solution or fixture slot");
            var instance = AuthoredInstanceReader.Parse(bundle, values["instance"], where + "." + slot.Value);
            var allowance = inventory.SingleOrDefault(item => item.Part == instance.Part);
            uses.TryGetValue(instance.Part, out var used);
            if (instance.Locked || allowance is null || used >= allowance.Count)
                throw PuzzleContentReader.Invalid(where, "solution", "locked, unsupported or excess inventory");
            uses[instance.Part] = used + 1;
            if (!authored.Target.AdmitsSolutionSlot(allowance, slot == authored.Goal.Target))
                throw PuzzleContentReader.Invalid(where, "solution", "incorrect goal target slot");
            foreach (var precision in new[] { 0f, .45f, 1f })
            {
                var created = instance.Create(bundle, new(1), new(precision));
                if (!created.Equals(allowance.Configure(bundle, created, new(precision))))
                    throw PuzzleContentReader.Invalid(where, "solution", "inventory configuration differs");
            }
            solution.Add(new(slot, instance));
        }
        if (solution.Count == 0 || !slots.Contains(authored.Goal.Target))
            throw PuzzleContentReader.Invalid(where, "solution", "empty solution or absent goal target");
        return solution;
    }


}
