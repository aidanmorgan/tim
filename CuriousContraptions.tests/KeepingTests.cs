using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The machine is kept (player-experience.md, "The machine is kept"). A reload is a second page over the same store.</summary>
public sealed partial class PalettePlacementTests
{
    private const string AsLeft = "Your last machine here is back.", NotKept = "This browser does not keep your machine. A reload loses it.",
        FromElsewhere = "Your last machine here cannot be opened in this version of the game.",
        NotFetched = "Your machine here could not be fetched. It may still be in Load.",
        Fetching = "Fetching your machine from this browser. One moment.", SavedWords = "Saved. Load shows all your saves.";
    /// <summary>What the page writes to the browser's log for us when it tells the player <see cref="NotKept"/>.</summary>
    private const string Unkept = "Workshop fault at UiHandler: System.";

    /// <summary>Time that passes when a test says so.</summary>
    private sealed class HandClock : TimeProvider
    {
        private readonly List<Alarm> _alarms = [];
        private TimeSpan _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("Ten hours east", TimeSpan.FromHours(10), null, null);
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
    private void Visit(MemoryStore store, Action<Workshop> play, IWorkshopClient? client = null, HandClock? clock = null, Action<Workshop>? start = null,
        int width = 1366, int height = 650) => OnPageOf(() =>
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
    }, width, height, 1, play);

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

