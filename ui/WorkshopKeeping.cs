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
    private const string Saved = "Saved. Load shows all your saves.", LoadedInPart = "Loaded, but not everything can be shown. Reload the page.",
        MachineStays = "Your machine stays as it is.";
    // Another tab may have left it, so these words hold for both.
    private const string AsLeft = "Your last machine here is back.", BringsBack = "Undo brings your machine back.",
        FetchingMachine = "Fetching your machine from this browser. One moment.";

    private MachineKeeper _keeper = null!;
    private WorkshopButton _startAgain = null!;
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
        _keeper.Keep(new(machine, new(Math.Max(_nextId.Value, after))));
        KeepLevel();
    }

    /// <summary>Remembers the level on the bench as the one that a reload opens.</summary>
    private void KeepLevel()
    {
        _keeper.Open(World.Construction.Puzzle.Id);
        Keep(UnwaitedAsync(_keeper.WriteAsync));
    }

    /// <summary>Puts another machine on the bench, and with it where that one is kept.</summary>
    private async Task<Submission> PutOnBench(WorkshopConstruction machine, RefusedRequest request, BenchKept bench)
    {
        var (before, revision) = (_keeper.Bench, World.Construction.Revision);
        _keeper.Bench = bench;
        var sent = await SubmitInTurn(machine, request);
        // The machine may be on the bench even if the page could not show all of it.
        if (!sent.Applied && World.Construction.Revision == revision) _keeper.Bench = before;
        // The list has the machines that are not on the bench.
        else if (bench.Place != before.Place) CloseSaves();
        return sent;
    }

    /// <summary>The boundary of work whose failure nobody else hears: what is asked of the browser's store while the page goes on, and each
    /// turn of the two lines.</summary>
    private async Task UnwaitedAsync(Func<Task> work)
    {
        try { await work(); }
        catch (Exception error) { HandlerFailed(nameof(UnwaitedAsync), error); }
    }

    /// <summary>Reads a machine that the browser has stored; null when this game cannot open it. Whatever is wrong with it, the level and the
    /// list of saves still open, so nothing stored can shut a player out.</summary>
    private WorkshopSavedConstruction? ReadKept(string stored)
    {
        try
        {
            var kept = WorkshopSaveCodec.DecodeStored(_core.Codecs.Commands, _core.Supply, _bundle, World.Registry.Elements, stored);
            if (!_puzzleChoices.Contains(kept.Construction.Puzzle.Id) || !kept.Construction.Settings.SameCadence(World.Construction.Settings))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.SaveSettingsMismatch, "The stored machine is of an unknown level or another cadence.");
            return kept;
        }
        catch (Exception error)
        {
            WorkshopUiFailure.Report(error, Diagnostics, RefusedRequest.Kept);
            return null;
        }
    }

    /// <summary>Opens the level that was open last, or the first lesson in a browser that names none.</summary>
    private async Task<bool> OpenLastAsync()
    {
        var (last, kept) = await Fetched(_keeper.ReadLastAsync(_puzzleChoices));
        if (await OpenLevelAsync(last, kept)) return true;
        if (!_workshopUiRemoved && kept.State != KeptState.Nothing)
        {
            // The bench is empty, and the machine is not lost.
            _openingWords = WorkshopRejectionWords.NotFetched;
            SayNotDone($"{_status.Text} {WorkshopRejectionWords.NotFetched}");
        }
        return false;
    }

    /// <summary>Waits for the browser. After a second the player reads what the page waits for.</summary>
    private async Task<T> Fetched<T>(Task<T> kept)
    {
        if (await Task.WhenAny(kept, Task.Delay(SlowFetch, KeepingClock)) != kept && !_workshopUiRemoved)
        {
            _status.Say(FetchingMachine);
            if (OperatingSystem.IsBrowser()) await BrowserWorkshopStartup.FetchingMachine();
        }
        return await kept;
    }

    private async Task<bool> OpenLevelAsync(PuzzleId level, KeptMachine kept)
    {
        if (_workshopUiRemoved || !await ShowLevelAsync(level, kept)) return false;
        KeepLevel();
        return true;
    }

    /// <summary>Puts the kept machine of a level on the bench, or the level as it is at first, and says which it is.</summary>
    private async Task<bool> ShowLevelAsync(PuzzleId level, KeptMachine kept)
    {
        var news = kept.State switch
        {
            KeptState.Unreadable => WorkshopRejectionWords.KeptFromElsewhere,
            KeptState.NoAnswer => WorkshopRejectionWords.NotFetched,
            KeptState.NoStore => WorkshopRejectionWords.NotKept,
            KeptState.Nothing or KeptState.Machine => null,
            _ => throw new ArgumentOutOfRangeException(nameof(kept), kept.State, "Not a state of a kept machine.")
        };
        if (kept.Place is { Machine: var machine } place)
        {
            var sent = await PutOnBench(machine.Construction, RefusedRequest.Kept, new(place, IsItsOwn: false));
            if (sent.Applied)
            {
                _nextId = new(Math.Max(_nextId.Value, machine.NextBodyId.Value));
                PresentLevel(StandsAsAtFirst ? null : AsLeft, withTask: false);
                return true;
            }
            if (sent.NotThisMachine is null) return false;
            news = sent.NotThisMachine;
        }
        var (first, nextId) = AsAtFirst(level, new(PrecisionInput(_precision.Value) / 100f));
        // The bench is empty when the game starts, and so is the free workshop at first.
        if (!level.IsAuthored && !World.Construction.Puzzle.Id.IsAuthored && StandsAsAtFirst) _keeper.Bench = default;
        else if (!(await PutOnBench(first, RefusedRequest.Lesson, default)).Applied) return false;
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
            : new(now.Revision, now.Settings with { RunLength = RunLength.Default }, WorkshopInstances.Empty,
                Atmosphere: PuzzleCatalogue.AtmosphereAtFirst(level)), new(_nextId.Value + count));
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
        var level = machine.Puzzle.Id;
        if (machine.Connections.Count > 0 || machine.Atmosphere != PuzzleCatalogue.AtmosphereAtFirst(level)) return false;
        var count = level.IsAuthored ? PuzzleCatalogue.Definition(level).Placements.Length : 0;
        if (machine.Instances.Count != count || count == 0) return machine.Instances.Count == count;
        // The parts of a level have identities in a row, so the machine's first one gives those that they would have.
        return PuzzleCatalogue.Create(_core.Supply, _bundle, level, machine.Revision, machine.Settings, machine.Instances[0].Id, machine.Puzzle.Precision)
            .Instances.Equals(machine.Instances);
    }

    private void StartAgain() => AskAfterStrand(ToBuild(new(nameof(StartAgain), _ => StartAgainAsync())));

    /// <summary>Puts the level back as it was at first, as one step of Undo.</summary>
    private async Task<bool> StartAgainAsync()
    {
        if (StandsAsAtFirst) return true;
        var (first, nextId) = AsAtFirst(World.Construction.Puzzle.Id, World.Construction.Puzzle.Precision);
        if (!await ExchangeAsync(new(first, nextId), RefusedRequest.StartAgain, default, "Start again")) return false;
        _status.Text = $"Started again. {BringsBack}";
        return true;
    }

    /// <summary>What replaced a machine as a whole.</summary>
    /// <param name="By">The button that did it.</param>
    /// <param name="Bench">Where the machine that Undo brings back is kept.</param>
    private readonly record struct Exchange(string By, BenchKept Bench);

    /// <summary>By the revision of the machine that Undo brings back.</summary>
    private readonly Dictionary<ConstructionRevision, Exchange> _exchanges = [];

    /// <summary>Replaces the machine on the bench by a whole other one, also of another level, as one step of Undo after the older ones.</summary>
    private async Task<bool> ExchangeAsync(WorkshopSavedConstruction next, RefusedRequest request, BenchKept bench, string by)
    {
        CancelPosePreview();
        var (previous, before) = (World.Construction, _keeper.Bench);
        var sent = await PutOnBench(next.Construction, request, bench);
        if (World.Construction.Revision != previous.Revision) _nextId = new(Math.Max(_nextId.Value, next.NextBodyId.Value));
        if (!sent.Applied) return false;
        PresentWithUndo();
        if (!MachinePlace.AreSame(previous, World.Construction))
        {
            _exchanges[previous.Revision] = new(by, before);
            PushUndo(previous);
        }
        RefreshRecoveryControls();
        return true;
    }

    /// <summary>Shows another machine whose exchange Undo takes back, so the older steps stay.</summary>
    private void PresentWithUndo()
    {
        var (steps, olderGone) = (_undo.ToArray(), _olderStepsGone);
        PresentOtherMachine();
        _undo.AddRange(steps);
        _olderStepsGone = olderGone;
    }

    /// <summary>What the page tells of its own accord, asked in every frame.</summary>
    private void TellNews()
    {
        if (!ShowsRefusal) TellFallenParts();
        NoteWhatStands();
        NoteRest();
        if (!ShowsRefusal) TellGoal();
        if (_ringed != Marked) ShowRing();
        NoteWhatStands();
        TellKeeping();
    }

    private void NoteWhatStands()
    {
        if (_stands.Said != _status.Said) _stands = (_status.Said, KeepingClock.GetTimestamp());
    }

    /// <summary>How long words stand on the status line before news that the player did not ask for may take their place.</summary>
    private static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(8);
    /// <summary>What was said last, and since when it stands there.</summary>
    private (int Said, long Since) _stands = (-1, 0);

    /// <summary>What the browser answered to Saves and Deletes, in the order of its answers. The words are chosen when they are said, because the
    /// bench may have changed by then; null when there is nothing left to say.</summary>
    private readonly Queue<(Func<string?> Words, bool IsDone)> _lateAnswers = [];
    /// <summary>The machines that the player has saved and not been told of, in the order of the presses, which is that of the answers too.</summary>
    private readonly Queue<WorkshopConstruction> _untoldSaves = [];

    /// <summary>How much the status line had said when the player last asked the browser for something. The answer may follow those words at
    /// once.</summary>
    private int _askedBrowser = -1;

    /// <summary>Says the next late answer that has something to say. False when none has.</summary>
    private bool TellLateAnswer()
    {
        while (_lateAnswers.TryDequeue(out var answer))
        {
            if (answer.Words() is not { } words) continue;
            if (answer.IsDone) _status.Say(words);
            else SayNotDone(words);
            return true;
        }
        return false;
    }

    /// <summary>What became of the oldest Save that the player has not been told of. Only the newest one is about the machine on the bench, if that is
    /// still the same. An older one that worked, or whose machine was saved again, says nothing.</summary>
    private string? WordsOfNextSave(SaveAnswer answer)
    {
        var (machine, isStored) = (_untoldSaves.Dequeue(), answer is SaveAnswer.Stored or SaveAnswer.SavedAlready);
        if (_untoldSaves.Count > 0)
        {
            return isStored || _untoldSaves.Any(newer => MachinePlace.AreSame(newer, machine)) ? null
                : answer == SaveAnswer.NoAnswer ? "The browser did not answer an earlier Save. Look in Load whether it worked."
                : "An earlier Save did not work: this browser did not store that machine.";
        }
        if (MachinePlace.AreSame(machine, World.Construction))
        {
            return answer switch
            {
                SaveAnswer.Stored => Saved,
                SaveAnswer.SavedAlready => "This machine is saved already.",
                SaveAnswer.NoAnswer => "The browser does not answer. Look in Load whether your machine was saved.",
                SaveAnswer.Refused => "This browser did not save your machine.",
                _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Not an answer to Save.")
            };
        }
        var (level, isHere) = (machine.Puzzle.Id, machine.Puzzle.Id == World.Construction.Puzzle.Id);
        var save = isHere ? "your last Save" : $"your last Save in {WorkshopRejectionWords.NameOf(level)}";
        return isStored ? isHere ? "Saved, without what you changed since." : $"Y{save[1..]} worked. Load shows all your saves."
            : answer == SaveAnswer.NoAnswer ? $"The browser does not answer. Look in Load whether {save} worked."
            : $"Y{save[1..]} did not work: this browser did not store that machine.";
    }

    /// <summary>Tells the late answers of the browser, and once of each machine that it does not keep, also in a level that the player has left.
    /// Nothing is told while a press is not wholly over, because its own words would wipe it. What only says what can be done next comes back by
    /// itself and gives way at once, as do the words that an answer was asked under; any others stay until he has had time to read them.</summary>
    private void TellKeeping()
    {
        var lost = _keeper.NotKept(World.Construction.Puzzle.Id, untold: true);
        if (!_line.IsEmpty || (lost is null && _lateAnswers.Count == 0)) return;
        var givesWay = (_status.Text == BuildStatus && _status.Text != _openingWords) || (_lateAnswers.Count > 0 && _status.Said == _askedBrowser);
        if (!givesWay && KeepingClock.GetElapsedTime(_stands.Since) < ReadingTime) return;
        if (TellLateAnswer() || lost is not { } level) return;
        _status.Say(WordsOfLoss(level));
        _keeper.Told(level);
    }

    private string WordsOfLoss(PuzzleId level) =>
        level == World.Construction.Puzzle.Id ? WorkshopRejectionWords.NotKept : WorkshopRejectionWords.NotKeptIn(level);

    /// <summary>What a reload loses, here or in a level that the player has left. Null when his machines are kept.</summary>
    private string? LostByReload => _keeper.NotKept(World.Construction.Puzzle.Id, untold: false) is { } level ? WordsOfLoss(level) : null;
}
