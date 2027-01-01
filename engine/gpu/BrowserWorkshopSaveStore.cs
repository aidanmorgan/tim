using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

internal enum StoredKind { OwnSave, KeptMachine, OpenLevel, SolvedLesson }

/// <summary>A place in the browser's storage: the saves that the player makes himself, the machines that the page keeps of one level or of the
/// free workshop, the name of the level that was open last, or the names of the lessons that the player has solved.</summary>
internal readonly record struct StoredPlace
{
    public StoredKind Kind { get; private init; }
    public PuzzleId Level { get; private init; }

    public static StoredPlace OwnSave { get; } = new() { Kind = StoredKind.OwnSave };
    public static StoredPlace OpenLevel { get; } = new() { Kind = StoredKind.OpenLevel };
    public static StoredPlace SolvedLesson { get; } = new() { Kind = StoredKind.SolvedLesson };
    public static StoredPlace MachineOf(PuzzleId level) => new() { Kind = StoredKind.KeptMachine, Level = level };

    /// <summary>How many entries stay here. The store drops older ones by itself, but never a save of the player or a solved lesson.</summary>
    public int Room => Kind switch
    {
        StoredKind.OwnSave or StoredKind.SolvedLesson => int.MaxValue,
        StoredKind.KeptMachine => 20,
        StoredKind.OpenLevel => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "Not a place in the storage.")
    };
}

/// <summary>What stands in the storage under one number. It never changes, and a higher number is newer.</summary>
/// <param name="Bytes">The stored bytes as base64.</param>
internal readonly record struct StoredEntry(int Number, DateTimeOffset Time, string Bytes);

/// <summary>Browser durable storage only; no simulation or animation authority. What the storage refuses is an <see cref="IOException"/>;
/// an answer that can no longer come is a <see cref="TimeoutException"/>.</summary>
internal interface IWorkshopSaveStore
{
    /// <summary>Stores the bytes as the newest entry of the place and gives its number. The entry that they replace, if it is still there, goes in
    /// the same step.</summary>
    Task<int> Save(StoredPlace place, byte[] bytes, int? replaces = null);
    /// <summary>The newest entries of the place, the newest one first.</summary>
    Task<ImmutableArray<StoredEntry>> Load(StoredPlace place, int most = int.MaxValue);
    /// <summary>Takes these entries away, as far as they are there.</summary>
    Task Delete(ImmutableArray<int> entries);
}

internal sealed partial class BrowserWorkshopSaveStore : IWorkshopSaveStore
{
    [JSImport("saveConstruction", "workshopClient")]
    private static partial Task<int> SaveBytes(string place, byte[] bytes, int? replaces, int room);
    [JSImport("loadConstructions", "workshopClient")]
    private static partial Task<string> LoadEntries(string place, int most);
    [JSImport("deleteConstructions", "workshopClient")]
    private static partial Task DeleteEntries(int[] entries);

    public Task<int> Save(StoredPlace place, byte[] bytes, int? replaces) =>
        Asked(() => SaveBytes(Key(place), bytes, replaces, place.Room), "The browser did not store this.");

    public Task<ImmutableArray<StoredEntry>> Load(StoredPlace place, int most) => Asked(async () =>
    {
        using var found = JsonDocument.Parse(await LoadEntries(Key(place), most));
        return found.RootElement.EnumerateArray().Select(entry => new StoredEntry(entry.GetProperty("id").GetInt32(),
            DateTimeOffset.FromUnixTimeMilliseconds(entry.GetProperty("time").GetInt64()), entry.GetProperty("bytes").GetString()!)).ToImmutableArray();
    }, "The browser did not give what is stored.");

    public Task Delete(ImmutableArray<int> entries) => Asked(async () =>
    {
        await DeleteEntries([.. entries]);
        return true;
    }, "The browser did not delete this.");

    private static async Task<T> Asked<T>(Func<Task<T>> ask, string refused)
    {
        try
        {
            await ImportPage();
            return await ask();
        }
        catch (JSException error) { throw new IOException(refused, error); }
        // The runtime cancels a request whose answer the browser has dropped.
        catch (TaskCanceledException error) { throw new TimeoutException("The browser dropped the request to its storage.", error); }
    }

    private static string Key(StoredPlace place) => place.Kind switch
    {
        StoredKind.OwnSave => "saved",
        StoredKind.KeptMachine => "kept/" + place.Level.Value,
        StoredKind.OpenLevel => "open",
        StoredKind.SolvedLesson => "solved",
        _ => throw new ArgumentOutOfRangeException(nameof(place), place, "Not a place in the storage.")
    };

    // The start reads before the client loads this module; the same address gives the same instance.
    private static async Task ImportPage()
    {
        if (!OperatingSystem.IsBrowser()) throw new PlatformNotSupportedException("Only a browser keeps machines.");
        using var document = JSHost.GlobalThis.GetPropertyAsJSObject("document")
            ?? throw new InvalidOperationException("A browser document is required.");
        var baseUri = document.GetPropertyAsString("baseURI")
            ?? throw new InvalidOperationException("The document resource origin is unavailable.");
        await JSHost.ImportAsync("workshopClient", new Uri(new Uri(baseUri), "workshop-client.js").AbsoluteUri);
    }
}