    /// <summary>Every save stays, the newest first, with its level, its time and its parts. An empty bench and a machine that the newest save of its
    /// level has already are not saved. failure: a save takes the place of another, the player cannot tell his saves apart, or the list fills with
    /// copies.</summary>
    [Fact]
    public void EverySaveStaysInTheList() => InTurn(() =>
    {
        var (store, lesson) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0]);
        Visit(store, scene =>
        {
            Open(scene, default);
            Action(scene, "Save");
            Assert.Equal("The bench is empty, so nothing was saved.", Status(scene));
            PlaceAt(scene, new("ball"), new(-2, 3, 0));
            var one = scene.World.Construction;
            Action(scene, "Save");
            Frame(scene);
            Assert.Equal(SavedWords, Status(scene));
            store.Now += TimeSpan.FromHours(20);
            PlaceAt(scene, new("lamp"), new(2, 3, 0));
            var two = scene.World.Construction;
            Action(scene, "Save");
            Open(scene, lesson);
            Action(scene, "Save");
            Frame(scene);
            Assert.Equal(SavedWords, Status(scene));
            Open(scene, default);
            Action(scene, "Save");
            Frame(scene);
            Assert.Equal("This machine is saved already.", Status(scene));

            var parts = PuzzleCatalogue.Definition(lesson).Placements.Length;
            Assert.Equal([$"{PuzzleCatalogue.Presentation(lesson).Title}\n1 Jan 2027, 10:05, {parts} parts", "Free workshop\n1 Jan 2027, 10:05, 2 parts",
                "Free workshop\n31 Dec 2026, 14:05, 1 part"], SaveRows(scene).Select(row => row.Text));
            LoadRow(scene, SaveRows(scene)[2]);
            AssertSameMachine(one, scene.World.Construction);
            LoadRow(scene, SaveRows(scene)[1]);
            AssertSameMachine(two, scene.World.Construction);
        });
    });

    /// <summary>M2. Each level brings its own machine back, in this visit and after a reload. What a Load brings is kept like any other change.
    /// failure: a look at another lesson costs the machine.</summary>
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
            LoadFirst(scene);
            AssertSameMachine(saved, scene.World.Construction);
        });
        Visit(store, scene =>
        {
            AssertLeft(scene, saved);
            LoadFirst(scene); // The same machine stands there already, so nothing is replaced.
            Assert.Equal("Loaded.", Status(scene));
        });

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

    /// <summary>A3. The player sets the air in the Free workshop, which keeps it while he looks at a lesson. The lesson has its own air and no control
    /// for it, and no Undo brings the other air in. failure: the lesson runs in a vacuum, or the Free workshop has lost its vacuum.</summary>
    [Fact]
    public void TheAirOfTheFreeWorkshopStaysThere() => InTurn(() =>
    {
        var lesson = new PuzzleId("burst_of_motion");
        Visit(MemoryStore.NewBrowser(), scene =>
        {
            Open(scene, default);
            PlaceAt(scene, new("balloon"), new(0, 4, 0));
            SelectVacuum(scene);
            Action(scene, "Save");
            AssertAir(AtmospherePreset.Vacuum, isShown: true);
            Open(scene, lesson);
            AssertAir(AtmospherePreset.Standard, isShown: false);
            Assert.Empty(Undo(scene));
            AssertAir(AtmospherePreset.Standard, isShown: false);
            LoadFirst(scene);
            AssertAir(AtmospherePreset.Vacuum, isShown: true);
            Assert.Empty(Undo(scene));
            Assert.Equal(lesson, scene.World.Construction.Puzzle.Id);
            AssertAir(AtmospherePreset.Standard, isShown: false);
            Open(scene, default);
            AssertAir(AtmospherePreset.Vacuum, isShown: true);

            void AssertAir(AtmospherePreset air, bool isShown)
            {
                Action(scene, "Menu");
                Assert.Equal(air, scene.World.Construction.Atmosphere);
                var list = Assert.Single(Descendants<OptionButton>(scene), list => list.Name == "Atmosphere");
                Assert.Equal((isShown, isShown), (list.IsVisibleInTree(), Assert.Single(Descendants<Label>(scene), label => label.Text == "Atmosphere").IsVisibleInTree()));
                if (isShown) Assert.Equal((int)air, list.GetSelectedId());
                Action(scene, "Menu");
            }
        });
    });

    /// <summary>A5. A lesson that declares a vacuum is untouched while it has one, so "Start again" is off. failure: it is on, and every press puts back what
    /// is there already. Controls: with a part placed it is on, and so it is in the Free workshop, whose air at first is the standard one.</summary>
    [Fact]
    public void ALessonInTheAirThatItDeclaresIsAsAtFirst() => InTurn(() =>
    {
        var lesson = new PuzzleId("first_principles");
        Visit(MemoryStore.NewBrowser(), scene =>
        {
            // The page installs the shipped lessons when it starts, so this one takes their place only now.
            var definition = PuzzleCatalogue.Definition(lesson) with { Atmosphere = AtmospherePreset.Vacuum };
            Open(scene, default);
            SelectVacuum(scene);
            Assert.False(IsAsAtFirst());
            using var catalogue = PuzzleCatalogue.Scoped(new Dictionary<PuzzleId, PuzzleDefinition> { [lesson] = definition });
            Open(scene, lesson);
            Assert.Equal(AtmospherePreset.Vacuum, scene.World.Construction.Atmosphere);
            Assert.True(IsAsAtFirst());
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            Assert.False(IsAsAtFirst());
            Action(scene, "Start again");
            Assert.Equal(AtmospherePreset.Vacuum, scene.World.Construction.Atmosphere);
            Assert.True(IsAsAtFirst());

            bool IsAsAtFirst()
            {
                Frame(scene);
                return StartAgainButton(scene).Disabled;
            }
        });
    });

    public enum Trouble { NoStore, Refused, Silent, OtherVersion, OtherAir }

    /// <summary>M5. Whatever is wrong with what the browser keeps, a level opens, the page says so, and building and Run work. What the player then
    /// builds is kept beside the machine that did not come. The stores that refuse and the one that never answers are conditions of the test.
    /// failure: the game does not start, the player is told at every change, or his first change replaces a machine that he has not
    /// seen. A2: a machine that was kept when a lesson could still be put into a vacuum does not fit the lesson, and must not shut it.</summary>
    [Theory]
    [InlineData(Trouble.OtherAir, FromElsewhere)]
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
        if (trouble == Trouble.OtherVersion) store.Add(StoredPlace.MachineOf(lesson), [1, 2, 3, 4]);
        if (trouble == Trouble.OtherAir) store.Add(StoredPlace.MachineOf(lesson), InVacuum(stored));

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
            if (trouble is not (Trouble.OtherVersion or Trouble.OtherAir)) godot.Errors.Expect(Unkept);

            void Change(float x)
            {
                PlaceAt(scene, new("ramp"), new(x, 4, 0));
                Frame(scene);
                Assert.DoesNotContain(words, Status(scene), StringComparison.Ordinal);
            }
        }, clock: clock, start: _ => clock.Pass(10));
        Visit(store, scene =>
        {
            AssertSameMachine(changed, scene.World.Construction);
            LoadRow(scene, KeptRows(scene)[0]);
            AssertSameMachine(stored, scene.World.Construction);
        });

        // As the game wrote it while it let the player set the air: the same lesson, declared with that air, is the only way to write one now.
        static byte[] InVacuum(WorkshopConstruction machine)
        {
            var definition = PuzzleCatalogue.Definition(machine.Puzzle.Id) with { Atmosphere = AtmospherePreset.Vacuum };
            using var catalogue = PuzzleCatalogue.Scoped(new Dictionary<PuzzleId, PuzzleDefinition> { [machine.Puzzle.Id] = definition });
            return WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
                new(machine with { Atmosphere = AtmospherePreset.Vacuum }, new(machine.Instances.Max(part => part.Id.Value) + 1)));
        }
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

    /// <summary>Two windows of one browser with one machine. What each makes of it is kept, and a level opens with the newest. failure: one window
    /// writes over an hour of work in the other.</summary>
    [Fact]
    public void NoWindowWritesOverWhatAnotherHasMade() => InTurn(() =>
    {
        var (store, lesson) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0]);
        WorkshopConstruction ofTheOther = default, ofTheOne = default;
        Visit(store, scene => PlaceAt(scene, new("ramp"), new(0, 4, 0)));
        Visit(store, one =>
        {
            Visit(store, other =>
            {
                PlaceAt(other, new("ramp"), new(3, 4, 0));
                ofTheOther = other.World.Construction;
            });
            PlaceAt(one, new("ramp"), new(-3, 4, 0));
            ofTheOne = one.World.Construction;
            Open(one, default);
            Open(one, lesson);
            AssertSameMachine(ofTheOne, one.World.Construction);
            LoadRow(one, KeptRows(one)[0]);
            AssertSameMachine(ofTheOther, one.World.Construction);
        });
    });

    /// <summary>A kept machine that the simulation refuses gives way to the level as it is at first, which can be played, and the player reads why.
    /// What he builds then is kept beside it. failure: the level does not open at all, or the bench is empty without a word, or a lack of memory that
    /// passes costs a large machine for good.</summary>
    [Theory]
    [InlineData(WorkshopRejection.InvalidConstruction, FromElsewhere)]
    [InlineData(WorkshopRejection.Capacity, "Your last machine here is now too large for this device. It is still in Load.")]
    public void AKeptMachineThatIsRefusedGivesWayToTheLevel(WorkshopRejection reason, string words) => InTurn(() =>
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
            AssertSameMachine(changed, scene.World.Construction);
            LoadRow(scene, KeptRows(scene)[0]);
            AssertSameMachine(refused, scene.World.Construction);
        });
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

    /// <summary>A kept machine that does not get through at the start leaves an empty bench. The player is told, and what he builds there is kept
    /// beside the machine. failure: the first part costs the whole machine of the free workshop.</summary>
    [Fact]
    public void AMachineThatDidNotGetThroughAtTheStartIsStillKept() => InTurn(() =>
    {
        var (store, reads, client) = (new MemoryStore(), new TaskCompletionSource(), new PlacementClient(PlacementAnswer.Applied));
        WorkshopConstruction machine = default, onTheEmptyBench = default;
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
            onTheEmptyBench = scene.World.Construction;
        }, client, start: _ =>
        {
            client.RefusesNextFor = WorkshopRejection.Transport;
            reads.SetResult();
        });
        Visit(store, scene =>
        {
            AssertSameMachine(onTheEmptyBench, scene.World.Construction);
            LoadRow(scene, KeptRows(scene)[0]);
            AssertSameMachine(machine, scene.World.Construction);
        });
    });

    /// <summary>One Undo takes a Load back, also into the level where the player was, with the steps before it. What stood in the other level is
    /// under "Kept by the game" there. failure: Load, pressed in a lesson, costs the player the machine of the Free workshop, his place in the
    /// lesson, or what he could undo before it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneUndoTakesALoadBack(bool fromALesson) => InTurn(() =>
    {
        var (store, lesson) = (MemoryStore.NewBrowser(), PuzzleCatalogue.Playable[0]);
        WorkshopConstruction free = default, left = default;
        Visit(store, scene =>
        {
            Open(scene, default);
            PlaceAt(scene, new("ball"), new(-2, 3, 0));
            Action(scene, "Save");
            var saved = scene.World.Construction;
            Action(scene, "Start again");
            foreach (var x in new[] { -4, 0, 4 }) PlaceAt(scene, new("lamp"), new(x, 3, 0));
            free = left = scene.World.Construction;
            if (fromALesson)
            {
                Open(scene, lesson);
                PlaceAt(scene, new("ramp"), new(0, 4, 0));
                left = scene.World.Construction;
            }
            LoadFirst(scene);
            AssertSameMachine(saved, scene.World.Construction);
            Assert.Equal("Loaded. Undo brings your machine back.", Status(scene));
            LoadRow(scene, KeptRows(scene)[0]);
            AssertSameMachine(free, scene.World.Construction);
            Assert.Empty(Undo(scene));
            Assert.Empty(Undo(scene));
            AssertSameMachine(left, scene.World.Construction);
            Assert.Equal("Undone: Load.", Status(scene));
            var parts = PartCount(scene);
            Assert.Empty(Undo(scene));
            Assert.Equal(parts - 1, PartCount(scene));
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
            left = scene.World.Construction;
        });
        Visit(store, scene => AssertSameMachine(left, scene.World.Construction));
    });

    /// <summary>A machine that is loaded from "Kept by the game" and not changed takes no second place, and a reload shows it. failure: the list
    /// fills with copies of one machine, and the older ones are dropped for them; or the reload shows another machine than the one that stood on
    /// the bench.</summary>
    [Fact]
    public void AKeptMachineThatIsOnlyLookedAtTakesNoSecondPlace() => InTurn(() =>
    {
        var store = new MemoryStore();
        WorkshopConstruction older = default;
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            older = scene.World.Construction;
            Action(scene, "Start again");
            PlaceAt(scene, new("lamp"), new(0, 4, 0));
            var kept = Assert.Single(KeptRows(scene));
            Assert.True(On(NoSaves(scene)).End.Y <= On(kept).Position.Y, "The sentence stands below machines that nobody saved.");
            LoadRow(scene, kept);
            Assert.Single(KeptRows(scene));
        });
        Visit(store, scene =>
        {
            AssertSameMachine(older, scene.World.Construction);
            Assert.Single(KeptRows(scene));
        });
    });

    /// <summary>The machine on the bench is not in the list, whether it was built here, brought by a reload or by an Undo while the list was open, or
    /// loaded in another tab too, so no "Delete" can take it. failure: the player deletes a row, builds on, and a reload shows an empty bench. Control: the row that the list
    /// does have is deleted.</summary>
    [Fact]
    public void TheMachineOnTheBenchCannotBeDeleted() => InTurn(() =>
    {
        var store = new MemoryStore();
        WorkshopConstruction built = default;
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            Assert.Empty(KeptRows(scene));
            PlaceAt(scene, new("ball"), new(3, 4, 0));
            Action(scene, "Start again");
            PlaceAt(scene, new("lamp"), new(0, 4, 0));
            Assert.Equal(2, PartsIn(Assert.Single(KeptRows(scene))));
            // The list is open while two Undos bring the machine of its row back.
            Assert.Empty(Undo(scene));
            Assert.Empty(Undo(scene));
            built = scene.World.Construction;
            Assert.Equal((2, false), (PartCount(scene), Named(scene, "SavesPanel").Visible));
        });
        Visit(store, scene =>
        {
            AssertSameMachine(built, scene.World.Construction);
            Assert.DoesNotContain(KeptRows(scene), row => PartsIn(row) == 2);
            // Another tab loads this machine too, which gives it another place in the browser.
            Visit(store, other =>
            {
                Action(other, "Start again");
                LoadRow(other, Assert.Single(KeptRows(other), row => PartsIn(row) == 2));
            });
            var rows = KeptRows(scene).Length;
            Assert.DoesNotContain(RowsShown(scene), row => PartsIn(row) == 2);
            for (; rows > 0; rows--)
            {
                var delete = Middle(Deletes(scene)[0]);
                Press(scene, delete);
                Press(scene, delete);
                Assert.Equal(rows - 1, RowsShown(scene).Length);
            }
        });
        Visit(store, scene => AssertSameMachine(built, scene.World.Construction));
    });

    /// <summary>The browser keeps the twenty newest machines of a level, one of them the machine on the bench, and every save. failure: the storage
    /// fills up without end, or a machine that the player has put away himself is gone.</summary>
    [Fact]
    public void OnlyOldKeptMachinesAreDropped() => InTurn(() => Visit(new MemoryStore(), scene =>
    {
        PlaceAt(scene, new("lamp"), new(0, 4, 0));
        Action(scene, "Save");
        WorkshopConstruction last = default;
        for (var time = 0; time < 11; time++)
        {
            Action(scene, "Start again");
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            last = scene.World.Construction;
            Action(scene, "Start again");
            PlaceAt(scene, new("ramp"), new(0, 4, 0));
        }
        Assert.Equal((1, 19), (SaveRows(scene).Length, KeptRows(scene).Length));
        LoadRow(scene, KeptRows(scene)[0]);
        AssertSameMachine(last, scene.World.Construction);
    }));

    /// <summary>What Save says when the browser refuses or does not answer, and Load when the list does not come. While the list is fetched the player
    /// builds on. failure: the player believes that his machine is saved, or stands before a list that never ends to load.</summary>
    [Fact]
    public void ABrowserThatDoesNotAnswerIsToldByName() => InTurn(() =>
    {
        var (store, clock) = (new MemoryStore(), new HandClock());
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            store.SaveReady = Task.FromException(new IOException("The storage is full."));
            Action(scene, "Save");
            Frame(scene);
            Assert.Equal("This browser did not save your machine.", Status(scene));
            var answer = new TaskCompletionSource();
            store.SaveReady = answer.Task;
            Action(scene, "Save");
            clock.Pass(10);
            Frame(scene);
            Assert.Equal("The browser does not answer. Look in Load whether your machine was saved.", Status(scene));
            answer.SetResult();
            Assert.Single(SaveRows(scene));

            store.LoadReady = new TaskCompletionSource().Task;
            Action(scene, "Load");
            PlaceAt(scene, new("lamp"), new(3, 4, 0));
            Assert.Equal(2, PartCount(scene));
            clock.Pass(10);
            Assert.Equal("Your saves could not be fetched. Close this and press Load again.", ListWords(scene));
            store.LoadReady = null;
            Assert.Single(SaveRows(scene));
            godot.Errors.Expect(Unkept);
        }, clock: clock);
    });

    /// <summary>"Delete" asks for a second press on the same place, which the second half of a double-click is not, and forgets the question when the
    /// player does anything else. Saves that cannot be opened have one line and one "Delete". failure: one careless press costs a machine for
    /// good.</summary>
    [Fact]
    public void DeleteAsksASecondTime() => InTurn(() =>
    {
        var (store, clock) = (new MemoryStore(), new HandClock());
        Visit(store, scene =>
        {
            Assert.Empty(SaveRows(scene));
            Assert.True(NoSaves(scene).IsVisibleInTree());
            for (var x = -3; x <= 3; x += 6)
            {
                PlaceAt(scene, new("ball"), new(x, 4, 0));
                Action(scene, "Save");
            }
            foreach (var place in new[] { StoredPlace.OwnSave, StoredPlace.OwnSave, StoredPlace.MachineOf(default) }) store.Add(place, [1, 2, 3, 4]);
            Assert.Equal(2, SaveRows(scene).Length);
            Assert.Equal("3 saves cannot be opened in this version of the game.", ListWords(scene));

            var delete = Deletes(scene)[0];
            var at = Middle(delete);
            Press(scene, at);
            Assert.Equal("Delete for good", delete.Text);
            Assert.True(On(delete).HasPoint(at));
            Mouse(at, MouseButton.Left, true, twice: true);
            Mouse(at, MouseButton.Left, false);
            Frame(scene);
            Assert.Equal((2, "Delete for good"), (RowsShown(scene, kept: false).Length, delete.Text));
            Press(scene, Middle(Named(scene, "SavesTitle")));
            Assert.Equal("Delete", delete.Text);
            Press(scene, at);
            Strike(scene, Key.Down, Key.Down);
            Assert.Equal("Delete", delete.Text);
            // Space starts a Run, and leads back from it.
            Press(scene, at);
            Strike(scene, Key.Space, Key.Space);
            Assert.Equal("Delete", delete.Text);
            Strike(scene, Key.Space, Key.Space);
            Press(scene, at);
            Press(scene, at);
            Assert.Equal(1, PartsIn(Assert.Single(SaveRows(scene))));

            store.DeleteReady = Task.FromException(new IOException("This store deletes nothing."));
            PressTwice();
            Frame(scene);
            Assert.Equal("The browser did not delete this.", Status(scene));
            var answer = new TaskCompletionSource();
            store.DeleteReady = answer.Task;
            PressTwice();
            clock.Pass(10);
            Frame(scene);
            Assert.Equal("The browser does not answer. Look in Load whether it was deleted.", Status(scene));
            store.DeleteReady = null;
            Assert.Single(SaveRows(scene));
            Assert.NotNull(ListWords(scene));
            PressTwice();
            Assert.Null(ListWords(scene));
            Assert.Single(SaveRows(scene));
            Strike(scene, Key.Escape, Key.Escape);
            Assert.False(Named(scene, "SavesPanel").Visible);
            godot.Errors.Expect(Unkept);

            // The one "Delete" of all that cannot be opened.
            void PressTwice()
            {
                var last = Deletes(scene)[^1];
                Press(scene, Middle(last));
                Press(scene, Middle(last));
            }
        }, clock: clock);
    });

    /// <summary>Of two saves deleted while the browser is slow, each row goes with its own answer, whichever comes first, and the row of one that
    /// the browser refuses stays. failure: a save that is gone still stands in the list, or one that is still stored does not.</summary>
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public void TwoDeletesAtOnceEachTakeTheirOwnRow(bool theLaterAnswersFirst, int? refused) => InTurn(() =>
    {
        var store = new MemoryStore();
        Visit(store, scene =>
        {
            for (var parts = 1; parts <= 3; parts++)
            {
                PlaceAt(scene, new("ball"), new(-6 + 3 * parts, 4, 0));
                Action(scene, "Save");
            }
            List<int> left = [.. SaveRows(scene).Select(PartsIn)];
            Assert.Equal("3 2 1", string.Join(' ', left));
            (int Parts, TaskCompletionSource Answer)[] asked = [(3, new()), (2, new())];
            for (var row = 0; row < asked.Length; row++)
            {
                store.DeleteReady = asked[row].Answer.Task;
                var delete = Middle(Deletes(scene)[row]);
                Press(scene, delete);
                Press(scene, delete);
            }
            Assert.Equal(left, RowsShown(scene, kept: false).Select(PartsIn));
            foreach (var (parts, answer) in theLaterAnswersFirst ? asked.Reverse() : asked)
            {
                if (parts == refused) answer.SetException(new IOException("This store does not delete it."));
                else
                {
                    answer.SetResult();
                    left.Remove(parts);
                }
                Assert.Equal(left, RowsShown(scene, kept: false).Select(PartsIn));
                Frame(scene);
                if (parts == refused) Assert.Equal("The browser did not delete this.", Status(scene));
            }
            Assert.Equal(left, SaveRows(scene).Select(PartsIn));
            if (refused is not null) godot.Errors.Expect(Unkept);
        });
    });

    /// <summary>What the browser is asked while the player goes on stays where the page's owner can await it, and building waits for none of it.
    /// failure: the page drops the list or the delete that the browser still owes it, so nothing can tell that it has not ended.</summary>
    [Fact]
    public void WhatTheBrowserStillOwesCanBeAwaited() => InTurn(() =>
    {
        var store = new MemoryStore();
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            Action(scene, "Save");
            Ended(scene.Unfinished);

            var (list, delete) = (new TaskCompletionSource(), new TaskCompletionSource());
            store.LoadReady = list.Task;
            Action(scene, "Load");
            var listing = scene.Unfinished;
            Assert.False(listing.IsCompleted);
            list.SetResult();
            Ended(listing);
            Frame(scene);

            store.DeleteReady = delete.Task;
            var button = Middle(Assert.Single(Deletes(scene)));
            Press(scene, button);
            Press(scene, button);
            var deleting = scene.Unfinished;
            PlaceAt(scene, new("ball"), new(3, 4, 0));
            Assert.Equal(2, scene.World.Construction.Instances.Count);
            Assert.False(deleting.IsCompleted);
            delete.SetResult();
            Ended(deleting);
            Assert.Empty(RowsShown(scene, kept: false));
        });
    });

    /// <summary>A list that was closed and asked for again shows the answer to the newer request only. failure: the older answer fills the list, the
    /// player deletes a save, and the newer answer, fetched before that, shows it again; or the older request, which the browser never answers,
    /// empties the good list after ten seconds.</summary>
    [Fact]
    public void AListThatIsAskedForAgainWaitsForItsOwnAnswer() => InTurn(() =>
    {
        var (store, clock) = (new MemoryStore(), new HandClock());
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            Action(scene, "Save");
            var (older, newer) = (new TaskCompletionSource(), new TaskCompletionSource());
            store.LoadReady = older.Task;
            Action(scene, "Load");
            Strike(scene, Key.Escape, Key.Escape);
            store.LoadReady = newer.Task;
            Action(scene, "Load");
            older.SetResult();
            Assert.Equal((0, "One moment."), (RowsShown(scene).Length, ListWords(scene)));
            newer.SetResult();
            Assert.Single(RowsShown(scene, kept: false));

            Strike(scene, Key.Escape, Key.Escape);
            store.LoadReady = new TaskCompletionSource().Task;
            Action(scene, "Load");
            Strike(scene, Key.Escape, Key.Escape);
            store.LoadReady = null;
            Assert.Single(SaveRows(scene));
            clock.Pass(10);
            Assert.Single(RowsShown(scene, kept: false));
            godot.Errors.Expect(Unkept);
        }, clock: clock);
    });

    /// <summary>A list that comes late gives the keyboard to its first row, but not once the player has begun something else. failure: he presses a
    /// part and then Enter or an arrow key, and a save is loaded over his machine.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALateListTakesTheKeyboardFromNothingNewer(bool hasPressedAPart) => InTurn(() =>
    {
        var (store, answer) = (new MemoryStore(), new TaskCompletionSource());
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            Action(scene, "Save");
            Frame(scene);
            store.LoadReady = answer.Task;
            Action(scene, "Load");
            Frame(scene);
            if (hasPressedAPart) Press(scene, BodyAt(scene, scene.World.Construction.Instances[0].Id.Value));
            answer.SetResult();
            Frame(scene);
            var row = Assert.Single(RowsShown(scene, kept: false));
            Assert.Equal(!hasPressedAPart, row.HasFocus());
        });
    });

    /// <summary>While the browser takes its time over a save, the player builds on, and each press is done at once. The save is the machine of the
    /// press, and its answer takes no place from words that he has not had time to read. A failed save drops nothing. failure: a part that he
    /// places after Save comes seconds later or not at all, or the save has parts that were not there at the press.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildingGoesOnWhileASaveIsUnderWay(bool stores) => InTurn(() =>
    {
        var (store, clock, answer) = (new MemoryStore(), new HandClock(), new TaskCompletionSource());
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            store.SaveReady = answer.Task;
            Action(scene, "Save");
            Assert.Equal("Saving your machine. One moment.", Status(scene));
            PlaceAt(scene, new("lamp"), new(0, 4, 0));
            PlaceAt(scene, new("lamp"), new(3, 4, 0));
            Assert.Equal(3, PartCount(scene));
            Assert.Empty(Undo(scene));
            var newer = Status(scene);
            Assert.StartsWith("Undone: ", newer, StringComparison.Ordinal);
            if (stores) answer.SetResult();
            else answer.SetException(new IOException("The storage is full."));
            Frame(scene);
            Assert.Equal((2, newer), (PartCount(scene), Status(scene)));
            clock.Pass(8);
            Frame(scene);
            Assert.Equal(stores ? "Saved, without what you changed since." : LastSaveFailed, Status(scene));
            store.SaveReady = null;
            var rows = SaveRows(scene);
            if (stores) Assert.Equal(1, PartsIn(Assert.Single(rows)));
            else Assert.Empty(rows);
            if (!stores) godot.Errors.Expect(Unkept);
        }, clock: clock);
    });

    private const string LastSaveFailed = "Your last Save did not work: this browser did not store that machine.",
        EarlierSaveFailed = "An earlier Save did not work: this browser did not store that machine.",
        EarlierSaveSilent = "The browser did not answer an earlier Save. Look in Load whether it worked.";

    public enum StoreDoes { Stores, Refuses, NeverAnswers }

    public static TheoryData<StoreDoes, StoreDoes, bool, bool> PairsOfAnswers()
    {
        var pairs = new TheoryData<StoreDoes, StoreDoes, bool, bool>();
        foreach (var first in Enum.GetValues<StoreDoes>())
            foreach (var second in Enum.GetValues<StoreDoes>())
                for (var way = 0; way < 4; way++) pairs.Add(first, second, way % 2 == 1, way >= 2);
        return pairs;
    }

    /// <summary>Two Saves of different machines while the browser is slow. The answer to the newer one stands last, whichever answer each gets and
    /// also when the older answer still waits to be told at the second press. An older Save that worked is not told; one that did not is told as an
    /// earlier one, and not at all once the same machine was saved again. failure: the page ends on "Saved." with a machine on the bench that the
    /// browser refused, or on "did not save" with one that is stored.</summary>
    [Theory]
    [MemberData(nameof(PairsOfAnswers))]
    public void TheAnswerToTheNewestSaveStandsLast(StoreDoes first, StoreDoes second, bool isFirstAnswered, bool isTheSame) => InTurn(() =>
    {
        var (store, clock) = (new MemoryStore(), new HandClock());
        Visit(store, scene =>
        {
            TaskCompletionSource[] answers = [new(), new()];
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            store.SaveReady = answers[0].Task;
            Action(scene, "Save");
            PlaceAt(scene, new("lamp"), new(0, 4, 0));
            // The words of an Undo stand until the player has had time to read them.
            if (!isTheSame) PlaceAt(scene, new("lamp"), new(3, 4, 0));
            Assert.Empty(Undo(scene));
            var told = new List<string>();
            if (isFirstAnswered) Answer(0, first);
            Action(scene, "Save");
            if (!isFirstAnswered) Answer(0, first);
            Answer(1, second);
            for (var time = 0; time < 4; time++)
            {
                clock.Pass(8);
                Look();
            }

            var isSavedAlready = isTheSame && first == StoreDoes.Stores;
            Assert.Equal(isSavedAlready ? "This machine is saved already." : second switch
            {
                StoreDoes.Stores => SavedWords,
                StoreDoes.Refuses => "This browser did not save your machine.",
                _ => "The browser does not answer. Look in Load whether your machine was saved."
            }, told[^1]);
            string[] earlier = (first, isTheSame) switch
            {
                (StoreDoes.Refuses, false) => [EarlierSaveFailed],
                // Ten seconds are long enough to tell it before the second press.
                (StoreDoes.NeverAnswers, false) when !isFirstAnswered => [EarlierSaveSilent],
                _ => []
            };
            Assert.Equal(earlier, told.Where(words => words.Contains("earlier Save", StringComparison.Ordinal)));
            store.SaveReady = null;
            int[] stored = [.. second == StoreDoes.Stores && !isSavedAlready ? [isTheSame ? 1 : 2] : Array.Empty<int>(), .. first == StoreDoes.Stores ? [1] : Array.Empty<int>()];
            Assert.Equal(stored, SaveRows(scene).Select(PartsIn));
            if (first != StoreDoes.Stores || (second != StoreDoes.Stores && !isSavedAlready)) godot.Errors.Expect(Unkept);

            // The browser is asked for the second save once the first one is answered.
            void Answer(int save, StoreDoes does)
            {
                if (save == 0) store.SaveReady = answers[1].Task;
                Frame(scene);
                if (does == StoreDoes.Stores) answers[save].SetResult();
                else if (does == StoreDoes.Refuses) answers[save].SetException(new IOException("The storage is full."));
                else clock.Pass(10);
                Look();
            }

            void Look()
            {
                Frame(scene);
                if (told.LastOrDefault() != Status(scene)) told.Add(Status(scene));
            }
        }, clock: clock);
    });

    /// <summary>What Save says when the bench no longer has the machine of the press: the player has changed it, or has gone to another level, whose
    /// machine was not saved. One that was changed and changed back is that machine again. failure: "This machine is saved already." over a lamp
    /// that is in no save, or "did not save your machine" in a level where he saved nothing.</summary>
    [Theory]
    [InlineData(StoreDoes.Stores, false, "Saved, without what you changed since.", "Your last Save in the Free workshop worked. Load shows all your saves.", SavedWords)]
    [InlineData(StoreDoes.Stores, true, "Saved, without what you changed since.", "Your last Save in the Free workshop worked. Load shows all your saves.",
        "This machine is saved already.")]
    [InlineData(StoreDoes.Refuses, false, LastSaveFailed, "Your last Save in the Free workshop did not work: this browser did not store that machine.",
        "This browser did not save your machine.")]
    [InlineData(StoreDoes.NeverAnswers, false, "The browser does not answer. Look in Load whether your last Save worked.",
        "The browser does not answer. Look in Load whether your last Save in the Free workshop worked.",
        "The browser does not answer. Look in Load whether your machine was saved.")]
    public void TheAnswerToASaveIsAboutTheMachineOfThePress(StoreDoes does, bool isSavedAlready, string changed, string elsewhere, string back) => InTurn(() =>
    {
        foreach (var (then, words) in new (Action<Workshop> Then, string Words)[]
        {
            (Change, changed),
            (scene => { Change(scene); Assert.Empty(Undo(scene)); }, back),
            (scene => Open(scene, PuzzleCatalogue.Playable[0]), elsewhere),
            (scene => { Change(scene); Open(scene, PuzzleCatalogue.Playable[0]); }, elsewhere)
        })
        {
            var (store, clock, answer) = (new MemoryStore(), new HandClock(), new TaskCompletionSource());
            Visit(store, scene =>
            {
                PlaceAt(scene, new("ball"), new(-3, 4, 0));
                if (isSavedAlready) Action(scene, "Save");
                store.LoadReady = answer.Task;
                Action(scene, "Save");
                then(scene);
                Frame(scene);
                if (does == StoreDoes.Stores) answer.SetResult();
                else if (does == StoreDoes.Refuses) answer.SetException(new IOException("The storage is broken."));
                else clock.Pass(10);
                clock.Pass(8);
                Frame(scene);
                Assert.Equal(words, Status(scene));
                if (does != StoreDoes.Stores) godot.Errors.Expect(Unkept);
            }, clock: clock);
        }

        static void Change(Workshop scene) => PlaceAt(scene, new("lamp"), new(3, 4, 0));
    });

    public enum PressAfterSave { None, PlacePart, StartAgain, OtherLevel, Undo }

    /// <summary>The browser answers a Save while the machine has not yet confirmed what was pressed last: a press after it, or the Save itself, which
    /// then takes so long that the page speaks of it. The answer is told after that and stands. failure: the words of the press wipe "did not
    /// work" after one frame, and the player never hears that his save is not there.</summary>
    [Theory]
    [InlineData(PressAfterSave.PlacePart, false, LastSaveFailed)]
    [InlineData(PressAfterSave.StartAgain, false, LastSaveFailed)]
    [InlineData(PressAfterSave.OtherLevel, false, "Your last Save in the Free workshop did not work: this browser did not store that machine.")]
    [InlineData(PressAfterSave.Undo, false, LastSaveFailed)]
    [InlineData(PressAfterSave.None, false, "This browser did not save your machine.")]
    [InlineData(PressAfterSave.None, true, SavedWords)]
    public void TheAnswerToASaveWaitsForTheMachineToConfirm(PressAfterSave press, bool stores, string words) => InTurn(() =>
    {
        var (store, clock, client, answer) = (new MemoryStore(), new HandClock(), new PlacementClient(PlacementAnswer.Applied), new TaskCompletionSource());
        Visit(store, scene =>
        {
            var checks = new SearchClock();
            scene.SearchClock = checks;
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            if (press == PressAfterSave.PlacePart) Choose(scene, new("lamp"));
            store.SaveReady = answer.Task;
            client.HoldNextCompletion = press == PressAfterSave.None;
            Action(scene, "Save");
            client.HoldNextCompletion = true;
            switch (press)
            {
                case PressAfterSave.PlacePart: Assert.Empty(Click(scene, BenchPlace(scene))); break;
                case PressAfterSave.StartAgain: Action(scene, "Start again"); break;
                case PressAfterSave.OtherLevel:
                    Assert.IsAssignableFrom<OptionButton>(Named(scene, "LevelPicker")).EmitSignal(OptionButton.SignalName.ItemSelected, 0); break;
                case PressAfterSave.Undo: Assert.Empty(Undo(scene)); break;
            }
            Assert.True(client.HasHeldCompletion);
            Frame(scene);
            if (stores) answer.SetResult();
            else answer.SetException(new IOException("The storage is full."));
            Frame(scene);
            if (press == PressAfterSave.None)
            {
                checks.Wait(2);
                Frame(scene);
                Assert.Equal("The last change is still being checked.", Status(scene));
            }
            client.Complete();
            Frame(scene);
            // What a press says of itself stands until the player has had time to read it.
            if (press != PressAfterSave.None) clock.Pass(8);
            for (var frame = 0; frame < 3; frame++)
            {
                Frame(scene);
                Assert.Equal(words, Status(scene));
            }
            if (!stores) godot.Errors.Expect(Unkept);
        }, client, clock);
    });

    /// <summary>Save and Run wait behind a slow change, and then the player presses Undo, which a Run refuses. failure: "Saving your machine" or
    /// "Saved" takes the place of the reason, and he never learns why Undo did nothing.</summary>
    [Fact]
    public void ASaveThatWaitedLeavesTheReasonOfALaterPress() => InTurn(() =>
    {
        var (store, clock, client) = (new MemoryStore(), new HandClock(), new PlacementClient(PlacementAnswer.Applied));
        Visit(store, scene =>
        {
            const string Reason = "Press Back to building first.";
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            Choose(scene, new("lamp"));
            client.HoldNextCompletion = true;
            Assert.Empty(Click(scene, BenchPlace(scene)));
            Assert.True(client.HasHeldCompletion);
            Action(scene, "Save");
            RunButton(scene).EmitSignal(BaseButton.SignalName.Pressed);
            Assert.Empty(Undo(scene));
            Assert.Equal(Reason, Status(scene));
            client.Complete();
            for (var frame = 0; frame < 3; frame++)
            {
                Frame(scene);
                Assert.Equal(Reason, Status(scene));
            }
        }, client, clock);
    });

    /// <summary>Load waits ten seconds for all the saves that are under way together, and then shows what is stored. failure: after three Saves that the
    /// browser does not answer the player looks at an empty list for half a minute.</summary>
    [Fact]
    public void LoadWaitsOnceForAllTheSavesUnderWay() => InTurn(() =>
    {
        var (store, clock) = (new MemoryStore(), new HandClock());
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            Action(scene, "Save");
            store.SaveReady = new TaskCompletionSource().Task;
            for (var x = 0; x <= 6; x += 3)
            {
                PlaceAt(scene, new("lamp"), new(x, 4, 0));
                Action(scene, "Save");
            }
            Action(scene, "Load");
            clock.Pass(9);
            Assert.Equal((0, "One moment."), (RowsShown(scene).Length, ListWords(scene)));
            clock.Pass(1);
            Assert.Equal(1, PartsIn(Assert.Single(RowsShown(scene, kept: false))));
            clock.Pass(10);
            clock.Pass(10);
            godot.Errors.Expect(Unkept);
        }, clock: clock);
    });

    /// <summary>A machine that the browser refuses, because it is too large, holds up no newer one of its level, and is written once the browser
    /// takes it, though the newer one still comes back. The store that refuses above a size is a condition of the test. failure: the player starts
    /// again, builds for an hour, and none of it is kept because of the machine before.</summary>
    [Fact]
    public void AMachineThatIsTooLargeHoldsUpNoNewerOne() => InTurn(() =>
    {
        var store = new MemoryStore();
        WorkshopConstruction large = default, newer = default;
        Visit(store, scene =>
        {
            PlaceAt(scene, new("ball"), new(-3, 4, 0));
            store.Largest = Convert.FromBase64String(Finished.Value(store.Load(StoredPlace.MachineOf(default), 1))[0].Bytes).Length;
            PlaceAt(scene, new("ball"), new(0, 4, 0));
            PlaceAt(scene, new("ball"), new(3, 4, 0));
            large = scene.World.Construction;
            Action(scene, "Start again");
            PlaceAt(scene, new("ball"), new(0, 2, 0));
            newer = scene.World.Construction;
            godot.Errors.Expect(Unkept);
            Visit(store, reloaded => AssertSameMachine(newer, reloaded.World.Construction));
            store.Largest = int.MaxValue;
            PlaceAt(scene, new("lamp"), new(3, 2, 0));
            newer = scene.World.Construction;
        });
        Visit(store, scene =>
        {
            AssertSameMachine(newer, scene.World.Construction);
            LoadRow(scene, KeptRows(scene)[0]);
            AssertSameMachine(large, scene.World.Construction);
        });
    });

    /// <summary>The same with a machine that cannot be encoded. The keeper stands alone here, because the page's own codec encodes every machine that
    /// the bench accepts. failure: one machine ends all keeping until the next reload.</summary>
    [Fact]
    public void AMachineThatCannotBeEncodedHoldsUpNoNewerOne() => InTurn(() => Visit(new MemoryStore(), scene =>
    {
        var store = new MemoryStore();
        PlaceAt(scene, new("ball"), new(0, 4, 0));
        var one = new WorkshopSavedConstruction(scene.World.Construction, new(9));
        PlaceAt(scene, new("lamp"), new(3, 4, 0));
        var two = new WorkshopSavedConstruction(scene.World.Construction, new(9));
        var keeper = new MachineKeeper(store, machine => machine == one ? throw new InvalidOperationException("This cannot be encoded.") : [2],
            _ => null, new HandClock(), scene.Diagnostics);
        keeper.Keep(one);
        Ended(keeper.WriteAsync());
        keeper.Bench = default;
        keeper.Keep(two);
        Ended(keeper.WriteAsync());
        Assert.Equal([2], Convert.FromBase64String(Assert.Single(Finished.Value(store.Load(StoredPlace.MachineOf(default), 9))).Bytes));
        Assert.Null(keeper.NotKept(default, untold: true));
        godot.Errors.Expect(Unkept);
    }));

    /// <summary>Every row can be read and pressed in the smallest window, and the keyboard goes through the list. failure: "Delete" stands outside the
    /// panel, a player without a mouse cannot load, or the row where the keyboard is has pale words on the pale panel.</summary>
    [Fact]
    public void TheListFitsTheSmallestWindow() => InTurn(() => Visit(new MemoryStore(), scene =>
    {
        for (var parts = 1; parts <= 5; parts++)
        {
            PlaceAt(scene, new("ball"), new(-5 + 2 * parts, 4, 0));
            Action(scene, "Save");
        }
        Assert.Equal(5, SaveRows(scene).Length);
        var panel = On(Named(scene, "SavesPanel"));
        Assert.True(new Rect2(Vector2.Zero, scene.GetViewport().GetVisibleRect().Size).Encloses(panel));
        foreach (var button in RowsShown(scene).Concat(Deletes(scene)))
        {
            var place = On(button);
            Assert.True(place.Position.X >= panel.Position.X && place.End.X <= panel.End.X, $"{button.Text} at {place} leaves the list at {panel}");
            Readable($"{button.Text} with the keyboard", GroundUnder(button, PageColour(scene)), button.GetThemeColor("font_focus_color"));
        }
        Strike(scene, Key.Down, Key.Down);
        Strike(scene, Key.Enter, Key.Enter);
        Assert.Equal(4, PartCount(scene));
    }, width: 1093, height: 520));

    private static Button[] RowsShown(Workshop scene, bool? kept = null) =>
        [.. Descendants<Button>(Named(scene, "SavesPanel")).Where(button => button.HasMeta("save_kept") && (kept is null || button.GetMeta("save_kept").AsBool() == kept))];
    private Button[] SaveRows(Workshop scene) => OpenedList(scene, kept: false);
    private Button[] KeptRows(Workshop scene) => OpenedList(scene, kept: true);
    private static Button[] Deletes(Workshop scene) =>
        [.. Descendants<Button>(Named(scene, "SavesPanel")).Where(button => button.IsVisibleInTree() && button.Text.StartsWith("Delete", StringComparison.Ordinal))];
    private static string? ListWords(Workshop scene) => Named(scene, "SavesWords") is Label { Visible: true } words ? words.Text : null;
    private static Label NoSaves(Workshop scene) =>
        Assert.Single(Descendants<Label>(Named(scene, "SavesPanel")), label => label.Text == "No saves yet. Save puts the machine on the bench away.");
    private static int PartsIn(Button row) => int.Parse(row.Text.Split(' ')[^2], System.Globalization.CultureInfo.InvariantCulture);
    private Button[] OpenedList(Workshop scene, bool kept)
    {
        Action(scene, "Load");
        Frame(scene);
        return RowsShown(scene, kept);
    }
    private static void LoadRow(Workshop scene, Button row)
    {
        row.EmitSignal(Button.SignalName.Pressed);
        Assert.False(Named(scene, "SavesPanel").Visible);
    }
    /// <summary>Loads the player's newest save.</summary>
    private static void LoadFirst(Workshop scene)
    {
        Action(scene, "Load");
        LoadRow(scene, RowsShown(scene, kept: false)[0]);
    }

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

    /// <summary>Across two levels. The browser refuses one lesson; the player leaves it, does not get back in at once, then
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
