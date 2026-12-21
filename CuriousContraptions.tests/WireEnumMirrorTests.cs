using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

/// <summary>S14 and ENGINE-CAPABILITY-INSTANCES D2 (row Q1): until ENGINE-WIRE-ABI moves ownership, every C# owner of a closed set
/// that crosses a worker or thread boundary agrees with its generated wire enum, member for member and in its underlying type
/// (excluded defects: a member added, renamed or renumbered on one side only, so the two threads read one value as different members;
/// a declaration whose width or signedness differs from its owner's, so a value one side writes does not fit or reads with another
/// sign on the other).</summary>
public sealed class WireEnumMirrorTests
{
    [Fact]
    public void EachDomainMirrorOfAWireEnumMatchesItsGeneratedDeclaration()
    {
        string[] differences =
        [
            .. Differences<WorkshopCommandKind, Wire.CommandKind>(),
            .. Differences<WorkshopResponseKind, Wire.ResponseKind>(),
            .. Differences<WorkshopSimulationPhase, Wire.SimulationPhase>(),
            .. Differences<WorkshopCommandOutcome, Wire.CommandOutcome>(),
            .. Differences<ElectricalEnable, Wire.ElectricalEnable>(),
            .. Differences<RunControlLane, Wire.RunControlLane>(),
            .. Differences<RunControlValueKind, Wire.RunControlValueKind>(),
            .. Differences<BodySleepPhase, Wire.BodySleepPhase>(),
            .. Differences<DriveArrival, Wire.DriveArrival>(),
            .. Differences<PrismaticDrivePhase, Wire.PrismaticDrivePhase>(),
            .. Differences<ActivationNodeKind, Wire.ActivationNodeKind>(),
            .. Differences<ActivationOccurrenceKind, Wire.ActivationOccurrenceKind>(),
            .. Differences<ActivationPhase, Wire.ActivationPhase>(),
            .. Differences<ActivationTimerPhase, Wire.ActivationTimerPhase>(),
            .. Differences<AnimationCadence, Wire.AnimationCadence>(),
            .. Differences<AnimationDeferralCause, Wire.AnimationDeferralCause>(),
            .. Differences<AnimationOutputKind, Wire.AnimationOutputKind>(),
            .. Differences<CuriousContraptions.Presentation.AnimationProperty, Wire.AnimationProperty>(),
            .. Differences<CaptureLatchPhase, Wire.CaptureLatchPhase>(),
            .. Differences<ClockDerivationOutcome, Wire.ClockDerivationOutcome>(),
            .. Differences<ClockDerivationReport, Wire.ClockDerivationReport>(),
            .. Differences<ClockMappingState, Wire.ClockMappingState>(),
            .. Differences<ClockRecalibrationCause, Wire.ClockRecalibrationCause>(),
            .. Differences<ContactLoadPhase, Wire.ContactLoadPhase>(),
            .. Differences<ElectricalSourcePayment, Wire.ElectricalSourcePayment>(),
            .. Differences<EventPublicationPreparation, Wire.EventPublicationPreparation>(),
            .. Differences<ExpectedRevisionKind, Wire.ExpectedRevisionKind>(),
            .. Differences<FaultSite, Wire.FaultSite>(),
            .. Differences<CuriousContraptions.Abstractions.Electrical.LogicGateOperation, Wire.LogicGateOperation>(),
            .. Differences<NativeClockProfile, Wire.NativeClockProfile>(),
            .. Differences<OscillatorPhase, Wire.OscillatorPhase>(),
            .. Differences<PhysicalStepProfile, Wire.PhysicalStepProfile>(),
            .. Differences<PortRole, Wire.PortRole>(),
            .. Differences<PosePublicationPreparation, Wire.PosePublicationPreparation>(),
            .. Differences<PresentationCadence, Wire.PresentationCadence>(),
            .. Differences<ScheduleControlKind, Wire.ScheduleControlKind>(),
            .. Differences<SimulationCadence, Wire.SimulationCadence>(),
            .. Differences<SimulationDomain, Wire.SimulationDomain>(),
            .. Differences<SimulationEventKind, Wire.SimulationEventKind>(),
            .. Differences<SupplyConsumerKind, Wire.SupplyConsumerKind>(),
            .. Differences<SupplyNodeKind, Wire.SupplyNodeKind>(),
            .. Differences<CuriousContraptions.Abstractions.Electrical.SupplyTerminal, Wire.SupplyTerminal>(),
            .. Differences<TraceEnd, Wire.TraceEnd>(),
            .. Differences<TraceTimingStatus, Wire.TraceTimingStatus>(),
            .. Differences<TransmissionEngagementPhase, Wire.TransmissionEngagementPhase>(),
            .. Differences<WorkshopCaptureKind, Wire.WorkshopCaptureKind>(),
            .. Differences<WorkshopCaptureMode, Wire.WorkshopCaptureMode>(),
            .. Differences<WorkshopCaptureStage, Wire.WorkshopCaptureStage>(),
            .. Differences<WorkshopClockDomain, Wire.WorkshopClockDomain>(),
            .. Differences<WorkshopConnectionDomain, Wire.WorkshopConnectionDomain>(),
            .. Differences<WorkshopFaultKind, Wire.WorkshopFaultKind>(),
            .. Differences<WorkshopGoalKind, Wire.WorkshopGoalKind>(),
            .. Differences<WorkshopPlacementMode, Wire.WorkshopPlacementMode>(),
            .. Differences<WorkshopRejection, Wire.WorkshopRejection>(),
            .. Differences<WorkshopRuntimeRole, Wire.WorkshopRuntimeRole>(),
            .. Differences<ResidenceOccupancy, Wire.ResidenceOccupancy>()
        ];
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
        Assert.Empty(Differences<Domain, MatchingWire>());
        Assert.Equal(["Domain / WrongValue: Enabled is 2 / 1"], Differences<Domain, WrongValue>());
        Assert.Equal(["Domain / WrongName: Enabled is 2 / missing", "Domain / WrongName: Ready is missing / 2"],
            Differences<Domain, WrongName>());
        // Same members, other storage: a different width, and the same width with the other signedness.
        Assert.Equal(["Domain / WrongWidth: underlying type is Byte / UInt32"], Differences<Domain, WrongWidth>());
        Assert.Equal(["Domain / WrongSign: underlying type is Byte / SByte"], Differences<Domain, WrongSign>());
    }

