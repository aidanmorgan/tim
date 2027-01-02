using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.ConnectionBench;
using Vector3 = System.Numerics.Vector3;

namespace CuriousContraptions.Tests;

/// <summary>What fits, and why not: one typed answer for a changed machine.</summary>
public sealed class ConnectionAdmissionTests
{
    /// <summary>Every cause of a refused connection has words, and none of them is a word of the code. failure: the player reads "level
    /// input" or "socket", which stand nowhere on the page.</summary>
    [Fact]
    public void EveryRefusedConnectionIsExplainedInPlainWords()
    {
        WorkshopEditRejection[] others =
        [
            WorkshopEditRejection.None, WorkshopEditRejection.FixedPart, WorkshopEditRejection.NotConfigurable, WorkshopEditRejection.OutOfRange,
            WorkshopEditRejection.IdentityExhausted, WorkshopEditRejection.SaveSettingsMismatch, WorkshopEditRejection.InventoryExceeded,
            WorkshopEditRejection.InventoryUnsupported, WorkshopEditRejection.PuzzleSettings, WorkshopEditRejection.UnsupportedPart,
            WorkshopEditRejection.InitialOverlap, WorkshopEditRejection.LogicInputsExceeded
        ];
        string[] codeWords = ["port", "input", "output", "level", "pulse", "consumer", "socket", "node", "click"];
        Assert.All(Enum.GetValues<WorkshopEditRejection>().Except(others), cause =>
        {
            var words = ConnectionCauses.Text(cause);
            Assert.EndsWith(".", words);
            Assert.DoesNotContain(codeWords, word => words.Contains(word, StringComparison.OrdinalIgnoreCase));
        });
    }

    private const string LevelProbe = "level_probe";
    private const string StoreProbe = "store_probe";
    private const string TwinGuide = "twin_guide";

    /// <summary>A machine and a pair that does not fit it, with what the refusal must name: the end at fault, the connections in the way by
    /// their place in the machine, and the parts. The control differs in one thing and fits.</summary>
    private sealed record Refused(WorkshopConstruction Machine, ConnectionEnd One, ConnectionEnd Other, ConnectionFault Fault, int[] Wires, ulong[] Parts,
        WorkshopConstruction ControlMachine, ConnectionEnd ControlOne, ConnectionEnd ControlOther);

    private static Refused On(WorkshopConstruction machine, ConnectionEnd one, ConnectionEnd other, ConnectionFault fault, int[] wires, ulong[] parts,
        ConnectionEnd controlOne, ConnectionEnd controlOther, WorkshopConstruction? control = null) =>
        new(machine, one, other, fault, wires, parts, control ?? machine, controlOne, controlOther);

    private static WorkshopConstruction Row(params string[] parts) => Machine(ConnectionBench.Parts(parts));

    /// <summary>Test declarations for what no delivered part has: an input whose node takes a held level only, a power store that feeds a
    /// socket, and two guides on one body.</summary>
    private static BundleEntry[] Probes()
    {
        BundleEntry lamp = TestBundle.Entry(new("lamp")), bumper = TestBundle.Entry(new("bumper")), pulley = TestBundle.Entry(new("pulley"));
        var supply = TestBundle.Entry(new("battery")).Ports.Single();
        var tie = pulley.Ports.Single();
        return
        [
            lamp with
            {
                Metadata = lamp.Metadata with { Id = LevelProbe },
                Signal = new SignalPayload([new SignalBooleanDescriptor(new("both"), LogicGateOperation.And, [new("a"), new("b")])], [],
                    [new(lamp.Ports.Single().Id, new(new("both"), SignalTerminal.Input, new("a")))]),
            },
            bumper with
            {
                Metadata = bumper.Metadata with { Id = StoreProbe }, Ports = [supply],
                Electrical = new ElectricalPayload(new SupplyGraphDescriptor([new SupplyStoreDescriptor(new("store"), new(1))], [],
                    [new(supply.Id, new(new("store"), SupplyTerminal.Output))])),
            },
            pulley with
            {
                Metadata = pulley.Metadata with { Id = TwinGuide },
                Ports = [tie with { Id = new("Near") }, tie with { Id = new("Far"), LocalPosition = tie.LocalPosition + Vector3.UnitX }],
            },
        ];
    }

