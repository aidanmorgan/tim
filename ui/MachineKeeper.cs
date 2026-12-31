using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What became of a level's machine. <see cref="NoAnswer"/>: the browser may have one, but does not give it. <see cref="NoStore"/>: it
/// has refused everything since the page was opened.</summary>
internal enum KeptState { Nothing, Machine, Unreadable, NoAnswer, NoStore }

/// <summary>What the browser has kept of one level.</summary>
/// <param name="ByOtherTab">Another tab has stored it since this one read or wrote there.</param>
internal readonly record struct KeptMachine(KeptState State, WorkshopSavedConstruction Machine = default, bool ByOtherTab = false);

/// <summary>How the newest machine of a level stands to the browser. It decides alone whether the level is read from the browser, whether its
/// changes are written, and whether the player is told. <see cref="Withheld"/>: the device has no room for the machine now, so it is not on the
/// bench, and what stands there must not take its place. <see cref="WithheldUnwritten"/>: so too, and only the page has it.
/// <see cref="Overtaken"/>: another tab has made a machine that this one has not seen, so the browser has that one, and only the page has this
/// tab's.</summary>
internal enum Keeping { NotFetched, Kept, Unwritten, Failed, FailedAndTold, Withheld, WithheldUnwritten, Overtaken, OvertakenAndTold }

/// <summary><see cref="Opened"/>: the level stands on the bench with what there was of it. <see cref="NoRoom"/>: it stands there as at first,
/// because the machine may stand there only later. <see cref="OlderWritten"/>: the machine has changed while this write was under way.
/// <see cref="OtherFound"/>: the browser has a machine that this tab has neither read nor written.</summary>
internal enum KeepingEvent { Fetched, NoAnswer, NotShown, Opened, NoRoom, Changed, Written, OlderWritten, OtherFound, WriteFailed, Told }

