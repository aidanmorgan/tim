using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The storage of one browser: the player's own save, and what the page keeps by itself. A second page over the same store is a
/// reload.</summary>
internal sealed class MemoryStore : IWorkshopSaveStore
{
    private readonly Dictionary<StoredPlace, byte[]> _kept;

    /// <summary>A browser in which the free workshop was open last and nothing is kept of it, so a page opens with an empty bench.</summary>
    public MemoryStore() : this(new() { [StoredPlace.OpenLevel] = "/"u8.ToArray() }) { }
    private MemoryStore(Dictionary<StoredPlace, byte[]> kept) => _kept = kept;

    /// <summary>A browser that has never shown the game.</summary>
    public static MemoryStore NewBrowser() => new([]);

    public byte[] Bytes { get; set; } = [];
    public Task? SaveReady { get; set; }
    public Task? LoadReady { get; set; }

    /// <summary>What no ordinary use produces: storage that answers what the page keeps late or never, or that refuses it.</summary>
    public Task? KeptWritesReady { get; set; }
    public Task? KeptReadsReady { get; set; }
    public bool RefusesToKeep { get; set; }
    /// <summary>The one level whose machine cannot be read or written.</summary>
    public PuzzleId? Damaged { get; set; }

    private void Admit(StoredPlace place)
    {
        if (RefusesToKeep || (Damaged is { } level && place == StoredPlace.MachineOf(level)))
            throw new IOException("This store refuses what the page keeps.");
    }

    /// <summary>Puts other bytes in the place of the machine that is kept of a level.</summary>
    public void Replace(PuzzleId level, byte[] bytes) => _kept[StoredPlace.MachineOf(level)] = bytes;

    public async Task Save(StoredPlace place, byte[] bytes)
    {
        if (place == StoredPlace.OwnSave)
        {
            await (SaveReady ?? Task.CompletedTask);
            Bytes = bytes;
            return;
        }
        await (KeptWritesReady ?? Task.CompletedTask);
        Admit(place);
        _kept[place] = bytes;
    }

    public async Task<string> Load(StoredPlace place)
    {
        if (place == StoredPlace.OwnSave)
        {
            await (LoadReady ?? Task.CompletedTask);
            return Convert.ToBase64String(Bytes);
        }
        await (KeptReadsReady ?? Task.CompletedTask);
        Admit(place);
        return Convert.ToBase64String(_kept.GetValueOrDefault(place) ?? []);
    }
}
