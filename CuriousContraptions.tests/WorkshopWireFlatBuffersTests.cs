using CuriousContraptions.Abstractions;
using System;
using CuriousContraptions.Gpu;
using Xunit;

namespace CuriousContraptions.Tests;

public sealed class WorkshopWireFlatBuffersTests
{
    private static readonly RuntimeSessionId Session = new(0x1122334455667788UL, 0x8877665544332211UL);

    [Fact]
    public void SharedTableVisitsBeyondOneMillionVerifyStructurallyButRemainSemanticallyInvalid()
    {
        var builder = new Google.FlatBuffers.FlatBufferBuilder(1);
        var parameter = CuriousContraptions.Wire.ParameterRecord.CreateParameterRecord(builder,
            builder.CreateString("unknown_parameter"), 1);
        var parameters = CuriousContraptions.Wire.InstanceRecord.CreateParametersVector(builder,
            Enumerable.Repeat(parameter, 1000).ToArray());
        var part = builder.CreateString(new PartId("ball").Value);
        CuriousContraptions.Wire.InstanceRecord.StartInstanceRecord(builder);
        CuriousContraptions.Wire.InstanceRecord.AddId(builder, 1);
        CuriousContraptions.Wire.InstanceRecord.AddPartId(builder, part);
        CuriousContraptions.Wire.InstanceRecord.AddParameters(builder, parameters);
        CuriousContraptions.Wire.InstanceRecord.AddCell(builder, CuriousContraptions.Wire.Vec3i.CreateVec3i(builder, 0, 0, 0));
        CuriousContraptions.Wire.InstanceRecord.AddLocal(builder, CuriousContraptions.Wire.Vec3f.CreateVec3f(builder, 0, 1, 0));
        CuriousContraptions.Wire.InstanceRecord.AddRotation(builder, CuriousContraptions.Wire.Quat4f.CreateQuat4f(builder, 0, 0, 0, 1));
        var instance = CuriousContraptions.Wire.InstanceRecord.EndInstanceRecord(builder);
        var instances = CuriousContraptions.Wire.ConstructionRecord.CreateInstancesVector(builder,
            Enumerable.Repeat(instance, 1001).ToArray());
        CuriousContraptions.Wire.ConstructionRecord.StartConstructionRecord(builder);
        CuriousContraptions.Wire.ConstructionRecord.AddAtmosphere(builder, (uint)AtmospherePreset.Standard);
        CuriousContraptions.Wire.ConstructionRecord.AddInstances(builder, instances);
        var settings = WorkshopCadenceSettings.Default();
        CuriousContraptions.Wire.ConstructionRecord.AddSettings(builder, CuriousContraptions.Wire.CadenceSettingsRecord.CreateCadenceSettingsRecord(
            builder, (uint)settings.Simulation, (uint)settings.Physical, (uint)settings.Animation,
            (uint)settings.Presentation, settings.PresentationRate.Numerator, settings.PresentationRate.Denominator));
        CuriousContraptions.Wire.ConstructionRecord.AddRunLength(builder, settings.RunLength.Seconds);
        var construction = CuriousContraptions.Wire.ConstructionRecord.EndConstructionRecord(builder);
        CuriousContraptions.Wire.SavedConstruction.StartSavedConstruction(builder);
        CuriousContraptions.Wire.SavedConstruction.AddConstruction(builder, construction);
        CuriousContraptions.Wire.SavedConstruction.AddNextBodyId(builder, 2);
        CuriousContraptions.Wire.SavedConstruction.FinishSizePrefixedSavedConstructionBuffer(builder,
            CuriousContraptions.Wire.SavedConstruction.EndSavedConstruction(builder));
        var bytes = builder.SizedByteArray();
        Assert.InRange(bytes.Length, 8000, 10000);
        var verified = WorkshopWireFlatBuffers.OpenFrame(bytes, CuriousContraptions.Wire.WireRootIdentifier.SavedConstruction,
            CuriousContraptions.Wire.SavedConstructionVerify.Verify);
        var saved = CuriousContraptions.Wire.SavedConstruction.GetRootAsSavedConstruction(verified);
        Assert.Equal(1001, saved.Construction!.Value.InstancesLength);
        Assert.Equal(1000, saved.Construction.Value.Instances(0)!.Value.ParametersLength);
        var refused = Assert.Throws<WireFaultException>(() => WorkshopAuthoringFlatBuffers.DecodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved.Construction.Value));
        Assert.Equal(WireFaultReason.OutOfRange, refused.Reason);
        Assert.Equal("Invalid declared parameters.", refused.Message);
    }

    [Fact]
    public void Command_SimpleRunAndReset_RoundTrips()
    {
        var run = new WorkshopCommand(new(1), WorkshopCommandKind.Run, new(10), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(2), Projection: new(3));
        var encoded = WorkshopWireFlatBuffers.EncodeCommand(run);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(encoded);
        Assert.Equal(run.Sequence, decoded.Sequence);
        Assert.Equal(run.Kind, decoded.Kind);
        Assert.Equal(run.Epoch, decoded.Epoch);
        Assert.Equal(run.Revision, decoded.Revision);
        Assert.Equal(run.RevisionKind, decoded.RevisionKind);
        Assert.Equal(run.Session, decoded.Session);
        Assert.Equal(run.Cadence, decoded.Cadence);
        Assert.Equal(run.Projection, decoded.Projection);
        Assert.Null(decoded.Scene);
        Assert.Null(decoded.Target);
        Assert.Null(decoded.RunControl);
    }

    [Fact]
    public void Command_InitializeWithSettings_RoundTrips()
    {
        var settings = WorkshopCadenceSettings.Default();
        var init = new WorkshopCommand(new(1), WorkshopCommandKind.Initialize, new(1), new(1), CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty)),
            Session: Session);
        var encoded = WorkshopWireFlatBuffers.EncodeCommand(init);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(encoded);
        Assert.Equal(init.Sequence, decoded.Sequence);
        Assert.Equal(init.Kind, decoded.Kind);
        Assert.Equal(settings, decoded.Scene!.Settings);
    }

    [Fact]
    public void Command_ConfigureCadence_RoundTrips()
    {
        var settings = new WorkshopCadenceSettings(
            SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz,
            AnimationCadence.Hz30, PresentationCadence.Hz60, new(60, 1), new(45f));
        var cmd = new WorkshopCommand(new(2), WorkshopCommandKind.ConfigureCadence, new(1), new(5), CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty)),
            Session: Session, Cadence: new(1), Projection: new(1));
        var encoded = WorkshopWireFlatBuffers.EncodeCommand(cmd);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(encoded);
        Assert.Equal(cmd.Sequence, decoded.Sequence);
        Assert.Equal(cmd.Kind, decoded.Kind);
        Assert.Equal(settings, decoded.Scene!.Settings);
    }

    [Fact]
    public void Command_ConfigureRunControl_RoundTrips()
    {
        var control = new WorkshopRunControl(new(42), new(5), RunControlValue.Of(ElectricalEnable.Enabled));
        var cmd = new WorkshopCommand(new(3), WorkshopCommandKind.ConfigureRunControl, new(1), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(1), Projection: new(1),
            RunControl: control);
        var encoded = WorkshopWireFlatBuffers.EncodeCommand(cmd);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(encoded);
        Assert.Equal(cmd.Sequence, decoded.Sequence);
        Assert.Equal(cmd.Kind, decoded.Kind);
        Assert.Equal(control, decoded.RunControl);
    }

    // The encoder refuses a ConfigureRunControl it could not represent canonically: no control, a zero owner or row id, a non-finite
    // value, or a control on another command kind.
    [Fact]
    public void Command_ConfigureRunControl_RefusesANonCanonicalControlAtTheEncoder()
    {
        var control = new WorkshopRunControl(new(42), new(5), RunControlValue.Of(ElectricalEnable.Enabled));
        var cmd = new WorkshopCommand(new(3), WorkshopCommandKind.ConfigureRunControl, new(1), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(1), Projection: new(1), RunControl: control);
        Assert.NotEmpty(WorkshopWireFlatBuffers.EncodeCommand(cmd));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cmd with { RunControl = null }));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cmd with { RunControl = control with { Owner = new(0) } }));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cmd with { RunControl = control with { Control = new(0) } }));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cmd with { RunControl = control with { Value = RunControlValue.Of(float.NaN) } }));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cmd with { Kind = WorkshopCommandKind.Pause }));
    }

    [Fact]
    public void Command_CancelWithTarget_RoundTrips()
    {
        var target = new WorkshopCommandIdentity(new(5), new(1), new(2), new(3), new(4));
        var cmd = new WorkshopCommand(new(6), WorkshopCommandKind.Cancel, new(1), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(1), Projection: new(1),
            Target: target);
        var encoded = WorkshopWireFlatBuffers.EncodeCommand(cmd);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(encoded);
        Assert.Equal(cmd.Sequence, decoded.Sequence);
        Assert.Equal(cmd.Kind, decoded.Kind);
        Assert.Equal(target, decoded.Target);
    }

    [Fact]
    public void Command_ConstructWithInstances_RoundTrips()
    {
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new([ball]));
        var cmd = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(1), default, CompiledSceneFixture.Compile(construction),
            Session: Session, Cadence: new(1), Projection: new(1));
        var encoded = WorkshopWireFlatBuffers.EncodeCommand(cmd);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(encoded);
        Assert.Equal(cmd.Sequence, decoded.Sequence);
        Assert.Equal(cmd.Kind, decoded.Kind);
        Assert.NotNull(decoded.Scene);
        Assert.Equal(construction.Revision, decoded.Scene!.Revision);
        Assert.Equal(construction.Instances.Count, decoded.Scene!.Owners.Length);
        Assert.Equal(ball.Id, decoded.Scene!.Owners[0]);
    }

    private static byte[] EncodeConstruction(WorkshopConstruction construction)
    {
        var builder = new Google.FlatBuffers.FlatBufferBuilder(1024);
        builder.Finish(WorkshopAuthoringFlatBuffers.EncodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, builder, construction).Value);
        return builder.SizedByteArray();
    }

    private static WorkshopConstruction DecodeConstruction(byte[] bytes) =>
        WorkshopAuthoringFlatBuffers.DecodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            CuriousContraptions.Wire.ConstructionRecord.GetRootAsConstructionRecord(new Google.FlatBuffers.ByteBuffer(bytes)));

    /// <summary>One instance of every encodable kind, each with non-default declared settings where it has any.</summary>
    public static TheoryData<IWorkshopInstance> EveryInstanceKind() => new()
    {
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), -1.25f, 3.5f, .5f, 0, 0, 0, 1) with { Locked = true },
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new(1), 2, 1, -.5f, 0, .7071068f, 0, .7071068f),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(1), -.7f, .55f, 0, 0, 0, 0, 1) with
            { Parameters = new([new(new("capture_margin"), .05f), new(new("capture_speed_limit"), 2.25f), new(new("capture_dwell"), .24f), new(new("capture_participation"), 1f), new(new("force_support_margin"), 0f), new(new("force_maximum_acceleration"), 0f)]) },
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ramp"), new(1), 1, 2, 0, 0, 0, .258819f, .9659258f, new([new(new("length"), 4f), new(new("width"), 1.5f)])),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(1), -1, 4, 0, 0, 0, 0, 1, WallFixture.Values(.4f, 6, 1.5f)),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(1), 0, 1, 0, 0, 0, 0, 1, new([new(new ParameterId("trigger_threshold"), 1.25f)])),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(1), 0, 1, 0, 0, 0, 0, 1, new InstanceParameterCollection([new(new ParameterId("delay_seconds"), 2.5f)])),
        PlacedParts.Springboard(new(1), 0, .2f, 0, 0, 0, 0, 1, compression: .2f),
        PlacedParts.Battery(new(1), 0, 1, 0, 60f, 30f, .5f, ElectricalEnable.Disabled),
        PlacedParts.Bumper(new(1), 0, 1, 0, strength: 6f),
        PlacedParts.Domino(new(1), .1f, .09f, 0, 0, 0, 0, 1),
        PlacedParts.Lamp(new(1), 3, 1, 0, 0, 0, 0, 1),
        PlacedParts.Latch(new(1), 0, 1, 0, 0, 0, 0, 1, locked: true),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),new(1), 0, 1, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new(1), 0, 1, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_90"), new(1), 0, 1, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("funnel"), new(1), 0, 1, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(1), 0, 1, 0, 0, 0, 0, 1),
        PlacedParts.Detector(new(1), 0, 1, 0, 0, 0, 0, 1),
        PlacedParts.Plate(new(1), 0, 1, 0, 2.25f),
        PlacedParts.Counter(new(1), 0, 1, 0, 0, 0, 0, 1, targetCount: 7),
        PlacedParts.Clock(new(1), 0, 1, 0, 0, 0, 0, 1, intervalSeconds: 3.5f),
    };

    // Every authored instance field survives decoding, including the construction settings and revision.
    [Theory]
    [MemberData(nameof(EveryInstanceKind))]
    public void Construction_EveryInstanceKind_RoundTripsEveryEncodedField(IWorkshopInstance instance)
    {
        var construction = new WorkshopConstruction(new(3), WorkshopCadenceSettings.Default(), new([instance]));
        var bytes = EncodeConstruction(construction);
        var decoded = DecodeConstruction(bytes);
        Assert.Equal(construction, decoded);
        var actual = Assert.Single(decoded.Instances);
        Assert.Equal(instance.GetType(), actual.GetType());
        Assert.Equal(instance.PartId, actual.PartId);
        // C-Memory: every instance now declares its colliders, so the decoded instance and its declared colliders both compare whole.
        Assert.Equal(instance, actual);
        Assert.Equal(instance.DeclaredColliders(RuntimeTestServices.Bundle), actual.DeclaredColliders(RuntimeTestServices.Bundle));
    }

    public static TheoryData<WorkshopGoalKind> EveryNamedGoalKind() => [.. Enum.GetValues<WorkshopGoalKind>()];

    // Story 9.4b: every declared goal kind keeps each goal field through the save codec.
    [Theory]
    [MemberData(nameof(EveryNamedGoalKind))]
    public void Construction_EveryGoalKind_RoundTripsEveryGoalField(WorkshopGoalKind kind)
    {
        var construction = kind switch
        {
            WorkshopGoalKind.Captured => PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new PuzzleId("spring_forward"), new(1), WorkshopCadenceSettings.Default(), new(1), new(1f)),
            WorkshopGoalKind.ActivatedAfter => PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("delayed_signal"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.5f)),
            WorkshopGoalKind.IntegrityBroken => PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("burst_of_motion"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.5f)),
            WorkshopGoalKind.None => new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
                new([WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 3, 0, 0, 0, 0, 1)])),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        Assert.Equal(kind, construction.Puzzle.Goal.Kind);
        var bytes = EncodeConstruction(construction);
        var decoded = DecodeConstruction(bytes);
        Assert.Equal(construction.Puzzle.Goal, decoded.Puzzle.Goal);
        Assert.Equal(construction.Puzzle.Id, decoded.Puzzle.Id);
        Assert.Equal(construction, decoded);
    }

    // The clock's interval and the counter's target are declared parameters of their generic instances (C-Clock, C-Memory). The
    // record-path layouts (the plate's and clock's slot-7 threshold, the counter's target_count) no longer exist in the current table;
    // their stored saves are refused at the verified boundaries (DeclaredOscillatorTests, DeclaredContactLoadTests, DeclaredMemoryTests).
    public enum DeclaredSetting { ClockIntervalSeconds, CounterTarget }

    private static (PartId Part, string Key) Owner(DeclaredSetting setting) => setting switch
    {
        DeclaredSetting.ClockIntervalSeconds => (new PartId("clock"), "interval_seconds"),
        DeclaredSetting.CounterTarget => (new PartId("counter"), "target_count"),
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "Unknown declared setting."),
    };

    // Story 9.4b: a missing, zero, non-integral or out-of-range declared setting is rejected, never replaced by a default
    // (AGENTS.md: no fallback). Admitted values decode (positive controls): a clock interval of 1 s and counter targets 1 and 9; a zero
    // interval and counter targets 0, 10, 2.5, -1, NaN and +Infinity are refused as invalid declared parameters (C-Memory D3).
    [Theory]
    [InlineData(DeclaredSetting.ClockIntervalSeconds, 1f, null)]
    [InlineData(DeclaredSetting.ClockIntervalSeconds, 0f, "Invalid declared parameters.")]
    [InlineData(DeclaredSetting.CounterTarget, 1f, null)]
    [InlineData(DeclaredSetting.CounterTarget, 9f, null)]
    [InlineData(DeclaredSetting.CounterTarget, 0f, "Invalid declared parameters.")]
    [InlineData(DeclaredSetting.CounterTarget, 10f, "Invalid declared parameters.")]
    [InlineData(DeclaredSetting.CounterTarget, 2.5f, "Invalid declared parameters.")]
    [InlineData(DeclaredSetting.CounterTarget, -1f, "Invalid declared parameters.")]
    [InlineData(DeclaredSetting.CounterTarget, float.NaN, "Invalid declared parameters.")]
    [InlineData(DeclaredSetting.CounterTarget, float.PositiveInfinity, "Invalid declared parameters.")]
    public void Construction_DeclaredSetting_DecodesOnlyAdmittedValuesAndNamesTheRejectedField(DeclaredSetting setting, float value, string? rejection)
    {
        var builder = new Google.FlatBuffers.FlatBufferBuilder(512);
        var part = builder.CreateString(Owner(setting).Part.Value); // the record's part identity is a string at the wire boundary
        var parameters = CuriousContraptions.Wire.InstanceRecord.CreateParametersVector(builder,
            [CuriousContraptions.Wire.ParameterRecord.CreateParameterRecord(builder, builder.CreateString(Owner(setting).Key), value)]);
        CuriousContraptions.Wire.InstanceRecord.StartInstanceRecord(builder);
        CuriousContraptions.Wire.InstanceRecord.AddParameters(builder, parameters);
        CuriousContraptions.Wire.InstanceRecord.AddId(builder, 1);
        CuriousContraptions.Wire.InstanceRecord.AddPartId(builder, part);
        CuriousContraptions.Wire.InstanceRecord.AddCell(builder, CuriousContraptions.Wire.Vec3i.CreateVec3i(builder, 0, 16, 0));
        CuriousContraptions.Wire.InstanceRecord.AddLocal(builder, CuriousContraptions.Wire.Vec3f.CreateVec3f(builder, 0, 0, 0));
        CuriousContraptions.Wire.InstanceRecord.AddRotation(builder, CuriousContraptions.Wire.Quat4f.CreateQuat4f(builder, 0, 0, 0, 1));
        var instance = CuriousContraptions.Wire.InstanceRecord.EndInstanceRecord(builder);
        var instances = CuriousContraptions.Wire.ConstructionRecord.CreateInstancesVector(builder, [instance]);
        var settings = WorkshopCadenceSettings.Default();
        CuriousContraptions.Wire.ConstructionRecord.StartConstructionRecord(builder);
        CuriousContraptions.Wire.ConstructionRecord.AddAtmosphere(builder, (uint)AtmospherePreset.Standard);
        CuriousContraptions.Wire.ConstructionRecord.AddRevision(builder, 1);
        CuriousContraptions.Wire.ConstructionRecord.AddSettings(builder, CuriousContraptions.Wire.CadenceSettingsRecord.CreateCadenceSettingsRecord(
            builder, (uint)settings.Simulation, (uint)settings.Physical,
            (uint)settings.Animation, (uint)settings.Presentation, settings.PresentationRate.Numerator, settings.PresentationRate.Denominator));
        CuriousContraptions.Wire.ConstructionRecord.AddRunLength(builder, settings.RunLength.Seconds);
        CuriousContraptions.Wire.ConstructionRecord.AddInstances(builder, instances);
        builder.Finish(CuriousContraptions.Wire.ConstructionRecord.EndConstructionRecord(builder).Value);
        var bytes = builder.SizedByteArray();
        if (rejection is null)
        {
            var decoded = Assert.IsType<WorkshopGenericInstance>(Assert.Single(DecodeConstruction(bytes).Instances));
            Assert.Equal((Owner(setting).Part, value), (decoded.PartId, decoded.Parameters[new ParameterId(Owner(setting).Key)]));
            return;
        }
        var fault = Assert.Throws<WireFaultException>(() => DecodeConstruction(bytes));
        Assert.Equal((WireFaultReason.OutOfRange, rejection), (fault.Reason, fault.Message));
    }

    // A Captured goal saves authored Body and Target identities, including after a replacement Receiver.
    [Fact]
    public void Construction_CapturedGoal_EncodesDeclaredBodyTargetAndSensor()
    {
        var lesson = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new PuzzleId("ready_to_rebound"), new(1), WorkshopCadenceSettings.Default(), new(1), new(1f));
        var replacement = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(4), 2, .55f, 0, 0, 0, 0, 1);
        var construction = PuzzleCatalogue.WithInstance(RuntimeTestServices.Bundle, lesson, replacement);
        var goal = construction.Puzzle.Goal;
        Assert.Equal(new GpuBodyId(1), goal.Body);
        Assert.Equal(new GpuBodyId(4), goal.Target);
        var builder = new Google.FlatBuffers.FlatBufferBuilder(1024);
        builder.Finish(WorkshopAuthoringFlatBuffers.EncodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, builder, construction).Value);
        var record = CuriousContraptions.Wire.ConstructionRecord.GetRootAsConstructionRecord(
            new Google.FlatBuffers.ByteBuffer(builder.SizedByteArray()));
        var puzzle = record.Puzzle!.Value;
        Assert.Equal((uint)WorkshopGoalKind.Captured, puzzle.GoalKind);
        Assert.Equal(1UL, puzzle.GoalBody);
        Assert.Equal(4UL, puzzle.GoalTarget);
        Assert.Equal(goal, WorkshopAuthoringFlatBuffers.DecodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, record).Puzzle.Goal);
    }

    [Fact]
    public void Command_InvalidInputs_Throw()
    {
        var valid = new WorkshopCommand(new(1), WorkshopCommandKind.Run, new(1), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(1), Projection: new(1));
        // Sequence 0
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(valid with { Sequence = default }));
        // Initialize with cadence != 0
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(
            new WorkshopCommand(new(1), WorkshopCommandKind.Initialize, new(1), new(1), CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty)),
                Session: Session, Cadence: new(1))));
        // Decode corrupt bytes
        Assert.Equal(WireFaultReason.TrailingBytes, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeCommand(new byte[16])).Reason);
    }

    // Blind hunter 4 (Story 9.4b final round): the retired DeviceLost rejection (6) is undefined on the FlatBuffers
    // response too, so a response carrying it rejects; its neighbours remain admitted. The retired ReliableStalled rejection (13,
    // ENGINE-ONE-WAY-INSTALL D3) is refused the same way.
    [Theory]
    [InlineData((byte)6, (byte)5, true)]
    [InlineData((byte)6, (byte)6, false)]
    [InlineData((byte)6, (byte)7, true)]
    [InlineData((byte)13, (byte)12, true)]
    [InlineData((byte)13, (byte)13, false)]
    [InlineData((byte)13, (byte)14, true)]
    public void Response_RetiredRejectionsAreUndefined(byte retired, byte reason, bool admitted)
    {
        // The encoder refuses an undefined reason, so the wire byte is found by encoding the retired value's defined neighbours.
        byte[] Encoded(WorkshopRejection rejection) => WorkshopWireFlatBuffers.EncodeResponse(new WorkshopResponse(new(10),
            WorkshopResponseKind.Acknowledgement, new(WorkshopCommandOutcome.Rejected, rejection), WorkshopSimulationPhase.Building,
            default, Session: Session));
        var below = Encoded((WorkshopRejection)(retired - 1));
        var above = Encoded((WorkshopRejection)(retired + 1));
        var at = Assert.Single(Enumerable.Range(0, below.Length), index => below[index] != above[index]);
        Assert.Throws<ArgumentException>(() => Encoded((WorkshopRejection)retired));
        below[at] = reason;
        if (admitted) Assert.Equal((WorkshopRejection)reason, WorkshopWireFlatBuffers.DecodeResponse(below).Result.Reason);
        else Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(below)).Reason);
    }

    [Fact]
    public void Response_Acknowledgement_RoundTrips()
    {
        var ack = new WorkshopResponse(new(10), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Building,
            default,
            Session: Session);
        var encoded = WorkshopWireFlatBuffers.EncodeResponse(ack);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(encoded);
        Assert.Equal(ack.Sequence, decoded.Sequence);
        Assert.Equal(ack.Kind, decoded.Kind);
        Assert.Equal(ack.Result, decoded.Result);
        Assert.Equal(ack.Phase, decoded.Phase);
        Assert.Equal(ack.Session, decoded.Session);
    }

    [Fact]
    public void Response_PhysicalRead_RoundTrips()
    {
        var master = new ClockGeneration(1);
        var stamp = new WorkshopClockStamp(WorkshopClockDomain.SimulationMonotonic, master, new(1_000_000), new(100));
        var canonical = new CanonicalBody(new(1), 1, 1, default, default, default);
        // An asleep body (D13): a dropped or zeroed sleep field would decode awake or be refused, never as asleep.
        var body = new PhysicsBodyRead(canonical, CanonicalRotation.Identity, default, default, BodySleepPhase.Asleep);
        var bodies = new PhysicsBodyReadSet(new[] { body });

        var capture = CaptureLatch.Clear(new(9), new(1));
        var captures = new PhysicsCaptureRead(new[] { capture });

        // The read carries the owners' stores only (Story 9A.23 D9: the occurrence rows are device-private).
        var work = new ContactWorkRead(new(40), new(1), 1, new(41));
        var contactWorks = new PhysicsContactWorkRead(new[] { work });

        // A 3600 J source holding 100 J: charged (Multi-Domain §1, empty source: at least 2⁻¹⁸ of its capacity), so it reads
        // available only while its decoded read keeps its capacity (a dropped capacity reads 0 J, an inert source never available).
        var elec = new ElectricalSourceRead(new(50), new(1), new(100f, 0f), new Joules(5f), ElectricalEnable.Enabled, 1, new(3600f), ElectricalSourcePayment.Store);
        var electrical = new PhysicsElectricalRead(new[] { elec });
        var cause = new ActivationCause(new(2), new(1), new(3), new(1, .1234567f), new(1.234567f), ActivationCauseKind.Physical);
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(2), cause.Time, cause);
        var activation = ActivationLatch.From(new(new(2), new(2), ActivationNodeKind.ContactSource, new(2)), occurrence);
        var timer = ActivationTimerState.Ready(new(4)).Trigger(new(new(4), 12), occurrence, 4);

        var read = new WorkshopRead(new(1), new(1), new(1), bodies, new(1), stamp, captures,
            PhysicsMotionRead.Decode(WireFaultTests.MotionBytes(canonical), bodies, new(1)),
            ContactWorks: contactWorks, Electrical: electrical,
            EnergyStores: new([new(new(41), new(1), new(16f, 0f), new(4f), new(12f), new(4f), new(12f), 2)]),
            Activations: new([activation]), Timers: new([timer]));

        var response = new WorkshopResponse(default, WorkshopResponseKind.Read,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Running,
            read,
            Session: Session,
            Publication: new(1),
            Cadence: new(1),
            MasterGeneration: master,
            Projection: new(1),
            SourcePulse: new(1));

        var encoded = WorkshopWireFlatBuffers.EncodeResponse(response);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(encoded);

        Assert.Equal(response.Sequence, decoded.Sequence);
        Assert.Equal(response.Kind, decoded.Kind);
        Assert.Equal(response.Result, decoded.Result);
        Assert.Equal(response.Phase, decoded.Phase);
        Assert.Equal(response.Session, decoded.Session);
        Assert.Equal(response.Publication, decoded.Publication);
        Assert.Equal(response.Cadence, decoded.Cadence);
        Assert.Equal(response.MasterGeneration, decoded.MasterGeneration);
        Assert.Equal(response.Projection, decoded.Projection);

        var decodedRead = decoded.Read;
        Assert.Equal(activation, decodedRead.Activations[0]);
        Assert.Equal(timer, decodedRead.Timers[0]);
        Assert.Equal(1.234567f, decodedRead.Activations[0].ApproachSpeed.Value);
        Assert.Equal(1.234567f, decodedRead.Timers[0].Input.Cause.ApproachSpeed.Value);
        Assert.Equal(read.Epoch, decodedRead.Epoch);
        Assert.Equal(read.Tick, decodedRead.Tick);
        Assert.Equal(read.Revision, decodedRead.Revision);
        Assert.Equal(read.Capture, decodedRead.Capture);

        Assert.Equal(1, decodedRead.Bodies.Count);
        Assert.Equal(body.Body.Id, decodedRead.Bodies[0].Body.Id);
        Assert.Equal(BodySleepPhase.Asleep, decodedRead.Bodies[0].Sleep);

        Assert.Equal(1, decodedRead.Captures.Count);
        Assert.Equal(capture.Sensor, decodedRead.Captures[0].Sensor);

        Assert.Equal(1, decodedRead.ContactWorks.Count);
        Assert.Equal(work, decodedRead.ContactWorks[0]);
        Assert.Equal(contactWorks.Count, decodedRead.ContactWorks.Count);
        for (var i = 0; i < contactWorks.Count; i++) Assert.Equal(contactWorks[i], decodedRead.ContactWorks[i]);

        Assert.Equal(1, decodedRead.Electrical.Count);
        Assert.Equal(elec.Remaining, decodedRead.Electrical[0].Remaining);
        Assert.Equal(elec.Debit, decodedRead.Electrical[0].Debit);
        Assert.Equal(elec.Capacity, decodedRead.Electrical[0].Capacity);
        Assert.True(decodedRead.Electrical[0].Available, "the decoded 3600 J source holding 100 J reads unavailable");
    }
}
