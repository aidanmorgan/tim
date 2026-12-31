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
        EmptyNotSaved = "The bench is empty, so nothing was saved.", MachineStays = "Your machine stays as it is.",
        UntouchedNotSaved = "This level is as it was at first, so nothing was saved.";
    private const string AsLeft = "Your machine is as you left it.", AsLeftInOtherTab = "Your machine is as you left it in another tab.",
        BringsBack = "Undo brings your machine back.",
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
        new(SaveStore, machine => WorkshopSaveCodec.Encode(_core.Supply, _bundle, machine), (level, stored) => ReadKept(level, stored), KeepingClock, Diagnostics);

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

    /// <summary>Reads what the browser has kept of a level, or what the player has saved. Whatever is wrong with it, the level still opens, so
    /// nothing stored can shut a player out.</summary>
    /// <param name="level">Null for the player's own save, which may be of any level.</param>
    private KeptMachine ReadKept(PuzzleId? level, string stored)
    {
        try
        {
            var kept = WorkshopSaveCodec.DecodeStored(_core.Codecs.Commands, _core.Supply, _bundle, World.Registry.Elements, stored);
            if (kept.Construction.Puzzle.Id != (level ?? kept.Construction.Puzzle.Id) ||!kept.Construction.Settings.SameCadence(World.Construction.Settings))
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
                _keeper.Shown(level, noRoom: false);
                _nextId = new(Math.Max(_nextId.Value, kept.Machine.NextBodyId.Value));
                var notWritten = NotWritten(level);
                PresentLevel(notWritten ?? (kept.ByOtherTab ? AsLeftInOtherTab : StandsAsAtFirst ? null : AsLeft), withTask: false);
                if (notWritten is not null) _keeper.Told(level);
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

    /// <param name="By">The button that exchanged one whole machine for another.</param>
    /// <param name="Replaced">What the other level had, when the new machine came with its own level.</param>
    private readonly record struct Exchange(string By, WorkshopSavedConstruction? Replaced);

    /// <summary>By the revision of the machine that Undo brings back.</summary>
    private readonly Dictionary<ConstructionRevision, Exchange> _exchanges = [];

    /// <summary>Shows a whole machine that took the place of another, as one step of Undo after the older ones.</summary>
    private void PresentAsStep(WorkshopConstruction previous, string by, WorkshopSavedConstruction? replaced = null)
    {
        PresentWithSteps();
        if (previous with { Revision = World.Construction.Revision } != World.Construction)
        {
            _exchanges[previous.Revision] = new(by, replaced);
            PushUndo(previous);
        }
        RefreshRecoveryControls();
    }

    private void PresentWithSteps()
    {
        var steps = _undo.ToArray();
        PresentOtherMachine();
        _undo.AddRange(steps);
        RefreshRecoveryControls();
    }

    /// <summary>Finishes the Undo of a whole exchange. The level that a Load came with gets back what it had.</summary>
    /// <returns>The words; null when this step was a single change.</returns>
    private string? UndoExchange(WorkshopConstruction step)
    {
        if (!_exchanges.Remove(step.Revision, out var exchange)) return null;
        _ownSaves = [];
        var words = $"Undone: {exchange.By}.";
        if (exchange.Replaced is not { } replaced) return words;
        PresentWithSteps();
        _keeper.Keep(replaced.Construction.Puzzle.Id, replaced);
        KeepLevel();
        return NotWritten(World.Construction.Puzzle.Id) is { } notWritten ? $"{words} {notWritten}" : words;
    }

    /// <summary>What a Load into another level than the one on the bench replaces there; null in the same level. Where the browser gives no machine,
    /// it is the level as at first.</summary>
    private async Task<KeptMachine?> ReplacedInAsync(PuzzleId level)
    {
        if (World.Construction.Puzzle.Id == level) return null;
        var kept = await Fetched(_keeper.ReadAsync(level));
        if (kept.State == KeptState.Machine) return kept;
        var (machine, nextId) = AsAtFirst(level, new(PrecisionInput(_precision.Value) / 100f));
        return kept with { Machine = new(machine, nextId) };
    }

    /// <param name="save">The stored text of the machine that is on the bench now.</param>
    private void PresentLoaded(WorkshopConstruction previous, KeptMachine? replaced, string save)
    {
        PresentAsStep(previous, "Load", replaced?.Machine);
        _ownSaves = [save];
        KeepLevel();
        var undoes = _undo.Count > 0 && _undo[^1] == previous && !IsAsAtFirst(previous);
        var words = "Loaded." + replaced switch
        {
            null => undoes ? $" {BringsBack}" : "",
            { State: KeptState.Unreadable } => " This replaced a machine that could not be opened. Undo brings back everything else as it was.",
            { ByOtherTab: true } => " This replaced your machine from another tab. Undo brings back everything as it was.",
            _ => " Undo brings back everything as it was."
        };
        _status.Text = NotWritten(World.Construction.Puzzle.Id) is { } notWritten ? $"{words} {notWritten}" : words;
    }

    /// <summary>The stored texts of the save that the machine on the bench goes on from: the player saved it or loaded it here. There are more after a
    /// write without an answer, which may still arrive.</summary>
    private string[] _ownSaves = [];

    /// <summary>The question whether Save may replace another machine. It holds for this save and this machine.</summary>
    /// <param name="Said">The count of the status line while the question stands. Once the line has said something else, the question is over.</param>
    private readonly record struct SaveQuestion(string Stored, ConstructionRevision Machine, long Since, int Said)
    {
        public bool Is(string stored, ConstructionRevision machine) => Stored == stored && Machine == machine;
    }

    private SaveQuestion? _asked;
    /// <summary>A press that comes sooner was made before the player could have read the question.</summary>
    private static readonly TimeSpan ReadsQuestion = TimeSpan.FromSeconds(1);

    private SaveQuestion? QuestionStanding => _asked is { } asked && asked.Said == _status.Said ? asked : null;

    /// <summary>The question that a press on Save answers if it is made now. The press decides this, and not the browser, which may answer much
    /// later.</summary>
    private SaveQuestion? AnsweredNow => QuestionStanding is { } asked && KeepingClock.GetElapsedTime(asked.Since) >= ReadsQuestion ? asked : null;

    /// <summary>What the page says in a frame about its own work does not end the question of Save. What the player does ends it, and so does
    /// news (<see cref="TellKeeping"/>), which takes the question away.</summary>
    private void RefreshBesideTheQuestion()
    {
        var stands = QuestionStanding is not null;
        RefreshPhysicsObservation();
        if (stands && _asked is { } asked) _asked = asked with { Said = _status.Said };
    }

    /// <summary>There is one save. Before another machine than its own newer state replaces it, the player is asked, and a second press on Save
    /// is his answer.</summary>
    /// <param name="answered">The question that this press answers.</param>
    /// <returns>The stored text that the machine may replace, or null when nothing is to be stored now.</returns>
    private async Task<string?> AsksFirstAsync(SaveQuestion? answered)
    {
        var stored = await MachineKeeper.InTime(SaveStore.Load(StoredPlace.OwnSave), KeepingClock);
        if (_workshopUiRemoved) return null;
        var machine = World.Construction.Revision;
        if (stored.Length == 0 || _ownSaves.Contains(stored) || answered?.Is(stored, machine) == true || QuestionOf(stored) is not { } question) return stored;
        var again = QuestionStanding is { } standing && standing.Is(stored, machine) ? standing : (SaveQuestion?)null;
        SayNotDone(again is null ? question : $"Nothing is saved yet. {question}");
        _asked = new(stored, machine, again?.Since ?? KeepingClock.GetTimestamp(), _status.Said);
        return null;
    }

    /// <summary>The writes of the player's save that the browser has not answered. Each may still arrive.</summary>
    private Task[] _ownWrites = [];

    /// <summary>Stores the machine as the player's save. A save that another tab stores after the look is not replaced: the player is asked about
    /// that one too.</summary>
    /// <returns>False when he was asked instead.</returns>
    private async Task<bool> StoreOwnAsync(SaveQuestion? answered)
    {
        var bytes = WorkshopSaveCodec.Encode(_core.Supply, _bundle, new(World.Construction, _nextId));
        var text = Convert.ToBase64String(bytes);
        while (await AsksFirstAsync(answered) is { } replaced)
        {
            var write = SaveStore.Save(StoredPlace.OwnSave, bytes, [replaced]);
            (_ownWrites, _ownSaves) = ([.. _ownWrites.Where(earlier => !earlier.IsCompleted), write], [.. _ownSaves, text]);
            if (!await MachineKeeper.InTime(write, KeepingClock)) continue;
            _ownSaves = [text];
            return true;
        }
        return false;
    }

    /// <summary>What the player reads when a Save fails. While a write has no answer, nobody knows whether the earlier save stays.</summary>
    private string NotSaved(string failure) => _ownWrites.All(write => write.IsCompleted) ? $"Not saved. An earlier save stays as it was. {failure}"
        : "It is not clear whether this machine was saved: the browser does not answer. Press Save again.";

    /// <summary>What to ask before this save is replaced; null when the player loses nothing by it.</summary>
    private string? QuestionOf(string stored)
    {
        const string There = "There is already a saved machine", Replaces = "Press Save again to replace it with this one.";
        if (stored == IWorkshopSaveStore.Unreadable) return $"{There}. {WorkshopRejectionWords.SaveDamaged} {Replaces}";
        var read = ReadKept(null, stored);
        if (read.State != KeptState.Machine) return $"{There}. {WorkshopRejectionWords.SaveFromElsewhere} {Replaces}";
        var saved = read.Machine.Construction;
        return saved with { Revision = World.Construction.Revision } == World.Construction || IsAsAtFirst(saved) ? null
            : $"{There}, in {WorkshopRejectionWords.NameOf(saved.Puzzle.Id)}. {Replaces} Load opens it.";
    }

    /// <summary>Says that nothing was saved, and what Load does if the player has a save. No other press waits for that second answer, which comes
    /// too late once something else is said.</summary>
    private void RefuseSave() => _ = UnwaitedAsync(SayNotSavedAsync);

    private async Task SayNotSavedAsync()
    {
        var words = World.Construction.Instances.Count == 0 ? EmptyNotSaved : UntouchedNotSaved;
        SayNotDone(words);
        var said = _status.Said;
        if (await _keeper.HasOwnSaveAsync() && !_workshopUiRemoved && _status.Said == said) SayNotDone($"{words} Load opens what you saved before.");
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
        _status.Text = (level == World.Construction.Puzzle.Id ? NotWritten(level) : null) ?? WordsOfLoss(level);
        _asked = null;
        _keeper.Told(level);
    }

    private string WordsOfLoss(PuzzleId level)
    {
        var here = level == World.Construction.Puzzle.Id;
        if (_keeper.StateOf(level) is Keeping.Overtaken or Keeping.OvertakenAndTold)
            return WorkshopRejectionWords.ChangedInOtherTab(here ? "here" : $"in {WorkshopRejectionWords.NameOf(level)}");
        return here ? WorkshopRejectionWords.NotKept : WorkshopRejectionWords.NotKeptIn(level);
    }

    /// <summary>What a reload loses, here or in a level that the player has left. Null when his machines are kept.</summary>
    private string? LostByReload => _keeper.StateOf(World.Construction.Puzzle.Id) is not (Keeping.Kept or Keeping.Unwritten) ? WordsOfLoss(World.Construction.Puzzle.Id)
        : _keeper.NotKept(World.Construction.Puzzle.Id, untold: false) is { } level ? WordsOfLoss(level) : null;
}
