using Godot;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class WorkshopStartupRefusalTests(NativeSceneFixture godot)
{
    [Fact]
    public void ProviderRefusalDisablesInheritedCallbacksAndCanBeRemoved()
    {
        var scene = new RefusedWorkshop();
        godot.Tree.Root.AddChild(scene);
        var error = Assert.IsType<EngineProviderException>(scene.Refusal);
        Assert.Equal(EngineProviderRefusal.ProviderUnavailable, error.Reason);
        Assert.Equal(Node.ProcessModeEnum.Disabled, scene.ProcessMode);
        Assert.False(scene.CanProcess());
        var label = Assert.IsType<Label>(Assert.Single(scene.GetChildren()));
        Assert.Equal(error.Message, label.Text);
        Assert.True(label.IsVisibleInTree());
        godot.Errors.Expect(error.Message);
        for (var frame = 0; frame < 3; frame++) godot.Engine.Iteration();
        using (var key = new InputEventKey { Keycode = Key.Space, Pressed = true })
            scene.GetViewport().PushInput(key);
        godot.Engine.Iteration();
        Assert.Empty(godot.Errors.Drain());
        scene.Free();
        godot.Engine.Iteration();
        Assert.False(GodotObject.IsInstanceValid(scene));
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    public async Task DefaultObservationExplicitlyRefusesTheNativePlatform()
    {
        var scene = new Workshop { Name = "Workshop" };
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            var fault = Assert.IsType<WorkshopFaultDiagnostic>(Assert.Single(scene.Diagnostics.Snapshot()));
            Assert.Equal(FaultSite.Startup, fault.Site);
            Assert.Contains("Workshop observation requires a browser document.", fault.Detail, StringComparison.Ordinal);
            Assert.Contains(nameof(PlatformNotSupportedException), fault.Detail, StringComparison.Ordinal);
            godot.Errors.Expect("Workshop observation requires a browser document.");
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    public enum EarlyFailure { ProviderRefused, ProviderThrows, DiagnosticsThrow }

    // Defect: a start that fails before the Workshop has its services is only logged, and the page's loading screen stays for ever.
    // Correct: the player is told the reason once, and the empty node stops processing.
    [Theory]
    [InlineData(EarlyFailure.ProviderRefused)]
    [InlineData(EarlyFailure.ProviderThrows)]
    [InlineData(EarlyFailure.DiagnosticsThrow)]
    public async Task AFailureBeforeTheServicesExistTellsThePlayerWhy(EarlyFailure failure)
    {
        var refusal = new EngineProviderException(EngineProviderId.Core, EngineProviderRefusal.ProviderUnavailable);
        var reason = failure == EarlyFailure.ProviderRefused ? refusal.Message : RefusingCore.Reason;
        var shown = new List<string>();
        var scene = new Workshop { Name = "Workshop" };
        scene.ShowStartupFailure = message => { shown.Add(message); return Task.CompletedTask; };
        scene.CoreProvider = () => failure switch
        {
            EarlyFailure.ProviderRefused => throw refusal,
            EarlyFailure.ProviderThrows => throw new InvalidOperationException(RefusingCore.Reason),
            _ => System.Reflection.DispatchProxy.Create<ICoreServices, RefusingCore>()
        };
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            Assert.Equal([reason], shown);
            Assert.False(scene.CanProcess());
            godot.Errors.Expect(reason);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    // Defect: a start that fails after its first wait has no caller left to hear it, so the loading screen stays without a reason.
    // Correct: the player is told the reason once, it is recorded, and the start is over without a failure of its own.
    [Fact]
    public async Task AStartThatFailsAfterAWaitTellsThePlayerWhy()
    {
        const string reason = "the worker never came";
        var worker = new TaskCompletionSource<IWorkshopClient>();
        var shown = new List<string>();
        var scene = new Workshop { Name = "Workshop" };
        scene.StartObservation = _ => Task.CompletedTask;
        scene.ClientFactory = () => worker.Task;
        scene.ShowStartupFailure = message => { shown.Add(message); return Task.CompletedTask; };
        godot.Tree.Root.AddChild(scene);
        try
        {
            Assert.False(scene.Startup.IsCompleted);
            worker.SetException(new InvalidOperationException(reason));
            await scene.Startup;
            Assert.Contains(reason, Assert.Single(shown), StringComparison.Ordinal);
            Assert.Contains(scene.Diagnostics.Snapshot(), record => record is WorkshopFaultDiagnostic { Site: FaultSite.Startup } fault &&
                fault.Detail.Contains(reason, StringComparison.Ordinal));
            godot.Errors.Expect(reason);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    // Defect: the failure of a start that cannot even show its reason is lost, because nobody hears the task.
    // Correct: it is in the log, and the start is over.
    [Fact]
    public async Task AStartThatCannotShowItsFailureIsLoggedAndOver()
    {
        const string screen = "the failure screen is gone";
        var scene = new Workshop { Name = "Workshop" };
        scene.ShowStartupFailure = _ => throw new InvalidOperationException(screen);
        scene.CoreProvider = () => throw new InvalidOperationException(RefusingCore.Reason);
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            Assert.Contains(godot.Errors.Drain(), error => error.ToString().Contains(screen, StringComparison.Ordinal));
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    // Core services whose every operation fails; a start asks for its diagnostics first.
    public class RefusingCore : System.Reflection.DispatchProxy
    {
        internal const string Reason = "the core services are not usable";
        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException(Reason);
    }
}

// Exercise the production refusal operation with inherited processing/input/removal in a real scene tree.
public partial class RefusedWorkshop : Workshop
{
    public EngineProviderException? Refusal { get; private set; }
    public override void _Ready()
    {
        try { _ = RuntimeProviders.ConstructCore(null); }
        catch (EngineProviderException error) { Refusal = error; RefuseStartup(error); }
    }
}
