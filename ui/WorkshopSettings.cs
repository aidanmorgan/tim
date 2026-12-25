using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace CuriousContraptions;

public partial class Workshop
{
    /// <summary>The open settings of a part, or its controls during one run. Its rows stay while the machine answers a change, so a second
    /// tap meets the same button.</summary>
    private sealed class SettingsPanel(WorkshopGenericInstance part, ulong? run)
    {
        public WorkshopGenericInstance Part { get; } = part;
        /// <summary>The epoch of the run, or null for the settings.</summary>
        public ulong? Run { get; } = run;
        public VBoxContainer Box { get; } = new();
        public List<NumberRow> Numbers { get; } = new(4);
        /// <summary>Each shows again what the machine has now.</summary>
        public List<Action> Refreshes { get; } = new(4);
        /// <summary>What each setting does with the value that was sent and the one that the part has then.</summary>
        public Dictionary<ParameterId, Action<float, float>> Answers { get; } = new(4);
    }

    private SettingsPanel? _settings;

    /// <summary>What a button of the selected part does: it opens the settings, starts a connection at a socket, or takes one away.</summary>
    private readonly record struct PartButton(PartId Kind, GpuBodyId Part, PortId? Socket, WorkshopConnection? Connection);

    private Dictionary<PartButton, WorkshopButton> _partButtons = new(8), _oldPartButtons = new(8);

    /// <summary>Shows the button as the last one of the list. One that does the same already stays, so a finger on it keeps its tap when
    /// an answer comes.</summary>
    private WorkshopButton ShowPartButton(PartButton use, Func<WorkshopButton> make)
    {
        if (!_oldPartButtons.Remove(use, out var button)) _connectionChoices.AddChild(button = make());
        _connectionChoices.MoveChild(button, -1);
        _partButtons.Add(use, button);
        return button;
    }

    private void ClosePanel() { DropSettings(); _runControlViews.Clear(); }

    /// <summary>Takes away everything but the open panel and the buttons of the selected part.</summary>
    private void RemoveOtherChoices()
    {
        foreach (var child in _connectionChoices.GetChildren())
        {
            if (child == _settings?.Box || child is WorkshopButton button && _partButtons.ContainsValue(button)) continue;
            _connectionChoices.RemoveChild(child); child.QueueFree();
        }
    }

    private SettingsPanel OpenPanel(WorkshopGenericInstance part, ulong? run)
    {
        _settings = new(part, run);
        _connectionChoices.AddChild(_settings.Box);
        return _settings;
    }

    private bool SettingsStay() => _settings is { } open && _selected?.AuthoredId == open.Part.Id && StillOf(open);

    /// <summary>Whether the machine still has the part, or the run, that the panel was opened for.</summary>
    private bool StillOf(SettingsPanel open) => open.Run is { } run
        ? World.WorkshopPhase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused && World.WorkshopRead.Epoch.Value == run
        : World.WorkshopPhase is WorkshopSimulationPhase.Building or WorkshopSimulationPhase.Admitting && PartOf(open) is not null;

    private WorkshopGenericInstance? PartOf(SettingsPanel open) =>
        World.Construction.Instances.FirstOrDefault(instance => instance.Id == open.Part.Id) is WorkshopGenericInstance now &&
        now.PartId == open.Part.PartId && now.Locked == open.Part.Locked ? now : null;

    /// <summary>Ends every hold and all typing in the open panel, which makes their changes.</summary>
    private void EndSettings()
    {
        if (_settings is not { } open) return;
        foreach (var number in open.Numbers) number.End();
    }

    /// <summary>Forgets what is being set. A list that is rebuilt changes no machine.</summary>
    private void DropSettings()
    {
        if (_settings is not { } open) return;
        foreach (var number in open.Numbers) number.Drop();
        _numberPad.Close();
        _settings = null;
    }

    private void AddConfigurationChoices(MachinePart part)
    {
        if (World.Construction.Instances.FirstOrDefault(instance => instance.Id == part.AuthoredId) is not WorkshopGenericInstance instance ||
            part.Definition.Parameters.Count == 0) return;
        // While the machine runs, a part offers only what its package declares run-editable.
        if (World.WorkshopPhase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused &&
            DeclaredPhysics.RunControls(_bundle, instance.PartId) is { Count: > 0 } runControls)
        { AddRunControls(part, instance, runControls); return; }
        ShowPartButton(new(instance.PartId, instance.Id, null, null),
            () => SignalButton("Settings", () => AskToBuild(() => OpenSettings(instance.Id)))).Disabled = !InBuild;
    }

