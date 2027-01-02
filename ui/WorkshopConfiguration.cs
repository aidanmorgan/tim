using CuriousContraptions.Abstractions;
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

public partial class Workshop
{
    private IPhysicsSceneDeclaration? _runControlPhysics;

    // The run-time controls a package declares (Story 9A.39; engine-run-control-table; engine-revolute-drive-target). Each is found
    // through the declaration and the installed run-control table, by owner and lane, and renders its typed value: an enable is a supply
    // toggle, a scalar a label (parameter, units, committed value) and a number row named after the parameter. Each send is one
    // typed ConfigureRunControl command for the next physics step; it changes the running world only, so the authored value, Undo,
    // Reset and a save are untouched. An accepted change shows as queued until a later committed tick of the same epoch reports it; a
    // second change while paused replaces it. A locked part compiles no row: its control shows its committed value and cannot be used.
    // The per-frame refresh updates the label and the toggle only, never a number the player is setting.
    private readonly System.Collections.Generic.List<(RunControlSite Site, Action<string> Show)> _runControlViews = new(4);
    private readonly System.Collections.Generic.Dictionary<RunControlId, (ulong Epoch, ulong Tick, RunControlValue Value)> _runControlQueued = new(16);

    /// <summary>What a control shows: the owner's committed lane value, unless a change to its row has no answer yet or is accepted and
    /// still queued (until a later committed tick of the same epoch reports it).</summary>
    private RunControlValue RunControlIntent(RunControlSite site)
    {
        if (site.Row is { } asked && _runWishes.ValueOf(asked.Id) is { } wanted) return wanted;
        var read = World.WorkshopRead;
        var committed = RunControlCommitted(site);
        if (site.Row is { } r && _runControlQueued.TryGetValue(r.Id, out var pending))
        {
            if (pending.Epoch != read.Epoch.Value ||
                (read.Tick.Value > pending.Tick && committed == pending.Value))
                _runControlQueued.Remove(r.Id);
            else return pending.Value;
        }
        return committed;
    }

    private RunControlValue RunControlCommitted(RunControlSite site) => site.Row is { } row
        ? _core.RunControls.Read(World.WorkshopRead, _runControlPhysics!, row)
        : _core.RunControls.Read(World.WorkshopRead, _runControlPhysics!, site.Owner, site.Lane, site.Source, site.Joint);

    /// <summary>What a control shows: an enable toggle names the change one click makes; a scalar shows its parameter, the committed
    /// value and the parameter's units. Either adds when an accepted change comes that is still pending.</summary>
    private string RunControlText(RunControlSite site)
    {
        var intent = RunControlIntent(site);
        var queued = site.Row is { } r && (_runWishes.ValueOf(r.Id) is not null || _runControlQueued.ContainsKey(r.Id));
        return (TryGetRunControlView(intent.Kind, out var view) ? view.Text(this, site, intent)
            : throw new System.Diagnostics.UnreachableException("A committed run-control value has an undefined kind.")) +
            (!queued ? "" : StandsStill ? " (when the machine goes on)" : " (in a moment)");
    }

    private string ScalarText(RunControlSite site) =>
        site.Parameter.Label + ": " + NumberRow.Words(RunControlCommitted(site).Scalar) + ParameterUnitLabels.After(site.Parameter.Unit);

    /// <summary>One declared run control on the panel: its compiled row (null while locked), owner, lane, exact slot identity and parameter.</summary>
    internal readonly record struct RunControlSite(RunControlRow? Row, GpuBodyId Owner, RunControlLane Lane, ElectricalSourceId Source,
        RevoluteConstraintId Joint, ParameterDescriptor Parameter);

    /// <summary>How one run-control value kind is shown: the text for the intended value, and the controls it adds to the open panel (an
    /// enable adds a toggle whose click reverses the value it shows; a scalar adds a label and a number row).</summary>
    internal sealed record RunControlView(Func<Workshop, RunControlSite, RunControlValue, string> Text, Action<Workshop, RunControlSite> Add);

