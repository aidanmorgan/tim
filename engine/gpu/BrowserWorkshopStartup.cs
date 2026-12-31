using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

/// <summary>Tells the page how the game's start ended. The page's loading screen covers the canvas until then, so an outcome the page
/// does not hear about would leave the player on that screen for ever.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
internal static partial class BrowserWorkshopStartup
{
    [JSImport("isolationQualified", "workshopIsolation")]
    private static partial void Qualify();
    [JSImport("stopIsolation", "workshopIsolation")]
    private static partial void Stop(string reason);

    /// <summary>Ends the loading screen: the game is ready to play.</summary>
    internal static async Task Complete()
    {
        await ImportPage();
        Qualify();
    }

    [JSImport("fetchingMachine", "workshopIsolation")]
    private static partial void Fetching();
    /// <summary>Tells the loading screen, while there is one, that the start waits for what the browser has kept.</summary>
    internal static async Task FetchingMachine()
    {
        await ImportPage();
        Fetching();
    }

    /// <summary>Stops the page's start through its one failure path: it shows <paramref name="reason"/> in place of the loading screen
    /// and logs it as an error. A start the page has already stopped keeps its first reason.</summary>
    internal static async Task Fail(string reason)
    {
        await ImportPage();
        Stop(reason);
    }

    // The page has already loaded this module; the same address gives the same instance.
    private static async Task ImportPage()
    {
        using var document = JSHost.GlobalThis.GetPropertyAsJSObject("document")
            ?? throw new InvalidOperationException("A browser document is required.");
        var baseUri = document.GetPropertyAsString("baseURI")
            ?? throw new InvalidOperationException("The document resource origin is unavailable.");
        await JSHost.ImportAsync("workshopIsolation", new Uri(new Uri(baseUri), "workshop-isolation.js").AbsoluteUri);
    }
}
