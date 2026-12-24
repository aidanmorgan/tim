using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

/// <summary>Tells the page that the game could not start. The page's loading screen covers the canvas until the Workshop qualifies,
/// so a refusal the page does not hear about would leave the player on that screen for ever.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
internal static partial class BrowserWorkshopStartup
{
    [JSImport("stopIsolation", "workshopIsolation")]
    private static partial void Stop(string reason);

    /// <summary>Stops the page's start through its one failure path: it shows <paramref name="reason"/> in place of the loading screen
    /// and logs it as an error. A start the page has already stopped keeps its first reason.</summary>
    internal static async Task Fail(string reason)
    {
        using var document = JSHost.GlobalThis.GetPropertyAsJSObject("document")
            ?? throw new InvalidOperationException("A browser document is required.");
        var baseUri = document.GetPropertyAsString("baseURI")
            ?? throw new InvalidOperationException("The document resource origin is unavailable.");
        // The page has already loaded this module; the same address gives the same instance.
        await JSHost.ImportAsync("workshopIsolation", new Uri(new Uri(baseUri), "workshop-isolation.js").AbsoluteUri);
        Stop(reason);
    }
}
