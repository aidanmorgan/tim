using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using Electrical = CuriousContraptions.Abstractions.Electrical;
using Presentation = CuriousContraptions.Presentation;
using Signal = CuriousContraptions.Abstractions.Signal;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

/// <summary>S14 and ENGINE-CAPABILITY-INSTANCES D2 (row Q1): until ENGINE-WIRE-ABI moves ownership, every C# owner of a closed set
/// that crosses a worker or thread boundary agrees with its generated wire enum, member for member and in its underlying type
/// (excluded defects: a member added, renamed or renumbered on one side only, so the two threads read one value as different members;
/// a declaration whose width or signedness differs from its owner's, so a value one side writes does not fit or reads with another
/// sign on the other). Completeness (B2): every production enum has exactly one wire role (WireEnumMirrorTests.Roles.cs), and each
/// set an encoded record carries across a boundary has a pair here, so a set cannot cross as a raw integer with no schema enum (the
/// gap of 41 sets that G1 left, run log E18).</summary>
public sealed partial class WireEnumMirrorTests
{
    // Each C# owner and the generated wire enum it must equal.
    private static readonly (Type Domain, Type Wire)[] Pairs =
    [
        (typeof(WorkshopCommandKind), typeof(Wire.CommandKind)),
        (typeof(WorkshopResponseKind), typeof(Wire.ResponseKind)),
        (typeof(WorkshopSimulationPhase), typeof(Wire.SimulationPhase)),
        (typeof(WorkshopCommandOutcome), typeof(Wire.CommandOutcome)),
        (typeof(ElectricalEnable), typeof(Wire.ElectricalEnable)),
        (typeof(RunControlLane), typeof(Wire.RunControlLane)),
        (typeof(RunControlValueKind), typeof(Wire.RunControlValueKind)),
        (typeof(BodySleepPhase), typeof(Wire.BodySleepPhase)),
        (typeof(DriveArrival), typeof(Wire.DriveArrival)),
        (typeof(PrismaticDrivePhase), typeof(Wire.PrismaticDrivePhase)),
        (typeof(ActivationNodeKind), typeof(Wire.ActivationNodeKind)),
        (typeof(ActivationOccurrenceKind), typeof(Wire.ActivationOccurrenceKind)),
        (typeof(ActivationPhase), typeof(Wire.ActivationPhase)),
        (typeof(ActivationTimerPhase), typeof(Wire.ActivationTimerPhase)),
        (typeof(AnimationCadence), typeof(Wire.AnimationCadence)),
        (typeof(AnimationDeferralCause), typeof(Wire.AnimationDeferralCause)),
        (typeof(AnimationOutputKind), typeof(Wire.AnimationOutputKind)),
        (typeof(Presentation.AnimationProperty), typeof(Wire.AnimationProperty)),
        (typeof(CaptureLatchPhase), typeof(Wire.CaptureLatchPhase)),
        (typeof(ClockDerivationOutcome), typeof(Wire.ClockDerivationOutcome)),
        (typeof(ClockDerivationReport), typeof(Wire.ClockDerivationReport)),
        (typeof(ClockMappingState), typeof(Wire.ClockMappingState)),
        (typeof(ClockRecalibrationCause), typeof(Wire.ClockRecalibrationCause)),
        (typeof(ContactLoadPhase), typeof(Wire.ContactLoadPhase)),
        (typeof(ElectricalSourcePayment), typeof(Wire.ElectricalSourcePayment)),
        (typeof(EventPublicationPreparation), typeof(Wire.EventPublicationPreparation)),
        (typeof(ExpectedRevisionKind), typeof(Wire.ExpectedRevisionKind)),
        (typeof(FaultSite), typeof(Wire.FaultSite)),
        (typeof(Electrical.LogicGateOperation), typeof(Wire.LogicGateOperation)),
        (typeof(NativeClockProfile), typeof(Wire.NativeClockProfile)),
        (typeof(OscillatorPhase), typeof(Wire.OscillatorPhase)),
        (typeof(PhysicalStepProfile), typeof(Wire.PhysicalStepProfile)),
        (typeof(PortRole), typeof(Wire.PortRole)),
        (typeof(PosePublicationPreparation), typeof(Wire.PosePublicationPreparation)),
        (typeof(PresentationCadence), typeof(Wire.PresentationCadence)),
        (typeof(ScheduleControlKind), typeof(Wire.ScheduleControlKind)),
        (typeof(SimulationCadence), typeof(Wire.SimulationCadence)),
        (typeof(SimulationDomain), typeof(Wire.SimulationDomain)),
        (typeof(SimulationEventKind), typeof(Wire.SimulationEventKind)),
        (typeof(SupplyConsumerKind), typeof(Wire.SupplyConsumerKind)),
        (typeof(SupplyNodeKind), typeof(Wire.SupplyNodeKind)),
        (typeof(Electrical.SupplyTerminal), typeof(Wire.SupplyTerminal)),
        (typeof(TraceEnd), typeof(Wire.TraceEnd)),
        (typeof(TraceTimingStatus), typeof(Wire.TraceTimingStatus)),
        (typeof(TransmissionEngagementPhase), typeof(Wire.TransmissionEngagementPhase)),
        (typeof(WorkshopCaptureKind), typeof(Wire.WorkshopCaptureKind)),
        (typeof(WorkshopCaptureMode), typeof(Wire.WorkshopCaptureMode)),
        (typeof(WorkshopCaptureStage), typeof(Wire.WorkshopCaptureStage)),
        (typeof(WorkshopClockDomain), typeof(Wire.WorkshopClockDomain)),
        (typeof(WorkshopConnectionDomain), typeof(Wire.WorkshopConnectionDomain)),
        (typeof(WorkshopFaultKind), typeof(Wire.WorkshopFaultKind)),
        (typeof(WorkshopGoalKind), typeof(Wire.WorkshopGoalKind)),
        (typeof(WorkshopPlacementMode), typeof(Wire.WorkshopPlacementMode)),
        (typeof(WorkshopRejection), typeof(Wire.WorkshopRejection)),
        (typeof(WorkshopRuntimeRole), typeof(Wire.WorkshopRuntimeRole)),
        (typeof(ResidenceOccupancy), typeof(Wire.ResidenceOccupancy)),
        // B2 D2 completeness: the compiled scene, construction, save and committed-read records, and the hand-laid schedule and
        // animation control records.
        (typeof(ActivationCauseKind), typeof(Wire.ActivationCauseKind)),
        (typeof(AirflowAvailability), typeof(Wire.AirflowAvailability)),
        (typeof(AirflowSampling), typeof(Wire.AirflowSampling)),
        (typeof(AnimationControlKind), typeof(Wire.AnimationControlKind)),
        (typeof(Presentation.AnimationCurve), typeof(Wire.AnimationCurve)),
        (typeof(Presentation.AnimationImpulseTiming), typeof(Wire.AnimationImpulseTiming)),
        (typeof(Presentation.AnimationImpulseVisibility), typeof(Wire.AnimationImpulseVisibility)),
        (typeof(AtmospherePreset), typeof(Wire.AtmospherePreset)),
        (typeof(BodyTargetKind), typeof(Wire.BodyTargetKind)),
        (typeof(BoxFace), typeof(Wire.BoxFace)),
        (typeof(ChamberPhase), typeof(Wire.ChamberPhase)),
        (typeof(ColliderShapeKind), typeof(Wire.ColliderShapeKind)),
        (typeof(CollisionParticipation), typeof(Wire.CollisionParticipation)),
        (typeof(ConnectedCollision), typeof(Wire.ConnectedCollision)),
        (typeof(ContinuousWorkInputKind), typeof(Wire.ContinuousWorkInputKind)),
        (typeof(Signal.EdgePolarity), typeof(Wire.EdgePolarity)),
        (typeof(ScalarObservationKind), typeof(Wire.ScalarObservationKind)),
        (typeof(Signal.ThresholdSense), typeof(Wire.ThresholdSense)),
        (typeof(CoordinateKind), typeof(Wire.CoordinateKind)),
        (typeof(CoordinateTravelPhase), typeof(Wire.CoordinateTravelPhase)),
        (typeof(FiniteWorkClearance), typeof(Wire.FiniteWorkClearance)),
        (typeof(FiniteWorkRequestResult), typeof(Wire.FiniteWorkRequestResult)),
        (typeof(GasOutletPhase), typeof(Wire.GasOutletPhase)),
        (typeof(IntegrityPhase), typeof(Wire.IntegrityPhase)),
        (typeof(IntegrityRepeat), typeof(Wire.IntegrityRepeat)),
        (typeof(PhysicalRequestOperation), typeof(Wire.PhysicalRequestOperation)),
        (typeof(PhysicalRequestTargetKind), typeof(Wire.PhysicalRequestTargetKind)),
        (typeof(PresentationCurve), typeof(Wire.PresentationCurve)),
        (typeof(PresentationDriver), typeof(Wire.PresentationDriver)),
        (typeof(PresentationEventMagnitude), typeof(Wire.PresentationEventMagnitude)),
        (typeof(PresentationOverlap), typeof(Wire.PresentationOverlap)),
        (typeof(PresentationProperty), typeof(Wire.PresentationProperty)),
        (typeof(PresentationValueMapping), typeof(Wire.PresentationValueMapping)),
        (typeof(PrismaticInactiveResponse), typeof(Wire.PrismaticInactiveResponse)),
        (typeof(PrismaticTargetSelection), typeof(Wire.PrismaticTargetSelection)),
        (typeof(ResidencePhase), typeof(Wire.ResidencePhase)),
        (typeof(RetentionMode), typeof(Wire.RetentionMode)),
        (typeof(RetentionPhase), typeof(Wire.RetentionPhase)),
        (typeof(RetentionRequestResult), typeof(Wire.RetentionRequestResult)),
        (typeof(RevoluteTravel), typeof(Wire.RevoluteTravel)),
        (typeof(RigidMotionKind), typeof(Wire.RigidMotionKind)),
        (typeof(RopeIntegrity), typeof(Wire.RopeIntegrity)),
        (typeof(RopeState), typeof(Wire.RopeState)),
        (typeof(ScheduleTransition), typeof(Wire.ScheduleTransition)),
        (typeof(SensorParticipation), typeof(Wire.SensorParticipation)),
        (typeof(SignalContactState), typeof(Wire.SignalContactState)),
        (typeof(Signal.TimerBoundary), typeof(Wire.TimerBoundary)),
        (typeof(Signal.TimerCompletionPolicy), typeof(Wire.TimerCompletionPolicy)),
        (typeof(Signal.TimerElapsedSignal), typeof(Wire.TimerElapsedSignal)),
        (typeof(TransmissionConstraintKind), typeof(Wire.TransmissionConstraintKind)),
        (typeof(WorldPlayback), typeof(Wire.WorldPlayback)),
    ];

