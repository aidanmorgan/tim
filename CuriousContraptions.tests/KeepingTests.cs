using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The machine is kept (player-experience.md, "The machine is kept"). A reload is a second page over the same store.</summary>
public sealed partial class PalettePlacementTests
{
    private const string AsLeft = "Your machine is as you left it.", NotKept = "This browser does not keep your machine. A reload loses it.",
        FromElsewhere = "Your last machine here comes from another version of the game and cannot be opened.",
        NotFetched = "Your machine here could not be fetched. Changes here are not kept. A reload tries again.",
        Fetching = "Fetching your machine from this browser. One moment.";
    /// <summary>What the page writes to the browser's log for us when it tells the player <see cref="NotKept"/>.</summary>
    private const string Unkept = "Workshop fault at UiHandler: System.";

    /// <summary>Time that passes when a test says so.</summary>
    private sealed class HandClock : TimeProvider
    {
        private readonly List<Alarm> _alarms = [];
        private TimeSpan _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now.Ticks;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var alarm = new Alarm(this, () => callback(state));
            alarm.Change(dueTime, period);
            _alarms.Add(alarm);
            return alarm;
        }
        public void Pass(double seconds)
        {
            _now += TimeSpan.FromSeconds(seconds);
            foreach (var alarm in _alarms.Where(alarm => alarm.Due <= _now).ToArray())
            {
                alarm.Due = null;
                alarm.Ring();
            }
        }

        private sealed class Alarm(HandClock clock, Action ring) : ITimer
        {
            public TimeSpan? Due { get; set; }
            public void Ring() => ring();
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime < TimeSpan.Zero ? null : clock._now + dueTime;
                return true;
            }
            public void Dispose() => clock._alarms.Remove(this);
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    /// <summary>Opens the page in the browser of this store, plays on it and shuts it.</summary>
    /// <param name="start">What happens while the page waits for the browser at its start.</param>
    private void Visit(MemoryStore store, Action<Workshop> play, IWorkshopClient? client = null, HandClock? clock = null, Action<Workshop>? start = null) => OnPageOf(() =>
    {
        var scene = new Workshop { Name = "Workshop", SaveStore = store, KeepingClock = clock ?? new HandClock() };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        scene.ClientFactory = () => Task.FromResult(client ?? new PlacementClient(PlacementAnswer.Applied));
        scene.SearchTime = scene.FinishTime = TimeSpan.MaxValue;
        scene.SearchClock = new SearchClock();
        godot.Tree.Root.AddChild(scene);
        scene.SetProcess(false);
        start?.Invoke(scene);
        Ended(scene.Startup);
        return scene;
    }, 1366, 650, 1, play);

    private static void AssertSameMachine(WorkshopConstruction expected, WorkshopConstruction actual)
    {
        Assert.Equal(expected.Puzzle, actual.Puzzle);
        Assert.Equal(expected.Instances, actual.Instances);
        Assert.Equal(expected.Connections, actual.Connections);
        Assert.Equal(expected.Atmosphere, actual.Atmosphere);
    }

    private static string TaskOf(PuzzleId lesson) => PuzzleCatalogue.Presentation(lesson).Task;
    private static Button StartAgainButton(Workshop scene) => ActionButton(scene, "Start again");
    private static int PartCount(Workshop scene) => scene.World.Construction.Instances.Count;

    /// <summary>M1 and M6. A reload, here in the middle of a run, opens the same level with the same machine as it was built: its parts, a strand
    /// of each kind, a turned part and a setting. It runs as before. failure: the player comes back to an empty bench, to a machine without
    /// its strands, or to one that lies as the run left it. Control: a browser that has never shown the game opens the first lesson with its
    /// task.</summary>
    [Fact]
    public async Task AReloadBringsBackTheMachineAsItWasBuilt()
    {
        var store = MemoryStore.NewBrowser();
        WorkshopConstruction built = default;
        await using var before = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        await using var after = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var travelled = 0f;
        InTurn(() => Visit(store, scene =>
        {
            var first = PuzzleCatalogue.Playable[0];
            Assert.Equal((first, TaskOf(first)), (scene.World.Construction.Puzzle.Id, Status(scene)));
            Open(scene, default);
            (string Part, float X, float Y)[] parts = [("battery", -4, 5), ("motor", -1, 5), ("conveyor", 2, 2.5f), ("ball", 2, 3.5f), ("switch", 2, 6), ("lamp", 5, 6),
                ("rope_anchor", -4, 3), ("weight", -2, 1.5f)];
            foreach (var (part, x, y) in parts) PlaceAt(scene, new(part), new(x, y, 0));
            Frame(scene);
            var ids = scene.World.Construction.Instances.Select(part => part.Id.Value).ToArray();
            Connect("Power", 0, "Supply", 1, "PowerIn");
            Connect("Belt", 1, "Drive", 2, "DriveIn");
            Connect("Signal", 4, "ActivationOut", 5, "ActivationIn");
            Connect("Rope", 6, "Tie", 7, "Tie");
            Strike(scene, Key.Escape, Key.Escape);
            Press(scene, BodyAt(scene, ids[5]));
            Action(scene, "Turn 90°");
            var battery = (WorkshopGenericInstance)scene.World.Construction.Instances[0];
            Ended(scene.Ask(_ => scene.ApplyDeclaredParametersAsync(battery.Id,
                new(new Dictionary<ParameterId, float>(battery.Parameters.ToDictionary()) { [new("capacity")] = 900f }))));
            built = scene.World.Construction;
            Assert.Equal(4, built.Connections.Select(strand => strand.Domain).Distinct().Count());
            travelled = RunFor(scene, before, ids[3]);
            Assert.True(MathF.Abs(travelled) > .2f, $"precondition: the belt carries the ball, here {travelled} m");
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);

            void Connect(string tool, int from, string output, int to, string input)
            {
                TakeTool(scene, tool);
                Press(scene, SocketAt(scene, ids[from], output));
                Press(scene, SocketAt(scene, ids[to], input));
                Assert.True(scene.World.Construction.Connections.Any(strand => strand.Source.Value == ids[from] && strand.Target.Value == ids[to]),
                    $"precondition: {tool} connects the two; the page says: {Status(scene)}");
            }
        }, new WorkshopIntegrationClient(before)));

