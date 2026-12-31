using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

internal enum StoredKind { OwnSave, KeptMachine, OpenLevel }

/// <summary>A place in the browser's storage: the save that the player makes himself, the machine that the page keeps for one level or for the
/// free workshop, or the name of the level that was open last.</summary>
internal readonly record struct StoredPlace
{
    public StoredKind Kind { get; private init; }
    public PuzzleId Level { get; private init; }

    public static StoredPlace OwnSave { get; } = new() { Kind = StoredKind.OwnSave };
    public static StoredPlace OpenLevel { get; } = new() { Kind = StoredKind.OpenLevel };
    public static StoredPlace MachineOf(PuzzleId level) => new() { Kind = StoredKind.KeptMachine, Level = level };
}

/// <summary>Browser durable storage only; no simulation or animation authority. What the storage refuses is an <see cref="IOException"/>;
/// an answer that can no longer come is a <see cref="TimeoutException"/>.</summary>
internal interface IWorkshopSaveStore
{
    /// <param name="known">Only one of these stored texts may be replaced; null when any may. Nothing comes between the look and the write.</param>
    /// <returns>Whether the bytes are stored. False when the place holds another text.</returns>
    Task<bool> Save(StoredPlace place, byte[] bytes, string[]? known);
    /// <summary>The stored bytes as base64, empty when there are none, or <see cref="Unreadable"/>.</summary>
    Task<string> Load(StoredPlace place);
    /// <summary>The text of a place whose value the browser cannot give as bytes, though it stores and gives others (`unreadable` in
    /// workshop-client.ts). It is no base64, so no stored bytes have it.</summary>
    const string Unreadable = "?";
}

internal sealed partial class BrowserWorkshopSaveStore : IWorkshopSaveStore
{
    [JSImport("saveConstruction", "workshopClient")]
    private static partial Task<bool> SaveBytes(byte[] bytes, string? kept, string[]? known);
    [JSImport("loadConstruction", "workshopClient")]
    private static partial Task<string> LoadBytes(string? kept);

    public async Task<bool> Save(StoredPlace place, byte[] bytes, string[]? known)
    {
        try
        {
            await ImportPage();
            return await SaveBytes(bytes, Key(place), known);
        }
        catch (JSException error) { throw new IOException("The browser did not store this.", error); }
        catch (TaskCanceledException error) { throw NoAnswer(error); }
    }

    public async Task<string> Load(StoredPlace place)
    {
        try
        {
            await ImportPage();
            return await LoadBytes(Key(place));
        }
        catch (JSException error) { throw new IOException("The browser did not give what is stored.", error); }
        catch (TaskCanceledException error) { throw NoAnswer(error); }
    }

    // The runtime cancels a request whose answer the browser has dropped.
    private static TimeoutException NoAnswer(TaskCanceledException dropped) => new("The browser dropped the request to its storage.", dropped);

    /// <summary>The key of what the page keeps by itself; null is the player's own save.</summary>
    private static string? Key(StoredPlace place) => place.Kind switch
    {
        StoredKind.OwnSave => null,
        StoredKind.KeptMachine => "kept/" + place.Level.Value,
        StoredKind.OpenLevel => "open",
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
