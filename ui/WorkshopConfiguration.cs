using CuriousContraptions.Abstractions;
using System;
using System.Globalization;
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
    private bool _runControlSending;

    /// <summary>What a control shows: the owner's committed lane value, unless an accepted change to its row is still queued (until a
    /// later committed tick of the same epoch reports it).</summary>
    private RunControlValue RunControlIntent(RunControlSite site)
    {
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
    /// value and the parameter's units. Either adds "(queued)" while an accepted change is pending.</summary>
    private string RunControlText(RunControlSite site)
    {
        var intent = RunControlIntent(site);
        var queued = site.Row is { } r && _runControlQueued.ContainsKey(r.Id);
        return (TryGetRunControlView(intent.Kind, out var view) ? view.Text(this, site, intent)
            : throw new System.Diagnostics.UnreachableException("A committed run-control value has an undefined kind.")) + (queued ? " (queued)" : "");
    }

    private string ScalarText(RunControlSite site) =>
        site.Parameter.Label + ": " + RunControlCommitted(site).Scalar.ToString("R", CultureInfo.InvariantCulture) + Units(site.Parameter);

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
        OpenPanel(instance, World.WorkshopRead.Epoch.Value);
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
        var open = _settings!;
        ElectricalEnable? wanted = null;
        Func<Task> send = async () =>
        {
            if (wanted is not { } sent || !StillOf(open) || site.Row is not { } row) return;
            if (!await ApplyRunControlAsync(new(site.Owner, row.Id, RunControlValue.Of(sent)), site.Parameter.Label) && wanted == sent) _numberRefused = true;
            if (wanted == sent) wanted = null;
        };
        var view = SignalButton("", () =>
        {
            wanted = (wanted ?? RunControlIntent(site).Enable) == ElectricalEnable.Enabled ? ElectricalEnable.Disabled : ElectricalEnable.Enabled;
            Change(send);
        });
        view.Disabled = site.Row is null;
        open.Box.AddChild(view);
        _runControlViews.Add((site, text => view.Text = text));
    }

    private void AddScalarControl(RunControlSite site)
    {
        var open = _settings!;
        var control = new VBoxContainer();
        var value = Text("", 14);
        control.AddChild(value);
        open.Box.AddChild(control);
        _runControlViews.Add((site, text => value.Text = text));
        // The number is the value the control intends: a queued change while it is pending, else the committed value.
        var number = AddNumber(site.Parameter.Key, RunControlIntent(site).Scalar, RangeOf(site.Parameter,
            site.Row?.Minimum ?? site.Parameter.Minimum, site.Row?.Maximum ?? site.Parameter.Maximum));
        control.AddChild(number);
        if (site.Row is not { } row) { number.Editable = false; return; }
        open.Numbers.Add(number);
        open.Refreshes.Add(() => number.Refresh(RunControlIntent(site).Scalar));
        float? waiting = null;
        Func<Task> send = async () =>
        {
            if (waiting is not { } sent) return;
            waiting = null;
            if (!StillOf(open)) return;
            var taken = await SubmitScalarRunControl(site.Owner, row, site.Parameter, sent);
            // Set again since: that number is sent next.
            if (waiting is not null || !StillOf(open)) return;
            _numberRefused |= !taken;
            number.Answer(sent, RunControlIntent(site).Scalar);
        };
        number.Ended += () => { waiting = number.Value; Change(send); };
    }

    /// <summary>A scalar control's new number takes the parameter's editor policy (a Clamp parameter clamps into its range), and a value
    /// still outside the row's bounds is the typed OutOfRange edit rejection. Nothing is sent on a refusal; the worker itself refuses,
    /// never clamps, an out-of-range value. True when the machine has taken it.</summary>
    private async Task<bool> SubmitScalarRunControl(GpuBodyId owner, RunControlRow row, ParameterDescriptor parameter, float value)
    {
        value = EditorValue(parameter, value);
        if (!_core.RunControls.WithinBounds(row, RunControlValue.Of(value)))
        {
            var refusal = new WorkshopEditRejectedException(WorkshopEditRejection.OutOfRange,
                $"{parameter.Label} must be between {Limit(row.Minimum)} and {Limit(row.Maximum)}{Units(parameter)}.");
            _status.Text = WorkshopUiFailure.Report(refusal, Diagnostics);
            return false;
        }
        return await ApplyRunControlAsync(new(owner, row.Id, RunControlValue.Of(value)), parameter.Label);
    }

    /// <summary>The value a typed editor entry submits: a finite value of a Clamp parameter is clamped into its declared range; any other
    /// value is unchanged. The build editor and a scalar run control share it.</summary>
    private static float EditorValue(ParameterDescriptor descriptor, float value) =>
        float.IsFinite(value) && descriptor.EditorPolicy == ParameterEditorPolicy.Clamp ? Math.Clamp(value, descriptor.Minimum, descriptor.Maximum) : value;

    /// <summary>Sends one run control and names its <paramref name="subject"/> in the status line. True when the machine has taken it.</summary>
    private async Task<bool> ApplyRunControlAsync(WorkshopRunControl control, string subject)
    {
        if (_gpuPending || _runControlSending) { _status.Text = WorkshopRejectionWords.StillWorking; return false; }
        _runControlSending = true;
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
                _status.Text = accepted
                    ? subject + " change accepted for the next physics step." : subject + " change was not applied.";
            }
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; }
        finally
        {
            _runControlSending = false;
            if (!_workshopUiRemoved) RefreshConnectionChoices();
        }
        return accepted;
    }

    /// <summary>The parameter unit table: the label each unit shows after a value.</summary>
    private static readonly System.Collections.Frozen.FrozenDictionary<CuriousContraptions.Abstractions.ParameterUnit, string> UnitLabels =
        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new System.Collections.Generic.Dictionary<CuriousContraptions.Abstractions.ParameterUnit, string>
        {
            [CuriousContraptions.Abstractions.ParameterUnit.None] = "",
            [CuriousContraptions.Abstractions.ParameterUnit.InverseSecond] = "s⁻¹",
            [CuriousContraptions.Abstractions.ParameterUnit.RadianPerSecondPerNewton] = "rad/s/N",
            [CuriousContraptions.Abstractions.ParameterUnit.NewtonSecond] = "N·s",
            [CuriousContraptions.Abstractions.ParameterUnit.Pascal] = "Pa",
            [CuriousContraptions.Abstractions.ParameterUnit.Metre] = "m",
            [CuriousContraptions.Abstractions.ParameterUnit.Kilogram] = "kg",
            [CuriousContraptions.Abstractions.ParameterUnit.Second] = "s",
            [CuriousContraptions.Abstractions.ParameterUnit.MetrePerSecond] = "m/s",
            [CuriousContraptions.Abstractions.ParameterUnit.MetrePerSecondSquared] = "m/s²",
            [CuriousContraptions.Abstractions.ParameterUnit.NewtonPerMetre] = "N/m",
            [CuriousContraptions.Abstractions.ParameterUnit.NewtonSecondPerMetre] = "N·s/m",
            [CuriousContraptions.Abstractions.ParameterUnit.Joule] = "J",
            [CuriousContraptions.Abstractions.ParameterUnit.Watt] = "W",
            [CuriousContraptions.Abstractions.ParameterUnit.Degree] = "°",
            [CuriousContraptions.Abstractions.ParameterUnit.RadianPerSecond] = "rad/s",
            [CuriousContraptions.Abstractions.ParameterUnit.NewtonMetre] = "N·m",
            [CuriousContraptions.Abstractions.ParameterUnit.Newton] = "N",
            [CuriousContraptions.Abstractions.ParameterUnit.MetrePerRadian] = "m/rad",
            [CuriousContraptions.Abstractions.ParameterUnit.RadianPerMetre] = "rad/m",
        });

    internal static string ParameterUnits(CuriousContraptions.Abstractions.ParameterUnit unit) =>
        UnitLabels.TryGetValue(unit, out var label) ? label
            : throw new System.Diagnostics.UnreachableException("The admitted schema contains an undefined parameter unit.");

    /// <summary>True when the part has these parameters now, also when it had them already.</summary>
    internal async Task<bool> ApplyDeclaredParametersAsync(GpuBodyId owner, InstanceParameterCollection parameters)
    {
        if (!CanEdit) return false;
        using var turn = TakeTurn();
        try
        {
            if (World.Construction.Instances.Single(instance => instance.Id == owner) is not WorkshopGenericInstance current || current.Locked)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.NotConfigurable, "This part has no editable parameters.");
            var values = parameters.ToDictionary();
            foreach (var descriptor in World.Registry.Definitions[current.PartId].Parameters)
            {
                var key = new ParameterId(descriptor.Key);
                if (values.TryGetValue(key, out var value))
                    values[key] = EditorValue(descriptor, value);
            }
            parameters = new(values);
            try { parameters.Validate(current.PartId); }
            catch (ArgumentException)
            {
                var failure = WorkshopUiFailure.Report(new WorkshopEditRejectedException(WorkshopEditRejection.OutOfRange, WorkshopRejectionWords.OutsideRange), Diagnostics);
                if (!_workshopUiRemoved) _status.Text = failure;
                return false;
            }
            if (current.Parameters.Equals(parameters)) return true;
            var previous = World.Construction;
            var proposed = previous.WithInstance(_bundle, current with { Parameters = parameters });
            proposed.Validate(_core.Supply, _bundle);
            if (!await SubmitUndoableConstruction(previous, proposed)) return false;
            _status.Text = "Parameters updated.";
            return true;
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) _status.Text = failure;
            return false;
        }
    }
}
