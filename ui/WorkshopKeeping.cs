using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The machine is kept (player-experience.md, "The machine is kept"): how a level opens with the machine that the browser has of it, how
/// it starts again, and what the player hears when the browser keeps nothing.</summary>
public partial class Workshop
{
    private const string Saved = "Saved in this browser.", LoadedInPart = "Loaded, but not everything can be shown. Reload the page.",
        EmptyNotSaved = "The bench is empty, so nothing was saved.", MachineStays = "Your machine stays as it is.";
    private const string AsLeft = "Your machine is as you left it.", BringsBack = "Undo brings your machine back.",
        FetchingMachine = "Fetching your machine from this browser. One moment.";

    private MachineKeeper _keeper = null!;
    private WorkshopButton _startAgain = null!;
    /// <summary>The player has read that this browser has no store at all.</summary>
    private bool _toldNoStore;
    private (ConstructionRevision Revision, bool Is)? _asAtFirst;

    private static readonly TimeSpan SlowFetch = TimeSpan.FromSeconds(1);
    /// <summary>Limits how long a level waits for the browser, and says when the player hears what it waits for.</summary>
    internal TimeProvider KeepingClock { get; set; } = TimeProvider.System;

    private MachineKeeper Keeper() =>
        new(SaveStore, machine => WorkshopSaveCodec.Encode(_core.Supply, _bundle, machine), ReadKept, KeepingClock, Diagnostics);

    /// <summary>Keeps the machine on the bench after an accepted request. A level that was only opened is as the browser has it already.</summary>
    private void KeepMachine(RefusedRequest request)
    {
        if (request is RefusedRequest.Lesson or RefusedRequest.Kept) return;
        var machine = World.Construction;
        var after = machine.Instances.Count == 0 ? 1 : checked(machine.Instances.Max(part => part.Id.Value) + 1);
        _keeper.Keep(machine.Puzzle.Id, new(machine, new(Math.Max(_nextId.Value, after))));
        _ = UnwaitedAsync(_keeper.WriteAsync);
    }

    /// <summary>After every request for a machine, whatever became of it: where the level's own machine stands on the bench, its changes are kept
    /// from here on.</summary>
    private void HearWhatStands()
    {
        if (_keeper.Stands(World.Construction)) _ = UnwaitedAsync(_keeper.WriteAsync);
    }

    /// <summary>Remembers the level on the bench as the one that a reload opens.</summary>
    private void KeepLevel()
    {
        _keeper.Open(World.Construction.Puzzle.Id);
        _ = UnwaitedAsync(_keeper.WriteAsync);
    }

    /// <summary>The boundary of what is asked of the browser's store while the page goes on.</summary>
    private async Task UnwaitedAsync(Func<Task> work)
    {
        try { await work(); }
        catch (Exception error) { HandlerFailed(nameof(UnwaitedAsync), error); }
    }

