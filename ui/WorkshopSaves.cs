using Godot;
using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The list of saves (player-experience.md, "The machine is kept"): the machines that the player has put away, those that the browser
/// keeps of the open level, and how one of them is opened or deleted.</summary>
public partial class Workshop
{
    private const string Delete = "Delete", DeleteForGood = "Delete for good", LoadsInBuilding = "Press Back to building before loading.";
    private PanelContainer _savesPanel = null!;
    private ScrollContainer _savesScroll = null!;
    private VBoxContainer _savesRows = null!;
    private Label _savesWords = null!;
    private WorkshopButton _deleteUnreadable = null!;
    /// <summary>What the open list shows, and the fetch whose answer it waits for or has: closed, and so with another level, it has neither.</summary>
    private SavedMachines? _saves;
    private Task<SavedMachines?>? _fetching;
    /// <summary>The button that asks "Delete for good".</summary>
    private WorkshopButton? _asksToDelete;
    /// <summary>Whether the last thing that the player pressed with the mouse was the list or the button that opened it.</summary>
    private bool _listLeads;
    /// <summary>Whether the list may give the keyboard to a row: the player has not begun something else.</summary>
    private bool TakesKeyboard => _listLeads && (GetViewport().GuiGetFocusOwner() is not { } owner || _savesPanel.IsAncestorOf(owner));

    private void MakeSavesPanel()
    {
        var contents = new VBoxContainer();
        contents.AddThemeConstantOverride("separation", 8);
        _savesScroll = Scrolling("SavesScroll", contents);
        _savesScroll.FollowFocus = true;
        _savesPanel = Panel("SavesPanel", _savesScroll);
        var title = Text("YOUR SAVES", 16, Navy);
        (title.Name, title.SizeFlagsHorizontal) = ("SavesTitle", Control.SizeFlags.ExpandFill);
        var top = new HBoxContainer();
        contents.AddChild(top);
        top.AddChild(title);
        top.AddChild(WordButton("Close", CloseSaves));
        _savesRows = new VBoxContainer();
        contents.AddChild(_savesRows);
        var last = new HBoxContainer();
        contents.AddChild(last);
        _savesWords = Paragraph("", 14, Muted, Vector2.Zero);
        (_savesWords.Name, _savesWords.SizeFlagsHorizontal) = ("SavesWords", Control.SizeFlags.ExpandFill);
        last.AddChild(_savesWords);
        _deleteUnreadable = DeleteButton(() => _saves!.Unreadable);
        last.AddChild(_deleteUnreadable);
        _savesPanel.Visible = false;
    }

    private void CloseSaves()
    {
        _savesPanel.Visible = false;
        (_fetching, _saves) = (null, null);
        EndQuestion();
    }

    /// <summary>Building goes on while the browser fetches the list.</summary>
    private async Task ShowSavesAsync()
    {
        _optionsPanel.Visible = _objectivePanel.Visible = false;
        _savesPanel.Visible = _listLeads = true;
        FillList(null, "One moment.");
        var fetching = _fetching = _keeper.ListAsync(World.Construction.Puzzle.Id);
        var found = await fetching;
        if (_workshopUiRemoved || _fetching != fetching) return;
        var takesKeyboard = TakesKeyboard;
        if (found is null) FillList(null, "Your saves could not be fetched. Close this and press Load again.");
        else FillList(found);
        if (takesKeyboard) FocusSave(0);
    }

    private void FillList(SavedMachines? saves, string? words = null)
    {
        EndQuestion();
        _saves = saves;
        foreach (var old in _savesRows.GetChildren())
        {
            _savesRows.RemoveChild(old);
            old.QueueFree();
        }
        var (kind, unreadable) = (StoredKind.OwnSave, saves?.Unreadable.Length ?? 0);
        if (saves is not null && unreadable == 0 && !saves.Rows.Any(row => row.Place.At.Kind == kind))
            _savesRows.AddChild(Paragraph("No saves yet. Save puts the machine on the bench away.", 14, Muted, Vector2.Zero));
        foreach (var row in saves?.Rows ?? [])
        {
            if (row.Place.At.Kind != kind) _savesRows.AddChild(Text("Kept by the game", 14, Navy));
            kind = row.Place.At.Kind;
            _savesRows.AddChild(RowOf(row));
        }
        _deleteUnreadable.Visible = unreadable > 0;
        words ??= unreadable > 0 ? WorkshopRejectionWords.SavesFromElsewhere(unreadable) : "";
        (_savesWords.Text, _savesWords.Visible) = (words, words.Length > 0);
    }

