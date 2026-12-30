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
internal readonly record struct KeptMachine(KeptState State, WorkshopSavedConstruction Machine = default);

/// <summary>Keeps in the browser the machine of each level, and which level was open last. The page never waits for a write: one is under way
/// at a time, and after it only the newest state of a level is written. A write that fails is tried again at the next change. A level is written
/// only after the browser has answered what it had of it, so that nothing unseen is replaced.</summary>
/// <param name="read">Reads the stored text of one level's machine.</param>
internal sealed class MachineKeeper(IWorkshopSaveStore store, Func<WorkshopSavedConstruction, byte[]> encode,
    Func<PuzzleId, string, KeptMachine> read, TimeProvider clock, IWorkshopDiagnostics diagnostics)
{
    private static readonly TimeSpan AnswersWithin = TimeSpan.FromSeconds(10);

    private sealed class Unwritten(Func<byte[]> bytes, WorkshopSavedConstruction machine = default)
    {
        public Func<byte[]> Bytes => bytes;
        public WorkshopSavedConstruction Machine => machine;
    }

    /// <summary>What the browser has not confirmed yet. Only so long is it newer than the store, which other windows write too.</summary>
    private readonly Dictionary<StoredPlace, Unwritten> _unwritten = [];
    private readonly HashSet<PuzzleId> _fetched = [];
    /// <summary>Both are asked for at once, so that the answers come while the game starts.</summary>
    private readonly (Task<PuzzleId?> Level, Task<string> Machine) _last = FetchLast(store);
    private PuzzleId? _open;
    private bool _writes, _answered;

    /// <summary>Why the browser does not keep the machine; null while it does. It stays the same object until everything is written.</summary>
    public Exception? Failure { get; private set; }

    /// <summary>Whether the changes of this level are written.</summary>
    public bool Knows(PuzzleId level) => _fetched.Contains(level);

    public void Keep(PuzzleId level, WorkshopSavedConstruction machine)
    {
        if (Knows(level)) _unwritten[StoredPlace.MachineOf(level)] = new(() => encode(machine), machine);
    }

    public void Open(PuzzleId level)
    {
        if (_open == level) return;
        _open = level;
        _unwritten[StoredPlace.OpenLevel] = new(() => Encoding.UTF8.GetBytes(LevelMark + level.Value));
    }

    /// <summary>What the browser has of this level did not get onto the bench, so nothing may replace it.</summary>
    public void NotShown(PuzzleId level) => _fetched.Remove(level);

    /// <summary>Writes what is not written yet, each once, unless a write is under way, which goes on with it.</summary>
    public async Task WriteAsync()
    {
        if (_writes) return;
        _writes = true;
        try
        {
            var refused = new HashSet<Unwritten>();
            while (_unwritten.FirstOrDefault(waiting => !refused.Contains(waiting.Value)) is { Value: { } newest } next)
            {
                if (await FailureOf(store.Save(next.Key, newest.Bytes())) is { } failure)
                {
                    Failure ??= failure;
                    refused.Add(newest);
                    continue;
                }
                if (ReferenceEquals(_unwritten[next.Key], newest)) _unwritten.Remove(next.Key);
                if (_unwritten.Count == 0) Failure = null;
            }
        }
        finally { _writes = false; }
    }

    public async Task<KeptMachine> ReadAsync(PuzzleId level) => _unwritten.TryGetValue(StoredPlace.MachineOf(level), out var newer)
        ? new(KeptState.Machine, newer.Machine)
        : await FoundAsync(level, store.Load(StoredPlace.MachineOf(level)));

    /// <summary>The level of these that was open last and its machine; the first one where the browser names none. If the browser does not answer
    /// which it was, its name stays stored for the next visit.</summary>
    public async Task<(PuzzleId Level, KeptMachine Machine)> ReadLastAsync(IReadOnlyList<PuzzleId> levels)
    {
        var first = levels[0];
        if (await FailureOf(_last.Level) is { } failure)
        {
            _open = first;
            return (first, Unanswered(failure));
        }
        if (await _last.Level is not { } last || !levels.Contains(last)) return (first, await ReadAsync(first));
        _open = last;
        return (last, await FoundAsync(last, _last.Machine));
    }

    /// <summary>Whether the player has put a machine away himself.</summary>
    public async Task<bool> HasOwnSaveAsync()
    {
        var save = store.Load(StoredPlace.OwnSave);
        return await FailureOf(save) is null && (await save).Length > 0;
    }

    private async Task<KeptMachine> FoundAsync(PuzzleId level, Task<string> stored)
    {
        _fetched.Remove(level);
        if (await FailureOf(stored) is { } failure) return Unanswered(failure);
        _fetched.Add(level);
        var text = await stored;
        return text.Length == 0 ? default : read(level, text);
    }

    private KeptMachine Unanswered(Exception failure)
    {
        if (_answered || failure is TimeoutException) return new(KeptState.NoAnswer);
        Failure ??= failure;
        return new(KeptState.NoStore);
    }

    /// <summary>Why the browser does not do what it was asked for in time; null when it does. While keeping fails, only the first is reported.</summary>
    private async Task<Exception?> FailureOf(Task asked)
    {
        try
        {
            await asked.WaitAsync(AnswersWithin, clock);
            _answered = true;
            return null;
        }
        catch (Exception error) when (error is IOException or TimeoutException)
        {
            if (Failure is null) WorkshopUiFailure.Report(error, diagnostics, RefusedRequest.Kept);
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
