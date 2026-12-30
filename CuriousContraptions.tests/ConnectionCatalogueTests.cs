using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.ConnectionBench;

namespace CuriousContraptions.Tests;

/// <summary>The question, the offers and the commit agree over every delivered part, and what they take can run.</summary>
public sealed class ConnectionCatalogueTests
{
    /// <summary>Every machine of two delivered parts, two of one part included.</summary>
    private static IEnumerable<WorkshopConstruction> Pairs() =>
        from first in Delivered
        from second in Delivered
        where string.CompareOrdinal(first, second) <= 0
        select Machine(Part(first, 1, -4), Part(second, 2, 4));

    /// <summary>A machine in which every kind has taken sockets, with a rope over a guide, chains of power and of signals, and parts that
    /// are still free.</summary>
    private static WorkshopConstruction Busy()
    {
        var parts = Parts("battery", "switch", "bumper", "motor", "reverse_transmission", "conveyor", "latch", "lamp", "switch", "counter", "delay",
            "lamp", "weight", "pulley", "weight", "pulley", "rope_anchor", "battery", "electrical_nand", "impact_lever", "clutch", "fan",
            "hold_timer", "ramp", "both_gate", "motor", "weight");
        return Joined(Machine(parts),
            (At(1, "Supply"), At(2, "PowerIn")), (At(2, "Supply"), At(3, "PowerIn")), (At(1, "Supply"), At(4, "PowerIn")),
            (At(4, "Drive"), At(5, "DriveIn")), (At(5, "Drive"), At(6, "DriveIn")),
            (At(1, "Supply"), At(7, "PowerIn")), (At(7, "ActivationOut"), At(8, "ActivationIn")),
            (At(9, "ActivationOut"), At(10, "ActivationIn")), (At(10, "ActivationOut"), At(11, "ActivationIn")), (At(11, "ActivationOut"), At(12, "ActivationIn")),
            (At(13, "Tie"), At(14, "Tie")), (At(14, "Tie"), At(15, "Tie")), (At(16, "Tie"), At(17, "Tie")),
            (At(18, "Supply"), At(19, "PowerIn")));
    }

    /// <summary>Asks for every ordered pair of ends, and holds each answer against the commit of the same record.</summary>
    private static void Agree(WorkshopConstruction machine)
    {
        var question = Question(machine);
        ConnectionEnd[] ends = [.. machine.Instances.SelectMany(Ends)];
        foreach (var one in ends)
            foreach (var other in ends)
            {
                var record = Record(machine.Instances, one, other);
                var answer = question.Ask(new ConnectionPair(one, other));
                var where = $"{one} to {other}";
                Same(Commit(machine with { Connections = machine.Connections.With(record) }), answer.Refusal, where);
                Assert.True(answer.Refusal is { } refusal
                    ? refusal.First == new ConnectionEnd(record.Source, record.Output) && refusal.Second == new ConnectionEnd(record.Target, record.Input)
                    : answer.Connections.SequenceEqual([record]), where);
            }
    }

    /// <summary>Compiles the physics scene of each machine that one more fitting connection makes. A scene that cannot be built
    /// throws.</summary>
    private static int Runs(WorkshopConstruction machine)
    {
        var question = Question(machine);
        ConnectionEnd[] ends = [.. machine.Instances.SelectMany(Ends)];
        var built = 0;
        for (var one = 0; one < ends.Length; one++)
            for (var other = one; other < ends.Length; other++)
                if (question.Ask(new ConnectionPair(ends[one], ends[other])) is { Fits: true } answer)
                {
                    var fitting = machine with { Connections = machine.Connections.With(answer.Connections[0]) };
                    try { _ = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, fitting, new(1, 2)); }
                    catch (ArgumentException refused) { Assert.Fail($"{answer.Connections[0]} fits, but its scene refuses: {refused.Message}"); }
                    built++;
                }
        return built;
    }

    [Fact]
    public void QuestionAndCommitAgreeForEveryPairOfSockets()
    {
        foreach (var machine in Pairs()) Agree(machine);
    }

    [Fact]
    public void QuestionAndCommitAgreeInABusyMachine() => Agree(Busy());

    [Fact]
    public void WhatFitsCanRun()
    {
        Assert.True(Pairs().Sum(Runs) > 0);
        Assert.True(Runs(Busy()) > 0);
    }

    /// <summary>One prepared question answers again as it did, whatever it has been asked in between.</summary>
    [Fact]
    public void AQuestionChangesNothing()
    {
        var machine = Busy();
        var before = machine.Connections.ToArray();
        var question = Question(machine);
        ConnectionPair[] pairs = [.. from one in machine.Instances.SelectMany(Ends) from other in machine.Instances.SelectMany(Ends) select new ConnectionPair(one, other)];
        var first = pairs.Select(pair => question.Ask(pair)).ToArray();
        _ = question.Ask(new ConnectionPair(At(27, "Tie"), At(16, "Tie")), new ConnectionPair(At(18, "Supply"), At(26, "PowerIn")));
        for (var i = 0; i < pairs.Length; i++) Same(first[i], question.Ask(pairs[i]), $"{pairs[i]}");
        Assert.Equal(before, machine.Connections);
    }

    /// <summary>The offers of a socket are the single questions of its pairs, from either end, and also when they are taken in portions
    /// with other questions between.</summary>
    [Fact]
    public void OffersAreTheSingleQuestions()
    {
        var machine = Busy();
        var question = Question(machine);
        ConnectionEnd[] ends = [.. machine.Instances.SelectMany(Ends)];
        foreach (var held in ends)
        {
            var offers = new List<ConnectionOffer>();
            foreach (var portion in question.Offers(held).Chunk(7))
            {
                offers.AddRange(portion);
                _ = question.Ask(new ConnectionPair(At(18, "Supply"), held));
            }
            Assert.Equal(ends, offers.Select(offer => offer.Other));
            foreach (var offer in offers)
            {
                Same(Question(machine).Ask(new ConnectionPair(held, offer.Other)), offer.Answer, $"{held} to {offer.Other}");
                Same(question.Ask(new ConnectionPair(offer.Other, held)), offer.Answer, $"{offer.Other} to {held}");
            }
        }
    }
}
