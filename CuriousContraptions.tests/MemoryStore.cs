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
    /// <summary>The player's own save holds something that the browser cannot give as bytes.</summary>
    public bool OwnIsUnreadable { get; set; }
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

    public async Task<bool> Save(StoredPlace place, byte[] bytes, string[]? known)
    {
        if (place == StoredPlace.OwnSave)
        {
            await (SaveReady ?? Task.CompletedTask);
            if (!MayReplace(OwnText)) return false;
            (Bytes, OwnIsUnreadable) = (bytes, false);
            return true;
        }
        await (KeptWritesReady ?? Task.CompletedTask);
        Admit(place);
        if (!MayReplace(Convert.ToBase64String(_kept.GetValueOrDefault(place) ?? []))) return false;
        _kept[place] = bytes;
        return true;

        bool MayReplace(string present) => present.Length == 0 || known is null || known.Contains(present);
    }

    private string OwnText => OwnIsUnreadable ? IWorkshopSaveStore.Unreadable : Convert.ToBase64String(Bytes);

    public async Task<string> Load(StoredPlace place)
    {
        if (place == StoredPlace.OwnSave)
        {
            await (LoadReady ?? Task.CompletedTask);
            return OwnText;
        }
        await (KeptReadsReady ?? Task.CompletedTask);
        Admit(place);
        return Convert.ToBase64String(_kept.GetValueOrDefault(place) ?? []);
    }
}