/// <summary>Keeps in the browser the machine of each level, and which level was open last. The page never waits for a write: one is under way
/// at a time, and after it only the newest state of a level is written. A write that fails is tried again at the next change. None takes the
/// place of what another tab has made since.</summary>
/// <param name="read">Reads the stored text of one level's machine.</param>
internal sealed class MachineKeeper(IWorkshopSaveStore store, Func<WorkshopSavedConstruction, byte[]> encode,
    Func<PuzzleId, string, KeptMachine> read, TimeProvider clock, IWorkshopDiagnostics diagnostics)
{
    private static readonly TimeSpan AnswersWithin = TimeSpan.FromSeconds(10);

    /// <param name="Machine">The level's own machine: the one that was fetched last or, once the player changed it, the one on the bench.</param>
    /// <param name="Seen">The stored texts that this tab knows: what it read or wrote last, and each write since that had no answer and may still
    /// arrive.</param>
    /// <param name="Found">The stored text that was read last, until the level stands on the bench with it or in its place. Only then has the player
    /// seen what became of it, so only then does this tab know it.</param>
    private sealed record Newest(Keeping State, Func<byte[]>? Bytes = null, WorkshopSavedConstruction Machine = default, string[]? Seen = null,
        string? Found = null)
    {
        public Newest OnBench => Found is { } found ? this with { Seen = [found], Found = null } : this;

        /// <summary>Another tab may write to the store too.</summary>
        public bool IsWaiting => State is Keeping.Unwritten or Keeping.Failed or Keeping.FailedAndTold or Keeping.WithheldUnwritten;

        /// <summary>Only the page has it.</summary>
        public bool IsNewer => IsWaiting || State is Keeping.Overtaken or Keeping.OvertakenAndTold;

        /// <summary>Whether another tab has stored this text.</summary>
        public bool IsOfOtherTab(string stored) => stored.Length > 0 && Seen is { } seen && !seen.Contains(stored);

        /// <summary>Whether what is on the bench may take its place.</summary>
        public bool Changes => State is not (Keeping.NotFetched or Keeping.Withheld or Keeping.WithheldUnwritten);
    }

    private readonly Dictionary<StoredPlace, Newest> _places = new() { [StoredPlace.OpenLevel] = new(Keeping.Kept) };
    /// <summary>Both are asked for at once, so that the answers come while the game starts.</summary>
    private readonly (Task<PuzzleId?> Level, Task<string> Machine) _last = FetchLast(store);
    private PuzzleId? _open;
    private bool _writes, _answered;

    /// <summary>The table of the contract (PLAY-KEEP, "One state for each level"). What it does not name changes nothing.</summary>
    private static Keeping After(Keeping state, KeepingEvent happened) => (state, happened) switch
    {
        (Keeping.NotFetched, KeepingEvent.Fetched) => Keeping.Kept,
        (Keeping.Kept, KeepingEvent.NoAnswer or KeepingEvent.NotShown) or (Keeping.Withheld, KeepingEvent.NoAnswer) => Keeping.NotFetched,
        (Keeping.Kept, KeepingEvent.NoRoom) or (Keeping.WithheldUnwritten, KeepingEvent.Written) => Keeping.Withheld,
        (Keeping.Unwritten or Keeping.Failed or Keeping.FailedAndTold or Keeping.Overtaken or Keeping.OvertakenAndTold, KeepingEvent.NoRoom) =>
            Keeping.WithheldUnwritten,
        (Keeping.Withheld, KeepingEvent.Opened) => Keeping.Kept,
        (Keeping.Kept, KeepingEvent.Changed) or (Keeping.WithheldUnwritten, KeepingEvent.Opened) => Keeping.Unwritten,
        (Keeping.Unwritten or Keeping.Failed or Keeping.FailedAndTold, KeepingEvent.Written) => Keeping.Kept,
        (Keeping.Failed or Keeping.FailedAndTold, KeepingEvent.OlderWritten) => Keeping.Unwritten,
        (Keeping.Unwritten or Keeping.Failed or Keeping.FailedAndTold, KeepingEvent.OtherFound) => Keeping.Overtaken,
        (Keeping.Unwritten, KeepingEvent.WriteFailed) => Keeping.Failed,
        (Keeping.Failed, KeepingEvent.Told) => Keeping.FailedAndTold,
        (Keeping.Overtaken, KeepingEvent.Told) => Keeping.OvertakenAndTold,
        _ => state
    };

    private Newest At(StoredPlace place) => _places.GetValueOrDefault(place) ?? new(Keeping.NotFetched);

    private void Happens(StoredPlace place, KeepingEvent happened)
    {
        var now = happened == KeepingEvent.Opened ? At(place).OnBench : At(place);
        _places[place] = now with { State = After(now.State, happened) };
    }

    private void Change(StoredPlace place, Func<byte[]> bytes, WorkshopSavedConstruction machine = default)
    {
        if (At(place) is { Changes: true } now) _places[place] = now.OnBench with { State = After(now.State, KeepingEvent.Changed), Bytes = bytes, Machine = machine };
    }

    public Keeping StateOf(PuzzleId level) => At(StoredPlace.MachineOf(level)).State;

    public void Keep(PuzzleId level, WorkshopSavedConstruction machine) =>
        Change(StoredPlace.MachineOf(level), () => encode(machine), machine);

    public void Open(PuzzleId level)
    {
        if (_open == level) return;
        _open = level;
        Change(StoredPlace.OpenLevel, () => Encoding.UTF8.GetBytes(LevelMark + level.Value));
    }

    /// <summary>What there is of this level did not get onto the bench, so nothing may replace what the browser has.</summary>
    public void NotShown(PuzzleId level) => Happens(StoredPlace.MachineOf(level), KeepingEvent.NotShown);

    /// <summary>The level opens as at first, either because there is nothing else that could ever stand there, or because the device has no room
    /// for its machine now.</summary>
    public void Shown(PuzzleId level, bool noRoom) => Happens(StoredPlace.MachineOf(level), noRoom ? KeepingEvent.NoRoom : KeepingEvent.Opened);

    /// <summary>What a Load has read and not brought to the bench stays unknown to this tab, so none of its own writes takes the place of it. A level
    /// of which this tab knows nothing else is not fetched, as before the Load. A withheld one keeps what was read: its changes are written only
    /// once that machine stands on the bench.</summary>
    public void ForgetUnshown()
    {
        foreach (var (place, newest) in _places.ToArray())
        {
            if (newest is not { Changes: true, Found: not null }) continue;
            _places[place] = newest with { Found = null };
            if (newest.Seen is null) NotShown(place.Level);
        }
    }

    /// <summary>Hears what stands on the bench. Where that is the level's own machine, which was withheld, the level has opened with it, whatever
    /// brought it there.</summary>
    /// <returns>Whether it is that machine.</returns>
    public bool Stands(WorkshopConstruction machine)
    {
        var place = StoredPlace.MachineOf(machine.Puzzle.Id);
        if (At(place) is not { Changes: false } kept || kept.Machine.Construction with { Revision = machine.Revision } != machine) return false;
        Happens(place, KeepingEvent.Opened);
        return true;
    }

    /// <summary>A level whose machine is not kept, though the player may have left it: this one, if it is one of them.</summary>
    /// <param name="untold">Only one of which the player has not been told.</param>
    public PuzzleId? NotKept(PuzzleId first, bool untold)
    {
        if (IsNotKept(StateOf(first))) return first;
        foreach (var (place, newest) in _places)
            if (place.Kind == StoredKind.KeptMachine && IsNotKept(newest.State)) return place.Level;
        return null;

        bool IsNotKept(Keeping state) => state is Keeping.Failed or Keeping.Overtaken || (!untold && state is Keeping.FailedAndTold or Keeping.OvertakenAndTold);
    }

    /// <summary>The player reads now that this level's machine is not kept.</summary>
    public void Told(PuzzleId level) => Happens(StoredPlace.MachineOf(level), KeepingEvent.Told);

    /// <summary>Writes what is not written yet, each once, unless a write is under way, which goes on with it.</summary>
    public async Task WriteAsync()
    {
        if (_writes) return;
        _writes = true;
        try
        {
            var refused = new HashSet<Func<byte[]>>();
            while (_places.FirstOrDefault(at => at.Value.IsWaiting && !refused.Contains(at.Value.Bytes!)) is { Value.Bytes: { } bytes, Key: var place })
            {
                var became = await StoreAsync(place, bytes());
                if (became != KeepingEvent.Written) refused.Add(bytes);
                Happens(place, became == KeepingEvent.Written && At(place).Bytes != bytes ? KeepingEvent.OlderWritten : became);
            }
        }
        finally { _writes = false; }
    }

    private async Task<KeepingEvent> StoreAsync(StoredPlace place, byte[] bytes)
    {
        // The first failure is enough for the log until a write has worked.
        var isNews = At(place).State is Keeping.Unwritten or Keeping.WithheldUnwritten;
        // Only a machine can be lost to another tab. The name of the level that was open last is simply the last one.
        var stored = store.Save(place, bytes, place.Kind == StoredKind.KeptMachine ? At(place).Seen : null);
        var failure = await FailureOf(stored, isNews);
        if (failure is null && !await stored) return KeepingEvent.OtherFound;
        var written = Convert.ToBase64String(bytes);
        if (failure is null) _places[place] = At(place) with { Seen = [written] };
        else if (failure is TimeoutException) _places[place] = At(place) with { Seen = [.. At(place).Seen ?? [], written] };
        return failure is null ? KeepingEvent.Written : KeepingEvent.WriteFailed;
    }

    public async Task<KeptMachine> ReadAsync(PuzzleId level)
    {
        if (At(StoredPlace.MachineOf(level)) is { IsNewer: true } newer) return new(KeptState.Machine, newer.Machine);
        var stored = store.Load(StoredPlace.MachineOf(level));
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
        async Task<string> MachineAsync() => Listed(await _last.Level) is null
            ? await store.Load(StoredPlace.MachineOf(levels[0]))
            : await _last.Machine;
    }

    /// <summary>Whether the player has put a machine away himself.</summary>
    public async Task<bool> HasOwnSaveAsync()
    {
        var save = store.Load(StoredPlace.OwnSave);
        return await FailureOf(save) is null && (await save).Length > 0;
    }

    private async Task<KeptMachine> FoundAsync(PuzzleId level, Task<string> stored, Exception? failure)
    {
        var place = StoredPlace.MachineOf(level);
        Happens(place, failure is null ? KeepingEvent.Fetched : KeepingEvent.NoAnswer);
        if (failure is not null) return new(_answered || failure is TimeoutException ? KeptState.NoAnswer : KeptState.NoStore);
        var text = await stored;
        var found = text.Length > 0 ? read(level, text) : default;
        var now = At(place);
        _places[place] = now with { Machine = found.Machine, Found = text };
        return found with { ByOtherTab = now.IsOfOtherTab(text) };
    }

    /// <summary>What the browser's store was asked for, or a <see cref="TimeoutException"/> when it does not answer. Nothing waits longer.</summary>
    public static Task<T> InTime<T>(Task<T> asked, TimeProvider clock) => asked.WaitAsync(AnswersWithin, clock);

    /// <summary>Why the browser does not do what it was asked for in time; null when it does.</summary>
    private async Task<Exception?> FailureOf<T>(Task<T> asked, bool isNews = true)
    {
        try
        {
            await InTime(asked, clock);
            _answered = true;
            return null;
        }
        catch (Exception error) when (error is IOException or TimeoutException)
        {
            if (isNews) WorkshopUiFailure.Report(error, diagnostics, RefusedRequest.Kept);
            return error;
        }
    }

    private static (Task<PuzzleId?> Level, Task<string> Machine) FetchLast(IWorkshopSaveStore store)
    {
        var level = LevelAsync();
        return (level, MachineAsync());

        async Task<PuzzleId?> LevelAsync() => LevelOf(await store.Load(StoredPlace.OpenLevel));
        async Task<string> MachineAsync() => await level is { } last ? await store.Load(StoredPlace.MachineOf(last)) : "";
    }

    /// <summary>Stands before the level's name, so that the free workshop, which has none, is told from nothing.</summary>
    private const string LevelMark = "/";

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
