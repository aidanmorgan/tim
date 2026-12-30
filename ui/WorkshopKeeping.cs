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
    /// <summary>The failure that the player has read about. It is told once, and again only after keeping has worked.</summary>
    private Exception? _toldFailure;
    private (ConstructionRevision Revision, bool Is)? _asAtFirst;

    private static readonly TimeSpan SlowFetch = TimeSpan.FromSeconds(1);
    /// <summary>Limits how long a level waits for the browser, and says when the player hears what it waits for.</summary>
    internal TimeProvider KeepingClock { get; set; } = TimeProvider.System;

    private MachineKeeper Keeper() =>
        new(SaveStore, machine => WorkshopSaveCodec.Encode(_core.Supply, _bundle, machine), ReadKept, KeepingClock, Diagnostics);

    private bool Keeps => _keeper.Failure is null && _keeper.Knows(World.Construction.Puzzle.Id);

    /// <summary>Keeps the machine on the bench after an accepted request. A level that was only opened is as the browser has it already.</summary>
    private void KeepMachine(RefusedRequest request)
    {
        if (request is RefusedRequest.Lesson or RefusedRequest.Kept) return;
        var machine = World.Construction;
        var after = machine.Instances.Count == 0 ? 1 : checked(machine.Instances.Max(part => part.Id.Value) + 1);
        _keeper.Keep(machine.Puzzle.Id, new(machine, new(Math.Max(_nextId.Value, after))));
        _ = WriteKeptAsync();
    }

    /// <summary>Remembers the level on the bench as the one that a reload opens.</summary>
    private void KeepLevel()
    {
        _keeper.Open(World.Construction.Puzzle.Id);
        _ = WriteKeptAsync();
    }

    private async Task WriteKeptAsync()
    {
        try { await _keeper.WriteAsync(); }
        catch (Exception error) { HandlerFailed(nameof(WriteKeptAsync), error); }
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
        if (!_keeper.Knows(World.Construction.Puzzle.Id))
        {
            _openingWords = WorkshopRejectionWords.NotFetched;
            SayNotDone($"{_status.Text} {WorkshopRejectionWords.NotFetched}");
        }
        return false;
    }

    /// <summary>Puts the kept machine of a level on the bench, or the level as it is at first, and says which it is.</summary>
    private async Task<bool> ShowLevelAsync(PuzzleId level, KeptMachine kept)
    {
        var news = kept.State switch
        {
            KeptState.Unreadable => WorkshopRejectionWords.KeptFromElsewhere,
            KeptState.NoAnswer => WorkshopRejectionWords.NotFetched,
            KeptState.NoStore => NewsOfKeeping(),
            _ => null
        };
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
            news = why;
        }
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
        if (!_keeper.Knows(previous.Puzzle.Id)) _status.Text += " " + WorkshopRejectionWords.NotFetched;
    }

    /// <summary>Says that nothing was saved, and what Load does if the player has a save.</summary>
    private async Task<bool> SayEmptyAsync()
    {
        SayNotDone(EmptyNotSaved);
        if (await _keeper.HasOwnSaveAsync() && !_workshopUiRemoved) SayNotDone($"{EmptyNotSaved} Load opens what you saved before.");
        return true;
    }

    /// <summary>Tells once that the browser does not keep the machine, when nothing else is being said.</summary>
    private void TellKeeping()
    {
        if (_line.IsEmpty && NewsOfKeeping() is { } news) _status.Text = news;
    }

    /// <summary>What the player must hear about keeping and has not heard yet.</summary>
    private string? NewsOfKeeping()
    {
        if (ReferenceEquals(_keeper.Failure, _toldFailure)) return null;
        _toldFailure = _keeper.Failure;
        return _toldFailure is null ? null : WorkshopRejectionWords.NotKept;
    }
}
