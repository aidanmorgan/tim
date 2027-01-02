using System.Diagnostics;
using System.Text.Json;

namespace CuriousContraptions.Tests;

/// <summary>Runs a compiled TypeScript tool of the wire schema (<c>.runtime-build/tools/runtime</c>): one JSON request in, one JSON array out.
/// Linked into tools/CodeGate.Tests.</summary>
internal static class WireTool
{
    public static async Task<JsonElement[]> RunAsync(string script, object[] request)
    {
        var path = Path.Combine(RepositoryFiles.Root, ".runtime-build/tools/runtime", script);
        var node = await FinishedProcess.RunAsync(new ProcessStartInfo("node", [path]) { WorkingDirectory = RepositoryFiles.Root },
            JsonSerializer.Serialize(request), TimeSpan.FromSeconds(30));
        Assert.True(node.ExitCode == 0, $"{script} failed ({node.ExitCode}): {node.Errors}");
        using var response = JsonDocument.Parse(node.Output);
        return response.RootElement.EnumerateArray().Select(value => value.Clone()).ToArray();
    }
}
