using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

internal enum KeptState { Nothing, Machine, Unreadable, NoAnswer }

/// <summary>What the browser has kept of one level.</summary>
internal readonly record struct KeptMachine(KeptState State, WorkshopSavedConstruction Machine = default);

/// <summary>Keeps in the browser the machine of each level, and which level was open last. The page never waits for a write: one is under way
/// at a time, and after it only the newest state of a level is written. A write that fails is tried again at the next change.</summary>
/// <param name="read">Reads the stored text of one level's machine.</param>
internal sealed class MachineKeeper(IWorkshopSaveStore store, Func<WorkshopSavedConstruction, byte[]> encode,
    Func<PuzzleId, string, KeptMachine> read, TimeProvider clock, IWorkshopDiagnostics diagnostics)
{
    private static readonly TimeSpan ReadsWithin = TimeSpan.FromSeconds(1), WritesWithin = TimeSpan.FromSeconds(10);

    /// <summary>The newest machine of each level that was changed since the page was opened. It is there also while its write waits.</summary>
    private readonly Dictionary<PuzzleId, WorkshopSavedConstruction> _newest = [];
    private readonly Dictionary<StoredPlace, Func<byte[]>> _unwritten = [];
    /// <summary>Asked for at once, so that the answer comes while the game starts.</summary>
    private readonly Task<(PuzzleId? Level, string Text)> _last = FetchLastAsync(store);
    private PuzzleId? _open;
    private bool _writes;
    private int _asked;

    /// <summary>Why the browser does not keep the machine; null while it does. It stays the same object until keeping has worked.</summary>
    public Exception? Failure { get; private set; }

    public void Keep(PuzzleId level, WorkshopSavedConstruction machine)
    {
        _newest[level] = machine;
        _unwritten[StoredPlace.MachineOf(level)] = () => encode(machine);
        _asked++;
    }

    public void Open(PuzzleId level)
    {
        if (_open == level) return;
        _open = level;
        _unwritten[StoredPlace.OpenLevel] = () => Encoding.UTF8.GetBytes(LevelMark + level.Value);
        _asked++;
    }

    /// <summary>Writes what is not written yet, unless a write is under way, which goes on with it.</summary>
    public async Task WriteAsync()
    {
        if (_writes) return;
        _writes = true;
        try
        {
            while (_unwritten.Count > 0)
            {
                var (place, bytes) = _unwritten.First();
                var asked = _asked;
                _unwritten.Remove(place);
                if (await Answers(store.Save(place, bytes()), WritesWithin)) Failure = null;
                else
                {
                    _unwritten.TryAdd(place, bytes);
                    if (asked == _asked) return;
                }
            }
        }
        finally { _writes = false; }
    }

    public async Task<KeptMachine> ReadAsync(PuzzleId level)
    {
        if (_newest.TryGetValue(level, out var machine)) return new(KeptState.Machine, machine);
        var stored = store.Load(StoredPlace.MachineOf(level));
        return await Answers(stored, ReadsWithin) ? Found(level, await stored) : new(KeptState.NoAnswer);
    }

    /// <summary>The level that was open last, null when the browser names none, and its machine. The start has given the browser time already;
    /// from here on it has as long as any other read.</summary>
    public async Task<(PuzzleId? Level, KeptMachine Machine)> ReadLastAsync()
    {
        if (!await Answers(_last, ReadsWithin)) return (null, new(KeptState.NoAnswer));
        var (level, text) = await _last;
        _open = level;
        return (level, level is { } open ? Found(open, text) : default);
    }

    private KeptMachine Found(PuzzleId level, string text) => text.Length == 0 ? default : read(level, text);

    /// <summary>Whether the browser does what it was asked for in time. The first of several failures is reported.</summary>
    private async Task<bool> Answers(Task asked, TimeSpan within)
    {
        try
        {
            await asked.WaitAsync(within, clock);
            return true;
        }
        catch (Exception error) when (error is IOException or TimeoutException)
        {
            if (Failure is null) WorkshopUiFailure.Report(error, diagnostics, RefusedRequest.Kept);
            Failure ??= error;
            return false;
        }
    }

    private static async Task<(PuzzleId? Level, string Text)> FetchLastAsync(IWorkshopSaveStore store) =>
        LevelOf(await store.Load(StoredPlace.OpenLevel)) is { } level ? (level, await store.Load(StoredPlace.MachineOf(level))) : (null, "");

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
