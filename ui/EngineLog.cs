using Godot;

namespace CuriousContraptions;

/// <summary>The engine's error log, which a browser shows in its console. <c>GD.PushError</c> cannot be used: it reads the .NET stack frame of
/// its caller, and the published build has none, so there the report of a fault was itself a null reference that hid the fault. The engine's
/// own function of that name takes only the text.</summary>
internal static class EngineLog
{
    private const string Text = "text";

    public static void Error(string text)
    {
        using var report = new Expression();
        report.Parse($"push_error({Text})", [Text]);
        report.Execute([text]);
    }
}