        InTurn(() => Visit(store, scene =>
        {
            Assert.Equal(AsLeft, Status(scene));
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            AssertSameMachine(built, scene.World.Construction);
            Assert.True(ActionButton(scene, "↺ Undo").Disabled);
            // The same outcome to a centimetre, far less than a part's own size.
            Assert.InRange(RunFor(scene, after, built.Instances[3].Id.Value), travelled - .01f, travelled + .01f);
        }, new WorkshopIntegrationClient(after)));

        // How far along the bench a part gets in two seconds.
        float RunFor(Workshop scene, WorkshopIntegrationHarness harness, ulong part)
        {
            Press(scene, Middle(RunButton(scene)));
            Ended(harness.Advance(1));
            var start = At();
            Ended(harness.Advance(2 * PlayRun.Hz));
            Frame(scene);
            return At() - start;

            float At()
            {
                Assert.True(harness.Committed.Bodies.TryGet(new(part), out var body));
                return (body.Body.Cell.X + body.Body.Local.X) / 16f;
            }
        }
    }

    /// <summary>Save replaces an older save by a machine, but never by an empty bench. failure: a player who presses Save where Load used to be
    /// loses the saved machine; Load then brings an empty bench. Before the first save nobody is promised one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveReplacesAMachineOnlyByAMachine(bool emptied) => InTurn(() => Visit(MemoryStore.NewBrowser(), scene =>
    {
        Open(scene, default);
        Action(scene, "Save");
        Assert.Equal("The bench is empty, so nothing was saved.", Status(scene));
        PlaceAt(scene, new("ball"), new(-2, 3, 0));
        Action(scene, "Save");
        var wanted = scene.World.Construction;
        if (emptied) Action(scene, "Start again");
        else
        {
            PlaceAt(scene, new("lamp"), new(2, 3, 0));
            wanted = scene.World.Construction;
        }
        Action(scene, "Save");
        Assert.Equal(emptied ? "The bench is empty, so nothing was saved. Load opens what you saved before." : "Saved in this browser.", Status(scene));
        if (!emptied) Action(scene, "Start again");
        Assert.Empty(scene.World.Construction.Instances);
        Action(scene, "Load");
        AssertSameMachine(wanted, scene.World.Construction);
    }));

    /// <summary>After Save on an empty bench the next press is carried out at once, even if the browser never says whether there is a save. failure:
    /// parts that the player places wait ten seconds, or the late answer wipes out why the next press was refused.</summary>
    [Fact]
    public void AnEmptySaveHoldsUpNothing() => InTurn(() =>
    {
        const string Empty = "The bench is empty, so nothing was saved.";
        var (answer, client) = (new TaskCompletionSource(), new PlacementClient(PlacementAnswer.Applied));
        var store = new MemoryStore { Bytes = [1], LoadReady = answer.Task };
        Visit(store, scene =>
        {
            Action(scene, "Save");
            Assert.Equal(Empty, Status(scene));
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            Assert.Equal(1, PartCount(scene));
            Assert.Empty(Undo(scene));
            Action(scene, "Save");
            client.RefusesNextFor = WorkshopRejection.Capacity;
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            var refusal = Status(scene);
            Assert.NotEqual(Empty, refusal);
            answer.SetResult();
            Assert.Equal(refusal, Status(scene));
        }, client, clock: new HandClock());
    });

    /// <summary>M2. Each level brings its own machine back, in this visit and after a reload, and none of it touches the save that the player made.
    /// What a Load brings is kept like any other change, and what it replaced comes back by Undo. failure: a look at another lesson costs the
    /// machine, or the next Load brings a machine that was never saved.</summary>
    [Fact]
    public void EachLevelKeepsItsOwnMachine() => InTurn(() =>
    {
        var store = MemoryStore.NewBrowser();
        var lesson = PuzzleCatalogue.Playable[0];
        WorkshopConstruction saved = default, free = default, inLesson = default;
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            inLesson = scene.World.Construction;
            Open(scene, default);
            PlaceAt(scene, new("ball"), new(-2, 3, 0));
            Action(scene, "Save");
            saved = scene.World.Construction;
            PlaceAt(scene, new("lamp"), new(2, 3, 0));
            free = scene.World.Construction;
            Open(scene, lesson);
            AssertLeft(scene, inLesson);
            Open(scene, default);
            AssertLeft(scene, free);
        });
        Visit(store, scene =>
        {
            AssertLeft(scene, free);
            Open(scene, lesson);
            AssertLeft(scene, inLesson);
            Action(scene, "Load");
            AssertSameMachine(saved, scene.World.Construction);
        });
        Visit(store, scene =>
        {
            AssertLeft(scene, saved);
            Open(scene, lesson);
            Action(scene, "Load"); // The same machine stands there already, so nothing is replaced.
            Assert.Equal("Loaded.", Status(scene));
            PlaceAt(scene, new("lamp"), new(2, 3, 0));
            free = scene.World.Construction;
            Open(scene, lesson);
            Action(scene, "Load");
            Assert.Empty(Undo(scene));
            AssertSameMachine(free, scene.World.Construction);
        });
        Visit(store, scene => AssertLeft(scene, free));

        static void AssertLeft(Workshop scene, WorkshopConstruction machine)
        {
            AssertSameMachine(machine, scene.World.Construction);
            Assert.Equal(AsLeft, Status(scene));
        }
    });

    /// <summary>M3. "Start again" puts the level back as it was at first, one Undo brings the machine back, and a reload shows what stood last. It is
    /// off while nothing has been changed, and during a run. The difficulty that the player chose is no change and stays, and so do his older
    /// steps of Undo. failure: a player who spoiled a lesson cannot begin anew, one press on "Start again" costs the machine or what he could
    /// undo before it, or the lesson is suddenly easier.</summary>
    [Theory]
    [InlineData("first_principles", "ramp")]
    [InlineData(null, "ball")]
    public void StartAgainPutsTheLevelBackAndUndoBringsTheMachine(string? name, string part) => InTurn(() =>
    {
        var store = MemoryStore.NewBrowser();
        var level = name is null ? default : new PuzzleId(name);
        WorkshopConstruction machine = default;
        var atFirst = 0;
        Visit(store, scene =>
        {
            Open(scene, level);
            atFirst = PartCount(scene);
            Assert.Single(Descendants<HSlider>(scene)).Value = 80;
            Frame(scene);
            Assert.True(StartAgainButton(scene).Disabled);
            var difficulty = scene.World.Construction.Puzzle.Precision;
            if (level.IsAuthored) Assert.Equal(.8f, difficulty.Value, .005f); // The nearest step of the slider.
            PlaceAt(scene, new(part), new(0, 4, 0));
            PlaceAt(scene, new(part), new(3, 4, 0));
            machine = scene.World.Construction;
            Press(scene, Middle(RunButton(scene)));
            Assert.True(StartAgainButton(scene).Disabled);
            Action(scene, "↶ Reset");
            Frame(scene);
            Assert.False(StartAgainButton(scene).Disabled);
            Action(scene, "Start again");
            Assert.Equal((level, atFirst), (scene.World.Construction.Puzzle.Id, PartCount(scene)));
            Assert.Equal("Started again. Undo brings your machine back.", Status(scene));
            Assert.Equal(difficulty, scene.World.Construction.Puzzle.Precision);
            Frame(scene);
            Assert.True(StartAgainButton(scene).Disabled);
            var slider = Assert.Single(Descendants<HSlider>(scene));
            if (level.IsAuthored) Choose(20);
            UndoesStartAgain();
            if (level.IsAuthored)
            {
                // The slider stands where the difficulty is again, so the one from before the Undo can be chosen.
                Assert.Equal(80, slider.Value);
                Choose(20);
                Assert.Equal(.2f, scene.World.Construction.Puzzle.Precision.Value, .005f);
                Choose(80);
            }
            Assert.Empty(Undo(scene));
            Assert.Equal(atFirst + 1, PartCount(scene));
            machine = scene.World.Construction;
            Action(scene, "Start again");
            UndoesStartAgain();

            void Choose(int difficultyShown)
            {
                slider.Value = difficultyShown;
                Frame(scene);
            }
            void UndoesStartAgain()
            {
                Assert.Empty(Undo(scene));
                AssertSameMachine(machine, scene.World.Construction);
                Assert.Equal("Undone: Start again.", Status(scene));
            }
        });
        Visit(store, scene =>
        {
            AssertSameMachine(machine, scene.World.Construction);
            Action(scene, "Start again");
        });
        Visit(store, scene =>
        {
            Assert.Equal((level, atFirst), (scene.World.Construction.Puzzle.Id, PartCount(scene)));
            Assert.NotEqual(AsLeft, Status(scene));
        });
    });

    /// <summary>M4. Ten changes while the first write is still under way are each on the bench at once, and the tenth is what a reload brings.
    /// The slow store is a condition of the test. failure: the player waits for the browser at every change, or an older machine is kept
    /// over a newer one.</summary>
    [Fact]
    public void ASlowBrowserKeepsTheLastOfManyChanges() => InTurn(() =>
    {
        var (store, written) = (new MemoryStore(), new TaskCompletionSource());
        store.KeptWritesReady = written.Task;
        WorkshopConstruction last = default;
        Visit(store, scene =>
        {
            for (var change = 0; change < 10; change++)
            {
                PlaceAt(scene, new("ball"), new(-4 + 2 * (change % 5), 3 + 2 * (change / 5), 0));
                Assert.Equal(change + 1, PartCount(scene));
            }
            last = scene.World.Construction;
            written.SetResult();
        });
        Visit(store, scene => AssertSameMachine(last, scene.World.Construction));
    });

    public enum Trouble { NoStore, Refused, Silent, OtherVersion }

    /// <summary>M5. Whatever is wrong with what the browser keeps, a level opens, the page says so, and building and Run work. A machine that the
    /// browser has and does not give is still there after a reload; only one that this game cannot read is replaced. The stores that refuse and the
    /// one that never answers are conditions of the test. failure: the game does not start, the player is told at every change, or his first
    /// change replaces a machine that he has not seen.</summary>
    [Theory]
    [InlineData(Trouble.NoStore, NotKept)]
    [InlineData(Trouble.Refused, NotFetched)]
    [InlineData(Trouble.Silent, NotFetched)]
    [InlineData(Trouble.OtherVersion, FromElsewhere)]
    public void ALevelOpensWhateverTheBrowserKeeps(Trouble trouble, string words) => InTurn(() =>
    {
        var (store, clock, lesson) = (MemoryStore.NewBrowser(), new HandClock(), PuzzleCatalogue.Playable[0]);
        var atFirst = 0;
        WorkshopConstruction stored = default, changed = default;
        Visit(store, scene =>
        {
            atFirst = PartCount(scene);
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            stored = scene.World.Construction;
        });
        store.RefusesToKeep = trouble == Trouble.NoStore;
        if (trouble == Trouble.Refused) store.Damaged = lesson;
        if (trouble == Trouble.Silent) store.KeptReadsReady = new TaskCompletionSource().Task;
        if (trouble == Trouble.OtherVersion) store.Replace(lesson, [1, 2, 3, 4]);

        Visit(store, scene =>
        {
            Assert.Equal((lesson, atFirst), (scene.World.Construction.Puzzle.Id, PartCount(scene)));
            Assert.Equal($"{words} {TaskOf(lesson)}", Status(scene));
            Change(0);
            Press(scene, Middle(RunButton(scene)));
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            Action(scene, "↶ Reset");
            Frame(scene);
            Assert.DoesNotContain(words, Status(scene), StringComparison.Ordinal);
            (store.RefusesToKeep, store.Damaged, store.KeptReadsReady) = (false, null, null);
            Change(3);
            changed = scene.World.Construction;
            if (trouble != Trouble.OtherVersion) godot.Errors.Expect(Unkept);

            void Change(float x)
            {
                PlaceAt(scene, new("ramp"), new(x, 4, 0));
                Frame(scene);
                Assert.DoesNotContain(words, Status(scene), StringComparison.Ordinal);
            }
        }, clock: clock, start: _ => clock.Pass(10));
        Visit(store, scene => AssertSameMachine(trouble == Trouble.OtherVersion ? changed : stored, scene.World.Construction));
    });

    /// <summary>M5, the control. While one machine cannot be fetched, the player reads it each time that he opens this level, and every other level is
    /// kept. failure: he builds on where nothing is kept without having been told, or one broken place costs all other machines.</summary>
    [Fact]
    public void OneMachineThatCannotBeFetchedIsToldEachTimeAndCostsNoOther() => InTurn(() =>
    {
        var (store, lesson) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0]);
        WorkshopConstruction free = default;
        Visit(store, scene =>
        {
            store.Damaged = lesson;
            PlaceAt(scene, new("ramp"), new(0, 4, 0)); // Its write is refused, and tried again from now on.
            Open(scene, default);
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            free = scene.World.Construction;
            godot.Errors.Expect(Unkept);
        });
        Visit(store, scene =>
        {
            AssertSameMachine(free, scene.World.Construction);
            for (var time = 0; time < 2; time++)
            {
                Open(scene, lesson);
                Assert.Equal($"{NotFetched} {TaskOf(lesson)}", Status(scene));
                godot.Errors.Expect(Unkept);
                Open(scene, default);
                Assert.Equal(AsLeft, Status(scene));
            }
        });
    });

    /// <summary>M5. A machine that comes after some seconds is waited for, at the start and in the level list, and the player reads what for. What he
    /// builds then stands on the machine that came. failure: the level opens without the machine, and the first change replaces it.</summary>
    [Fact]
    public void AMachineThatComesLateIsWaitedFor() => InTurn(() =>
    {
        var (store, clock, lesson) = (MemoryStore.NewBrowser(), new HandClock(), PuzzleCatalogue.Playable[0]);
        WorkshopConstruction inLesson = default, free = default;
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            inLesson = scene.World.Construction;
            Open(scene, default);
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            free = scene.World.Construction;
        });
        var answer = Hold();
        Visit(store, scene =>
        {
            AssertCame(scene, free);
            answer = Hold();
            var picker = Assert.IsAssignableFrom<OptionButton>(Named(scene, "LevelPicker"));
            picker.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            ComeLate(scene);
            AssertCame(scene, inLesson);
            PlaceAt(scene, new("ramp"), new(3, 4, 0));
            inLesson = scene.World.Construction;
        }, clock: clock, start: ComeLate);
        Visit(store, scene => AssertCame(scene, inLesson));

        TaskCompletionSource Hold()
        {
            var ready = new TaskCompletionSource();
            store.KeptReadsReady = ready.Task;
            return ready;
        }
        void ComeLate(Workshop scene)
        {
            clock.Pass(.9);
            Assert.NotEqual(Fetching, Status(scene));
            clock.Pass(.2);
            Assert.Equal(Fetching, Status(scene));
            clock.Pass(8);
            store.KeptReadsReady = null;
            answer.SetResult();
        }
        static void AssertCame(Workshop scene, WorkshopConstruction machine)
        {
            AssertSameMachine(machine, scene.World.Construction);
            Assert.Equal(AsLeft, Status(scene));
        }
    });

    /// <summary>Two windows of one browser. A level opens with what the other window made of it since. failure: the first window brings its own older
    /// machine back, and its next change replaces an hour of work.</summary>
    [Fact]
    public void ALevelOpensWithWhatAnotherWindowMadeOfIt() => InTurn(() =>
    {
        var (store, lesson) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0]);
        Visit(store, one =>
        {
            PlaceAt(one, new("ramp"), new(0, 4, 0));
            Open(one, default);
            WorkshopConstruction newer = default;
            Visit(store, other =>
            {
                Open(other, lesson);
                PlaceAt(other, new("ramp"), new(3, 4, 0));
                newer = other.World.Construction;
            });
            Open(one, lesson);
            AssertSameMachine(newer, one.World.Construction);
        });
    });

    /// <summary>A kept machine that the simulation refuses gives way to the level as it is at first, which can be played, and the player reads why.
    /// The next change replaces one that can never stand there, and not one that the device has no room for now: that comes back when there is room.
    /// failure: the level does not open at all, or the bench is empty without a word, or a lack of memory that passes costs a large machine for
    /// good.</summary>
    [Theory]
    [InlineData(WorkshopRejection.InvalidConstruction, FromElsewhere, true)]
    [InlineData(WorkshopRejection.Capacity, $"Your last machine here is now too large for this device. {StillThere}", false)]
    public void AKeptMachineThatIsRefusedGivesWayToTheLevel(WorkshopRejection reason, string words, bool replaced) => InTurn(() =>
    {
        var (store, lesson, client) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0], new PlacementClient(PlacementAnswer.Applied));
        WorkshopConstruction refused = default, changed = default;
        Visit(store, scene =>
        {
            var atFirst = PartCount(scene);
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            refused = scene.World.Construction;
            Open(scene, default);
            client.RefusesNextFor = reason;
            Open(scene, lesson);
            Assert.Equal((atFirst, $"{words} {TaskOf(lesson)}"), (PartCount(scene), Status(scene)));
            PlaceAt(scene, new("ramp"), new(3, 4, 0));
            Assert.Equal(atFirst + 1, PartCount(scene));
            changed = scene.World.Construction;
        }, client);
        Visit(store, scene =>
        {
            AssertSameMachine(replaced ? changed : refused, scene.World.Construction);
            // There is room again, so what the player builds on it is kept.
            PlaceAt(scene, new("ramp"), new(-3, 4, 0));
            changed = scene.World.Construction;
        });
        Visit(store, scene => AssertSameMachine(changed, scene.World.Construction));
    });
    private const string StillThere = "Your machine is still in this browser. Changes here are not kept.";

    /// <summary>In the same visit: the machine that the device had no room for stands there again once there is room, with the changes that came
    /// after, whether the level is opened again or Undo of the Load brings it. A machine that Load brings meanwhile does not replace it, and the
    /// player is told. This holds too where the browser never took the large machine and only the page has it. failure: a Load, or building on,
    /// after a lack of memory costs the large machine, or changes are lost without a word.</summary>
    [Theory]
    [InlineData(false, true, StillThere)]
    [InlineData(true, true, StillThere)]
    [InlineData(true, false, "This browser may not have your machine yet. Changes here are not kept.")]
    public void AMachineWithoutRoomComesBackWhenThereIsRoom(bool byUndo, bool written, string words) => InTurn(() =>
    {
        var (store, lesson, client) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0], new PlacementClient(PlacementAnswer.Applied));
        WorkshopConstruction last = default;
        Visit(store, scene =>
        {
            Action(scene, "Save");
            store.Damaged = written ? null : lesson;
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            var large = scene.World.Construction;
            Open(scene, default);
            client.RefusesNextFor = WorkshopRejection.Capacity;
            Open(scene, lesson);
            Open(scene, default);
            Action(scene, "Load");
            Assert.Equal((lesson, $"Loaded. Undo brings your machine back. {words}"), (scene.World.Construction.Puzzle.Id, Status(scene)));
            if (byUndo) Assert.Empty(Undo(scene));
            else
            {
                Open(scene, default);
                Open(scene, lesson);
            }
            AssertSameMachine(large, scene.World.Construction);
            store.Damaged = null;
            PlaceAt(scene, new("ramp"), new(3, 4, 0));
            last = scene.World.Construction;
            if (!written) godot.Errors.Expect(Unkept);
        }, client);
        Visit(store, scene => AssertSameMachine(last, scene.World.Construction));
    });

    /// <summary>A change whose write fails after the player has gone to another level is told there, with the name of the level: once, not over words
    /// that he has just been given, and before he reloads because the machine no longer answers. failure: he changes a lesson, goes on
    /// elsewhere, and a reload brings the lesson without the change, though nobody said so. Control: the write gets through, and nothing is
    /// said.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMachineThatIsLostAfterItsLevelWasLeftIsToldWithTheLevel(bool lost) => InTurn(() =>
    {
        var (store, clock, client, lesson) = (MemoryStore.NewBrowser(), new HandClock(), new PlacementClient(PlacementAnswer.Applied), PuzzleCatalogue.Playable[0]);
        var words = $"This browser does not keep your machine in \"{PuzzleCatalogue.Presentation(lesson).Title}\". A reload loses it.";
        Visit(store, scene =>
        {
            var answer = new TaskCompletionSource();
            store.KeptWritesReady = answer.Task;
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            Open(scene, default);
            store.KeptWritesReady = null;
            if (!lost) answer.SetResult();
            clock.Pass(10);
            store.Damaged = lost ? lesson : null;
            Action(scene, "Save");
            var refusal = Status(scene);
            Later(1);
            Assert.Equal(refusal, Status(scene));
            Later(10);
            Assert.Equal(lost ? words : refusal, Status(scene));
            PlaceAt(scene, new("ball"), new(0, 4, 0)); // The lesson's write is tried again, and fails again.
            Later(10);
            Assert.NotEqual(words, Status(scene));
            client.TransportState = WorkshopTransportState.RecoveryBlocked;
            Frame(scene);
            Assert.Equal("The machine no longer answers. Reload the page. " + (lost ? words : "Your machine is kept."), Status(scene));
            if (lost) godot.Errors.Expect(Unkept);

            void Later(double seconds)
            {
                Frame(scene);
                clock.Pass(seconds);
                Frame(scene);
            }
        }, client, clock);
    });

    /// <summary>A kept machine that does not get through at the start leaves an empty bench. The player is told, and a part that he places there does
    /// not replace the machine. failure: the first part costs the whole machine of the free workshop.</summary>
    [Fact]
    public void AMachineThatDidNotGetThroughAtTheStartIsStillKept() => InTurn(() =>
    {
        var (store, reads, client) = (new MemoryStore(), new TaskCompletionSource(), new PlacementClient(PlacementAnswer.Applied));
        WorkshopConstruction machine = default;
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            machine = scene.World.Construction;
        });
        store.KeptReadsReady = reads.Task;
        Visit(store, scene =>
        {
            Assert.Empty(scene.World.Construction.Instances);
            Assert.EndsWith(NotFetched, Status(scene), StringComparison.Ordinal);
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            Assert.Equal(1, PartCount(scene));
        }, client, start: _ =>
        {
            client.RefusesNextFor = WorkshopRejection.Transport;
            reads.SetResult();
        });
        Visit(store, scene => AssertSameMachine(machine, scene.World.Construction));
    });

    /// <summary>One Undo brings back the machine that a Load replaced: the one on the bench, or, when the save belongs to another level, the one that
    /// was kept there. The machine of the lesson that was left stays with its lesson. failure: Load, pressed in a lesson, costs the player the
    /// machine of the Free workshop.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneUndoBringsBackWhatALoadReplaced(bool fromALesson) => InTurn(() =>
    {
        var (store, lesson) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0]);
        WorkshopConstruction replaced = default, inLesson = default;
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            inLesson = scene.World.Construction;
            Open(scene, default);
            PlaceAt(scene, new("ball"), new(-2, 3, 0));
            Action(scene, "Save");
            var saved = scene.World.Construction;
            Action(scene, "Start again");
            foreach (var x in new[] { -4, 0, 4 }) PlaceAt(scene, new("lamp"), new(x, 3, 0));
            replaced = scene.World.Construction;
            if (fromALesson) Open(scene, lesson);
            Action(scene, "Load");
            AssertSameMachine(saved, scene.World.Construction);
            Assert.Equal("Loaded. Undo brings your machine back.", Status(scene));
            Assert.Empty(Undo(scene));
            AssertSameMachine(replaced, scene.World.Construction);
            Assert.Equal("Undone: Load.", Status(scene));
        });
        Visit(store, scene =>
        {
            AssertSameMachine(replaced, scene.World.Construction);
            Open(scene, lesson);
            AssertSameMachine(inLesson, scene.World.Construction);
        });
    });

    /// <summary>M5, the control. A browser that stops keeping is told of at that change and not at the next one, and again when it stops a second
    /// time. failure: the player hears of it only when the machine is lost.</summary>
    [Fact]
    public void EachTimeTheBrowserStopsKeepingIsToldOnce() => InTurn(() =>
    {
        var store = new MemoryStore();
        Visit(store, scene =>
        {
            for (var time = 0; time < 2; time++)
            {
                store.RefusesToKeep = false;
                Assert.NotEqual(NotKept, AfterAChange(3 * time, 2));
                store.RefusesToKeep = true;
                Assert.Equal(NotKept, AfterAChange(3 * time, 4));
                Assert.NotEqual(NotKept, AfterAChange(3 * time, 6));
                godot.Errors.Expect(Unkept);
            }

            string AfterAChange(float x, float y)
            {
                PlaceAt(scene, new("ball"), new(x - 3, y, 0));
                Frame(scene);
                return Status(scene);
            }
        });
    });

    /// <summary>The start asks for the name of the level and then for its machine, and waits ten seconds for both together. failure: the player looks at
    /// the loading screen for twenty.</summary>
    [Fact]
    public void TheStartWaitsOnceForTheNameAndTheMachine() => InTurn(() =>
    {
        var (store, clock, name) = (new MemoryStore(), new HandClock(), new TaskCompletionSource());
        store.KeptReadsReady = name.Task;
        Visit(store, scene =>
        {
            Assert.Equal((default, NotFetched), (scene.World.Construction.Puzzle.Id, Status(scene)));
            godot.Errors.Expect(Unkept);
        }, clock: clock, start: _ =>
        {
            clock.Pass(6);
            store.KeptReadsReady = new TaskCompletionSource().Task;
            name.SetResult();
            clock.Pass(4);
        });
    });

    /// <summary>One level with its browser, driven through the keeper's own members.</summary>
    private sealed class KeptLevel
    {
        private static readonly PuzzleId Level = PuzzleCatalogue.Playable[0];
        private readonly MemoryStore _store = MemoryStore.NewBrowser();
        private readonly MachineKeeper _keeper;
        private byte _changes;

        // A machine is here only a number, the next free identity.
        public KeptLevel() => _keeper = new(_store, machine => [(byte)machine.NextBodyId.Value],
            (_, stored) => new(KeptState.Machine, new(default, new(Convert.FromBase64String(stored)[0]))), new HandClock(), new WorkshopDiagnostics());

        public Keeping State => _keeper.StateOf(Level);

        public static async Task<KeptLevel> In(Keeping state)
        {
            var level = new KeptLevel();
            KeepingEvent[] way = state switch
            {
                Keeping.NotFetched => [],
                Keeping.Kept => [KeepingEvent.Fetched],
                Keeping.Unwritten => [KeepingEvent.Fetched, KeepingEvent.Changed],
                Keeping.Failed => [KeepingEvent.Fetched, KeepingEvent.Changed, KeepingEvent.WriteFailed],
                Keeping.FailedAndTold => [KeepingEvent.Fetched, KeepingEvent.Changed, KeepingEvent.WriteFailed, KeepingEvent.Told],
                Keeping.Withheld => [KeepingEvent.Fetched, KeepingEvent.NoRoom],
                Keeping.WithheldUnwritten => [KeepingEvent.Fetched, KeepingEvent.Changed, KeepingEvent.NoRoom],
                _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Not a state.")
            };
            foreach (var step in way) await level.Meets(step);
            Assert.Equal(state, level.State);
            return level;
        }

        public async Task Meets(KeepingEvent happened)
        {
            _store.Damaged = happened is KeepingEvent.NoAnswer or KeepingEvent.WriteFailed ? Level : null;
            switch (happened)
            {
                case KeepingEvent.Fetched or KeepingEvent.NoAnswer: await _keeper.ReadAsync(Level); break;
                case KeepingEvent.NotShown: _keeper.NotShown(Level); break;
                case KeepingEvent.Opened or KeepingEvent.NoRoom: _keeper.Shown(Level, happened == KeepingEvent.NoRoom); break;
                case KeepingEvent.Changed: _keeper.Keep(Level, new(default, new(++_changes))); break;
                case KeepingEvent.Written or KeepingEvent.WriteFailed: await _keeper.WriteAsync(); break;
                case KeepingEvent.Told: _keeper.Told(Level); break;
                default: throw new ArgumentOutOfRangeException(nameof(happened), happened, "Not an event.");
            }
            _store.Damaged = null;
        }

        /// <summary>One write is under way while the machine changes, and it ends before the newer one is written.</summary>
        public async Task<bool> KeepsTheNewerOne(bool withoutRoom, Keeping wanted)
        {
            var (older, newer) = (new TaskCompletionSource(), new TaskCompletionSource());
            _store.KeptWritesReady = older.Task;
            var writes = _keeper.WriteAsync();
            await Meets(KeepingEvent.Changed);
            if (withoutRoom) await Meets(KeepingEvent.NoRoom);
            _store.KeptWritesReady = newer.Task;
            older.SetResult();
            Assert.Equal(wanted, State);
            newer.SetResult();
            await writes;
            return await _store.Load(StoredPlace.MachineOf(Level)) == Convert.ToBase64String([_changes]);
        }

        public bool Tells() => _keeper.NotKept(Level, untold: true) == Level;

        public async Task<bool> OpensWhatTheBrowserHas()
        {
            _store.Replace(Level, [99]);
            return (await _keeper.ReadAsync(Level)).Machine.NextBodyId.Value == 99;
        }

        public async Task<bool> WritesAChange()
        {
            await Meets(KeepingEvent.Changed);
            await _keeper.WriteAsync();
            return await _store.Load(StoredPlace.MachineOf(Level)) == Convert.ToBase64String([_changes]);
        }
    }

    /// <summary>The table of the contract: every state of a level with every event, and what each state means for reading, writing and telling.
    /// failure: a machine that the page still holds is forgotten, or a stored one that the player has not seen is replaced, or a loss is not
    /// told. The end of an older write needs a change on the way and is walked by <see cref="AnOlderWriteNeverPassesForTheNewerMachine"/>.</summary>
    [Fact]
    public async Task EveryStateOfALevelHasOneAnswerToEveryEvent()
    {
        const Keeping n = Keeping.NotFetched, k = Keeping.Kept, u = Keeping.Unwritten, f = Keeping.Failed, t = Keeping.FailedAndTold,
            w = Keeping.Withheld, p = Keeping.WithheldUnwritten;
        (Keeping State, Keeping[] After, bool Opens, bool Writes, bool Tells)[] table =
        [ //  Fetched, NoAnswer, NotShown, Opened, NoRoom, Changed, Written, WriteFailed, Told
            (n, [k, n, n, n, n, n, n, n, n], true, false, false),
            (k, [k, n, n, k, w, u, k, k, k], true, true, false),
            (u, [u, u, u, u, p, u, k, f, u], false, true, false),
            (f, [f, f, f, f, p, f, k, f, t], false, true, true),
            (t, [t, t, t, t, p, t, k, t, t], false, true, false),
            (w, [w, n, w, k, w, w, w, w, w], true, false, false),
            (p, [p, p, p, u, p, p, w, p, p], false, false, false)
        ];
        Assert.Equal(System.Enum.GetValues<Keeping>(), table.Select(row => row.State));
        var events = System.Enum.GetValues<KeepingEvent>().Except([KeepingEvent.OlderWritten]).ToArray();
        foreach (var row in table)
        {
            foreach (var (happened, after) in events.Zip(row.After))
            {
                var level = await KeptLevel.In(row.State);
                await level.Meets(happened);
                Assert.Equal((row.State, happened, after), (row.State, happened, level.State));
            }
            Assert.Equal(events.Length, row.After.Length);
            Assert.Equal((row.State, row.Opens), (row.State, await (await KeptLevel.In(row.State)).OpensWhatTheBrowserHas()));
            Assert.Equal((row.State, row.Writes), (row.State, await (await KeptLevel.In(row.State)).WritesAChange()));
            Assert.Equal((row.State, row.Tells), (row.State, (await KeptLevel.In(row.State)).Tells()));
        }
    }

    /// <summary>The last event of the table: a write ends after the machine has changed. failure: the newer machine counts as written, and where the
    /// device has no room for it just then, it is lost.</summary>
    [Fact]
    public void AnOlderWriteNeverPassesForTheNewerMachine() => InTurn(() =>
    {
        foreach (var state in (Keeping[])[Keeping.Unwritten, Keeping.Failed, Keeping.FailedAndTold])
        {
            Assert.True(EndsAtOnce(EndsAtOnce(KeptLevel.In(state)).KeepsTheNewerOne(withoutRoom: false, Keeping.Unwritten)));
            Assert.True(EndsAtOnce(EndsAtOnce(KeptLevel.In(state)).KeepsTheNewerOne(withoutRoom: true, Keeping.WithheldUnwritten)));
        }

        static T EndsAtOnce<T>(Task<T> work)
        {
            Assert.True(work.IsCompleted);
            return work.GetAwaiter().GetResult();
        }
    });

    /// <summary>The same on the page, across two levels. The browser refuses one lesson; the player leaves it, does not get back in at once, then
    /// builds on there. In the Free workshop he hears nothing while that is kept, and is told when all writes stop. Once the browser works
    /// again, one change writes both. failure: what he built after coming back is lost without a word, or he is told of the wrong level.</summary>
    [Fact]
    public void AMachineThatCouldNotBeWrittenIsKeptOnceTheBrowserWorksAgain() => InTurn(() =>
    {
        var (store, lesson, client) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0], new PlacementClient(PlacementAnswer.Applied));
        WorkshopConstruction inLesson = default, free = default;
        Visit(store, scene =>
        {
            store.Damaged = lesson;
            Assert.Equal(NotKept, AfterA("ramp", 0));
            Open(scene, default);
            Assert.NotEqual(NotKept, AfterA("ball", -3));
            client.RefusesNextFor = WorkshopRejection.Transport;
            Assert.IsAssignableFrom<OptionButton>(Named(scene, "LevelPicker")).EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            Assert.Equal(default, scene.World.Construction.Puzzle.Id);
            Open(scene, lesson);
            Assert.NotEqual(NotKept, AfterA("ramp", 3));
            inLesson = scene.World.Construction;
            Open(scene, default);
            store.RefusesToKeep = true;
            Assert.Equal(NotKept, AfterA("ball", 0));
            (store.RefusesToKeep, store.Damaged) = (false, null);
            Assert.NotEqual(NotKept, AfterA("ball", 3));
            free = scene.World.Construction;
            godot.Errors.Expect(Unkept);

            string AfterA(string part, float x)
            {
                PlaceAt(scene, new(part), new(x, 4, 0));
                Frame(scene);
                return Status(scene);
            }
        }, client);
        Visit(store, scene =>
        {
            AssertSameMachine(free, scene.World.Construction);
            Open(scene, lesson);
            AssertSameMachine(inLesson, scene.World.Construction);
        });
    });

    /// <summary>A page whose machine no longer answers says what a reload brings. failure: the player is afraid to reload, or loses a machine
    /// that the browser does not keep.</summary>
    [Theory]
    [InlineData(true, "The machine no longer answers. Reload the page. Your machine is kept.")]
    [InlineData(false, "The machine no longer answers. Reload the page. This browser does not keep your machine. A reload loses it.")]
    public void ALostMachineSaysWhatAReloadBrings(bool keeps, string words) => InTurn(() =>
    {
        var client = new PlacementClient(PlacementAnswer.Applied);
        Visit(new MemoryStore { RefusesToKeep = !keeps }, scene =>
        {
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            client.TransportState = WorkshopTransportState.RecoveryBlocked;
            Frame(scene);
            Assert.Equal(words, Status(scene));
            if (!keeps) godot.Errors.Expect(Unkept);
        }, client);
    });

    /// <summary>A lesson and a difficulty that the simulation refuses are answered as what they are, and the machine stays. failure: a player who
    /// chose a lesson reads "Try another place or setting.", although he placed nothing.</summary>
    [Theory]
    [InlineData(WorkshopRejection.InvalidConstruction, "This level cannot be opened.", "This difficulty is not possible with your machine.")]
    [InlineData(WorkshopRejection.Capacity, "This level is too large for this device.", "At this difficulty the machine is too large for this device.")]
    public void ARefusedLevelOrDifficultyIsAnsweredAsSuch(WorkshopRejection reason, string ofTheLevel, string ofTheDifficulty) => InTurn(() =>
    {
        var client = new PlacementClient(PlacementAnswer.Applied);
        Visit(MemoryStore.NewBrowser(), scene =>
        {
            var before = scene.World.Construction;
            (client.Answer, client.RejectedFor) = (PlacementAnswer.Rejected, reason);
            Assert.IsAssignableFrom<OptionButton>(Named(scene, "LevelPicker")).EmitSignal(OptionButton.SignalName.ItemSelected, 1);
            Assert.StartsWith(ofTheLevel, Status(scene), StringComparison.Ordinal);
            Assert.Single(Descendants<HSlider>(scene)).Value = 80;
            Frame(scene);
            Assert.StartsWith(ofTheDifficulty, Status(scene), StringComparison.Ordinal);
            Assert.Equal(before, scene.World.Construction);
        }, client);
    });
}
