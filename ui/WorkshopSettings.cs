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
        /// <summary>The settings that the player has finished and that are not on their way yet.</summary>
        public Dictionary<ParameterId, float> Waiting { get; } = new(4);
        /// <summary>What each setting does with the value that was sent and the one that the part has then.</summary>
        public Dictionary<ParameterId, Action<float, float>> Answers { get; } = new(4);
    }

    private SettingsPanel? _settings;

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
        var configure = SignalButton("Configure", () => AfterNumbers(() => OpenSettings(part)));
        configure.Disabled = !InBuild;
        _connectionChoices.AddChild(configure);
    }

    private void OpenSettings(MachinePart part)
    {
        if (_selected != part) { _status.Text = WorkshopRejectionWords.ChangedMeanwhile; return; }
        if (World.Construction.Instances.Single(instance => instance.Id == part.AuthoredId) is not WorkshopGenericInstance instance) return;
        var open = OpenPanel(instance, null);
        Func<Task> send = () => SendSettings(open);
        foreach (var descriptor in part.Definition.Parameters)
        {
            var key = new ParameterId(descriptor.Key);
            var setting = new VBoxContainer();
            if (descriptor.Kind == Abstractions.ParameterKind.Choice) AddChoice(setting, open, descriptor, key, Set);
            else AddNumberSetting(setting, open, descriptor, key, Set);
            open.Box.AddChild(setting);

            void Set(float value) { open.Waiting[key] = value; Change(send); }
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
        open.Refreshes.Add(() => { if (!open.Waiting.ContainsKey(key) && PartOf(open) is { } now) options.Select((int)now.Parameters[key]); });
    }

    private void AddNumberSetting(VBoxContainer setting, SettingsPanel open, ParameterDescriptor descriptor, ParameterId key, Action<float> set)
    {
        var number = AddNumber(descriptor.Key, open.Part.Parameters[key], RangeOf(descriptor, descriptor.Minimum, descriptor.Maximum));
        number.Editable = !open.Part.Locked;
        setting.AddChild(Text($"{descriptor.Label} ({Limit(descriptor.Minimum)} to {Limit(descriptor.Maximum)}{Units(descriptor)})", 14));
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

    /// <summary>Sends everything that waits as one change of the part.</summary>
    private async Task SendSettings(SettingsPanel open)
    {
        var sent = open.Waiting.ToArray();
        open.Waiting.Clear();
        if (sent.Length == 0 || !StillOf(open) || PartOf(open) is not { } part) return;
        var values = part.Parameters.ToDictionary();
        foreach (var (key, value) in sent) values[key] = value;
        if (!CanEdit) _status.Text = WorkshopRejectionWords.StillWorking;
        var taken = await ApplyDeclaredParametersAsync(part.Id, new(values));
        foreach (var (key, value) in sent)
        {
            // Set again since: that number is sent next.
            if (open.Waiting.ContainsKey(key)) continue;
            _numberRefused |= !taken;
            if (PartOf(open) is { } now) open.Answers[key](value, now.Parameters[key]);
        }
    }
}
