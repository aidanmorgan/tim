using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The tools of the top row on the page: taking one, putting it away, and which of them a lesson shows.</summary>
public partial class Workshop
{
    private readonly ConnectionTools _tools = new();
    private ConnectionToolBar _toolBar = null!;
    /// <summary>The taken tool while the player builds. During a Run none counts.</summary>
    private WorkshopConnectionDomain? ToolInUse => Builds ? _tools.Taken : null;

    private void MakeTools()
    {
        _toolBar = new ConnectionToolBar(ChooseConnectionTool);
        _canvas.AddChild(_toolBar);
        _canvas.AddChild(_drawing);
        _canvas.MoveChild(_drawing, 0); // Under every panel.
    }

    /// <summary>Escape closes the list of saves. Without it, it gives up what still waits for its turn or looks for its place, and says so, or
    /// else goes one step back.</summary>
    private void HearEscape()
    {
        if (_savesPanel.Visible) { CloseSaves(); return; }
        _optionsPanel.Visible = false;
        var looked = _finishing is not null;
        var dropped = GiveUpWaiting(press => !press.StepsBack);
        EndNumbers();
        if (dropped || looked)
        {
            _reason = null;
            SayNotDone(WaitingDropped);
        }
        else if (_openPress is not null) _openPress = null;
        else if (_tools.Taken is { } domain) AskToStepBack(domain);
        else CancelTool();
    }

    /// <summary>With a tool taken each press on Escape is one step back, which stands in the line as every other press does.</summary>
    private void AskToStepBack(WorkshopConnectionDomain domain)
    {
        var step = StepsBack(domain).Take(_line.Unanswered.Count(press => press.StepsBack) + 1).Last();
        AskToBuild(new Press(nameof(AskToStepBack), _ => StepBackAsync(), OfThisMachine: true, StepsBack: true));
        if (_line.Waits(press => press.StepsBack)) _status.Say($"{step} as soon as the last change is done.");
    }

    /// <summary>What the next steps back do, as <see cref="StepBackAsync"/> takes them.</summary>
    private IEnumerable<string> StepsBack(WorkshopConnectionDomain domain)
    {
        var strand = ConnectionKinds.Of(domain).Strand;
        if (_strand is not null) yield return $"The chosen {strand} is let go";
        if (_tools.Hand is null && _tools.Named is not null) yield return "The names are put away";
        else if (_tools is { Hand: not null, Sent: null }) yield return $"The {strand} is put away";
        yield return "The tool is put away";
    }

    /// <summary>Goes one step back: from the chosen strand, from the strand in hand or the names, and then from the tool.</summary>
    private Task<bool> StepBackAsync()
    {
        if (_tools.Taken is not { } domain) CancelTool();
        else if (_strand is not null)
        {
            Select(null);
            SayWhatCanBeDone();
        }
        else if (_tools.Hand is not null || _tools.Named is not null) return PutAwayAsync(domain);
        else CancelTool();
        return Task.FromResult(true);
    }

    internal void CancelTool()
    {
        _tool = null;
        _tools.PutAway();
        _reason = null;
        GiveUpPose();
        _orbiting = false;
        ClearPreview();
        Select(null);
        RefreshLayerAppearance();
        if (_status != null && CanEdit) SayWhatCanBeDone();
    }

    /// <summary>The tools of the machine on the bench: those that its parts and the parts of its list can use.</summary>
    private void OfferTools() => _tools.Offer(PuzzleCatalogue.AllowsConnections(World.Construction.Puzzle)
        ? LessonTools.For(World.Registry.Ports, PartsOfLesson()) : []);

    private IEnumerable<(PartId Part, bool Two)> PartsOfLesson()
    {
        var fixtures = World.Construction.Instances.Where(part => part.Locked).ToLookup(part => part.PartId);
        foreach (var part in _inventory.Keys.Union(World.Construction.Instances.Select(part => part.PartId)))
        {
            var allowed = _inventory.GetValueOrDefault(part, PartAllowance.None);
            yield return (part, allowed.Kind == PartAllowanceKind.Unlimited || allowed.Count + fixtures[part].Count() > 1);
        }
    }

    /// <summary>Takes a tool, or puts it away when it is taken already.</summary>
    private void ChooseConnectionTool(WorkshopConnectionDomain domain) => AskAfterStrand(() =>
    {
        if (!_tools.Shown.Contains(domain)) return;
        var again = _tools.Taken == domain;
        CancelTool();
        if (again) return;
        _openingWords = null;
        _tools.Take(domain);
        SayWhatCanBeDone();
    });

    /// <summary>Whether a field shows that it is active. The keys that write then belong to it.</summary>
    private bool TypesInAField => GetViewport().GuiGetFocusOwner() is LineEdit;

    /// <summary>Whether this key takes or leaves a tool. The numbers count by their place on the keyboard, as the camera's keys do.</summary>
    private bool TakesToolKey(InputEventKey key)
    {
        if (key.CtrlPressed || key.MetaPressed || key.AltPressed || TypesInAField) return false;
        for (var place = 0; place < ConnectionKinds.InToolOrder.Length; place++)
        {
            if (key.PhysicalKeycode != ConnectionToolBar.KeyOf(place)) continue;
            var domain = ConnectionKinds.InToolOrder[place];
            if (!_tools.Shown.Contains(domain)) return false;
            if (_inRun) SayBuildFirst();
            else ChooseConnectionTool(domain);
            return true;
        }
        return false;
    }

    /// <summary>What a player with nothing in hand can do here.</summary>
    private string RestingWords => _tools.Shown.IsEmpty ? "Choose a part to place it." : "Choose a part to place it, or a tool at the top to connect parts.";

    private const string RunningWords = "Back to building restores the starting arrangement.";

    /// <summary>During Run nothing can be connected, and the tools are away.</summary>
    private void RefreshToolBar() => _toolBar.Show(_inRun ? [] : _tools.Shown, _tools.Taken, Builds, Layout.ShowsWords, Layout.ShowsKeys);
}
