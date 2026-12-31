using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Story 9A.44 (D4): a puzzle record carries exactly nine f32 assistance knots. Every half-precision-era lesson save is refused
/// with its typed reason at both decode boundaries, and a nine-knot save round-trips bit for bit.</summary>
public sealed class F32SaveBoundaryTests
{
    private static WorkshopConstruction DecodeAuthoring(byte[] bytes)
    {
        RuntimeTestServices.Core.Codecs.Commands.ValidateSaveFrame(bytes);
        var saved = CuriousContraptions.Wire.SavedConstruction.GetRootAsSavedConstruction(
            Google.FlatBuffers.ByteBufferUtil.RemoveSizePrefix(new Google.FlatBuffers.ByteBuffer(bytes)));
        return WorkshopAuthoringFlatBuffers.DecodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved.Construction!.Value);
    }

    private static string Fixture(string name) => Path.Combine(twodog.Engine.ResolveProjectDir(), "CuriousContraptions.tests/Fixtures", name);

    private static WorkshopConstruction Lesson(string id, float precision) =>
        PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new PuzzleId(id), new(2), WorkshopCadenceSettings.Default(), new(1), new(precision));

    private static AssistanceKnot[] Knots(WorkshopPuzzle puzzle) =>
    [
        puzzle.PrimaryAssistance.Forgiving, puzzle.PrimaryAssistance.Balanced, puzzle.PrimaryAssistance.Precise,
        puzzle.TargetAssistance.Forgiving, puzzle.TargetAssistance.Balanced, puzzle.TargetAssistance.Precise,
        puzzle.PlacementAssistance.Forgiving, puzzle.PlacementAssistance.Balanced, puzzle.PlacementAssistance.Precise,
    ];

    private static float[] Lanes(AssistanceKnot k) =>
    [
        k.Precision, k.PositionWindow.Value, k.RotationWindowDegrees, k.MaximumPositionCorrection.Value, k.MaximumRotationCorrectionDegrees,
        k.Blend.Value, k.CaptureMargin.Value, k.CaptureSpeed.Value, k.CaptureDwell.Value, k.GuideAcceleration.Value, k.TriggerThreshold
    ];

    /// <summary>A buffer with the encoded assistance vector's element count rewritten. The count is the u32 directly before the first
    /// knot's 44 bytes (its eleven little-endian f32 lanes).</summary>
    private static byte[] WithKnotCount(byte[] encoded, WorkshopPuzzle puzzle, uint count)
    {
        var first = Lanes(Knots(puzzle)[0]).SelectMany(value => BitConverter.GetBytes(value)).ToArray();
        var at = encoded.AsSpan().IndexOf(first);
        Assert.True(at >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(encoded.AsSpan(at - 4)) == WorkshopAuthoringFlatBuffers.AssistanceKnotCount,
            "the encoded puzzle's nine-knot assistance vector");
        var changed = (byte[])encoded.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(at - 4), count);
        return changed;
    }

    private static readonly string VerifierExplanation = "This save cannot be loaded: The FlatBuffers verifier refused a " +
        WorkshopWireFlatBuffers.FileIdentifier(CuriousContraptions.Wire.WireRootIdentifier.SavedConstruction) + " buffer.";

    [Fact]
    public void AHalfPrecisionEraLessonSaveIsAVerifierRefusalAtBothBoundaries()
    {
        // A pre-9A.44 lesson save (captured at f1ad3bd1) is not a save of this schema: its puzzle's assistance vector holds 198
        // elements, which as 44-byte knot records overrun the buffer, so the verifier refuses it before any field rule.
        var legacy = File.ReadAllBytes(Fixture("save-f1ad3bd1-authored-puzzle.bin"));
        var refusal = SaveFixture.Refused(WorkshopSaveRejection.VerifierRejected, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, legacy));
        Assert.Equal(VerifierExplanation, refusal.Message);
        // Independent current-authoring malformed-vector control: 198 declared 44-byte knots
        // exceed this small lesson packet. Never read an unsupported save through the current schema.
        const uint count = 198;
        var construction = Lesson("first_principles", .45f);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3)));
        Assert.Equal(WireFaultReason.VerifierRejected, Assert.Throws<WireFaultException>(() =>
            DecodeAuthoring(WithKnotCount(encoded, construction.Puzzle, count))).Reason);
    }

    [Fact]
    public async Task ARefusedLegacyLoadLeavesTheLiveSimulationUnchangedAndShowsItsExplanation()
    {
        // The Workshop's Load decodes the stored text before it submits anything (ui/Workshop.cs LoadSaveAsync), so a refused legacy
        // save never reaches the live simulation: the refusal is the status the player reads, the simulation's committed read is the
        // same after the attempt, and it goes on advancing its own bench.
        await using var device = new WorkshopGpuDevice(new CuriousContraptions.Simulation.BrowserGpuTransport(new CuriousContraptions.Abstractions.EventRingPublication()), new(101, 206));
        await using var simulation = new WorkshopSimulation(device, CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty)),
            new(1), new WorkshopPhysicsEngineTests.NoInstallation(), GpuDeviceOwnership.Borrowed);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Initialize()).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Construct(CompiledSceneFixture.Compile(Lesson("first_principles", .45f)))).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        for (var tick = 0; tick < 3; tick++) Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
        var before = simulation.Committed;
        var stored = Convert.ToBase64String(await File.ReadAllBytesAsync(Fixture("save-f1ad3bd1-authored-puzzle.bin"),
            TestContext.Current.CancellationToken));
        var refusal = SaveFixture.Refused(WorkshopSaveRejection.VerifierRejected, () => WorkshopSaveCodec.DecodeStored(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, stored));
        Assert.True(WorkshopUiFailure.IsRejection(refusal));
        Assert.Equal("Your last machine here cannot be opened in this version of the game.", WorkshopUiFailure.Report(refusal, simulation.Diagnostics));
        NoFixedCapacityTests.AssertSameState(before, simulation.Committed, "the live simulation after a refused load");
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
        Assert.Equal(before.Tick.Value + 1, simulation.Committed.Tick.Value);
    }

    [Fact]
    public void EightKnotsAreAMissingFieldAtTheSaveBoundary()
    {
        var construction = Lesson("first_principles", .45f);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3)));
        var refusal = SaveFixture.Refused(WorkshopSaveRejection.MissingField,
            () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WithKnotCount(encoded, construction.Puzzle, 8)));
        // A current save with the wrong count is told its count.
        Assert.Equal("This save cannot be loaded: The saved puzzle holds 8 assistance knots; a puzzle holds exactly nine.", refusal.Message);
    }

    // The authored knot rule (finite, non-negative, knots at precisions 0, 0.45 and 1) is applied before any domain construction:
    // a finite forged knot that breaks it is the typed OutOfRange refusal. Control: the authored knots load.
    public enum ForgedKnot { NegativeSpeed, BalancedAtHalf, ForgivingAboveZero }

    [Theory]
    [InlineData(ForgedKnot.NegativeSpeed)]
    [InlineData(ForgedKnot.BalancedAtHalf)]
    [InlineData(ForgedKnot.ForgivingAboveZero)]
    public void AFiniteKnotOutsideTheAuthoredRuleIsOutOfRangeAtTheSaveBoundary(ForgedKnot forged)
    {
        var construction = Lesson("first_principles", .45f);
        var profile = construction.Puzzle.TargetAssistance;
        Assert.Equal(new WorkshopSavedConstruction(construction, new(3)),
            WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, SaveFixture.Forged(construction, 3)));
        var changed = forged switch
        {
            ForgedKnot.NegativeSpeed => profile with { Balanced = profile.Balanced with { CaptureSpeed = new(-.5f) } },
            ForgedKnot.BalancedAtHalf => profile with { Balanced = profile.Balanced with { Precision = .5f } },
            _ => profile with { Forgiving = profile.Forgiving with { Precision = .1f } },
        };
        var save = SaveFixture.Forged(construction with { Puzzle = construction.Puzzle with { TargetAssistance = changed } }, 3);
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, save));
    }

    /// <summary>A save that really carries ten knot records is refused with its count at the save boundary and is a typed missing
    /// field at the authoring boundary; the same lesson with nine records loads at both.</summary>
    [Fact]
    public void ASaveCarryingTenKnotsIsRefusedWithItsCountAtBothBoundaries()
    {
        var construction = Lesson("first_principles", .45f);
        var ten = SaveFixture.Forged(construction, 3, assistanceKnots: 10);
        var refusal = SaveFixture.Refused(WorkshopSaveRejection.MissingField,
            () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, ten));
        Assert.Equal("This save cannot be loaded: The saved puzzle holds 10 assistance knots; a puzzle holds exactly nine.", refusal.Message);
        Assert.Equal(WireFaultReason.MissingField, Assert.Throws<WireFaultException>(() => DecodeAuthoring(ten)).Reason);
        var nine = SaveFixture.Forged(construction, 3);
        Assert.Equal(construction, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, nine).Construction);
        Assert.Equal(construction, DecodeAuthoring(nine));
    }

    [Theory]
    [InlineData(8u)]
    [InlineData(1_000_000u)]
    public void AKnotCountOtherThanNineIsATypedWireFaultAtTheAuthoringBoundary(uint count)
    {
        var construction = Lesson("first_principles", .45f);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3)));
        Assert.Equal(construction, DecodeAuthoring(encoded)); // control: nine knots decode
        var fault = Assert.Throws<WireFaultException>(() => DecodeAuthoring(WithKnotCount(encoded, construction.Puzzle, count)));
        // A million 44-byte records exceed any save, wherever the vector lies, so the verifier refuses them; a shorter vector than
        // nine lies within the frame and reaches the authored count rule.
        Assert.Equal(count > 9 ? WireFaultReason.VerifierRejected : WireFaultReason.MissingField, fault.Reason);
    }

    [Fact]
    public void ANineKnotF32SaveRoundTripsEveryLaneValue()
    {
        var construction = Lesson("first_principles", .45f);
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3))));
        var (expected, actual) = (Knots(construction.Puzzle), Knots(decoded.Construction.Puzzle));
        for (var knot = 0; knot < expected.Length; knot++)
            Assert.Equal(Lanes(expected[knot]), Lanes(actual[knot]));
        Assert.Equal(.45f, decoded.Construction.Puzzle.Precision.Value);
    }

    [Fact]
    public void PrecisionOneIsAdmittedAndTheNextF32AboveIsOutOfRange()
    {
        var construction = Lesson("first_principles", 1f);
        var saved = new WorkshopSavedConstruction(construction, new(3));
        Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
        var above = construction with { Puzzle = construction.Puzzle with { Precision = new(MathF.BitIncrement(1f)) } };
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, SaveFixture.Forged(above, 3)));
    }

    [Fact]
    public void SavePrevalidationAdmitsAOneHundredTwentySecondGoalAndRefusesTheNextF32Above()
    {
        // The save's own range rule, run on the opened record: exactly 120 s passes it, and the next f32 above is its OutOfRange
        // refusal (no domain guard is reached).
        var lesson = Lesson("delayed_signal", .45f);
        var construction = lesson with { Settings = lesson.Settings with { RunLength = new(300f) } }; // the longest Run: only the goal's own range decides
        var goal = construction.Puzzle.Goal;
        Assert.Equal(WorkshopGoalKind.ActivatedAfter, goal.Kind);
        CuriousContraptions.Wire.SavedConstruction Opened(float seconds) => WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, SaveFixture.Forged(
            construction with { Puzzle = construction.Puzzle with { Goal = goal with { MinimumDuration = new(seconds) } } },
            construction.Instances.Max(instance => instance.Id.Value) + 1));
        WorkshopSavePrevalidation.Check(RuntimeTestServices.Core.Supply, Opened(120f), SaveFixture.Elements);
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSavePrevalidation.Check(RuntimeTestServices.Core.Supply, Opened(MathF.BitIncrement(120f)), SaveFixture.Elements));
    }

    /// <summary>The encoded buffer with one lane of one profile's Balanced knot (the knot records are contiguous, 44 bytes each in
    /// primary, target, placement order) replaced by <paramref name="value"/>.</summary>
    private static byte[] WithKnotLane(byte[] encoded, WorkshopPuzzle puzzle, int profile, int lane, float value)
    {
        var at = encoded.AsSpan().IndexOf(Lanes(Knots(puzzle)[0]).SelectMany(v => BitConverter.GetBytes(v)).ToArray());
        Assert.True(at >= 4, "the encoded puzzle's assistance vector");
        var changed = (byte[])encoded.Clone();
        BinaryPrimitives.WriteSingleLittleEndian(changed.AsSpan(at + (profile * WorkshopAuthoringFlatBuffers.KnotsPerProfile + 1) * 44 + lane * 4), value);
        return changed;
    }

    /// <summary>Every lane (11) of every profile (3), each with NaN, +∞, −∞ and a finite negative value.</summary>
    public static TheoryData<int, int, float> PoisonedKnotLanes()
    {
        var data = new TheoryData<int, int, float>();
        foreach (var profile in new[] { 0, 1, 2 })
            for (var lane = 0; lane < 11; lane++)
                foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -.5f })
                    data.Add(profile, lane, value);
        return data;
    }

    // Save boundary: a non-finite lane is NonFinite and a finite negative one OutOfRange, both refused before any domain construction.
    [Theory]
    [MemberData(nameof(PoisonedKnotLanes))]
    public void APoisonedKnotLaneIsTheTypedRefusalAtTheSaveBoundary(int profile, int lane, float value)
    {
        var construction = Lesson("first_principles", .45f);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3)));
        Assert.Equal(new WorkshopSavedConstruction(construction, new(3)), WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, encoded)); // control
        SaveFixture.Refused(float.IsFinite(value) ? WorkshopSaveRejection.OutOfRange : WorkshopSaveRejection.NonFinite,
            () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WithKnotLane(encoded, construction.Puzzle, profile, lane, value)));
    }

    // Authoring boundary: the same lanes break the authored knot rule, refused as the typed OutOfRange wire fault.
    [Theory]
    [MemberData(nameof(PoisonedKnotLanes))]
    public void APoisonedKnotLaneIsTheTypedWireFaultAtTheAuthoringBoundary(int profile, int lane, float value)
    {
        var construction = Lesson("first_principles", .45f);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3)));
        Assert.Equal(construction, DecodeAuthoring(encoded)); // control
        var fault = Assert.Throws<WireFaultException>(() =>
            DecodeAuthoring(WithKnotLane(encoded, construction.Puzzle, profile, lane, value)));
        Assert.Equal(WireFaultReason.OutOfRange, fault.Reason);
    }

    // Authoring boundary, authored shape: a finite knot off its precision (Balanced at 0.5) is the same typed fault.
    [Fact]
    public void AKnotOffItsAuthoredPrecisionIsTheTypedWireFaultAtTheAuthoringBoundary()
    {
        var construction = Lesson("first_principles", .45f);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3)));
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() =>
            DecodeAuthoring(WithKnotLane(encoded, construction.Puzzle, 1, 0, .5f))).Reason);
    }

    // A current save whose assistance vector is empty (no deprecated slot) is told its count, not that it predates f32 assistance.
    [Fact]
    public void AnEmptyKnotVectorWithoutTheDeprecatedSlotIsToldItsCount()
    {
        var construction = Lesson("first_principles", .45f);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(3)));
        var refusal = SaveFixture.Refused(WorkshopSaveRejection.MissingField,
            () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WithKnotCount(encoded, construction.Puzzle, 0)));
        Assert.Equal("This save cannot be loaded: The saved puzzle holds 0 assistance knots; a puzzle holds exactly nine.", refusal.Message);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void ANonFinitePrecisionIsRefusedAtTheSaveBoundary(float value)
    {
        var construction = Lesson("first_principles", .45f);
        var forged = construction with { Puzzle = construction.Puzzle with { Precision = new(value) } };
        SaveFixture.Refused(WorkshopSaveRejection.NonFinite, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, SaveFixture.Forged(forged, 3)));
    }
}
