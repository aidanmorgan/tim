using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What became of a level's machine. <see cref="NoAnswer"/>: the browser may have one, but does not give it. <see cref="NoStore"/>: it
/// has refused everything since the page was opened, which is said once.</summary>
internal enum KeptState { Nothing, Machine, Unreadable, NoAnswer, NoStore }

/// <summary>What the browser has kept of one level.</summary>
internal readonly record struct KeptMachine(KeptState State, MachinePlace? Place = null);

/// <summary>What became of a machine that the player puts away.</summary>
internal enum SaveAnswer { Stored, SavedAlready, Refused, NoAnswer }

/// <summary>What became of saves that the player deletes. <see cref="NoAnswer"/>: the browser may still do it.</summary>
internal enum DeleteAnswer { Deleted, Refused, NoAnswer }

/// <summary>One machine in the browser's storage: a save of the player, or one that the page keeps, which is written anew with each of its
/// changes.</summary>
internal sealed class MachinePlace(StoredPlace at)
{
    public StoredPlace At { get; } = at;
    /// <summary>The number under which its last state is stored; null when none is.</summary>
    public int? Entry { get; set; }
    /// <summary>The last write. The browser may still carry it out after the page has stopped waiting for it.</summary>
    public Task<int>? Sent { get; set; }
    /// <summary>What is to be written, a new one for each change.</summary>
    public Func<byte[]>? Bytes { get; set; }
    /// <summary>Whether the last write failed.</summary>
    public bool IsRefused { get; set; }
    public WorkshopSavedConstruction Machine { get; set; }

    public bool Holds(WorkshopConstruction machine) => AreSame(Machine.Construction, machine);

    /// <summary>Whether two machines are the same, however many changes led to each.</summary>
    public static bool AreSame(WorkshopConstruction one, WorkshopConstruction other) => one with { Revision = other.Revision } == other;
}

/// <summary>Where the machine on the bench is kept.</summary>
/// <param name="IsItsOwn">The place was made for it, so its changes are written there. Otherwise the machine was brought from there, and gets a
/// place of its own with its first change.</param>
internal readonly record struct BenchKept(MachinePlace? Place, bool IsItsOwn);

/// <summary>A machine in the list of saves, as it was when the list was fetched, and its number then.</summary>
internal sealed record SavedRow(MachinePlace Place, int Entry, WorkshopSavedConstruction Machine, DateTimeOffset Time);

/// <summary>The machines that the player can load, the newest first, and the numbers of those that this game cannot open. The one on the bench
/// is not a machine to load, so where it is kept is left out.</summary>
internal sealed record SavedMachines(ImmutableArray<SavedRow> Rows, ImmutableArray<int> Unreadable);

