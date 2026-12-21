using System.Reflection;
using System.Text.RegularExpressions;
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
/// sign on the other). Completeness (B2): every closed set production code decodes from an encoded record has a pair here, so a
/// set cannot cross as a raw integer with no schema enum (the gap of 41 sets that G1 left, run log E18).</summary>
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
        (typeof(CoordinateEndpoint), typeof(Wire.CoordinateEndpoint)),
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

    /// <summary>The one decoded set with no pair: the compiled body declaration's payload policy, which G3 deletes with that record's
    /// <c>payload</c> field (contract Deletes), so it gets no schema enum. The completeness guard requires that it is still decoded, so
    /// this entry fails once G3 deletes the set and cannot outlive it.</summary>
    private const string DeletedByG3 = nameof(PayloadPolicy);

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

    /// <summary>Architecture guard (D2 completeness): every closed set that production code decodes from an encoded record has a pair
    /// in <see cref="Pairs"/>. It reads every production C# source (<see cref="ProductionSourceRoots"/>) for the three decode forms:
    /// an <c>ObservationEnum</c> decode, a cast of a <c>BinaryPrimitives</c> read (the hand-laid ring, clock, schedule and worker
    /// records) and a cast inside a FlatBuffers codec (a source that names the generated <c>CuriousContraptions.Wire</c> namespace).
    /// Failure: a closed set crosses a thread as a raw integer that no schema enum declares, so TypeScript and the other worker read
    /// it without its members. The world bytes stay inside the Simulation worker, so the sets only their row helpers read (a
    /// candidate's status, an orientation sensor's phase) are out of scope. Positive controls:
    /// <see cref="TheGuardFindsEachDecodeOfAClosedSet"/>.</summary>
    [Fact]
    public void EveryClosedSetDecodedFromAnEncodedRecordHasAWirePair()
    {
        var root = twodog.Engine.ResolveProjectDir();
        var sources = ProductionSourceRoots.Directories
            .SelectMany(directory => Directory.EnumerateFiles(Path.Combine(root, directory), "*.cs", SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path)).Where(path => !ProductionSourceRoots.IsBuildOutput(path))
            .Order(StringComparer.Ordinal).ToArray();
        var enums = ProductionEnumNames();
        var decoded = sources
            .SelectMany(path => DecodedSets(File.ReadAllText(Path.Combine(root, path)), enums).Select(name => (Name: name, Path: path)))
            .ToArray();
        // Setup preconditions: the scan sees each decode form, and the one unpaired set is still decoded.
        Assert.Contains(decoded, entry => entry.Name == nameof(ResidencePhase));
        Assert.Contains(decoded, entry => entry.Name == nameof(ScheduleTransition));
        Assert.Contains(decoded, entry => entry.Name == nameof(ActivationCauseKind));
        Assert.Contains(decoded, entry => entry.Name == DeletedByG3);
        var paired = Pairs.Select(pair => pair.Domain.Name).ToHashSet(StringComparer.Ordinal);
        string[] unpaired = [.. decoded.Where(entry => !paired.Contains(entry.Name) && entry.Name != DeletedByG3)
            .Select(entry => $"{entry.Name} ({entry.Path})").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Assert.True(unpaired.Length == 0, "Closed sets decoded from an encoded record with no wire pair: " + string.Join(", ", unpaired));
    }

    [Theory]
    [InlineData("var phase = ObservationEnum<Unpaired>(row.Phase);", "Unpaired")]
    [InlineData("var phase = ObservationEnum<CuriousContraptions.Gpu.Unpaired>(row.Phase);", "Unpaired")]
    [InlineData("var kind = (Unpaired)BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);", "Unpaired")]
    [InlineData("using W = CuriousContraptions.Wire;\nvar kind = (Abstractions.Unpaired)row.Kind;", "Unpaired")]
    [InlineData("var kind = (Unpaired)row.Kind;", null)]
    [InlineData("// var phase = ObservationEnum<Unpaired>(row.Phase);", null)]
    [InlineData("using W = CuriousContraptions.Wire;\nvar width = (uint)row.Width;", null)]
    [InlineData("var phase = ObservationEnum<Other>(row.Phase);", null)]
    public void TheGuardFindsEachDecodeOfAClosedSet(string source, string? expected)
    {
        string[] found = expected is null ? [] : [expected];
        Assert.Equal(found, DecodedSets(source, new HashSet<string>(["Unpaired"], StringComparer.Ordinal)));
    }

    [GeneratedRegex(@"ObservationEnum<(?:\w+\.)*(\w+)>")]
    private static partial Regex ObservationDecode();

    [GeneratedRegex(@"\((?:\w+\.)*(\w+)\)\s*BinaryPrimitives\.Read")]
    private static partial Regex HandLaidRead();

    [GeneratedRegex(@"\((?:\w+\.)*(\w+)\)\s*[\w(]")]
    private static partial Regex Cast();

    [GeneratedRegex(@"\bCuriousContraptions\.Wire\b")]
    private static partial Regex GeneratedWireNamespace();

    /// <summary>The closed sets (members of <paramref name="enums"/>) that <paramref name="source"/> decodes from an encoded record;
    /// comments are not code.</summary>
    private static IEnumerable<string> DecodedSets(string source, IReadOnlySet<string> enums)
    {
        var code = Regex.Replace(source, @"//[^\n]*|/\*[\s\S]*?\*/", "");
        var decodes = ObservationDecode().Matches(code).Concat(HandLaidRead().Matches(code));
        if (GeneratedWireNamespace().IsMatch(code)) decodes = decodes.Concat(Cast().Matches(code));
        return decodes.Select(match => match.Groups[1].Value).Where(enums.Contains).Distinct(StringComparer.Ordinal);
    }

    // The enums of the built game assemblies beside this test, without the generated wire enums.
    private static HashSet<string> ProductionEnumNames() =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "CuriousContraptions*.dll")
            .Where(path => !string.Equals(path, typeof(WireEnumMirrorTests).Assembly.Location, StringComparison.Ordinal))
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .SelectMany(LoadableTypes)
            .Where(type => type.IsEnum && type.Namespace != typeof(Wire.CommandKind).Namespace)
            .Select(type => type.Name).ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException partial) { return partial.Types.OfType<Type>(); }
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