    [Fact]
    public void EachDomainMirrorOfAWireEnumMatchesItsGeneratedDeclaration()
    {
        string[] differences = [.. Pairs.SelectMany(pair => Differences(pair.Domain, pair.Wire))];
        Assert.True(differences.Length == 0, string.Join(Environment.NewLine, differences));
    }

    private enum Domain : byte { Enabled = 2, Disabled = 0 }
    private enum MatchingWire : byte { Disabled = 0, Enabled = 2 }
    private enum WrongValue : byte { Disabled = 0, Enabled = 1 }
    private enum WrongName : byte { Disabled = 0, Ready = 2 }
    private enum WrongWidth : uint { Disabled = 0, Enabled = 2 }
    private enum WrongSign : sbyte { Disabled = 0, Enabled = 2 }

    [Fact]
    public void EnumComparisonReportsWrongValuesNamesAndUnderlyingTypes()
    {
        Assert.Empty(Differences(typeof(Domain), typeof(MatchingWire)));
        Assert.Equal(["Domain / WrongValue: Enabled is 2 / 1"], Differences(typeof(Domain), typeof(WrongValue)));
        Assert.Equal(["Domain / WrongName: Enabled is 2 / missing", "Domain / WrongName: Ready is missing / 2"],
            Differences(typeof(Domain), typeof(WrongName)));
        // Same members, other storage: a different width, and the same width with the other signedness.
        Assert.Equal(["Domain / WrongWidth: underlying type is Byte / UInt32"], Differences(typeof(Domain), typeof(WrongWidth)));
        Assert.Equal(["Domain / WrongSign: underlying type is Byte / SByte"], Differences(typeof(Domain), typeof(WrongSign)));
    }

    private static IEnumerable<string> Differences(Type domainType, Type wireType)
    {
        var domainWidth = Enum.GetUnderlyingType(domainType);
        var wireWidth = Enum.GetUnderlyingType(wireType);
        if (domainWidth != wireWidth)
            yield return $"{domainType.Name} / {wireType.Name}: underlying type is {domainWidth.Name} / {wireWidth.Name}";
        var domain = MemberValues(domainType);
        var wire = MemberValues(wireType);
        foreach (var name in domain.Keys.Union(wire.Keys).Order(StringComparer.Ordinal))
        {
            decimal? expected = domain.TryGetValue(name, out var domainValue) ? domainValue : null;
            decimal? actual = wire.TryGetValue(name, out var wireValue) ? wireValue : null;
            if (expected != actual)
                yield return $"{domainType.Name} / {wireType.Name}: {name} is {Format(expected)} / {Format(actual)}";
        }
    }

    private static string Format(decimal? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "missing";

    private static Dictionary<string, decimal> MemberValues(Type type) =>
        Enum.GetNames(type).ToDictionary(name => name,
            name => Convert.ToDecimal(Enum.Parse(type, name), System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);
}
