using CuriousContraptions.Web;

namespace CuriousContraptions.Tests;

/// <summary>The web page starts its engine this way: a page that cannot start gives the engine up and says why it could not.</summary>
public sealed class OwnedStartTests
{
    private readonly InvalidOperationException _startError = new("the start");
    private readonly IOException _endError = new("the end");
    private int _ends;

    /// <summary>failure: the engine stays behind without an owner (no end), or its end hides why the page did not start.</summary>
    [Fact]
    public async Task AStartThatFailsEndsWhatIsOwnedAndSaysWhy()
    {
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => OwnedStart.RunAsync(() => Task.FromException(_startError), End));
        Assert.Same(_startError, thrown);
        Assert.Equal(1, _ends);
    }

    /// <summary>failure: a start that throws before it has a Task, as the engine's does, passes the end by.</summary>
    [Fact]
    public async Task AStartThatFailsAtOnceEndsWhatIsOwnedToo()
    {
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => OwnedStart.RunAsync(() => throw _startError, End));
        Assert.Same(_startError, thrown);
        Assert.Equal(1, _ends);
    }

    /// <summary>failure: only the end's error is seen, and the reason why the page did not start is lost.</summary>
    [Fact]
    public async Task WhenTheEndFailsTooBothAreToldTheStartFirst()
    {
        var thrown = await Assert.ThrowsAsync<AggregateException>(() =>
            OwnedStart.RunAsync(() => Task.FromException(_startError), () => ValueTask.FromException(_endError)));
        Assert.Equal([_startError, _endError], thrown.InnerExceptions);
    }

    /// <summary>failure: the engine is ended under a page that is running.</summary>
    [Fact]
    public async Task AStartThatWorksEndsNothing()
    {
        var started = false;
        await OwnedStart.RunAsync(() => { started = true; return Task.CompletedTask; }, End);
        Assert.True(started);
        Assert.Equal(0, _ends);
    }

    private ValueTask End()
    {
        _ends++;
        return ValueTask.CompletedTask;
    }
}