    private static IEnumerable<string> Differences<TDomain, TWire>() where TDomain : struct, Enum where TWire : struct, Enum
    {
        var domainType = Enum.GetUnderlyingType(typeof(TDomain));
        var wireType = Enum.GetUnderlyingType(typeof(TWire));
        if (domainType != wireType)
            yield return $"{typeof(TDomain).Name} / {typeof(TWire).Name}: underlying type is {domainType.Name} / {wireType.Name}";
        var domain = MemberValues<TDomain>();
        var wire = MemberValues<TWire>();
        foreach (var name in domain.Keys.Union(wire.Keys).Order(StringComparer.Ordinal))
        {
            decimal? expected = domain.TryGetValue(name, out var domainValue) ? domainValue : null;
            decimal? actual = wire.TryGetValue(name, out var wireValue) ? wireValue : null;
            if (expected != actual)
                yield return $"{typeof(TDomain).Name} / {typeof(TWire).Name}: {name} is {Format(expected)} / {Format(actual)}";
        }
    }

    private static string Format(decimal? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "missing";

    private static Dictionary<string, decimal> MemberValues<T>() where T : struct, Enum =>
        Enum.GetNames<T>().ToDictionary(name => name,
            name => Convert.ToDecimal(Enum.Parse<T>(name), System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);
}