    private HBoxContainer RowOf(SavedRow row)
    {
        var machine = row.Machine.Construction;
        var (time, parts) = (TimeZoneInfo.ConvertTime(row.Time, KeepingClock.LocalTimeZone), machine.Instances.Count);
        var open = ListButton(string.Create(CultureInfo.InvariantCulture,
            $"{TitleOf(machine.Puzzle.Id)}\n{time:d MMM yyyy, HH:mm}, {parts} {(parts == 1 ? "part" : "parts")}"), () => LoadMachine(row));
        open.SetMeta("save_kept", row.Place.At.Kind == StoredKind.KeptMachine);
        (open.Alignment, open.TextOverrunBehavior, open.SizeFlagsHorizontal) =
            (HorizontalAlignment.Left, TextServer.OverrunBehavior.TrimEllipsis, Control.SizeFlags.ExpandFill);
        var line = new HBoxContainer();
        line.AddChild(open);
        line.AddChild(DeleteButton(() => [row.Entry]));
        return line;
    }

    /// <summary>A button with these words and no picture.</summary>
    private static WorkshopButton ListButton(string words, Action? pressed)
    {
        var button = Button(words, pressed);
        (button.Text, button.Icon) = (words, null);
        return button;
    }

    /// <summary>A button that deletes with its second press. It is as wide as its question, so that the question stands under the pointer.</summary>
    private WorkshopButton DeleteButton(Func<ImmutableArray<int>> entries)
    {
        var button = ListButton(Delete, null);
        button.CustomMinimumSize = new(136, 40);
        // The second half of a double-click belongs to the first press.
        button.GuiInput += input => { if (input is InputEventMouseButton { DoubleClick: true }) button.AcceptEvent(); };
        button.Pressed += () =>
        {
            if (_asksToDelete == button) Keep(UnwaitedAsync(() => DeleteAsync(entries())));
            else (_asksToDelete, button.Text) = (button, DeleteForGood);
        };
        return button;
    }

    private void EndQuestion()
    {
        if (_asksToDelete is { } button) button.Text = Delete;
        _asksToDelete = null;
    }

    /// <summary>Hears whether the player goes on in the list. Anything that he does but press the same button again ends its question.</summary>
    private void SavesHear(InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true } at) _listLeads = _savesPanel.Visible && SwipeList.Contains(_savesPanel, at.Position);
        if (_asksToDelete is not { } button) return;
        var ends = input switch
        {
            InputEventMouseButton { Pressed: true } press => press.ButtonIndex != MouseButton.Left || !SwipeList.Contains(button, press.Position),
            InputEventKey { Pressed: true, Keycode: not (Key.Enter or Key.KpEnter) } => true,
            _ => false
        };
        if (ends) EndQuestion();
    }

    /// <summary>Takes out of the list what the browser has deleted. Other rows may have gone from it by then.</summary>
    private async Task DeleteAsync(ImmutableArray<int> entries)
    {
        EndQuestion();
        _askedBrowser = _status.Said;
        var answer = await _keeper.DeleteAsync(entries);
        if (_workshopUiRemoved) return;
        if (answer != DeleteAnswer.Deleted)
        {
            _lateAnswers.Enqueue((() => answer == DeleteAnswer.NoAnswer
                ? "The browser does not answer. Look in Load whether it was deleted."
                : "The browser did not delete this.", IsDone: false));
        }
        else if (_saves is { } shown)
        {
            var takesKeyboard = TakesKeyboard;
            FillList(new(shown.Rows.RemoveAll(IsGone), shown.Unreadable.RemoveAll(entries.Contains)));
            if (takesKeyboard) FocusSave(Math.Max(0, shown.Rows.ToList().FindIndex(IsGone)));
        }

        bool IsGone(SavedRow row) => entries.Contains(row.Entry);
    }

    /// <summary>Gives the keyboard to a row, or to the last one when there are fewer.</summary>
    private void FocusSave(int row)
    {
        var rows = _savesRows.GetChildren().OfType<HBoxContainer>().ToArray();
        if (rows.Length > 0) rows[Math.Min(row, rows.Length - 1)].GetChild<Control>(0).GrabFocus();
    }

    private void LoadMachine(SavedRow row)
    {
        CloseSaves();
        AskAfterStrand(new Press(nameof(LoadMachine), _ =>
        {
            if (CanEdit) return LoadAsync(row);
            ShowBuildActionRefusal(LoadsInBuilding);
            return Task.FromResult(true);
        }));
    }

    /// <summary>Puts a machine of the list on the bench, also one of another level, as one step of Undo.</summary>
    private async Task<bool> LoadAsync(SavedRow row)
    {
        var previous = World.Construction;
        // Only a machine that the page kept has a place already.
        var bench = row.Place.At.Kind == StoredKind.KeptMachine ? new BenchKept(row.Place, IsItsOwn: false) : default;
        if (!await ExchangeAsync(row.Machine, RefusedRequest.Load, bench, "Load"))
        {
            // The machine may have been changed even if the page could not show all of it.
            if (!_workshopUiRemoved && World.Construction.Revision != previous.Revision) _status.Say(LoadedInPart);
            return false;
        }
        var leads = previous.Puzzle.Id != World.Construction.Puzzle.Id || !IsAsAtFirst(previous);
        _status.Text = leads && _undo.Count > 0 && _undo[^1] == previous ? $"Loaded. {BringsBack}" : "Loaded.";
        return true;
    }
}
