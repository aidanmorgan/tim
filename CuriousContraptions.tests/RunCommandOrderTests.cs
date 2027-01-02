using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What becomes of a press while the worker has not yet answered the press before it. The page runs over the browser client, whose
/// next answer the test holds back, as a slow phone does.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class RunCommandOrderTests(NativeSceneFixture godot)
{
    // Clear of the numbers that the page gives to newly placed parts, which start at 1.
    private static readonly GpuBodyId Lever = new(101);
    private static readonly GpuBodyId OtherLever = new(102);
    private static readonly GpuBodyId Motor = new(109);
    private static readonly PortId TieA = new("TieA");
    private static readonly PortId TieB = new("TieB");

    public enum Press { Space, Reset, Pause, Resume, Step, Cut, Speed }

    /// <summary>When a press falls while the one before it waits for its answer: at once; after the machine has moved on, with no picture
    /// since; after it has moved on and a picture was drawn, which cannot show it before the answer; or after the answer, before anything is
    /// drawn.</summary>
    public enum Moment { AtOnce, NotDrawn, Drawn, Answered }

    /// <summary>The ticks by which the machine moves on before the answer to Run or Resume is read.</summary>
    private const int MovedOn = 2;

    /// <summary>Defect excluded: the second press meets "A Workshop command is pending", so the player reads a fault, or nothing, and the
    /// machine does not do what was asked.</summary>
    [Theory]
    [InlineData(Press.Cut, Press.Space)]
    [InlineData(Press.Cut, Press.Reset)]
    [InlineData(Press.Cut, Press.Pause)]
    [InlineData(Press.Cut, Press.Resume)]
    [InlineData(Press.Cut, Press.Step)]
    [InlineData(Press.Speed, Press.Space)]
    [InlineData(Press.Speed, Press.Reset)]
    [InlineData(Press.Speed, Press.Pause)]
    [InlineData(Press.Speed, Press.Resume)]
    [InlineData(Press.Speed, Press.Step)]
    public Task APressBeforeTheLastAnswerIsShownAtOnceAndThenDone(Press first, Press second) => Play(async bench =>
    {
        await bench.Start(paused: second is Press.Resume or Press.Step);
        if (first == Press.Speed) bench.Select(Motor);
        var tick = bench.MachineTick;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(first);

        bench.Do(second);
        var button = second == Press.Space ? WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Run) : Label(second);
        Assert.True(bench.LooksPressed(button), "the button does not show that it is wanted");
        Assert.Equal(second switch
        {
            Press.Pause => "Pausing.", Press.Resume => "Resuming.", Press.Step => "Taking one step.", _ => "Going back to building."
        }, bench.Status);

        bench.Transport.ReleaseAcknowledgement();
        var expected = second switch
        {
            Press.Pause or Press.Step => WorkshopSimulationPhase.Paused, Press.Resume => WorkshopSimulationPhase.Running,
            _ => WorkshopSimulationPhase.Building
        };
        await bench.Until(() => bench.Scene.World.WorkshopPhase == expected && !bench.LooksPressed(button));
        if (second == Press.Step) Assert.Equal(tick + 1, bench.MachineTick);
    });

    /// <summary>Defect excluded: a later press pushes an earlier one out, although its button says that it is queued.</summary>
    [Fact]
    public Task PressesAreDoneInTheirOrder() => Play(async bench =>
    {
        await bench.Start();
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Cut(0);
        Assert.Equal(["Cut in a moment"], bench.CutWords);
        bench.Cut(1);
        Assert.Equal(["Cut in a moment"], bench.CutWords);
        bench.Do(Press.Pause);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused);
        Assert.Equal([WorkshopCommandKind.CutRope, WorkshopCommandKind.CutRope, WorkshopCommandKind.Pause], bench.Transport.SentKinds.Skip(sent));
        bench.Do(Press.Step);
        await bench.Until(() => bench.Hanging.Length == 0);
    });

    /// <summary>Defect excluded: a machine that the player sends back to building is first paused, or stopped by a refused Pause.</summary>
    [Fact]
    public Task ResetTakesThePlaceOfEveryWaitingPress() => Play(async bench =>
    {
        await bench.Start();
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Cut(0);
        bench.Do(Press.Pause);
        bench.Do(Press.Reset);
        Assert.True(bench.IsOff("Pause"), "Pause can be pressed though nothing follows Reset");
        bench.PressEvenIfOff("Pause");
        Assert.Equal((false, true), (bench.LooksPressed("Pause"), bench.LooksPressed("↶ Reset")));

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building);
        Assert.Equal([WorkshopCommandKind.CutRope, WorkshopCommandKind.Reset], bench.Transport.SentKinds.Skip(sent));
    });

    /// <summary>Defect excluded: presses that wait for an answer leave the machine in another state than the same presses made one after
    /// the other, so a paused machine runs on or a Step is lost. After Run and Resume the machine moves on by itself, and a page that judges
    /// a press by what it last drew, or by whether an answer is still missing, drops it at one of the moments.</summary>
    [Theory]
    [InlineData(WorkshopSimulationPhase.Running, Press.Cut, Moment.AtOnce)]
    [InlineData(WorkshopSimulationPhase.Paused, Press.Cut, Moment.AtOnce)]
    [InlineData(WorkshopSimulationPhase.Running, Press.Pause, Moment.AtOnce)]
    [InlineData(WorkshopSimulationPhase.Paused, Press.Resume, Moment.AtOnce)]
    [InlineData(WorkshopSimulationPhase.Paused, Press.Step, Moment.AtOnce)]
    [InlineData(WorkshopSimulationPhase.Building, Press.Space, Moment.AtOnce)]
    [InlineData(WorkshopSimulationPhase.Building, Press.Space, Moment.NotDrawn)]
    [InlineData(WorkshopSimulationPhase.Building, Press.Space, Moment.Drawn)]
    [InlineData(WorkshopSimulationPhase.Building, Press.Space, Moment.Answered)]
    [InlineData(WorkshopSimulationPhase.Paused, Press.Resume, Moment.NotDrawn)]
    [InlineData(WorkshopSimulationPhase.Paused, Press.Resume, Moment.Drawn)]
    [InlineData(WorkshopSimulationPhase.Paused, Press.Resume, Moment.Answered)]
    public Task WaitingPressesEndAsTheSamePressesOneByOne(WorkshopSimulationPhase start, Press first, Moment moment) => Play(async bench =>
    {
        Press[] keys = [Press.Pause, Press.Resume, Press.Step];
        Press[][] orders = [.. keys.Select(a => new[] { a }), .. from a in keys from b in keys select new[] { a, b },
            .. from a in keys from b in keys from c in keys select new[] { a, b, c }];
        var wrong = new List<string>();
        foreach (var order in orders)
        {
            if (start != WorkshopSimulationPhase.Building) await bench.Start(start == WorkshopSimulationPhase.Paused);
            var (paused, steps) = (start == WorkshopSimulationPhase.Paused, moment == Moment.AtOnce ? 0ul : MovedOn);
            void Follow(Press press)
            {
                if (press == Press.Step) steps++;
                else if (press != Press.Cut) paused = press == Press.Pause;
            }
            var tick = bench.MachineTick;
            await bench.HoldAnswerTo(first, moment);
            Follow(first);
            foreach (var press in order)
            {
                // A button takes a press when the presses before it leave the machine so that it does something.
                var works = press == Press.Pause ? !paused : paused;
                if (bench.IsOff(Label(press)) == works) wrong.Add($"{string.Join(", ", order)}: {press} is {(works ? "off" : "on")}");
                else if (works) { bench.Do(press); Follow(press); }
            }

            if (moment != Moment.Answered) bench.Transport.ReleaseAcknowledgement();
            await bench.Until(() => !bench.AnyLooksPressed);
            var ended = (bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused, bench.MachineTick - tick);
            if (ended != (paused, steps)) wrong.Add($"{string.Join(", ", order)}: (paused, steps) is {ended}, not {(paused, steps)}");
            bench.Do(Press.Reset);
            await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building && !bench.AnyLooksPressed);
        }
        Assert.Empty(wrong);
    });

    /// <summary>Defect excluded: Reset or "Back to building" is lost while Run or Resume has no answer or is not drawn, and the machine
    /// runs on.</summary>
    [Theory]
    [InlineData(Press.Space, Moment.AtOnce)]
    [InlineData(Press.Space, Moment.NotDrawn)]
    [InlineData(Press.Space, Moment.Drawn)]
    [InlineData(Press.Space, Moment.Answered)]
    [InlineData(Press.Resume, Moment.AtOnce)]
    [InlineData(Press.Resume, Moment.NotDrawn)]
    [InlineData(Press.Resume, Moment.Drawn)]
    [InlineData(Press.Resume, Moment.Answered)]
    public Task TheWayBackIsTakenAtEveryMoment(Press first, Moment moment) => Play(async bench =>
    {
        foreach (var back in new[] { Press.Reset, Press.Space })
        {
            if (first == Press.Resume) await bench.Start(paused: true);
            await bench.HoldAnswerTo(first, moment);
            var sent = bench.Transport.SentKinds.Count;
            bench.Do(back);
            if (moment != Moment.Answered)
            {
                Assert.True(bench.LooksPressed("↶ Reset"), "the button does not show that it is wanted");
                bench.Transport.ReleaseAcknowledgement();
            }
            await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building && !bench.AnyLooksPressed);
            Assert.Equal([WorkshopCommandKind.Reset], bench.Transport.SentKinds.Skip(sent));
        }
    });

    /// <summary>Defect excluded: a rope or a part cannot be chosen, or its Cut or speed is lost, while the Run that the player asked for has no
    /// answer or is not drawn.</summary>
    [Theory]
    [InlineData(Press.Cut, Moment.AtOnce)]
    [InlineData(Press.Cut, Moment.NotDrawn)]
    [InlineData(Press.Cut, Moment.Drawn)]
    [InlineData(Press.Cut, Moment.Answered)]
    [InlineData(Press.Speed, Moment.AtOnce)]
    [InlineData(Press.Speed, Moment.NotDrawn)]
    [InlineData(Press.Speed, Moment.Drawn)]
    [InlineData(Press.Speed, Moment.Answered)]
    public Task TheMachineCanBeChangedAtEveryMomentOfRun(Press change, Moment moment) => Play(async bench =>
    {
        await bench.HoldAnswerTo(Press.Space, moment);
        if (change == Press.Speed) bench.Select(Motor);
        bench.Do(change);
        if (change == Press.Cut) Assert.Equal(["Cut in a moment"], bench.CutWords);
        else Assert.Equal("Speed: 6 rad/s (in a moment)", bench.Speed);

        if (moment != Moment.Answered) bench.Transport.ReleaseAcknowledgement();
        bench.Do(Press.Pause);
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused && !bench.AnyLooksPressed);
        bench.Do(Press.Step);
        await bench.Until(() => change == Press.Cut ? bench.Hanging is [1] : bench.Speed == "Speed: 7 rad/s");
    });

    /// <summary>Defect excluded: a refused Run leaves the page as if a machine ran, or the presses behind it still go to the worker, and the
    /// part that the player places at that moment is refused as busy and gone without a word.</summary>
    [Theory]
    [InlineData(Press.Pause)]
    [InlineData(Press.Step)]
    [InlineData(Press.Speed)]
    [InlineData(Press.Cut)]
    [InlineData(Press.Reset)]
    public Task ARefusedRunLeavesTheBenchUsable(Press waiting) => Play(async bench =>
    {
        var wall = new PartId("wall");
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.RewriteNextDispatch = command => command with { Revision = new(command.Revision.Value + 1) };
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(Press.Space);
        bench.Select(waiting == Press.Speed ? Motor : Lever);
        if (waiting == Press.Step) bench.Do(Press.Pause); // Only a paused machine takes a step.
        bench.Do(waiting);
        // Were the waiting press sent, its answer would still be missing when the wall is placed.
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Status == "The machine changed in the meantime. Try again.");
        Assert.Equal("BUILD MODE", bench.State);
        var sentForRun = bench.Transport.SentKinds.Skip(sent).ToArray();
        bench.Transport.HoldNextAcknowledgement = false;

        await bench.Scene.Ask(_ => bench.Scene.PlaceAsync(wall, new(new(-5, 6, 0), Quaternion.Identity, null, PlacementRefusal.None)));
        Assert.Single(bench.Scene.World.Parts, part => part.PartId == wall);
        Assert.Equal([WorkshopCommandKind.Run], sentForRun);
        Assert.Equal(WorkshopSimulationPhase.Building, bench.Scene.World.WorkshopPhase);
        Assert.True(bench.IsOff("Pause"), "Pause can be pressed though no machine runs");
        Assert.False(bench.AnyLooksPressed, "a button still waits for a machine that never ran");
        await bench.Start();
    });

    public enum Meanwhile { Nothing, ChoosesARope, ChoosesAPart, PressesDelete }

    /// <summary>What the player did since the press on Run is answered on the line, and the start of the machine does not take that answer
    /// away. A part's words are in its panel, so the line tells of the start. failure: "Back to building restores the starting arrangement."
    /// covers the only words that say how the chosen strand is removed.</summary>
    [Theory]
    [InlineData(Meanwhile.Nothing, Moment.AtOnce)] // control
    [InlineData(Meanwhile.Nothing, Moment.Answered)] // control
    [InlineData(Meanwhile.ChoosesARope, Moment.AtOnce)]
    [InlineData(Meanwhile.ChoosesARope, Moment.NotDrawn)]
    [InlineData(Meanwhile.ChoosesARope, Moment.Drawn)]
    [InlineData(Meanwhile.ChoosesARope, Moment.Answered)]
    [InlineData(Meanwhile.ChoosesAPart, Moment.AtOnce)]
    [InlineData(Meanwhile.PressesDelete, Moment.AtOnce)]
    public Task TheStartOfTheMachineLeavesNewerWords(Meanwhile meanwhile, Moment moment) => Play(async bench =>
    {
        await bench.HoldAnswerTo(Press.Space, moment);
        if (meanwhile == Meanwhile.ChoosesARope) bench.Choose(1);
        else if (meanwhile == Meanwhile.ChoosesAPart) bench.Select(Motor);
        else if (meanwhile == Meanwhile.PressesDelete) bench.Strike(Key.Delete);

        if (moment != Moment.Answered) bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.State == "MACHINE RUNNING" && !bench.IsOff("Pause"));
        bench.Frame();
        Assert.Equal(meanwhile switch
        {
            Meanwhile.ChoosesARope => RopeWords, Meanwhile.PressesDelete => "Press Back to building first.",
            Meanwhile.Nothing or Meanwhile.ChoosesAPart => StartWords,
            _ => throw new ArgumentOutOfRangeException(nameof(meanwhile), meanwhile, null)
        }, bench.Status);
        if (meanwhile == Meanwhile.ChoosesAPart) Assert.True(bench.SpeedCanBeSet, "the part is no longer chosen");
    });

    /// <summary>When a start takes long, the page says so over what the player has just done, and after the start that stands there again.
    /// failure: the start's own words stand there, and the player no longer reads how the chosen rope is cut or why Delete did nothing.</summary>
    [Theory]
    [InlineData(Meanwhile.Nothing, StartWords)] // control
    [InlineData(Meanwhile.ChoosesARope, RopeWords)]
    [InlineData(Meanwhile.PressesDelete, "Press Back to building first.")]
    public Task AfterALongStartTheLineTellsOfTheLastPressAgain(Meanwhile meanwhile, string told) => Play(async bench =>
    {
        await bench.HoldAnswerTo(Press.Space, Moment.AtOnce);
        if (meanwhile == Meanwhile.ChoosesARope) bench.Choose(1);
        else if (meanwhile == Meanwhile.PressesDelete) bench.Strike(Key.Delete);
        bench.WaitLong();

        bench.Transport.AnswerOverdue = false;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.State == "MACHINE RUNNING" && !bench.IsOff("Pause"));
        bench.Frame();
        Assert.Equal(told, bench.Status);
    });

    /// <summary>A press during a long wait says what is on its way, and its own answer replaces that. failure: "Pausing." stands for good over a
    /// machine that is paused.</summary>
    [Theory]
    [InlineData(Press.Space, Press.Pause, PausedWords)]
    [InlineData(Press.Speed, Press.Pause, PausedWords)]
    [InlineData(Press.Cut, Press.Pause, PausedWords)]
    [InlineData(Press.Step, Press.Resume, StartWords)]
    public Task APressDuringALongWaitGetsItsAnswer(Press slow, Press second, string answer) => Play(async bench =>
    {
        if (slow != Press.Space) await bench.Start(paused: slow == Press.Step);
        if (slow == Press.Speed) bench.Select(Motor);
        await bench.HoldAnswerTo(slow, Moment.AtOnce);
        bench.WaitLong();
        bench.Do(second);

        bench.Transport.AnswerOverdue = false;
        bench.Transport.HoldNextDispatch = true; // The second press is on its way for a frame, and the machine does not have it yet.
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => !bench.Transport.HoldNextDispatch);
        bench.Frame();
        Assert.Equal(second == Press.Pause ? "Pausing." : "Resuming.", bench.Status);
        bench.Transport.ReleaseDispatch();
        await bench.Until(() => !bench.AnyLooksPressed);
        bench.Frame();
        Assert.Equal(answer, bench.Status);
    });

    public enum BeforeRun { MovesAPart, Connects, Undoes }

    /// <summary>A key that is refused after the press on Run says why, also while that Run still waits behind a change, whatever that change
    /// has to say of itself and however long it takes. failure: "Connected: …" or the words of the start cover the reason.</summary>
    [Theory]
    [InlineData(BeforeRun.MovesAPart, false)]
    [InlineData(BeforeRun.MovesAPart, true)]
    [InlineData(BeforeRun.Connects, false)]
    [InlineData(BeforeRun.Connects, true)]
    [InlineData(BeforeRun.Undoes, false)]
    public Task ARunThatWaitedLeavesTheReasonOfALaterPress(BeforeRun change, bool takesLong) => Play(async bench =>
    {
        if (change == BeforeRun.Connects)
        {
            bench.Strike(Key.Z, command: true);
            await bench.Until(() => bench.Scene.World.Construction.Connections.Count == 1);
        }
        bench.Select(Motor);
        bench.Transport.HoldNextAcknowledgement = true;
        var laid = Task.CompletedTask;
        switch (change)
        {
            case BeforeRun.MovesAPart: bench.Strike(Key.Pageup); break;
            case BeforeRun.Connects: laid = bench.Scene.LayStrand(new(Lever, TieA, OtherLever, TieA, WorkshopConnectionDomain.Rope)); break;
            case BeforeRun.Undoes: bench.Strike(Key.Z, command: true); break;
            default: throw new ArgumentOutOfRangeException(nameof(change), change, null);
        }
        bench.Do(Press.Space);
        bench.Strike(Key.Z, command: true);
        Assert.Equal("Press Back to building first.", bench.Status);
        if (takesLong) bench.WaitLong();

        bench.Transport.AnswerOverdue = false;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.State == "MACHINE RUNNING" && !bench.IsOff("Pause"));
        await laid;
        bench.Frame();
        Assert.Equal("Press Back to building first.", bench.Status);
    });

    /// <summary>A reason that "This takes longer than usual." covers is over when the player goes on to something else. failure: after the start
    /// "Press Back to building first." stands there again, for a key that he pressed before he looked at a rope and let it go.</summary>
    [Fact]
    public Task ACoveredReasonDoesNotComeBackAfterTheNextAction() => Play(async bench =>
    {
        await bench.HoldAnswerTo(Press.Space, Moment.AtOnce);
        bench.Strike(Key.Z, command: true);
        Assert.Equal("Press Back to building first.", bench.Status);
        bench.WaitLong();
        bench.Choose(1);
        Assert.Equal(RopeWords, bench.Status);
        bench.ClickBesideTheParts();

        bench.Transport.AnswerOverdue = false;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.State == "MACHINE RUNNING" && !bench.IsOff("Pause"));
        bench.Frame();
        Assert.Equal(StartWords, bench.Status);
    });

    /// <summary>A click on a strand gives the speed that is being typed to the machine, and the line tells of the strand and not of the speed.
    /// failure: "Speed changed." covers how the strand is cut.</summary>
    [Fact]
    public Task TheClickThatEndsTheTypingIsTheNewerPress() => Play(async bench =>
    {
        await bench.Start();
        bench.Select(Motor);
        bench.TypeSpeed("7");
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Choose(1);
        var answers = bench.Transport.CompletedAcknowledgements.Count;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Transport.CompletedAcknowledgements.Count > answers);
        bench.Frame();
        Assert.Equal(RopeWords, bench.Status);
        bench.Select(Motor);
        await bench.Until(() => bench.Speed == "Speed: 7 rad/s", runsOn: true);
    });

    /// <summary>A refused start is said, whatever the player chose since the press. failure: the line offers the cut of a rope in a Run that
    /// never began, and nothing says why.</summary>
    [Fact]
    public Task ARefusedStartIsSaidOverNewerWords() => Play(async bench =>
    {
        bench.Transport.RewriteNextDispatch = command => command with { Revision = new(command.Revision.Value + 1) };
        await bench.HoldAnswerTo(Press.Space, Moment.AtOnce);
        bench.Choose(1);
        Assert.Equal(RopeWords, bench.Status);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.State == "BUILD MODE");
        bench.Frame();
        Assert.Equal("The machine changed in the meantime. Try again.", bench.Status);
    });

    /// <summary>The late answer to a press in a Run leaves the words of the strand that the player has chosen since, as the start does.
    /// Control: with nothing chosen since, the answer is said. failure: the player reads "Speed changed." and not how the strand that he has
    /// just clicked is cut or removed.</summary>
    [Theory]
    [InlineData(Press.Speed, "Speed changed.")]
    [InlineData(Press.Pause, PausedWords)]
    [InlineData(Press.Resume, StartWords)]
    [InlineData(Press.Cut, null)]
    public Task ALateAnswerLeavesTheWordsOfAStrandChosenSince(Press first, string? answer) => Play(async bench =>
    {
        bool[] turns = answer is null ? [true] : [false, true];
        foreach (var chooses in turns)
        {
            await bench.Start(paused: first == Press.Resume);
            if (first == Press.Speed) bench.Select(Motor);
            var answers = bench.Transport.CompletedAcknowledgements.Count;
            await bench.HoldAnswerTo(first, Moment.AtOnce);
            if (chooses) bench.Choose(1);

            bench.Transport.ReleaseAcknowledgement();
            await bench.Until(() => bench.Transport.CompletedAcknowledgements.Count > answers && !bench.AnyLooksPressed &&
                (first != Press.Cut || bench.Hanging is [1]), runsOn: first == Press.Cut);
            bench.Frame();
            Assert.Equal(chooses ? RopeWords : answer, bench.Status);
            bench.Do(Press.Reset);
            await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building);
        }
    });

    private const string StartWords = "Back to building restores the starting arrangement.",
        PausedWords = "Paused. Resume goes on. Step goes on by a moment.",
        RopeWords = "Rope: Impact lever, First rope, to Impact lever, First rope. Press Cut rope to cut it.";

    /// <summary>Defect excluded: the words of a refused Cut are gone before the player can read them, because the next press in the line
    /// writes its own over them.</summary>
    [Fact]
    public Task ARefusalStaysReadableUntilTheNextPress() => Play(async bench =>
    {
        await bench.Start();
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.RewriteNextDispatch = command => command with { Cut = new(ulong.MaxValue) };
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Cut(0);
        bench.Do(Press.Pause);
        Assert.Equal("Pausing.", bench.Status);

        bench.Transport.HoldNextAcknowledgement = true;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Transport.SentKinds.Count == sent + 2);
        Assert.Equal("That rope is no longer there.", bench.Status);
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused && !bench.AnyLooksPressed);
        bench.Frame();
        Assert.Equal("That rope is no longer there.", bench.Status);

        bench.Do(Press.Resume);
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Running && !bench.AnyLooksPressed);
        Assert.NotEqual("That rope is no longer there.", bench.Status);
    });

    /// <summary>Defect excluded: a newer speed takes the place of one that was asked before a Step, so the Step runs at the old speed; or
    /// two speeds in a row are both sent.</summary>
    [Fact]
    public Task ANewerSpeedReplacesOnlyTheLastPress() => Play(async bench =>
    {
        await bench.Start(paused: true);
        bench.Select(Motor);
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(Press.Step);
        bench.AskSpeed("5");
        bench.AskSpeed("7");
        bench.Do(Press.Step);
        bench.AskSpeed("8");

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Transport.SentKinds.Count >= sent + 4 && !bench.AnyLooksPressed);
        Assert.Equal([WorkshopCommandKind.Step, WorkshopCommandKind.ConfigureRunControl, WorkshopCommandKind.Step, WorkshopCommandKind.ConfigureRunControl],
            bench.Transport.SentKinds.Skip(sent));
        Assert.Equal("Speed: 7 rad/s (when the machine goes on)", bench.Speed);
        bench.Do(Press.Step);
        await bench.Until(() => bench.Speed == "Speed: 8 rad/s");
    });

    /// <summary>Defect excluded: a rope is cut or a speed is changed "in a moment" on a paused machine, where nothing happens until the player
    /// goes on; or a change that still waits is said to be made.</summary>
    [Theory]
    [InlineData(Press.Cut, Press.Step)]
    [InlineData(Press.Cut, Press.Resume)]
    [InlineData(Press.Speed, Press.Step)]
    [InlineData(Press.Speed, Press.Resume)]
    public Task AChangeOfAPausedMachineComesWhenItGoesOn(Press change, Press goesOn) => Play(async bench =>
    {
        await bench.Start(paused: true);
        if (change == Press.Speed) bench.Select(Motor);
        var sent = bench.Transport.SentKinds.Count;
        bench.Do(change);
        await bench.Until(() => bench.Transport.SentKinds.Count == sent + 1 && bench.Status.EndsWith("when the machine goes on.", StringComparison.Ordinal));
        for (var frame = 0; frame < 3; frame++) bench.Frame();
        Assert.Equal(change == Press.Cut ? "The rope is cut when the machine goes on." : "Speed changes when the machine goes on.", bench.Status);
        if (change == Press.Cut) Assert.Equal(["Cut when the machine goes on"], bench.CutWords);
        else Assert.Equal("Speed: 6 rad/s (when the machine goes on)", bench.Speed);

        bench.Do(goesOn);
        await bench.Until(() => !bench.AnyLooksPressed);
        await bench.Until(() => change == Press.Cut ? bench.Hanging is [1] : bench.Speed == "Speed: 7 rad/s", runsOn: goesOn == Press.Resume);
    });

    /// <summary>Defect excluded: a rope chosen while Reset waits keeps "Cut rope" in Build, where that button takes the player's rope away; or a
    /// part chosen then has no settings in Build.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task WhatIsChosenWhileResetWaitsShowsNoCutInBuild(bool rope) => Play(async bench =>
    {
        await bench.Start();
        bench.Choose(0);
        Assert.Equal(["Cut rope"], bench.CutWords);
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(Press.Pause);
        bench.Do(Press.Reset);
        if (rope) bench.Choose(0); else bench.Select(Lever);
        bench.Frame();
        Assert.Empty(bench.CutWords);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building && !bench.AnyLooksPressed);
        Assert.Empty(bench.CutWords);
        Assert.Equal(!rope, bench.Words.Contains("Settings"));
        Assert.Equal([0, 1], bench.Hanging);
    });

    /// <summary>Defect excluded: a cut stands as asked for on a machine that can never do it, because the worker is lost.</summary>
    [Fact]
    public Task ALostWorkerLeavesNothingQueued() => Play(async bench =>
    {
        await bench.Start();
        bench.Transport.HoldNextDispatch = true;
        bench.Do(Press.Pause);
        bench.Cut(0);
        Assert.Equal(["Cut when the machine goes on"], bench.CutWords);

        bench.Transport.RetireTransport("the worker is gone");
        bench.Transport.ReleaseDispatch();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Faulted && !bench.AnyLooksPressed);
        Assert.DoesNotContain(bench.CutWords, words => words.StartsWith("Cut in a moment", StringComparison.Ordinal) || words.StartsWith("Cut when", StringComparison.Ordinal));
    }, workerIsLost: true);

    /// <summary>Defect excluded: "Cut in a moment" stands on a machine that can never do it, because its Run has ended.</summary>
    [Fact]
    public Task AnEndedRunLeavesNothingQueued() => Play(async bench =>
    {
        var built = bench.Scene.World.Construction;
        await bench.Scene.World.ReplaceConstruction(built with { Settings = built.Settings with { RunLength = new(.1f) } });
        await bench.Start();
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Cut(0);
        bench.Cut(1);
        await bench.Transport.Advance((int)(bench.Scene.World.Construction.Settings.RunTickLimit - bench.Transport.Committed.Tick.Value));
        await bench.Transport.CompleteRun();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Completed);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => !bench.CutWords.Contains("Cut in a moment"));
        Assert.Equal([WorkshopCommandKind.CutRope, WorkshopCommandKind.CutRope], bench.Transport.SentKinds.Skip(sent));
        Assert.DoesNotContain("not possible", bench.Status, StringComparison.Ordinal);
        Assert.True(bench.IsOff("Pause"), "Pause can be pressed though the Run has ended");
    });

    /// <summary>The way back is pressed just before the Run ends by itself, and pressed again while the worker refuses it and while it is sent
    /// once more. Defect excluded: the press is lost with the Run that it named; or the presses after it bring a Reset of their own, or get
    /// between the two, so that the bench is taken away again or never comes.</summary>
    [Theory]
    [InlineData(Press.Reset)]
    [InlineData(Press.Space)]
    public Task AResetThatMeetsTheEndOfTheRunIsOneResetForThePlayer(Press back) => Play(async bench =>
    {
        var wall = new PartId("wall");
        var built = bench.Scene.World.Construction;
        await bench.Scene.World.ReplaceConstruction(built with { Settings = built.Settings with { RunLength = new(.1f) } });
        await bench.Start();
        await bench.Transport.Advance((int)(bench.Scene.World.Construction.Settings.RunTickLimit - bench.Transport.Committed.Tick.Value));
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextDispatch = bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(back);
        await bench.Transport.CompleteRun();
        bench.Transport.ReleaseDispatch();
        PressAgain();

        bench.Transport.HoldNextAcknowledgement = true;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Transport.SentKinds.Count == sent + 2);
        PressAgain();
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building && !bench.AnyLooksPressed);
        Assert.Equal([WorkshopCommandKind.Reset, WorkshopCommandKind.Reset], bench.Transport.SentKinds.Skip(sent));
        Assert.DoesNotContain("Try again", bench.Status, StringComparison.Ordinal);
        await bench.Scene.Ask(_ => bench.Scene.PlaceAsync(wall, new(new(-5, 6, 0), Quaternion.Identity, null, PlacementRefusal.None)));
        Assert.Single(bench.Scene.World.Parts, part => part.PartId == wall);
        await bench.Start();

        void PressAgain()
        {
            bench.Frame();
            Assert.True(bench.LooksPressed("↶ Reset"), "the button does not show that it is wanted");
            bench.Do(Press.Reset);
            bench.Do(Press.Space);
            bench.PressEvenIfOff("Pause");
        }
    });

    /// <summary>Defect excluded: a Cut or a speed that is pressed before Pause is answered is dropped without a word.</summary>
    [Theory]
    [InlineData(Press.Cut)]
    [InlineData(Press.Speed)]
    public Task AChangePressedBeforePauseIsAnsweredIsKept(Press change) => Play(async bench =>
    {
        await bench.Start();
        if (change == Press.Speed) bench.Select(Motor);
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(Press.Pause);
        bench.Do(change);
        if (change == Press.Cut) Assert.Equal(["Cut when the machine goes on"], bench.CutWords);
        else Assert.Equal("Speed: 6 rad/s (when the machine goes on)", bench.Speed);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused);
        bench.Do(Press.Step);
        await bench.Until(() => change == Press.Cut ? bench.Hanging is [1] : bench.Speed == "Speed: 7 rad/s");
    });

    /// <summary>Defect excluded: the panel is drawn anew while Resume or Step waits for its answer, and the speed then takes no number for the
    /// rest of the Run.</summary>
    [Theory]
    [InlineData(Press.Resume)]
    [InlineData(Press.Step)]
    public Task TheMotorCanStillBeSetAfterACutLandsBeforeTheAnswer(Press playback) => Play(async bench =>
    {
        await bench.Start(paused: true);
        bench.Cut(0);
        bench.Select(Motor);
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(playback);
        if (playback == Press.Resume) await bench.Transport.Advance(2);
        bench.Frame();
        Assert.True(bench.SpeedCanBeSet);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => !bench.LooksPressed(Label(playback)));
        Assert.True(bench.SpeedCanBeSet);
    });

    /// <summary>Defect excluded: Reset pressed before the machine has started is lost, and the machine runs on.</summary>
    [Fact]
    public Task ResetPressedWhileTheMachineStartsIsDone() => Play(async bench =>
    {
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(Press.Space);
        bench.Do(Press.Reset);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building);
        Assert.Equal([WorkshopCommandKind.Run, WorkshopCommandKind.Reset], bench.Transport.SentKinds.Skip(sent));
    });

    /// <summary>Defect excluded: Pause, Resume or Step pressed in Build goes to a machine that does not run, and the part that the player
    /// places before its answer is refused as busy and gone without a word.</summary>
    [Theory]
    [InlineData(Press.Pause)]
    [InlineData(Press.Resume)]
    [InlineData(Press.Step)]
    public Task APlaybackPressInBuildDoesNotLoseThePartPlacedAfterIt(Press playback) => Play(async bench =>
    {
        var wall = new PartId("wall");
        bench.Transport.HoldNextAcknowledgement = true;
        bench.PressEvenIfOff(Label(playback));
        bench.Transport.HoldNextAcknowledgement = false;
        await bench.Scene.Ask(_ => bench.Scene.PlaceAsync(wall, new(new(-5, 6, 0), Quaternion.Identity, null, PlacementRefusal.None)));
        Assert.Single(bench.Scene.World.Parts, part => part.PartId == wall);
        Assert.True(bench.IsOff(Label(playback)), "the button can be pressed though no machine runs");

        await bench.Start(paused: playback != Press.Pause);
        bench.Frame();
        Assert.False(bench.IsOff(Label(playback)), "the button takes no press though a machine is there");
    });

    /// <summary>Defect excluded: Reset behind an overdue Cut or Run is lost, or overtakes it, when the worker answers the Cancel that the
    /// command was already done.</summary>
    [Theory]
    [InlineData(Press.Cut, Moment.AtOnce, WorkshopCommandKind.CutRope)]
    [InlineData(Press.Space, Moment.NotDrawn, WorkshopCommandKind.Run)]
    [InlineData(Press.Space, Moment.Drawn, WorkshopCommandKind.Run)]
    public Task AnOverdueCommandIsFinishedAndTheResetFollows(Press first, Moment moment, WorkshopCommandKind command) => Play(async bench =>
    {
        if (first == Press.Cut) await bench.Start();
        var sent = bench.Transport.SentKinds.Count;
        await bench.HoldAnswerTo(first, moment);
        bench.Transport.AnswerOverdue = true;
        bench.Frame();
        bench.Do(Press.Reset);
        Assert.True(bench.LooksPressed("↶ Reset"), "the button does not show that it is wanted");
        await bench.Until(() => bench.Transport.SentKinds.Count == sent + 2);
        Assert.Equal([command, WorkshopCommandKind.Cancel], bench.Transport.SentKinds.Skip(sent));

        bench.Transport.AnswerOverdue = false;
        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building && !bench.LooksPressed("↶ Reset"));
        Assert.Equal([command, WorkshopCommandKind.Cancel, WorkshopCommandKind.Reset], bench.Transport.SentKinds.Skip(sent));
        bench.Do(Press.Space);
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Running);
    });

    private static string Label(Press press) => press switch
    {
        Press.Reset => "↶ Reset", Press.Pause => "Pause", Press.Resume => "Resume", Press.Step => "Step",
        _ => throw new ArgumentOutOfRangeException(nameof(press), press, "This press has no one button.")
    };

    /// <summary>Two levers joined by two ropes, and a Motor beside them. No fault may be logged, unless the test takes the worker away.</summary>
    private async Task Play(Func<Bench, Task> play, bool workerIsLost = false)
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = new Workshop { Name = "Workshop", SaveStore = new MemoryStore() };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(transport.Client);
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            // Each test draws its own frames, so none comes between a press and what the test reads after it.
            scene.SetProcess(false); scene.World.SetProcess(false);
            await scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(),
                new([Part("impact_lever", Lever, 0, 6), Part("impact_lever", OtherLever, 0, 3), Part("motor", Motor, 5, 4)])));
            foreach (var tie in new[] { TieB, TieA })
                await scene.LayStrand(new(Lever, tie, OtherLever, tie, WorkshopConnectionDomain.Rope));
            Assert.Equal(2, scene.World.Construction.Connections.Count);
            await play(new(godot, scene, transport));
            Assert.Equal(workerIsLost, scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>().Any());
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        var errors = godot.Errors.Drain();
        if (!workerIsLost) Assert.Empty(errors);
    }

    private static WorkshopGenericInstance Part(string id, GpuBodyId body, float x, float y) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(id), body, x, y, 0, 0, 0, 0, 1, InstanceParameterCollection.Defaults(new PartId(id)));

    private sealed class Bench(NativeSceneFixture godot, Workshop scene, WorkshopActivationAnimationTests.NativeClient transport)
    {
        /// <summary>The tick at which the machine itself is; the picture follows it.</summary>
        public ulong MachineTick => transport.Committed.Tick.Value;
        public Workshop Scene => scene;
        public WorkshopActivationAnimationTests.NativeClient Transport => transport;
        public string Status => Assert.Single(All<Label>(), label => label.Name == "WorkshopStatus").Text;
        public string State => Assert.Single(All<Label>(), label => label.Name == "WorkshopState").Text;
        public string Speed => Assert.Single(All<Label>(), label => label.Text.StartsWith("Speed:", StringComparison.Ordinal)).Text;
        public bool SpeedCanBeSet => SpeedField.Editable;
        private LineEdit SpeedField => Assert.Single(All<LineEdit>(), edit => edit.Name == "speed");
        /// <summary>What the panel says for the chosen rope: the button that cuts it, or how far the cut is. Read also before the frame that
        /// opens the panel.</summary>
        public string[] CutWords => [.. All<Control>().Where(control => control.Visible)
            .Select(control => control switch { Button button => button.Text, Label label => label.Text, _ => "" })
            .Where(words => words is "Cut rope" or "Cut in a moment" or "Cut when the machine goes on")];
        /// <summary>The ropes that are drawn: 0 is the one on the right, 1 the one on the left.</summary>
        public int[] Hanging => [.. Enumerable.Range(0, 2).Where(rope => PiecesOf(rope).Any())];
        private IEnumerable<MeshInstance3D> PiecesOf(int rope) => All<MeshInstance3D>()
            .Where(piece => piece.GetParent().Name == "WorkshopConnections" && piece.Visible && piece.Mesh is CylinderMesh && piece.Position.X > 0 == (rope == 0));

        public async Task Start(bool paused = false)
        {
            Do(Press.Space);
            await Until(() => scene.World.WorkshopPhase == WorkshopSimulationPhase.Running);
            await transport.Advance(2);
            if (paused) Do(Press.Pause);
            await Until(() => scene.World.WorkshopPhase == (paused ? WorkshopSimulationPhase.Paused : WorkshopSimulationPhase.Running));
        }

        /// <summary>Presses <paramref name="first"/>, holds its answer back, and goes on to <paramref name="moment"/>.</summary>
        public async Task HoldAnswerTo(Press first, Moment moment)
        {
            transport.HoldNextAcknowledgement = true;
            Do(first);
            if (moment == Moment.AtOnce) return;
            await transport.Advance(MovedOn);
            if (moment == Moment.Drawn) Frame();
            if (moment != Moment.Answered) return;
            var answers = transport.CompletedAcknowledgements.Count;
            transport.ReleaseAcknowledgement();
            await Until(() => transport.CompletedAcknowledgements.Count > answers, drawn: false);
        }

        public void Do(Press press)
        {
            if (press == Press.Cut) { Cut(0); return; }
            if (press == Press.Speed) { AskSpeed("7"); return; }
            if (press == Press.Space) { Strike(Key.Space); return; }
            Click(Named(Label(press)));
        }

        /// <summary>A key as the game gets it: the page sees it only if nothing that has the keyboard takes it first.</summary>
        public void Strike(Key key, bool command = false)
        {
            foreach (var pressed in new[] { true, false })
            {
                using var press = new InputEventKey { Keycode = key, CtrlPressed = command, Pressed = pressed };
                scene.GetViewport().PushInput(press);
            }
        }

        /// <summary>The answer stays out so long that the page says so.</summary>
        public void WaitLong()
        {
            transport.AnswerOverdue = true;
            Frame();
            Assert.StartsWith("This takes longer than usual.", Status, StringComparison.Ordinal);
        }

        public void AskSpeed(string value)
        {
            TypeSpeed(value);
            SpeedField.EmitSignal(LineEdit.SignalName.TextSubmitted, value);
        }

        public void TypeSpeed(string value)
        {
            Assert.True(SpeedCanBeSet, "the speed takes no number");
            SpeedField.Text = value;
        }

        /// <summary>Clicks this rope and then the button that cuts it.</summary>
        public void Cut(int rope)
        {
            Choose(rope);
            Click(Named("Cut rope"));
        }

        /// <summary>Clicks this rope half-way between the two levers, which hang at 6 m and 3 m.</summary>
        public void Choose(int rope) => ClickAt(PiecesOf(rope).MinBy(piece => MathF.Abs(piece.Position.Y - 4.5f))!.Position);
        public string[] Words => [.. All<Button>().Select(button => button.Text)];
        public bool AnyLooksPressed => new[] { Press.Reset, Press.Pause, Press.Resume, Press.Step }.Any(press => LooksPressed(Label(press)));

        /// <summary>As the pointer does it: a button that is off takes no press.</summary>
        private static void Click(Button button)
        {
            Assert.True(!button.Disabled && button.Visible, $"\"{button.Text}\" takes no press");
            button.EmitSignal(BaseButton.SignalName.Pressed);
        }

        public bool IsOff(string label) => Named(label).Disabled;
        public void PressEvenIfOff(string label) => Named(label).EmitSignal(BaseButton.SignalName.Pressed);

        public bool LooksPressed(string label)
        {
            var button = Named(label);
            return button.GetThemeStylebox("normal") == button.GetThemeStylebox("pressed");
        }

        private Button Named(string label) => Assert.Single(All<Button>(), button => button.Text == label || button.Name == label ||
            (button.HasMeta("action_label") && button.GetMeta("action_label").AsString() == label));

        public void ClickBesideTheParts() => ClickAt(new(-4, 4.5f, 0));
        public void Select(GpuBodyId part) => ClickAt(scene.World.Parts.Single(item => item.AuthoredId == part).GlobalPosition);

        private void ClickAt(Vector3 place)
        {
            using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
                Position = Assert.Single(All<Camera3D>()).UnprojectPosition(place) };
            scene._UnhandledInput(click);
        }

        /// <summary>One display frame of a 60 Hz screen: the engine's next frame, a sixtieth of a second later.</summary>
        public void Frame()
        {
            transport.StallBrowser(1000 / 60d);
            godot.Engine.Iteration();
            scene.World._Process(0); scene._Process(0);
        }

        /// <summary>Waits, drawing frames unless told not to, until the page shows what the answers on their way bring. A machine that
        /// runs on by itself goes one tick further at each look.</summary>
        public async Task Until(Func<bool> shown, bool drawn = true, bool runsOn = false)
        {
            var guard = new StallGuard(transport);
            while (true)
            {
                if (drawn) Frame();
                if (runsOn)
                {
                    var tick = transport.Advance(1);
                    Assert.True(tick.IsCompleted, "The tick has to end at once, or an answer could arrive between it and the look at the page.");
                    await tick;
                }
                if (shown()) return;
                Assert.False(guard.Stalls(), $"The page stays at {scene.World.WorkshopPhase}, \"{Status}\".");
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }

        private IEnumerable<T> All<T>() where T : Node =>
            scene.FindChildren("*", "", true, false).OfType<T>().Where(node => !node.IsQueuedForDeletion());
    }
}