    private void OpenSettings(GpuBodyId id)
    {
        if (_selected is not { } part || part.AuthoredId != id) { _status.Text = WorkshopRejectionWords.ChangedMeanwhile; return; }
        if (World.Construction.Instances.Single(instance => instance.Id == part.AuthoredId) is not WorkshopGenericInstance instance) return;
        var open = OpenPanel(instance, null);
        foreach (var descriptor in part.Definition.Parameters)
        {
            var key = new ParameterId(descriptor.Key);
            var setting = new VBoxContainer();
            if (descriptor.Kind == Abstractions.ParameterKind.Choice) AddChoice(setting, open, descriptor, key, Set);
            else AddNumberSetting(setting, open, descriptor, key, Set);
            open.Box.AddChild(setting);

            void Set(float value) => AskNumber(new(open, key), () => SendSettingAsync(open, key, value), () => ShowAnswer(open, key, value));
        }
        RefreshConnectionChoices();
    }

    /// <summary>A Choice is picked from its declared options, by index, and counts when it is picked.</summary>
    private void AddChoice(VBoxContainer setting, SettingsPanel open, ParameterDescriptor descriptor, ParameterId key, Action<float> set)
    {
        var options = new OptionButton { Name = descriptor.Key, CustomMinimumSize = new(140, 44), Disabled = open.Part.Locked };
        for (var i = 0; i < descriptor.Options.Count; i++) options.AddItem(descriptor.Options[i], i);
        options.Select((int)open.Part.Parameters[key]);
        setting.AddChild(Text(descriptor.Label, 14));
        setting.AddChild(options);
        options.ItemSelected += index => set(index);
        open.Answers[key] = (_, now) => { if (GodotObject.IsInstanceValid(options)) options.Select((int)now); };
        open.Refreshes.Add(() => { if (!IsSetAgain(new(open, key)) && PartOf(open) is { } now) options.Select((int)now.Parameters[key]); });
    }

    private void AddNumberSetting(VBoxContainer setting, SettingsPanel open, ParameterDescriptor descriptor, ParameterId key, Action<float> set)
    {
        var label = Text($"{descriptor.Label} ({Limit(descriptor.Minimum)} to {Limit(descriptor.Maximum)}{Units(descriptor)})", 14);
        var number = AddNumber(descriptor.Key, open.Part.Parameters[key], RangeOf(descriptor, descriptor.Minimum, descriptor.Maximum), label, NameOf(descriptor));
        number.Editable = !open.Part.Locked;
        setting.AddChild(label);
        setting.AddChild(number);
        open.Numbers.Add(number);
        number.Ended += () => set(number.Value);
        open.Answers[key] = number.Answer;
        open.Refreshes.Add(() => { if (PartOf(open) is { } now) number.Refresh(now.Parameters[key]); });
    }

    private static NumberRange RangeOf(ParameterDescriptor descriptor, float minimum, float maximum) =>
        descriptor.Kind == Abstractions.ParameterKind.WholeNumber ? new(minimum, maximum, 1, true) : new(minimum, maximum, 0);

    /// <summary>A limit as a player reads it. What is refused is still the limit itself.</summary>
    internal static string Limit(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Units(ParameterDescriptor descriptor) => ParameterUnits(descriptor.Unit) is { Length: > 0 } units ? " " + units : "";

    private static string NameOf(ParameterDescriptor descriptor) =>
        ParameterUnits(descriptor.Unit) is { Length: > 0 } units ? $"{descriptor.Label} ({units})" : descriptor.Label;

    /// <summary>Changes one setting of the part as it is when its turn comes. The panel may be closed by then; the number still counts while
    /// the part is there.</summary>
    private async Task<bool> SendSettingAsync(SettingsPanel open, ParameterId key, float value)
    {
        if (_inRun) ShowBuildActionRefusal(ReturnToBuilding);
        if (!StillOf(open) || PartOf(open) is not { } part) return true;
        if (!await ApplyDeclaredParametersAsync(part.Id, new(new Dictionary<ParameterId, float>(part.Parameters.ToDictionary()) { [key] = value }))) return false;
        if (!IsSetAgain(new(open, key))) ShowAnswer(open, key, value);
        return true;
    }

    private void ShowAnswer(SettingsPanel open, ParameterId key, float sent)
    {
        if (PartOf(open) is { } now) open.Answers[key](sent, now.Parameters[key]);
    }
}
