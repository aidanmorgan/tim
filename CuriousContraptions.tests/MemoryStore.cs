using System.Collections.Immutable;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The storage of one browser: the player's own saves, and what the page keeps by itself. A second page over the same store is a
/// reload.</summary>
internal sealed class MemoryStore : IWorkshopSaveStore
{
    private readonly List<(StoredPlace Place, StoredEntry Entry)> _entries = [];
    private int _last;

    /// <summary>A browser in which the free workshop was open last and nothing is kept of it, so a page opens with an empty bench.</summary>
    public MemoryStore() => Add(StoredPlace.OpenLevel, "/"u8.ToArray());

    /// <summary>A browser that has never shown the game.</summary>
    public static MemoryStore NewBrowser()
    {
        var store = new MemoryStore();
        store._entries.Clear();
        return store;
    }

    /// <summary>The newest save of the player, empty when there is none. What is set becomes his only save.</summary>
    public byte[] Bytes
    {
        get => Newest(StoredPlace.OwnSave).FirstOrDefault() is { Bytes: { } bytes } ? Convert.FromBase64String(bytes) : [];
        set
        {
            _entries.RemoveAll(at => at.Place == StoredPlace.OwnSave);
            if (value.Length > 0) Add(StoredPlace.OwnSave, value);
        }
    }

    public Task? SaveReady { get; set; }
    public Task? LoadReady { get; set; }

    /// <summary>What no ordinary use produces: storage that answers what the page keeps late or never, or that refuses it.</summary>
    public Task? KeptWritesReady { get; set; }
    public Task? KeptReadsReady { get; set; }
    public bool RefusesToKeep { get; set; }
    /// <summary>The size in bytes above which it refuses a machine that the page keeps.</summary>
    public int Largest { get; set; } = int.MaxValue;
    /// <summary>When the next delete is answered. One that fails deletes nothing.</summary>
    public Task? DeleteReady { get; set; }
    /// <summary>The one level whose machine cannot be read or written.</summary>
    public PuzzleId? Damaged { get; set; }

    /// <summary>What the clock of the browser shows when something is stored.</summary>
    public DateTimeOffset Now { get; set; } = new(2026, 12, 31, 4, 5, 0, TimeSpan.Zero);

    private void Admit(StoredPlace place)
    {
        if (RefusesToKeep || (Damaged is { } level && place == StoredPlace.MachineOf(level)))
            throw new IOException("This store refuses what the page keeps.");
    }

    private IEnumerable<StoredEntry> Newest(StoredPlace place) =>
        _entries.Where(at => at.Place == place).Select(at => at.Entry).OrderByDescending(entry => entry.Number);

    /// <summary>Puts these bytes there as the newest entry.</summary>
    public int Add(StoredPlace place, byte[] bytes)
    {
        _entries.Add((place, new(++_last, Now, Convert.ToBase64String(bytes))));
        return _last;
    }

    public async Task<int> Save(StoredPlace place, byte[] bytes, int? replaces)
    {
        var own = place == StoredPlace.OwnSave;
        var number = ++_last; // A browser carries out writes in the order in which they were asked for, however late.
        await ((own ? SaveReady : KeptWritesReady) ?? Task.CompletedTask);
        if (!own) Admit(place);
        if (!own && bytes.Length > Largest) throw new IOException("This store has no room for this machine.");
        _entries.RemoveAll(at => at.Entry.Number == replaces);
        _entries.Add((place, new(number, Now, Convert.ToBase64String(bytes))));
        foreach (var old in Newest(place).Skip(place.Room).ToArray()) _entries.RemoveAll(at => at.Entry == old);
        return number;
    }

    public async Task<ImmutableArray<StoredEntry>> Load(StoredPlace place, int most)
    {
        var own = place == StoredPlace.OwnSave;
        await ((own ? LoadReady : KeptReadsReady) ?? Task.CompletedTask);
        if (!own) Admit(place);
        return [.. Newest(place).Take(most)];
    }

    public async Task Delete(ImmutableArray<int> entries)
    {
        await (DeleteReady ?? Task.CompletedTask);
        _entries.RemoveAll(at => entries.Contains(at.Entry.Number));
    }
}
