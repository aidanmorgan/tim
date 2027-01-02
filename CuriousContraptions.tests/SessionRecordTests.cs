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
        var counts = read.Value[1..].Select(receipt => (long)((AnimationDeferralDiagnostic)receipt.Record).Count).ToArray();
        Assert.Equal(1, counts[0]);
        var newest = counts[1..];
        Assert.Equal(Enumerable.Range(0, newest.Length).Select(index => (long)repeats - newest.Length + 1 + index), newest);
        Assert.Equal((ulong)repeats + 1, read.Value[^1].Ordinal.Value);
        // The reader is told what it can no longer have, and one that follows along misses nothing.
        Assert.Equal((ulong)(repeats + 1 - kept), read.Dropped);
        var last = port.Diagnostics(port.Session, new(repeats));
        Assert.Equal((1, 0UL), (last.Value!.Length, last.Dropped));
    }

    [Fact]
    public async Task ManyCommandsKeepTheNewestReceipts()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var port = transport.Client.Observation;
        for (var command = 0; command < 300; command++) await transport.Client.Execute(WorkshopCommandKind.Save);
        var kept = port.Receipts(port.Session, default).Value!.Length;
        for (var command = 0; command < 100; command++) await transport.Client.Execute(WorkshopCommandKind.Save);

        var read = port.Receipts(port.Session, default);
        Assert.Equal(kept, read.Value!.Length);
        Assert.True(read.Value[^1].Ordinal.Value >= 400, "the newest command has its receipt");
        Assert.Equal(read.Dropped + (ulong)kept, read.Value[^1].Ordinal.Value);
        // The first receipt of the session stays too; the newest follow each other without a gap.
        Assert.All(read.Value.Skip(1).Zip(read.Value.Skip(2)), pair => Assert.Equal(pair.First.Ordinal.Value + 1, pair.Second.Ordinal.Value));
    }

    /// <summary>A picture that fails in every frame reports a fault sixty times a second. Defects excluded: within seconds those reports
    /// push out the earlier fault that caused them, or the first report of the burst itself.</summary>
    [Fact]
    public void AFaultInEveryFramePushesOutNeitherItsFirstReportNorAnotherSitesFault()
    {
        var journal = new WorkshopDiagnostics();
        journal.Fault(FaultSite.Installation, new InvalidOperationException("the cause"));
        for (var frame = 1; frame <= 2_000; frame++) journal.Fault(FaultSite.Presentation, new InvalidOperationException($"frame {frame} of the burst"));

        var kept = journal.Snapshot().Cast<WorkshopFaultDiagnostic>().ToArray();
        Assert.Contains("the cause", kept[0].Detail, StringComparison.Ordinal);
        Assert.Contains("frame 1 of the burst", kept[1].Detail, StringComparison.Ordinal);
        Assert.Contains("frame 2000 of the burst", kept[^1].Detail, StringComparison.Ordinal);
        Assert.True(kept.Length < 1_000, "the burst does not fill the memory");
    }

    /// <summary>The longest level's Run is recorded as whole as a short one's. Defect excluded: the store is sized for a 30 s Run, so the
    /// beginning of a 300 s Run, which names its machine, is gone before the Run can be read.</summary>
    [Fact]
    public void TheLongestRunIsRecordedWholeWhileOlderRunsGo()
    {
        var trace = new WorkshopTrace();
        var settings = WorkshopCadenceSettings.Default();
        for (ulong run = 1; run <= 5; run++) Record(run, settings);
        var longest = settings with { RunLength = RunLength.Maximum };
        Record(6, longest);

        var captures = trace.Diagnostics.Snapshot().Cast<WorkshopCaptureDiagnostic>().Where(record => record.Kind == WorkshopCaptureKind.Timing).ToArray();
        Assert.DoesNotContain(captures, record => record.Epoch.Value == 1);
        var whole = captures.Where(record => record.Epoch.Value == 6).ToArray();
        Assert.Equal((WorkshopCaptureStage.Begin, WorkshopCaptureStage.End), (whole[0].Stage, whole[^1].Stage));
        Assert.Equal(TraceTimingStatus.Complete, whole[0].Status);
        Assert.Equal(Enumerable.Range(1, (int)longest.RunTickLimit).Select(tick => tick / 1024d), whole.SelectMany(record => record.Milliseconds));

        void Record(ulong run, WorkshopCadenceSettings level)
        {
            var scene = CompiledSceneFixture.Compile(new WorkshopConstruction(new(run), level, new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1))));
            trace.Begin(new(101, 206), scene, new(run), new(run), new(level.Simulation, level.Physical, new(1)));
            for (ulong tick = 1; tick <= level.RunTickLimit; tick++) trace.RecordTickDuration(new(tick), tick / 1024d);
            trace.FinishCapture(TraceEnd.Complete);
            trace.Flush(WorkshopSimulationPhase.Completed);
        }
    }

    /// <summary>Each Run is recorded with the machine it ran. Defects excluded: every machine ever run stays in memory, or a machine is let
    /// go while its record can still be read, which ends the reader's session.</summary>
    [Fact]
    public async Task AMachineIsKeptAsLongAsTheRecordOfItsRun()
    {
        const int runs = 150;
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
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