/// <summary>Keeps in the browser the machines of each level, which level was open last and which lessons are solved. The page never waits for
/// a write: one is under way at a time, and the machine of a level that changed last is written last. A write that fails holds up no other
/// and is tried again at the next change.</summary>
/// <param name="read">Reads a stored machine; null when this game cannot open it.</param>
internal sealed class MachineKeeper(IWorkshopSaveStore store, Func<WorkshopSavedConstruction, byte[]> encode,
    Func<string, WorkshopSavedConstruction?> read, TimeProvider clock, IWorkshopDiagnostics diagnostics)
{
    private static readonly TimeSpan AnswersWithin = TimeSpan.FromSeconds(10);

    /// <summary>The kept places that this page has made or read, so that each is one place however often it is read.</summary>
    private readonly List<MachinePlace> _known = [];
    /// <summary>What the browser does not have yet, in the order of the last change.</summary>
    private readonly List<MachinePlace> _unwritten = [];
    /// <summary>What changed last in each level: the machine that a reload has to bring.</summary>
    private readonly Dictionary<StoredPlace, MachinePlace> _newest = [];
    /// <summary>The levels whose newest machine could not be written, and whether the player has been told.</summary>
    private readonly Dictionary<StoredPlace, bool> _refused = [];
    /// <summary>What this round of writes could not write.</summary>
    private readonly HashSet<MachinePlace> _tried = [];
    /// <summary>The last Save of the player: one is under way at a time, so that each knows of the ones before it.</summary>
    private Task _saving = Task.CompletedTask;
    private readonly MachinePlace _openLevel = new(StoredPlace.OpenLevel);
    /// <summary>Both are asked for at once, so that the answers come while the game starts.</summary>
    private readonly (Task<PuzzleId?> Level, Task<ImmutableArray<StoredEntry>> Machine) _last = FetchLast(store);
    private PuzzleId? _open;
    private bool _writes, _answered, _noStore;

    /// <summary>Set before another machine comes to the bench, so that its first write finds its place.</summary>
    public BenchKept Bench { get; set; }

    /// <summary>Keeps the machine on the bench. One that was brought from a kept place and is not changed only becomes the newest one there.</summary>
    public void Keep(WorkshopSavedConstruction machine)
    {
        if (Bench.Place is not { } place || (!Bench.IsItsOwn && !place.Holds(machine.Construction)))
        {
            _known.Add(place = new(StoredPlace.MachineOf(machine.Construction.Puzzle.Id)));
            Bench = new(place, IsItsOwn: true);
        }
        place.Machine = machine;
        Change(place, () => encode(machine));
    }

    /// <summary>Remembers the level that a reload opens.</summary>
    public void Open(PuzzleId level)
    {
        if (_open == level) return;
        _open = level;
        Change(_openLevel, () => BytesOf(level));
    }

    /// <summary>Remembers that the player has solved this lesson. Each lesson has an entry of its own, so that no tab takes a tick from
    /// another.</summary>
    public void Solved(PuzzleId level) => Change(new(StoredPlace.SolvedLesson), () => BytesOf(level));

    /// <summary>The lessons that the player has solved; none when the browser does not give them.</summary>
    public async Task<ImmutableArray<PuzzleId>> SolvedAsync()
    {
        var stored = store.Load(StoredPlace.SolvedLesson);
        return await FailureOf(stored) is null ? [.. (await stored).Select(entry => LevelOf(entry.Bytes)).OfType<PuzzleId>()] : [];
    }

    private void Change(MachinePlace place, Func<byte[]> bytes)
    {
        place.Bytes = bytes;
        _newest[place.At] = place;
        _unwritten.Remove(place);
        _unwritten.Add(place);
    }

    /// <summary>A level whose machine could not be written, though the player may have left it: this one, if it is one of them.</summary>
    /// <param name="untold">Only one of which the player has not been told.</param>
    public PuzzleId? NotKept(PuzzleId first, bool untold)
    {
        var levels = _refused.Where(at => at.Key.Kind == StoredKind.KeptMachine && !(untold && at.Value)).Select(at => at.Key.Level).ToArray();
        return levels.Contains(first) || (_noStore && !untold) ? first : levels.Length > 0 ? levels[0] : null;
    }

    /// <summary>The player reads now that this level's machine is not kept.</summary>
    public void Told(PuzzleId level) => _refused[StoredPlace.MachineOf(level)] = true;

    /// <summary>Writes what is not written yet, each once, unless a write is under way, which goes on with it.</summary>
    public async Task WriteAsync()
    {
        _tried.Clear();
        if (_writes) return;
        _writes = true;
        try
        {
            while (_unwritten.Find(place => !_tried.Contains(place)) is { Bytes: { } bytes } place)
            {
                if (place.Sent is { IsCompletedSuccessfully: true } late) place.Entry = await late;
                var stored = place.Sent = SendAsync(place, bytes);
                // The first failure is enough for the log until a write has worked.
                var failed = await FailureOf(stored, isNews: !place.IsRefused) is not null;
                place.IsRefused = failed;
                var newest = _newest[place.At];
                if (failed)
                {
                    _tried.Add(place);
                    // Of a browser that has no store at all the player has read already.
                    if (newest == place) _refused.TryAdd(place.At, _noStore);
                    continue;
                }
                place.Entry = await stored;
                if (place.Bytes == bytes) _unwritten.Remove(place);
                if (newest == place) _refused.Remove(place.At);
                // An older machine that could be written only now stands before the newest one, which goes there again.
                else if (!_unwritten.Contains(newest)) _unwritten.Add(newest);
            }
        }
        finally { _writes = false; }
    }

    private async Task<int> SendAsync(MachinePlace place, Func<byte[]> bytes) => await store.Save(place.At, bytes(), place.Entry);

    public async Task<KeptMachine> ReadAsync(PuzzleId level)
    {
        if (_newest.TryGetValue(StoredPlace.MachineOf(level), out var newer) && _unwritten.Contains(newer)) return new(KeptState.Machine, newer);
        var stored = NewestAsync(store, level);
        return await FoundAsync(level, stored, await FailureOf(stored));
    }

    /// <summary>The level of these that was open last and its machine; the first one where the browser names none. The name and the machine share
    /// one wait. If the browser does not answer which level it was, its name stays stored for the next visit.</summary>
    public async Task<(PuzzleId Level, KeptMachine Machine)> ReadLastAsync(IReadOnlyList<PuzzleId> levels)
    {
        var stored = MachineAsync();
        var failure = await FailureOf(stored);
        PuzzleId? named = null;
        if (_last.Level.IsCompletedSuccessfully)
        {
            _answered = true;
            named = Listed(await _last.Level);
            _open = named;
        }
        else _open = levels[0];
        var level = named ?? levels[0];
        return (level, await FoundAsync(level, stored, failure));

        PuzzleId? Listed(PuzzleId? last) => last is { } name && levels.Contains(name) ? name : null;
        async Task<ImmutableArray<StoredEntry>> MachineAsync() => Listed(await _last.Level) is null
            ? await NewestAsync(store, levels[0])
            : await _last.Machine;
    }

    private async Task<KeptMachine> FoundAsync(PuzzleId level, Task<ImmutableArray<StoredEntry>> stored, Exception? failure)
    {
        if (failure is not null)
        {
            if (_answered || failure is TimeoutException) return new(KeptState.NoAnswer);
            var isSaid = _noStore;
            _noStore = true;
            return new(isSaid ? KeptState.Nothing : KeptState.NoStore);
        }
        if (await stored is not [var newest, ..]) return default;
        return Read(StoredPlace.MachineOf(level), newest) is { } row ? new(KeptState.Machine, row.Place) : new(KeptState.Unreadable);
    }

    private SavedRow? Read(StoredPlace at, StoredEntry entry)
    {
        if (read(entry.Bytes) is not { } machine || (at.Kind == StoredKind.KeptMachine && at.Level != machine.Construction.Puzzle.Id)) return null;
        if (_known.Find(known => known.Entry == entry.Number) is not { } place)
        {
            place = new(at) { Entry = entry.Number, Machine = machine };
            if (at.Kind == StoredKind.KeptMachine) _known.Add(place);
        }
        return new(place, entry.Number, machine, entry.Time);
    }

    /// <summary>Puts a machine away as a new save, unless the newest save of its level is the same.</summary>
    public Task<SaveAnswer> SaveAsync(WorkshopSavedConstruction machine)
    {
        var saving = InTurnAsync(_saving);
        _saving = saving;
        return saving;

        async Task<SaveAnswer> InTurnAsync(Task before)
        {
            await before;
            var answer = AnswerAsync();
            return await FailureOf(answer) switch
            {
                null => await answer,
                TimeoutException => SaveAnswer.NoAnswer,
                _ => SaveAnswer.Refused
            };
        }

        async Task<SaveAnswer> AnswerAsync()
        {
            var level = machine.Construction.Puzzle.Id;
            var newest = (await store.Load(StoredPlace.OwnSave)).Select(entry => Read(StoredPlace.OwnSave, entry))
                .FirstOrDefault(save => save?.Machine.Construction.Puzzle.Id == level);
            if (newest?.Place.Holds(machine.Construction) == true) return SaveAnswer.SavedAlready;
            await store.Save(StoredPlace.OwnSave, encode(machine));
            return SaveAnswer.Stored;
        }
    }

    /// <summary>The player's saves and what is kept of this level beside the machine on the bench; null when the browser does not give them. Saves
    /// that are under way are waited for, all together no longer than for one answer.</summary>
    public async Task<SavedMachines?> ListAsync(PuzzleId level)
    {
        await Task.WhenAny(_saving, Task.Delay(AnswersWithin, clock));
        var both = Task.WhenAll(store.Load(StoredPlace.OwnSave), store.Load(StoredPlace.MachineOf(level)));
        if (await FailureOf(both) is not null) return null;
        var found = await both;
        // The browser may have carried out a write whose answer the loop of writes has not taken yet.
        foreach (var place in _known)
            if (place.Sent is { IsCompletedSuccessfully: true } sent) place.Entry = await sent;
        var entries = found[0].Select(entry => (entry.Number, Row: Read(StoredPlace.OwnSave, entry)))
            .Concat(found[1].Select(entry => (entry.Number, Row: Read(StoredPlace.MachineOf(level), entry)))).ToArray();
        return new([.. entries.Select(entry => entry.Row).OfType<SavedRow>().Where(row => !IsOnBench(row))],
            [.. entries.Where(entry => entry.Row is null).Select(entry => entry.Number)]);
    }

    /// <summary>Whether this is what the page keeps of the machine on the bench. Another tab that loaded it has put it into a place of its own.</summary>
    private bool IsOnBench(SavedRow row) => Bench.Place is { } bench && (row.Place == bench
        || (row.Place.At.Kind == StoredKind.KeptMachine && bench.Holds(row.Machine.Construction)));

    public async Task<DeleteAnswer> DeleteAsync(ImmutableArray<int> entries) => await FailureOf(store.Delete(entries)) switch
    {
        null => DeleteAnswer.Deleted,
        TimeoutException => DeleteAnswer.NoAnswer,
        _ => DeleteAnswer.Refused
    };

    /// <summary>Why something was not done in time, for whatever reason; null when it was. Nothing that goes wrong with one machine may stop the
    /// others from being kept.</summary>
    private async Task<Exception?> FailureOf(Task asked, bool isNews = true)
    {
        try
        {
            await asked.WaitAsync(AnswersWithin, clock);
            (_answered, _noStore) = (true, false);
            return null;
        }
        catch (Exception error)
        {
            if (isNews) WorkshopUiFailure.Report(error, diagnostics, RefusedRequest.Kept);
            return error;
        }
    }

    private static Task<ImmutableArray<StoredEntry>> NewestAsync(IWorkshopSaveStore store, PuzzleId level) => store.Load(StoredPlace.MachineOf(level), 1);

    private static (Task<PuzzleId?> Level, Task<ImmutableArray<StoredEntry>> Machine) FetchLast(IWorkshopSaveStore store)
    {
        var level = LevelAsync();
        return (level, MachineAsync());

        async Task<PuzzleId?> LevelAsync() => await store.Load(StoredPlace.OpenLevel) is [var last, ..] ? LevelOf(last.Bytes) : null;
        async Task<ImmutableArray<StoredEntry>> MachineAsync() => await level is { } last ? await NewestAsync(store, last) : [];
    }

    /// <summary>Stands before the level's name, so that the free workshop, which has none, is told from nothing.</summary>
    private const string LevelMark = "/";

    private static byte[] BytesOf(PuzzleId level) => Encoding.UTF8.GetBytes(LevelMark + level.Value);

    private static PuzzleId? LevelOf(string stored)
    {
        var bytes = new byte[stored.Length];
        if (!Convert.TryFromBase64String(stored, bytes, out var length)) return null;
        var text = Encoding.UTF8.GetString(bytes, 0, length);
        if (!text.StartsWith(LevelMark, StringComparison.Ordinal)) return null;
        var name = text[LevelMark.Length..];
        return name.Length == 0 ? default(PuzzleId) : string.IsNullOrWhiteSpace(name) ? null : new PuzzleId(name);
    }
}
