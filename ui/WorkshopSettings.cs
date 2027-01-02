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
    private sealed class SettingsPanel(WorkshopGenericInstance part, bool ofRun)
    {
        public WorkshopGenericInstance Part { get; } = part;
        /// <summary>Whether these are the controls of a run, not the settings.</summary>
        public bool OfRun { get; } = ofRun;
        public VBoxContainer Box { get; } = new();
        public Dictionary<ParameterId, NumberRow> Numbers { get; } = new(4);
        /// <summary>Each shows again what the machine has now.</summary>
        public List<Action> Refreshes { get; } = new(4);
        /// <summary>What each setting does with the value that was sent and the one that the part has then.</summary>
        public Dictionary<ParameterId, Action<float, float>> Answers { get; } = new(4);
    }

    private SettingsPanel? _settings;

    /// <summary>Holds the button that opens the settings, or the open settings, or the controls of a run.</summary>
    private VBoxContainer _settingsList = null!;
    /// <summary>The button that opens the settings of a part, and for which part it was made.</summary>
    private (PartId Kind, GpuBodyId Part, WorkshopButton Button)? _settingsButton;

    private void RefreshSettingsList()
    {
        _drawnPanelForm = PanelForm;
        if (_settingsList is null) return;
        if (!SettingsStay()) ClosePanel();
        WorkshopButton? offer = null;
        if (_settings is { } open)
        {
            foreach (var refresh in open.Refreshes) refresh();
            RefreshRunControlObservation();
        }
        else if (_selected is { } part) offer = OfferSettings(part);
        if (offer is null) _settingsButton = null;
        foreach (var child in _settingsList.GetChildren())
        {
            if (child == offer || child == _settings?.Box) continue;
            _settingsList.RemoveChild(child); child.QueueFree();
        }
    }

    private void ClosePanel() { DropSettings(); _runControlViews.Clear(); }

    private SettingsPanel OpenPanel(WorkshopGenericInstance part, bool ofRun)
    {
        _settings = new(part, ofRun);
        _settingsList.AddChild(_settings.Box);
        return _settings;
    }

    private bool SettingsStay() => _settings is { } open && _selected?.AuthoredId == open.Part.Id && StillOf(open);

    /// <summary>Whether the machine still has the part, or the run, that the panel was opened for.</summary>
    private bool StillOf(SettingsPanel open) => open.OfRun ? MachineTakesCommands : Builds && PartOf(open) is not null;

    private WorkshopGenericInstance? PartOf(SettingsPanel open) =>
        World.Construction.Instances.FirstOrDefault(instance => instance.Id == open.Part.Id) is WorkshopGenericInstance now &&
        now.PartId == open.Part.PartId && now.Locked == open.Part.Locked ? now : null;

    /// <summary>Ends every hold and all typing in the open panel, which makes their changes.</summary>
    private void EndSettings()
    {
        if (_settings is not { } open) return;
        foreach (var number in open.Numbers.Values) number.End();
    }

    /// <summary>Forgets what is being set, and what the line says of it. A list that is rebuilt changes no machine.</summary>
    private void DropSettings()
    {
        if (_settings is not { } open) return;
        foreach (var number in open.Numbers.Values)
        {
            number.Drop();
            TakeBackWordsOf(number);
        }
        _numberPad.Close();
        _settings = null;
    }

    /// <summary>Offers the settings of the part while building. During a Run a part offers only what its package declares run-editable.</summary>
    /// <returns>The button that opens the settings; null when the part has none to open.</returns>
    private WorkshopButton? OfferSettings(MachinePart part)
    {
        if (World.Construction.Instances.FirstOrDefault(instance => instance.Id == part.AuthoredId) is not WorkshopGenericInstance instance ||
            part.Definition.Parameters.Count == 0) return null;
        if (!Builds)
        {
            if (MachineTakesCommands && DeclaredPhysics.RunControls(_bundle, instance.PartId) is { Count: > 0 } controls) AddRunControls(part, instance, controls);
            return null;
        }
        // The same button stays, so a finger on it keeps its tap when an answer comes.
        if (_settingsButton is { } kept && kept.Kind == instance.PartId && kept.Part == instance.Id) return kept.Button;
        var button = SignalButton("Settings", () => AskToBuild(() => OpenSettings(instance.Id), ofThisMachine: true));
        _settingsList.AddChild(button);
        _settingsButton = (instance.PartId, instance.Id, button);
        return button;
    }

    private void OpenSettings(GpuBodyId id)
    {
        if (_selected is not { } part || part.AuthoredId != id) { SayNotDone(WorkshopRejectionWords.ChangedMeanwhile); return; }
        if (World.Construction.Instances.Single(instance => instance.Id == part.AuthoredId) is not WorkshopGenericInstance instance) return;
        var open = OpenPanel(instance, false);
        foreach (var descriptor in part.Definition.Parameters)
        {
            var key = new ParameterId(descriptor.Key);
            var setting = new VBoxContainer();
            if (descriptor.Kind == Abstractions.ParameterKind.Choice) AddChoice(setting, open, descriptor, key, Set);
            else AddNumberSetting(setting, open, descriptor, key, Set);
            open.Box.AddChild(setting);

            void Set(float value) => AskNumber(new(open, key), () => SendSettingAsync(open, key, value), () => ShowAnswer(open, key, value));
        }
        RefreshSettingsList();
    }

    /// <summary>A Choice is picked from its declared options, by index, and counts when it is picked.</summary>
    private void AddChoice(VBoxContainer setting, SettingsPanel open, ParameterDescriptor descriptor, ParameterId key, Action<float> set)
    {
        var options = ListLook.Dress(new OptionButton { Name = descriptor.Key, CustomMinimumSize = new(140, 44), FitToLongestItem = false, ClipText = true, Disabled = open.Part.Locked });
        for (var i = 0; i < descriptor.Options.Count; i++) options.AddItem(descriptor.Options[i], i);
        options.Select((int)open.Part.Parameters[key]);
        setting.AddChild(Caption(descriptor.Label));
        setting.AddChild(options);
        options.ItemSelected += index => set(index);
        open.Answers[key] = (_, now) => { if (GodotObject.IsInstanceValid(options)) options.Select((int)now); };
        open.Refreshes.Add(() => { if (!IsSetAgain(new(open, key)) && PartOf(open) is { } now) options.Select((int)now.Parameters[key]); });
    }

    private void AddNumberSetting(VBoxContainer setting, SettingsPanel open, ParameterDescriptor descriptor, ParameterId key, Action<float> set)
    {
        var label = Caption($"{descriptor.Label} ({Limit(descriptor.Minimum)} to {Limit(descriptor.Maximum)}{ParameterUnitLabels.After(descriptor.Unit)})");
        var number = AddNumber(descriptor.Key, open.Part.Parameters[key], RangeOf(descriptor, descriptor.Minimum, descriptor.Maximum), label, NameOf(descriptor));
        number.Editable = !open.Part.Locked;
        setting.AddChild(label);
        setting.AddChild(number);
        open.Numbers.Add(key, number);
        number.Ended += () => set(number.Value);
        // The machine has this number, so the turn of this press only says the limit. Before that the change under way says it.
        number.AtLimit += () => { if (number.Value == number.Accepted) set(number.Value); };
        open.Answers[key] = number.Answer;
        open.Refreshes.Add(() => { if (PartOf(open) is { } now) number.Refresh(now.Parameters[key]); });
    }

    /// <summary>The words over a value. Long ones take a second line and never widen the panel.</summary>
    private static Label Caption(string words) => Paragraph(words, 14, Cream, Vector2.Zero);

    private static NumberRange RangeOf(ParameterDescriptor descriptor, float minimum, float maximum) =>
        descriptor.Kind == Abstractions.ParameterKind.WholeNumber ? new(minimum, maximum, 1, true, descriptor.EditorPolicy) : new(minimum, maximum, 0, Beyond: descriptor.EditorPolicy);

    /// <summary>A limit as a player reads it. What is refused is still the limit itself.</summary>
    internal static string Limit(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static NumberName NameOf(ParameterDescriptor descriptor) => new(descriptor.Label, ParameterUnitLabels.Of(descriptor.Unit));

    /// <summary>Changes one setting of the part as it is when its turn comes. The panel may be closed by then; the number still counts while
    /// the part is there.</summary>
    private async Task<bool> SendSettingAsync(SettingsPanel open, ParameterId key, float value)
    {
        if (_inRun) ShowBuildActionRefusal(ReturnToBuilding);
        if (!StillOf(open) || PartOf(open) is not { } part) return true;
        var parameters = new Dictionary<ParameterId, float>(part.Parameters.ToDictionary()) { [key] = value };
        if (!await ApplyDeclaredParametersAsync(part.Id, new(parameters), open.Numbers.GetValueOrDefault(key))) return false;
        if (!IsSetAgain(new(open, key))) ShowAnswer(open, key, value);
        return true;
    }

    private void ShowAnswer(SettingsPanel open, ParameterId key, float sent)
    {
        if (PartOf(open) is { } now) open.Answers[key](sent, now.Parameters[key]);
    }
}