    private static readonly System.Collections.Frozen.FrozenDictionary<RunControlValueKind, RunControlView> RunControlViews =
        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new System.Collections.Generic.Dictionary<RunControlValueKind, RunControlView>
        {
            [RunControlValueKind.Enable] = new(static (_, _, intent) => intent.Enable == ElectricalEnable.Enabled ? "Disable supply" : "Enable supply",
                static (workshop, site) => workshop.AddEnableControl(site)),
            [RunControlValueKind.Scalar] = new(static (workshop, site, _) => workshop.ScalarText(site),
                static (workshop, site) => workshop.AddScalarControl(site)),
        });

    /// <summary>The run-control view of <paramref name="kind"/>; false for a kind with no row (each site keeps its own refusal).</summary>
    internal static bool TryGetRunControlView(RunControlValueKind kind, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out RunControlView view) =>
        RunControlViews.TryGetValue(kind, out view);

    private void RefreshRunControlObservation()
    {
        foreach (var (site, show) in _runControlViews) show(RunControlText(site));
    }

    private void AddRunControls(MachinePart part, WorkshopGenericInstance instance, System.Collections.Generic.IReadOnlyList<DeclaredRunControl> controls)
    {
        var owner = instance.Id;
        var physics = WorkshopPhysicsCompiler.Compile(_core, _bundle, World.Construction, new(1, 1));
        _runControlPhysics = physics;
        OpenPanel(instance, true);
        for (var i = 0; i < controls.Count; i++)
        {
            var declared = controls[i];
            var lane = declared.Lane;
            var source = declared.SourceNode is { } selected
                ? World.Construction.Instances.Identities[owner].Supply[selected].Source : default;
            var joint = declared.Coordinate is { Kind: CoordinateKind.Revolute } coord &&
                coord.Index >= 0 && coord.Index < World.Construction.Instances.Identities[owner].Hinges.Length
                ? World.Construction.Instances.Identities[owner].Hinges[coord.Index].Joint : default;
            var parameter = part.Definition.Parameters.Single(descriptor => descriptor.Key == declared.Parameter.Value);
            var laneIndex = _core.RunControls.Slot(physics, lane, owner, source, joint);
            var row = _core.RunControls.Find(World.RunControls, owner, lane, source, laneIndex);
            if (!TryGetRunControlView(_core.RunControls.ValueKind(lane), out var view))
                throw new System.Diagnostics.UnreachableException("A declared run control names an undefined lane kind.");
            view.Add(this, new(row, owner, lane, source, joint, parameter));
        }
        RefreshRunControlObservation();
    }

    private void AddEnableControl(RunControlSite site)
    {
        var view = SignalButton("", site.Row is { } row
            ? () => AskMachine(new(WorkshopCommandKind.ConfigureRunControl, new(site.Owner, row.Id, RunControlValue.Of(
                RunControlIntent(site).Enable == ElectricalEnable.Enabled ? ElectricalEnable.Disabled : ElectricalEnable.Enabled)), site.Parameter.Label))
            : null);
        view.Disabled = site.Row is null;
        _settings!.Box.AddChild(view);
        _runControlViews.Add((site, text => view.Text = text));
    }

    private void AddScalarControl(RunControlSite site)
    {
        var open = _settings!;
        var control = new VBoxContainer();
        var value = Caption("");
        control.AddChild(value);
        open.Box.AddChild(control);
        _runControlViews.Add((site, text => value.Text = text));
        // The number is the value the control intends: a queued change while it is pending, else the committed value.
        var number = AddNumber(site.Parameter.Key, RunControlIntent(site).Scalar, RangeOf(site.Parameter,
            site.Row?.Minimum ?? site.Parameter.Minimum, site.Row?.Maximum ?? site.Parameter.Maximum), value, NameOf(site.Parameter));
        control.AddChild(number);
        if (site.Row is not { } row) { number.Editable = false; return; }
        var key = new ParameterId(site.Parameter.Key);
        open.Numbers.Add(key, number);
        open.Refreshes.Add(() => number.Refresh(RunControlIntent(site).Scalar));
        open.Answers[key] = number.Answer;
        number.Ended += () => { AskScalar(site, row, number); SayPastLimit(number); };
        number.AtLimit += () => SayPastLimit(number);
    }

    /// <summary>Asks the machine for a scalar control's new number. It takes the parameter's editor policy (a Clamp parameter clamps into its
    /// range), and a value still outside the row's bounds is the typed OutOfRange edit rejection: nothing is asked, and the number that the
    /// machine has comes back. The worker itself refuses, never clamps, an out-of-range value.</summary>
    private void AskScalar(RunControlSite site, RunControlRow row, NumberRow number)
    {
        var parameter = site.Parameter;
        var value = EditorValue(parameter, number.Value);
        if (_core.RunControls.WithinBounds(row, RunControlValue.Of(value)))
        {
            if (value != number.Value) number.Show(value);
            _ = WishAsync(new(WorkshopCommandKind.ConfigureRunControl, new(site.Owner, row.Id, RunControlValue.Of(value)), parameter.Label));
            return;
        }
        _numberRefused = true;
        number.Show(RunControlIntent(site).Scalar);
        SayOfATypedNumber(OutOfRange(NameOf(parameter).Between(number.Range), number));
    }

    /// <summary>Notes the refusal of a number in the log, and gives the words for it.</summary>
    private NumberWords OutOfRange(string limits, NumberRow? number)
    {
        _ = WorkshopUiFailure.Report(new WorkshopEditRejectedException(WorkshopEditRejection.OutOfRange, limits), Diagnostics);
        return new(limits, number, UntilTyped: true);
    }

    /// <summary>The number row of a control hears what the machine has now, unless the player has asked for another value since.</summary>
    private void AnswerRunControl(WorkshopRunControl control)
    {
        if (_settings is not { OfRun: true } open || _runWishes.ValueOf(control.Control) is not null) return;
        foreach (var (site, _) in _runControlViews)
            if (site.Row?.Id == control.Control && open.Answers.TryGetValue(new(site.Parameter.Key), out var answer))
                answer(control.Value.Scalar, RunControlIntent(site).Scalar);
    }

    /// <summary>The value a typed editor entry submits: a finite value of a Clamp parameter is clamped into its declared range; any other
    /// value is unchanged. The build editor and a scalar run control share it.</summary>
    private static float EditorValue(ParameterDescriptor descriptor, float value) =>
        float.IsFinite(value) && descriptor.EditorPolicy == ParameterEditorPolicy.Clamp ? Math.Clamp(value, descriptor.Minimum, descriptor.Maximum) : value;

    /// <summary>Sends one run control and names its <paramref name="subject"/> in the status line. True when the machine has taken it.</summary>
    private async Task<bool> SendRunControlAsync(WorkshopRunControl control, string subject)
    {
        var epoch = World.WorkshopRead.Epoch.Value;
        var tick = World.WorkshopRead.Tick.Value;
        var accepted = false;
        try
        {
            var result = await World.ConfigureRunControl(control);
            accepted = result.Result.Outcome == WorkshopCommandOutcome.Applied && World.WorkshopRead.Epoch.Value == epoch;
            if (accepted)
                _runControlQueued[control.Control] = (epoch, tick, control.Value);
            if (!_workshopUiRemoved)
            {
                if (accepted) _status.Text = StandsStill ? $"{subject} changes when the machine goes on." : $"{subject} changed.";
                else TellRefusal(result.Result);
            }
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) SayNotDone(failure); }
        return accepted;
    }

    /// <summary>The settings that the part takes, or null when it refuses one, and what the page says of a number beyond its limits.</summary>
    private (InstanceParameterCollection? Taken, string? Limit) WithinLimits(PartId part, InstanceParameterCollection asked)
    {
        var (values, limit, declared) = (asked.ToDictionary(), (string?)null, World.Registry.Definitions[part].Parameters);
        if (values.Count != declared.Count) return (null, WorkshopRejectionWords.OutsideRange);
        foreach (var descriptor in declared)
        {
            var key = new ParameterId(descriptor.Key);
            if (!values.TryGetValue(key, out var value)) return (null, WorkshopRejectionWords.OutsideRange);
            var (range, name) = (RangeOf(descriptor, descriptor.Minimum, descriptor.Maximum), NameOf(descriptor));
            var taken = values[key] = EditorValue(descriptor, value);
            if (!range.Takes(taken)) return (null, name.Between(range));
            if (taken != value) limit = name.Taken(value > taken, taken);
        }
        return (new(values), limit);
    }

    /// <summary>True when the part has these parameters now, also when it had them already. What is said of a limit is said of the number in
    /// <paramref name="asked"/>, where the player set it.</summary>
    internal async Task<bool> ApplyDeclaredParametersAsync(GpuBodyId owner, InstanceParameterCollection parameters, NumberRow? asked = null)
    {
        if (!CanEdit) return false;
        try
        {
            if (World.Construction.Instances.Single(instance => instance.Id == owner) is not WorkshopGenericInstance current || current.Locked)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.NotConfigurable, WorkshopRejectionWords.NothingToSet);
            var (taken, limit) = WithinLimits(current.PartId, parameters);
            if (taken is null)
            {
                SayOfANumber(OutOfRange(limit!, asked));
                return false;
            }
            var (changed, edge) = WithinTheBench(current, current with { Parameters = taken });
            string? inside = null;
            if (!current.Parameters.Equals(changed.Parameters))
            {
                inside = InsideWords(current, changed);
                var previous = World.Construction;
                var proposed = previous.WithInstance(_bundle, changed);
                proposed.Validate(_core.Supply, _bundle);
                if (!await SubmitUndoableConstruction(previous, proposed, "Settings changed.", inside)) return false;
                inside = WithTheRope(inside);
            }
            if ((edge ?? limit ?? asked?.PastLimit) is { } said) SayTheLimit(said, inside, asked);
            return true;
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) Refuse(failure);
            return false;
        }
    }
}