    private static T Declared<T>(IReadOnlyList<BundleEntry> entries, Func<T> act)
    {
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(entry => (new PartId(entry.Metadata.Id), entry.Ports))));
        return act();
    }

    private static WorkshopGenericInstance Fan(ulong id, FanIntegrationTests.Supply supply) =>
        FanIntegrationTests.Fan(supply) with { Id = new(id) };

    private static WorkshopConstruction Anchors(float x, float y, float z) =>
        Machine(Part("rope_anchor", 1, -x, -y, -z), Part("rope_anchor", 2, x, y, z));

    private static Refused Scenario(WorkshopEditRejection cause)
    {
        var plain = Row("battery", "motor", "battery");
        switch (cause)
        {
            case WorkshopEditRejection.ConnectionsNotAllowed:
                return On(plain with { Puzzle = Lesson() }, At(1, "Supply"), At(2, "PowerIn"), ConnectionFault.Neither, [], [],
                    At(1, "Supply"), At(2, "PowerIn"), plain);
            case WorkshopEditRejection.PartHasNoSocket:
                return On(Row("battery", "ramp", "motor"), At(1, "Supply"), new(new(2), default), ConnectionFault.Second, [], [],
                    At(1, "Supply"), At(3, "PowerIn"));
            case WorkshopEditRejection.SocketKindDiffers:
                return On(Row("battery", "lamp", "motor"), At(1, "Supply"), At(2, "ActivationIn"), ConnectionFault.Neither, [], [],
                    At(1, "Supply"), At(3, "PowerIn"));
            case WorkshopEditRejection.SocketDirectionSame:
                return On(plain, At(3, "Supply"), At(1, "Supply"), ConnectionFault.Neither, [], [], At(3, "Supply"), At(2, "PowerIn"));
            case WorkshopEditRejection.InactivePort:
                return On(Machine(Part("battery", 2, 8), Fan(1, FanIntegrationTests.Supply.Shaft)), At(2, "Supply"), At(1, "PowerIn"), ConnectionFault.Second, [], [],
                    At(2, "Supply"), At(1, "PowerIn"), Machine(Part("battery", 2, 8), Fan(1, FanIntegrationTests.Supply.Electrical)));
            case WorkshopEditRejection.SamePart:
                return On(Row("conveyor", "conveyor"), At(1, "Drive"), At(1, "DriveIn"), ConnectionFault.Neither, [], [], At(1, "Drive"), At(2, "DriveIn"));
            case WorkshopEditRejection.LevelDrivesLevelInputOnly:
                return On(Row("latch", "delay", "lamp"), At(1, "ActivationOut"), At(2, "ActivationIn"), ConnectionFault.Second, [], [],
                    At(1, "ActivationOut"), At(3, "ActivationIn"));
            case WorkshopEditRejection.PulseIntoLevelInput:
                return On(Row("switch", LevelProbe, "latch"), At(1, "ActivationOut"), At(2, "ActivationIn"), ConnectionFault.Second, [], [],
                    At(3, "ActivationOut"), At(2, "ActivationIn"));
            case WorkshopEditRejection.AlreadyConnected:
                return On(Joined(Row("battery", "motor", "motor"), (At(1, "Supply"), At(2, "PowerIn"))), At(2, "PowerIn"), At(1, "Supply"),
                    ConnectionFault.Neither, [0], [], At(1, "Supply"), At(3, "PowerIn"));
            case WorkshopEditRejection.PowerInputSupplied:
                return On(Joined(Row("battery", "motor", "battery", "motor"), (At(1, "Supply"), At(2, "PowerIn"))), At(3, "Supply"), At(2, "PowerIn"),
                    ConnectionFault.Second, [0], [1], At(3, "Supply"), At(4, "PowerIn"));
            case WorkshopEditRejection.DriveInputTaken:
                return On(Joined(Row("motor", "conveyor", "motor", "conveyor"), (At(1, "Drive"), At(2, "DriveIn"))), At(3, "Drive"), At(2, "DriveIn"),
                    ConnectionFault.Second, [0], [1], At(3, "Drive"), At(4, "DriveIn"));
            case WorkshopEditRejection.DriveOutputTaken:
                return On(Joined(Row("motor", "conveyor", "motor", "conveyor"), (At(1, "Drive"), At(2, "DriveIn"))), At(1, "Drive"), At(4, "DriveIn"),
                    ConnectionFault.First, [0], [2], At(3, "Drive"), At(4, "DriveIn"));
            case WorkshopEditRejection.RopeEndTaken:
                return On(Joined(Row("weight", "pulley", "weight", "weight", "pulley"), (At(1, "Tie"), At(2, "Tie")), (At(2, "Tie"), At(3, "Tie"))),
                    At(4, "Tie"), At(2, "Tie"), ConnectionFault.First, [0, 1], [1, 3], At(4, "Tie"), At(5, "Tie"));
            case WorkshopEditRejection.LevelInputFollowsOneLevel:
                return On(Joined(Row("latch", "lamp", "switch", "lamp"), (At(1, "ActivationOut"), At(2, "ActivationIn"))), At(3, "ActivationOut"), At(2, "ActivationIn"),
                    ConnectionFault.Second, [0], [1], At(3, "ActivationOut"), At(4, "ActivationIn"));
            case WorkshopEditRejection.LevelIntoPulsedInput:
                return On(Joined(Row("switch", "lamp", "latch", "lamp"), (At(1, "ActivationOut"), At(2, "ActivationIn"))), At(3, "ActivationOut"), At(2, "ActivationIn"),
                    ConnectionFault.Second, [0], [1], At(3, "ActivationOut"), At(4, "ActivationIn"));
            case WorkshopEditRejection.RopeTooShort:
                return On(Anchors(0, 0, 0), At(1, "Tie"), At(2, "Tie"), ConnectionFault.Neither, [], [], At(1, "Tie"), At(2, "Tie"), Anchors(1, 0, 0));
            case WorkshopEditRejection.RopeTooLong:
                return On(Anchors(64, 64, 64), At(1, "Tie"), At(2, "Tie"), ConnectionFault.Neither, [], [], At(1, "Tie"), At(2, "Tie"), Anchors(64, 64, 0));
            case WorkshopEditRejection.RopeClosesRing:
                return On(Joined(Row("pulley", "pulley", "pulley", "weight"), (At(1, "Tie"), At(2, "Tie")), (At(2, "Tie"), At(3, "Tie"))),
                    At(3, "Tie"), At(1, "Tie"), ConnectionFault.Neither, [], [1, 2, 3], At(3, "Tie"), At(4, "Tie"));
            case WorkshopEditRejection.RopeMeetsBodyTwice:
                return On(Joined(Row("impact_lever", "pulley", "impact_lever"), (At(1, "TieA"), At(2, "Tie"))), At(2, "Tie"), At(1, "TieB"),
                    ConnectionFault.Neither, [], [1], At(2, "Tie"), At(3, "TieB"));
            case WorkshopEditRejection.NonmonotoneFeedback:
                return On(Row("electrical_nand"), At(1, "Supply"), At(1, "FirstIn"), ConnectionFault.Neither, [], [1],
                    At(1, "Supply"), At(1, "FirstIn"), Row("both_gate"));
            case WorkshopEditRejection.SecondPowerSource:
                var chain = Row("battery", "switch", "bumper", "battery");
                return On(Joined(chain, (At(1, "Supply"), At(2, "PowerIn")), (At(2, "Supply"), At(3, "PowerIn"))), At(4, "Supply"), At(2, "PowerIn"),
                    ConnectionFault.Neither, [], [3], At(4, "Supply"), At(2, "PowerIn"), Joined(chain, (At(1, "Supply"), At(2, "PowerIn"))));
            case WorkshopEditRejection.StoreRouteTarget:
                return On(Row(StoreProbe, "bumper", "battery"), At(1, "Supply"), At(2, "PowerIn"), ConnectionFault.Neither, [], [2],
                    At(3, "Supply"), At(2, "PowerIn"));
            default: throw new ArgumentOutOfRangeException(nameof(cause), cause, "No scenario.");
        }
    }

    private static WorkshopPuzzle Lesson() => PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
        new("first_principles"), new(1), WorkshopCadenceSettings.Default(), new(11), new(1f)).Puzzle;

    public static TheoryData<WorkshopEditRejection> Causes => new(
        WorkshopEditRejection.ConnectionsNotAllowed, WorkshopEditRejection.PartHasNoSocket, WorkshopEditRejection.SocketKindDiffers,
        WorkshopEditRejection.SocketDirectionSame, WorkshopEditRejection.InactivePort, WorkshopEditRejection.SamePart,
        WorkshopEditRejection.LevelDrivesLevelInputOnly, WorkshopEditRejection.PulseIntoLevelInput, WorkshopEditRejection.AlreadyConnected,
        WorkshopEditRejection.PowerInputSupplied, WorkshopEditRejection.DriveInputTaken, WorkshopEditRejection.DriveOutputTaken,
        WorkshopEditRejection.RopeEndTaken, WorkshopEditRejection.LevelInputFollowsOneLevel, WorkshopEditRejection.LevelIntoPulsedInput,
        WorkshopEditRejection.RopeTooShort, WorkshopEditRejection.RopeTooLong, WorkshopEditRejection.RopeClosesRing,
        WorkshopEditRejection.RopeMeetsBodyTwice, WorkshopEditRejection.NonmonotoneFeedback, WorkshopEditRejection.SecondPowerSource,
        WorkshopEditRejection.StoreRouteTarget);

    /// <summary>Each cause, who is at fault and who is in the way, beside a control that differs in one thing and fits.</summary>
    [Theory]
    [MemberData(nameof(Causes))]
    public void EachCauseNamesWhatIsInTheWay(WorkshopEditRejection cause) => Declared(Probes(), () =>
    {
        var scenario = Scenario(cause);
        var refusal = Assert.IsType<ConnectionRefusal>(Question(scenario.Machine).Ask(new ConnectionPair(scenario.One, scenario.Other)).Refusal);
        Assert.Equal((cause, scenario.Fault), (refusal.Cause, refusal.Fault));
        Assert.Equal(scenario.Wires.Select(wire => scenario.Machine.Connections[wire]), refusal.Connections);
        Assert.Equal(scenario.Parts, refusal.Parts.Select(part => part.Value));
        var control = Question(scenario.ControlMachine).Ask(new ConnectionPair(scenario.ControlOne, scenario.ControlOther));
        Assert.True(control.Fits, $"control: {control.Refusal}");
        return true;
    });

    /// <summary>A loop of signals without a delay names its parts; the same loop through a delay fits.</summary>
    [Fact]
    public void ASignalLoopNamesItsParts()
    {
        static ConnectionAnswer Close(string second) => Question(Joined(Row("counter", second),
            (At(1, "ActivationOut"), At(2, "ActivationIn")))).Ask(new ConnectionPair(At(2, "ActivationOut"), At(1, "ActivationIn")));
        var refusal = Assert.IsType<ConnectionRefusal>(Close("counter").Refusal);
        Assert.Equal(WorkshopEditRejection.NonmonotoneFeedback, refusal.Cause);
        Assert.Equal([1UL, 2UL], refusal.Parts.Select(part => part.Value));
        Assert.True(Close("delay").Fits);
    }

    /// <summary>A rope over both guides of one body meets that body twice, though neither guide is full.</summary>
    [Fact]
    public void ARopeOverTwoGuidesOfOneBodyMeetsItTwice() => Declared(Probes(), () =>
    {
        var machine = Joined(Row("weight", TwinGuide, "pulley", TwinGuide), (At(1, "Tie"), At(2, "Near")), (At(2, "Near"), At(3, "Tie")));
        var refusal = Question(machine).Ask(new ConnectionPair(At(3, "Tie"), At(2, "Far"))).Refusal;
        Assert.Equal(WorkshopEditRejection.RopeMeetsBodyTwice, refusal?.Cause);
        Assert.True(Question(machine).Ask(new ConnectionPair(At(3, "Tie"), At(4, "Far"))).Fits);
        return true;
    });

    /// <summary>A record that no pair of sockets gives is a defect; the right one, and a rope in either order, are taken.</summary>
    [Fact]
    public void ARecordTurnedRoundOrOfAWrongKindIsMalformed()
    {
        var parts = Row("battery", "motor", "weight", "rope_anchor");
        ConnectionRefusal? With(WorkshopConnection record) => Commit(parts with { Connections = new(record) });
        var wire = Record(parts.Instances, At(1, "Supply"), At(2, "PowerIn"));
        Assert.Null(With(wire));
        Assert.Equal(WorkshopEditRejection.MalformedConnection,
            With(new(wire.Target, wire.Input, wire.Source, wire.Output, wire.Domain))?.Cause);
        Assert.Equal(WorkshopEditRejection.MalformedConnection, With(wire with { Domain = WorkshopConnectionDomain.Activation })?.Cause);
        var rope = Record(parts.Instances, At(3, "Tie"), At(4, "Tie"));
        Assert.Null(With(rope));
        Assert.Null(With(rope with { Source = rope.Target, Target = rope.Source }));
        Assert.Equal(WorkshopEditRejection.MalformedConnection, With(rope with { RopeLength = null })?.Cause);
    }

    /// <summary>An end lifted off its socket can go back there or to a free one; a taken socket refuses it.</summary>
    [Fact]
    public void AMovedEndFitsWhereItWasAndWhereItIsFree()
    {
        var machine = Joined(Row("battery", "motor", "battery", "motor", "motor"), (At(1, "Supply"), At(2, "PowerIn")), (At(3, "Supply"), At(4, "PowerIn")));
        var question = Question(machine, machine.Connections[0]);
        Assert.Equal([machine.Connections[0]], question.Ask(new ConnectionPair(At(1, "Supply"), At(2, "PowerIn"))).Connections);
        Assert.True(question.Ask(new ConnectionPair(At(1, "Supply"), At(5, "PowerIn"))).Fits);
        Assert.Equal(WorkshopEditRejection.PowerInputSupplied, question.Ask(new ConnectionPair(At(1, "Supply"), At(4, "PowerIn"))).Refusal?.Cause);
    }

    /// <summary>A rope goes over a guide in one change, tied anew or spliced; a second half that does not fit refuses the whole, in either
    /// order.</summary>
    [Fact]
    public void ARopeGoesOverAGuideInOneChange()
    {
        var parts = Row("weight", "pulley", "weight", "rope_anchor", "pulley");
        ConnectionPair before = new(At(1, "Tie"), At(2, "Tie")), after = new(At(2, "Tie"), At(3, "Tie"));
        Assert.Equal(2, Question(parts).Ask(before, after).Connections.Length);

        var tied = Joined(parts, (At(1, "Tie"), At(3, "Tie")));
        var spliced = Question(tied, tied.Connections[0]).Ask(before, after);
        var route = Assert.Single(RopeTopology.Compile(spliced.Connections, end =>
            DeclaredPorts.Current.Attachment(tied.Instances.Single(part => part.Id == end.Body).PartId, end.Socket)));
        Assert.True(route.Complete);
        Assert.Equal([1UL, 2UL, 3UL], route.Attachments.Select(end => end.Body.Value));

        var taken = Question(Joined(parts, (At(2, "Tie"), At(5, "Tie"))));
        Assert.Equal(WorkshopEditRejection.RopeEndTaken, taken.Ask(before, after).Refusal?.Cause);
        Assert.False(taken.Ask(after, before).Fits);
    }

    [Fact]
    public void APuzzleWithoutConnectionsOffersNone()
    {
        var machine = Row("battery", "motor", "ramp", "weight") with { Puzzle = Lesson() };
        var held = At(1, "Supply");
        Assert.All(Question(machine).Offers(held), offer => Assert.Equal(WorkshopEditRejection.ConnectionsNotAllowed, offer.Answer.Refusal?.Cause));
        Assert.Equal(WorkshopEditRejection.ConnectionsNotAllowed,
            Commit(machine with { Connections = new(Record(machine.Instances, held, At(2, "PowerIn"))) })?.Cause);
        Assert.Contains(Question(machine with { Puzzle = default }).Offers(held), offer => offer.Answer.Fits);
    }

    /// <summary>Letting go on a part tells the socket that came nearest to fitting, not the one of another kind beside it.</summary>
    [Fact]
    public void LettingGoOnAPartTellsTheNearestSocket()
    {
        var machine = Joined(Row("battery", "motor", "battery", "motor"), (At(1, "Supply"), At(2, "PowerIn")));
        Assert.Equal(WorkshopEditRejection.PowerInputSupplied, Question(machine).Drop(At(3, "Supply"), new(2)).Refusal?.Cause);
        Assert.Equal(new PortId("PowerIn"), Assert.Single(Question(machine).Drop(At(3, "Supply"), new(4)).Connections).Input);
    }

    /// <summary>Two sockets that fail for one reason: the first declared one answers.</summary>
    [Fact]
    public void LettingGoOnEqualSocketsTellsTheFirstDeclared()
    {
        var refusal = Question(Row("battery", "impact_lever")).Drop(At(1, "Supply"), new(2)).Refusal;
        Assert.Equal((WorkshopEditRejection.SocketKindDiffers, At(2, "TieA")), (refusal?.Cause, refusal?.Second));
    }

    /// <summary>A part that is gone, under the finger or at the held end, is a typed answer and never an exception.</summary>
    [Fact]
    public void LettingGoWithAnAbsentPartIsMalformed()
    {
        var question = Question(Row("battery", "motor"));
        Assert.Equal(WorkshopEditRejection.MalformedConnection, question.Drop(At(1, "Supply"), new(9)).Refusal?.Cause);
        Assert.Equal(WorkshopEditRejection.MalformedConnection, question.Drop(At(9, "Supply"), new(2)).Refusal?.Cause);
        Assert.True(question.Drop(At(1, "Supply"), new(2)).Fits);
    }

    /// <summary>Parts the engine has never heard of, their sockets declared in either order, get the answers their declarations give.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnknownPartsGetTheirAnswers(bool reversed)
    {
        BundleEntry Unknown(string known, string id)
        {
            var entry = TestBundle.Entry(new(known));
            return entry with { Metadata = entry.Metadata with { Id = id }, Ports = reversed ? [.. entry.Ports.Reverse()] : entry.Ports };
        }
        _ = Declared([Unknown("clutch", "stranger"), Unknown("latch", "keeper"), Unknown("impact_lever", "beam")], () =>
        {
            var machine = Row("battery", "motor", "stranger", "keeper", "beam", "lamp", "weight", "delay", "switch");
            WorkshopEditRejection? Cause(ConnectionEnd one, ConnectionEnd other) => Question(machine).Ask(new ConnectionPair(one, other)).Refusal?.Cause;
            Assert.Null(Cause(At(1, "Supply"), At(3, "PowerIn")));
            Assert.Null(Cause(At(2, "Drive"), At(3, "DriveIn")));
            Assert.Null(Cause(At(9, "ActivationOut"), At(4, "SetIn")));
            Assert.Null(Cause(At(4, "ActivationOut"), At(6, "ActivationIn")));
            Assert.Null(Cause(At(5, "TieB"), At(7, "Tie")));
            Assert.Equal(WorkshopEditRejection.SocketKindDiffers, Cause(At(1, "Supply"), At(3, "DriveIn")));
            Assert.Equal(WorkshopEditRejection.SocketDirectionSame, Cause(At(2, "Drive"), At(3, "Drive")));
            Assert.Equal(WorkshopEditRejection.LevelDrivesLevelInputOnly, Cause(At(4, "ActivationOut"), At(8, "ActivationIn")));
            Assert.Equal(WorkshopEditRejection.SamePart, Cause(At(5, "TieA"), At(5, "TieB")));
            return true;
        });
    }
}
