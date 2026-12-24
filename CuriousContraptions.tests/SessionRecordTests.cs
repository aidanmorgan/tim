using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>The records that a page keeps while it is open. They must not grow with the time it is played: a phone's page runs out of
/// memory and the player loses the machine.</summary>
public sealed class SessionRecordTests
{
    /// <summary>Defects excluded: a record that repeats for hours fills the memory, or it pushes out the one fault that a reader needs.</summary>
    [Fact]
    public void AKindThatRepeatsForHoursKeepsItsNewestRecordsAndPushesOutNoOtherKind()
    {
        const int repeats = 20_000;
        var journal = new WorkshopDiagnostics();
        var port = new WorkshopObservation(RuntimeTestServices.Core, new(101, 206), journal);
        journal.Fault(FaultSite.Advance, new InvalidOperationException("the one that matters"));
        for (var count = 1; count <= repeats / 2; count++) journal.Record(new AnimationDeferralDiagnostic(AnimationDeferralCause.Preparation, (ulong)count));
        var kept = journal.Snapshot().Length;
        for (var count = repeats / 2 + 1; count <= repeats; count++) journal.Record(new AnimationDeferralDiagnostic(AnimationDeferralCause.Preparation, (ulong)count));

        var read = port.Diagnostics(port.Session, default);
        Assert.Equal(kept, read.Value!.Length);
        Assert.Contains("the one that matters", Assert.IsType<WorkshopFaultDiagnostic>(read.Value[0].Record).Detail, StringComparison.Ordinal);
        var newest = read.Value[1..].Select(receipt => (long)((AnimationDeferralDiagnostic)receipt.Record).Count).ToArray();
        Assert.Equal(Enumerable.Range(0, newest.Length).Select(index => (long)repeats - newest.Length + 1 + index), newest);
        Assert.Equal((ulong)repeats + 1, read.Value[^1].Ordinal.Value);
        // The reader is told what it can no longer have, and one that follows along misses nothing.
        Assert.Equal((ulong)(repeats + 1 - kept), read.Dropped);
        var last = port.Diagnostics(port.Session, new((ulong)repeats));
        Assert.Equal((1, 0UL), (last.Value!.Length, last.Dropped));
    }

    [Fact]
    public async Task ManyCommandsKeepTheNewestReceipts()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        for (var command = 0; command < 300; command++) await transport.Client.Execute(WorkshopCommandKind.Save);
        var kept = port.Receipts(port.Session, default).Value!.Length;
        for (var command = 0; command < 100; command++) await transport.Client.Execute(WorkshopCommandKind.Save);

        var read = port.Receipts(port.Session, default);
        Assert.Equal(kept, read.Value!.Length);
        Assert.True(read.Value[^1].Ordinal.Value >= 400, "the newest command has its receipt");
        Assert.Equal(read.Dropped + (ulong)kept, read.Value[^1].Ordinal.Value);
        Assert.All(read.Value.Zip(read.Value.Skip(1)), pair => Assert.Equal(pair.First.Ordinal.Value + 1, pair.Second.Ordinal.Value));
    }

    /// <summary>Each Run is recorded with the machine it ran. Defects excluded: every machine ever run stays in memory, or a machine is let
    /// go while its record can still be read, which ends the reader's session.</summary>
    [Fact]
    public async Task AMachineIsKeptAsLongAsTheRecordOfItsRun()
    {
        const int runs = 150;
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        var trace = new WorkshopTrace();
        var scenes = new List<CompiledSceneId>();
        for (var run = 0; run < runs; run++)
        {
            await transport.Construct(new(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), run % 5, 6, 0, 0, 0, 0, 1))));
            var before = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
            var scene = transport.InstalledScene;
            scenes.Add(scene.Identity);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await transport.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
            await transport.Client.Execute(WorkshopCommandKind.Reset);
            var recorded = trace.Diagnostics.Snapshot().LastOrDefault();
            trace.Begin(port.Session, scene, before.Read.Epoch, before.Projection,
                new(scene.Settings.Simulation, scene.Settings.Physical, before.Cadence));
            trace.FinishCapture(TraceEnd.Reset);
            trace.Flush(WorkshopSimulationPhase.Building);
            var all = trace.Diagnostics.Snapshot();
            transport.DeliverObservation(WorkshopWireFlatBuffers.EncodeObservations(new(port.Session, WorkshopRuntimeRole.Simulation,
                [.. all.Skip(recorded is null ? 0 : Array.IndexOf(all, recorded) + 1)])));
        }

        var kept = port.Diagnostics(port.Session, default);
        Assert.Equal(WorkshopObservationRefusal.None, kept.Refusal);
        var readable = kept.Value!.Select(receipt => receipt.Record).OfType<WorkshopCaptureDiagnostic>()
            .Where(record => record.Scene is not null).Select(record => record.Scene!.Value).Distinct().ToArray();
        Assert.Equal(scenes[^1], readable[^1]);
        Assert.All(readable, scene => Assert.Equal(WorkshopObservationRefusal.None, port.Authored(port.Session, scene).Refusal));
        Assert.DoesNotContain(scenes[0], readable);
        Assert.Equal(WorkshopObservationRefusal.NotCommitted, port.Authored(port.Session, scenes[0]).Refusal);
    }
}