    /// <summary>Reads what the browser has kept of a level. Whatever is wrong with it, the level still opens, so nothing stored can shut a
    /// player out.</summary>
    private KeptMachine ReadKept(PuzzleId level, string stored)
    {
        try
        {
            var kept = WorkshopSaveCodec.DecodeStored(_core.Codecs.Commands, _core.Supply, _bundle, World.Registry.Elements, stored);
            if (kept.Construction.Puzzle.Id != level || !kept.Construction.Settings.SameCadence(World.Construction.Settings))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.SaveSettingsMismatch, "The kept machine is of another level or cadence.");
            return new(KeptState.Machine, kept);
        }
        catch (Exception error)
        {
            WorkshopUiFailure.Report(error, Diagnostics, RefusedRequest.Kept);
            return new(KeptState.Unreadable);
        }
    }

    /// <summary>Opens the level that was open last, or the first lesson in a browser that names none.</summary>
    private async Task<bool> OpenLastAsync()
    {
        var (last, kept) = await Fetched(_keeper.ReadLastAsync(_puzzleChoices));
        return await OpenLevelAsync(last, kept);
    }

    /// <summary>Waits for the browser. After a second the player reads what the page waits for.</summary>
    private async Task<T> Fetched<T>(Task<T> kept)
    {
        if (await Task.WhenAny(kept, Task.Delay(SlowFetch, KeepingClock)) != kept && !_workshopUiRemoved)
        {
            _status.Text = FetchingMachine;
            if (OperatingSystem.IsBrowser()) await BrowserWorkshopStartup.FetchingMachine();
        }
        return await kept;
    }

    private async Task<bool> OpenLevelAsync(PuzzleId level, KeptMachine kept)
    {
        if (_workshopUiRemoved) return false;
        if (await ShowLevelAsync(level, kept))
        {
            KeepLevel();
            return true;
        }
        if (_workshopUiRemoved) return false;
        _keeper.NotShown(level);
        // The bench has what stood there before: at the start an empty one, which must not take the place of a machine.
        if (NotWritten(World.Construction.Puzzle.Id) is { } notWritten)
        {
            _openingWords = notWritten;
            SayNotDone($"{_status.Text} {notWritten}");
        }
        return false;
    }

    /// <summary>Why the changes in a level are not kept, when they are not.</summary>
    private string? NotWritten(PuzzleId level) => WorkshopRejectionWords.NotWritten(_keeper.StateOf(level));

    /// <summary>Puts the kept machine of a level on the bench, or the level as it is at first, and says which it is.</summary>
    private async Task<bool> ShowLevelAsync(PuzzleId level, KeptMachine kept)
    {
        var news = kept.State switch
        {
            KeptState.Unreadable => WorkshopRejectionWords.KeptFromElsewhere,
            KeptState.NoAnswer => WorkshopRejectionWords.NotFetched,
            KeptState.NoStore when !_toldNoStore => WorkshopRejectionWords.NotKept,
            _ => null
        };
        _toldNoStore |= kept.State == KeptState.NoStore;
        if (kept.State == KeptState.Machine)
        {
            var sent = await SubmitInTurn(kept.Machine.Construction, RefusedRequest.Kept);
            if (sent.Applied)
            {
                _nextId = new(Math.Max(_nextId.Value, kept.Machine.NextBodyId.Value));
                PresentLevel(StandsAsAtFirst ? null : AsLeft, withTask: false);
                return true;
            }
            if (sent.NotThisMachine is not { } why) return false;
            _keeper.Shown(level, sent.MayStandLater);
            news = sent.MayStandLater ? $"{why} {NotWritten(level)}" : why;
        }
        else _keeper.Shown(level, noRoom: false);
        var (first, nextId) = AsAtFirst(level, new(PrecisionInput(_precision.Value) / 100f));
        // The bench is empty when the game starts, and so is the free workshop at first.
        var empty = !level.IsAuthored && !World.Construction.Puzzle.Id.IsAuthored && StandsAsAtFirst;
        if (!empty && !await SubmitConstruction(first, RefusedRequest.Lesson)) return false;
        _nextId = nextId;
        PresentLevel(news, withTask: true);
        return true;
    }

    private void PresentLevel(string? news, bool withTask)
    {
        PresentOtherMachine();
        if (news is null) return;
        _openingWords = withTask && _openingWords is { } task ? $"{news} {task}" : news;
        SayWhatCanBeDone();
    }

    /// <summary>A level as it is at first, and the next free identity after it.</summary>
    private (WorkshopConstruction Machine, GpuBodyId NextId) AsAtFirst(PuzzleId level, PuzzlePrecision precision)
    {
        var (now, count) = (World.Construction, level.IsAuthored ? (ulong)PuzzleCatalogue.Definition(level).Placements.Length : 0);
        if (_nextId.Value > ulong.MaxValue - count)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.IdentityExhausted, WorkshopRejectionWords.MachineFull);
        return (level.IsAuthored
            ? PuzzleCatalogue.Create(_core.Supply, _bundle, level, now.Revision, now.Settings, _nextId, precision)
            : new(now.Revision, now.Settings with { RunLength = RunLength.Default }, WorkshopInstances.Empty), new(_nextId.Value + count));
    }

    /// <summary>Whether the level stands on the bench as it was at first. The difficulty is the player's choice and no change.</summary>
    private bool StandsAsAtFirst
    {
        get
        {
            var machine = World.Construction;
            if (_asAtFirst is { } known && known.Revision == machine.Revision) return known.Is;
            var isAtFirst = IsAsAtFirst(machine);
            _asAtFirst = (machine.Revision, isAtFirst);
            return isAtFirst;
        }
    }

    private bool IsAsAtFirst(WorkshopConstruction machine)
    {
        if (machine.Connections.Count > 0 || machine.Atmosphere != AtmospherePreset.Standard) return false;
        var level = machine.Puzzle.Id;
        var count = level.IsAuthored ? PuzzleCatalogue.Definition(level).Placements.Length : 0;
        if (machine.Instances.Count != count || count == 0) return machine.Instances.Count == count;
        // The parts of a level have identities in a row, so the machine's first one gives those that they would have.
        return PuzzleCatalogue.Create(_core.Supply, _bundle, level, machine.Revision, machine.Settings, machine.Instances[0].Id, machine.Puzzle.Precision)
            .Instances.Equals(machine.Instances);
    }

    private void StartAgain()
    {
        _tools.LetGo();
        AskToBuild(StartAgainAsync);
    }

    /// <summary>Puts the level back as it was at first, as one step of Undo.</summary>
    private async Task<bool> StartAgainAsync()
    {
        if (StandsAsAtFirst) return true;
        CancelPosePreview();
        var previous = World.Construction;
        var (first, nextId) = AsAtFirst(previous.Puzzle.Id, previous.Puzzle.Precision);
        if (!await SubmitConstruction(first, RefusedRequest.StartAgain)) return false;
        _nextId = nextId;
        PresentAsStep(previous, "Start again");
        _status.Text = $"Started again. {BringsBack}";
        return true;
    }

    /// <summary>What replaced a machine as a whole, by the revision of the machine that Undo brings back.</summary>
    private readonly Dictionary<ConstructionRevision, string> _exchanges = [];

    /// <summary>Shows a whole machine that took the place of another in its level, as one step of Undo after the older ones of that level.</summary>
    /// <param name="by">The button that did it.</param>
    private void PresentAsStep(WorkshopConstruction previous, string by)
    {
        var steps = _undo.Where(step => step.Puzzle.Id == previous.Puzzle.Id).ToArray();
        PresentOtherMachine();
        _undo.AddRange(steps);
        if (previous with { Revision = World.Construction.Revision } != World.Construction)
        {
            _exchanges[previous.Revision] = by;
            PushUndo(previous);
        }
        RefreshRecoveryControls();
    }

    private string? WordsOfExchange(WorkshopConstruction undone) => _exchanges.TryGetValue(undone.Revision, out var by) ? $"Undone: {by}." : null;

    /// <summary>The machine that a Load into this level replaces: the one on the bench, or, from another level, the one that is kept of it. Null
    /// when the page is gone.</summary>
    private async Task<WorkshopConstruction?> MachineOfAsync(PuzzleId level)
    {
        if (World.Construction.Puzzle.Id == level) return World.Construction;
        var kept = await Fetched(_keeper.ReadAsync(level));
        if (_workshopUiRemoved) return null;
        var (machine, nextId) = kept.State == KeptState.Machine ? (kept.Machine.Construction, kept.Machine.NextBodyId)
            : AsAtFirst(level, new(PrecisionInput(_precision.Value) / 100f));
        // An Undo of the Load brings these parts back, so no later part may take their identities.
        _nextId = new(Math.Max(_nextId.Value, nextId.Value));
        // A kept machine carries the revision of an earlier visit.
        return machine with { Revision = World.Construction.Revision };
    }

    private void PresentLoaded(WorkshopConstruction previous)
    {
        PresentAsStep(previous, "Load");
        KeepLevel();
        _status.Text = _undo.Count > 0 && _undo[^1] == previous && !IsAsAtFirst(previous) ? $"Loaded. {BringsBack}" : "Loaded.";
        if (NotWritten(previous.Puzzle.Id) is { } notWritten) _status.Text += " " + notWritten;
    }

    /// <summary>Says that nothing was saved, and what Load does if the player has a save. No other press waits for that second answer, which comes
    /// too late once something else is said.</summary>
    private void RefuseEmptySave() => _ = UnwaitedAsync(SayEmptyAsync);

    private async Task SayEmptyAsync()
    {
        SayNotDone(EmptyNotSaved);
        var said = _status.Said;
        if (await _keeper.HasOwnSaveAsync() && !_workshopUiRemoved && _status.Said == said) SayNotDone($"{EmptyNotSaved} Load opens what you saved before.");
    }

    /// <summary>What the page tells of its own accord, asked in every frame.</summary>
    private void TellNews()
    {
        if (!ShowsRefusal) TellFallenParts();
        TellKeeping();
    }

    /// <summary>How long words stand on the status line before news that the player did not ask for may take their place.</summary>
    private static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(8);
    /// <summary>What was said last, and since when it stands there.</summary>
    private (int Said, long Since) _stands = (-1, 0);

    /// <summary>Tells once of each machine that the browser does not keep, also in a level that the player has left. What only
    /// says what can be done next comes back by itself and gives way at once; any other words stay until he has had time to read them.</summary>
    private void TellKeeping()
    {
        if (_stands.Said != _status.Said) _stands = (_status.Said, KeepingClock.GetTimestamp());
        if (!_line.IsEmpty || _keeper.NotKept(World.Construction.Puzzle.Id, untold: true) is not { } level) return;
        if ((_status.Text != BuildStatus || _status.Text == _openingWords) && KeepingClock.GetElapsedTime(_stands.Since) < ReadingTime) return;
        _status.Text = WordsOfLoss(level);
        _keeper.Told(level);
    }

    private string WordsOfLoss(PuzzleId level) =>
        level == World.Construction.Puzzle.Id ? WorkshopRejectionWords.NotKept : WorkshopRejectionWords.NotKeptIn(level);

    /// <summary>What a reload loses, here or in a level that the player has left. Null when his machines are kept.</summary>
    private string? LostByReload => _keeper.StateOf(World.Construction.Puzzle.Id) is not (Keeping.Kept or Keeping.Unwritten) ? WorkshopRejectionWords.NotKept
        : _keeper.NotKept(World.Construction.Puzzle.Id, untold: false) is { } level ? WordsOfLoss(level) : null;
}
