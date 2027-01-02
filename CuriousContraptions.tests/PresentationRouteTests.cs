using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using Godot;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class PresentationRouteTests(NativeSceneFixture godot)
{
    // Tolerance for independently computed unit-envelope and interpolation samples.
    private const float SampleAllowance = 1e-5f;
    private const string CompiledRefusal = "Compiled presentation track is invalid.";

    public enum DriverClass { Physical, Normalized, Level, ThreeState, FourState, Prismatic, FiniteWork, Event }

    private static readonly (PresentationDriver Driver, DriverClass Class)[] DriverRows =
    [
        (PresentationDriver.Event, DriverClass.Event),
        (PresentationDriver.CommittedActivation, DriverClass.Level),
        (PresentationDriver.CommittedCount, DriverClass.Level),
        (PresentationDriver.CommittedOscillatorPhase, DriverClass.Normalized),
        (PresentationDriver.CommittedTimerProgress, DriverClass.Normalized),
        (PresentationDriver.CommittedTimerPhase, DriverClass.ThreeState),
        (PresentationDriver.CommittedSupply, DriverClass.Level),
        (PresentationDriver.CommittedCharge, DriverClass.Level),
        (PresentationDriver.CommittedActuatorDrive, DriverClass.Level),
        (PresentationDriver.CommittedContactLoadPhase, DriverClass.ThreeState),
        (PresentationDriver.CommittedActuatorState, DriverClass.ThreeState),
        (PresentationDriver.CommittedTimerRemaining, DriverClass.Normalized),
        (PresentationDriver.CommittedTimerActive, DriverClass.Level),
        (PresentationDriver.CommittedElectricalSocket, DriverClass.Level),
        (PresentationDriver.CommittedWheelAngle, DriverClass.Physical),
        (PresentationDriver.CommittedSurfaceDeflection, DriverClass.Physical),
        (PresentationDriver.CommittedTransmissionClosure, DriverClass.Normalized),
        (PresentationDriver.CommittedTransmissionPhase, DriverClass.FourState),
        (PresentationDriver.CommittedRevoluteAngle, DriverClass.Physical),
        (PresentationDriver.CommittedPrismaticPhase, DriverClass.Prismatic),
        (PresentationDriver.CommittedRetentionReleased, DriverClass.Level),
        (PresentationDriver.CommittedStoredFraction, DriverClass.Normalized),
        (PresentationDriver.CommittedFiniteWorkState, DriverClass.FiniteWork),
        (PresentationDriver.CommittedGasRadius, DriverClass.Physical),
        (PresentationDriver.CommittedFlowSpeed, DriverClass.Physical),
        (PresentationDriver.CommittedContactClosed, DriverClass.Level),
    ];

    public static TheoryData<PresentationDriver, DriverClass> DriverCases
    {
        get
        {
            var cases = new TheoryData<PresentationDriver, DriverClass>();
            foreach (var (driver, kind) in DriverRows) cases.Add(driver, kind);
            return cases;
        }
    }

    private static bool Discrete(DriverClass kind) =>
        kind is DriverClass.ThreeState or DriverClass.FourState or DriverClass.Prismatic or DriverClass.FiniteWork;

    private static bool ExpectedMapping(DriverClass kind, PresentationValueMapping mapping) => mapping switch
    {
        PresentationValueMapping.Identity => !Discrete(kind),
        PresentationValueMapping.SineCyclesToUnit => kind == DriverClass.Normalized,
        PresentationValueMapping.ClampToEndpoints => kind is DriverClass.Physical or DriverClass.Normalized,
        PresentationValueMapping.StateValues => Discrete(kind),
        _ => false
    };

    private static bool ExpectedCurve(DriverClass kind, PresentationCurve curve, float duration, PresentationOverlap overlap)
    {
        var replace = overlap == PresentationOverlap.Replace;
        if (kind == DriverClass.Event)
            return duration > 0 && (replace || overlap == PresentationOverlap.HoldFirst
                ? curve is PresentationCurve.SmoothStep or PresentationCurve.CubicSmoothStep
                : curve is PresentationCurve.LinearDecay or PresentationCurve.SineSquaredPulse or PresentationCurve.SmoothRiseFall);
        if (!replace || duration < 0) return false;
        if (kind == DriverClass.Level)
            return curve == PresentationCurve.Linear || duration > 0 && curve is PresentationCurve.SmoothStep or PresentationCurve.CubicSmoothStep;
        if (Discrete(kind)) return duration == 0 && curve == PresentationCurve.Linear;
        return duration == 0 && curve is PresentationCurve.Linear or PresentationCurve.ExponentialFollow or PresentationCurve.IntegratedRate;
    }

    private static bool ExpectedSignal(PresentationDriver driver, SignalNodeKind kind, TimerElapsedSignal elapsed, SimulationEventKind occurrence)
    {
        if (driver == PresentationDriver.Event)
            return occurrence switch
            {
                SimulationEventKind.TriggerActivated => kind is SignalNodeKind.Contact or SignalNodeKind.Orientation or SignalNodeKind.Oscillator or SignalNodeKind.Edge ||
                    (kind == SignalNodeKind.Timer && elapsed == TimerElapsedSignal.Activation),
                SimulationEventKind.Passage => kind == SignalNodeKind.Passage,
                SimulationEventKind.ThresholdReached => kind == SignalNodeKind.PulseCount,
                SimulationEventKind.MemoryChanged => kind == SignalNodeKind.Memory,
                SimulationEventKind.LevelChanged => kind is SignalNodeKind.Threshold or SignalNodeKind.Boolean,
                _ => false
            };
        return driver switch
        {
            PresentationDriver.CommittedActivation => true,
            PresentationDriver.CommittedCount => kind == SignalNodeKind.PulseCount,
            PresentationDriver.CommittedOscillatorPhase => kind == SignalNodeKind.Oscillator,
            PresentationDriver.CommittedTimerProgress or PresentationDriver.CommittedTimerRemaining or
                PresentationDriver.CommittedTimerActive or PresentationDriver.CommittedTimerPhase => kind == SignalNodeKind.Timer,
            PresentationDriver.CommittedContactLoadPhase => kind == SignalNodeKind.Threshold,
            _ => false
        };
    }

    [Theory, MemberData(nameof(DriverCases))]
    public void DriverRuleMatrix(PresentationDriver driver, DriverClass expected)
    {
        Assert.Equal(expected is DriverClass.Normalized or DriverClass.Physical, PresentationDriverRules.ContinuousPhysical(driver));
        Assert.Equal(expected == DriverClass.Normalized, PresentationDriverRules.ContinuousNormalized(driver));
        Assert.Equal(expected == DriverClass.Level, PresentationDriverRules.LevelDriver(driver));
        Assert.Equal(expected == DriverClass.ThreeState, PresentationDriverRules.Discrete3State(driver));
        Assert.Equal(expected == DriverClass.FourState, PresentationDriverRules.Discrete4State(driver));
        Assert.Equal(Discrete(expected), PresentationDriverRules.Route(driver)!.IsDiscrete);
        Assert.False(PresentationDriverRules.AdmitsPayload((PresentationStatePayload)255, null, null, null, null));
        foreach (var mapping in Enum.GetValues<PresentationValueMapping>().Append((PresentationValueMapping)255))
            Assert.Equal(ExpectedMapping(expected, mapping), PresentationDriverRules.SupportsMapping(driver, mapping));
        foreach (var curve in Enum.GetValues<PresentationCurve>())
        foreach (var duration in new[] { -.25f, 0f, .25f })
        foreach (var overlap in Enum.GetValues<PresentationOverlap>())
            Assert.Equal(ExpectedCurve(expected, curve, duration, overlap), PresentationDriverRules.Supports(driver, curve, duration, overlap));

        foreach (var kind in Enum.GetValues<SignalNodeKind>().Append((SignalNodeKind)255))
        foreach (var elapsed in Enum.GetValues<TimerElapsedSignal>())
        foreach (var occurrence in Enum.GetValues<SimulationEventKind>())
            Assert.Equal(ExpectedSignal(driver, kind, elapsed, occurrence), SignalObservationRules.Supports(kind, elapsed, driver, occurrence));
    }

    private sealed record Fixture(BundleEntry Entry, int Index, WorkshopConstruction Construction, ICompiledScene Scene, CompiledPresentationTrack Track)
    {
        public PresentationBinding Binding => Entry.Presentation.Bindings[Index];
    }

    private static WorkshopConstruction Build(BundleEntry entry, bool sibling = false)
    {
        var id = new PartId(entry.Metadata.Id);
        var first = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0f, 4f, 0f, 0f, 0f, 0f, 1f);
        var instances = sibling
            ? new WorkshopInstances(first, WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(2), 8f, 4f, 0f, 0f, 0f, 0f, 1f))
            : new WorkshopInstances(first);
        return new(new(2), WorkshopCadenceSettings.Default(), instances);
    }

    private static Fixture Installed(BundleEntry entry, int index, bool sibling = false)
    {
        var construction = Build(entry, sibling);
        using var scoped = DeclaredPhysics.Scoped([entry]);
        var scene = CompiledSceneFixture.Compile(construction);
        return new(entry, index, construction, scene,
            scene.Presentation.Single(track => track.Owner == new GpuBodyId(1) && track.Binding == index));
    }

    /// <summary>The latch's supply contact, drawn in place of its first binding: no catalogue package draws a contact's closure yet.</summary>
    internal static BundleEntry ClosureLatch()
    {
        var latch = TestBundle.Entry(new("latch"));
        var contact = latch.Electrical!.SupplyGraph!.Nodes.OfType<SupplyContactDescriptor>().Single().Id;
        return WithBinding(latch, 0, latch.Presentation.Bindings[0] with
        {
            Driver = PresentationDriver.CommittedContactClosed, SignalNode = null, SupplyNode = contact,
            From = 0f, To = 1f, Curve = PresentationCurve.Linear, Duration = 0f
        });
    }

    private static Fixture ForDriver(PresentationDriver driver, bool sibling = false)
    {
        if (driver == PresentationDriver.CommittedContactClosed) return Installed(ClosureLatch(), 0, sibling);
        var entry = driver == PresentationDriver.Event ? DeclaredPhysics.Of(new("bumper")) :
            DeclaredPhysics.Entries.Values.OrderBy(candidate => candidate.Metadata.Id, StringComparer.Ordinal)
                .First(candidate => candidate.Presentation.Bindings.Any(binding => binding.Driver == driver));
        var index = Array.FindIndex(entry.Presentation.Bindings.ToArray(), binding => binding.Driver == driver);
        return Installed(entry, index, sibling);
    }

    private static BundleEntry WithBinding(BundleEntry entry, int index, PresentationBinding binding)
    {
        var bindings = entry.Presentation.Bindings.ToArray();
        bindings[index] = binding;
        return entry with { Presentation = entry.Presentation with { Bindings = bindings } };
    }

    private static (BundleErrorCode Code, string Path)[] Diagnostics(BundleEntry entry) =>
        BundleValidator.Validate([new("route", entry)]).Select(error => (error.Code, error.Detail.Split(':', 2)[0][(error.Detail.IndexOf('.') + 1)..])).ToArray();

    private static (BundleErrorCode Code, string Path)[] Diagnostics(Fixture fixture, PresentationBinding binding) =>
        Diagnostics(WithBinding(fixture.Entry, fixture.Index, binding));

    private static ICompiledScene Recreate(Fixture fixture, CompiledPresentationTrack track) =>
        RuntimeTestServices.Core.CreateScene(fixture.Scene.Identity, fixture.Scene.Revision, fixture.Scene.Settings,
            fixture.Scene.Physics, fixture.Scene.Activation, fixture.Scene.Presentation
                .Select(candidate => candidate.Target == fixture.Track.Target ? track : candidate),
            fixture.Scene.Owners, fixture.Scene.RunControls, fixture.Scene.MechanicalLinks);

    private static void Reject(Fixture fixture, CompiledPresentationTrack track) =>
        Assert.Equal(CompiledRefusal, Assert.Throws<ArgumentException>(() => Recreate(fixture, track)).Message);

    private static (BundleErrorCode Code, string Path) Domain(string path) => (BundleErrorCode.OutOfRange, path);
    private static (BundleErrorCode Code, string Path) Undefined(string path) => (BundleErrorCode.UndefinedEnum, path);

    [Theory, MemberData(nameof(DriverCases))]
    public void AdmissionAcceptsRoutesAndRefusesPayloadAndCurveChanges(PresentationDriver driver, DriverClass expected)
    {
        var fixture = ForDriver(driver);
        var binding = fixture.Binding;
        var track = fixture.Track;
        Assert.Empty(Diagnostics(fixture, binding));
        Assert.Contains(Recreate(fixture, track).Presentation, result => result.Target == track.Target && result.Declaration.Driver == driver);

        foreach (var mapping in Enum.GetValues<PresentationValueMapping>())
        {
            var property = (binding.Curve == PresentationCurve.IntegratedRate || (mapping == PresentationValueMapping.ClampToEndpoints && binding.From > binding.To))
                ? binding with { Curve = PresentationCurve.Linear, From = Math.Min(binding.From, binding.To), To = Math.Max(binding.From, binding.To) }
                : binding;
            var changed = property with { Mapping = mapping };
            // The unbounded physical family uses a signed writer to isolate mapping applicability.
            if (expected == DriverClass.Physical)
                changed = changed with { Property = PresentationProperty.LocalRotationZ, Curve = PresentationCurve.Linear };
            var compiled = track with { Declaration = track.Declaration with
                { Property = changed.Property, Curve = changed.Curve, Mapping = mapping, From = changed.From, To = changed.To } };
            if (ExpectedMapping(expected, mapping))
            {
                Assert.Empty(Diagnostics(fixture, changed));
                _ = Recreate(fixture, compiled);
            }
            else
            {
                Assert.Contains(Domain("Presentation.Mapping"), Diagnostics(fixture, changed));
                Reject(fixture, compiled);
            }
        }

        foreach (var curve in Enum.GetValues<PresentationCurve>())
        foreach (var duration in new[] { 0f, .25f })
        foreach (var overlap in Enum.GetValues<PresentationOverlap>())
            CheckCurve(fixture, expected, curve, duration, overlap);

        CheckPayload(fixture, binding with { StateValues = binding.StateValues.HasValue ? null : new(0f, 0f, 0f) },
            track.Declaration with { StateValues = binding.StateValues.HasValue ? null : new(0f, 0f, 0f) });
        CheckPayload(fixture, binding with { FourStateValues = binding.FourStateValues.HasValue ? null : new(0f, 0f, 0f, 0f) },
            track.Declaration with { FourStateValues = binding.FourStateValues.HasValue ? null : new(0f, 0f, 0f, 0f) });
        CheckPayload(fixture, binding with { PrismaticValues = binding.PrismaticValues.HasValue ? null : new(0f, 0f, 0f, 0f, 0f, 0f) },
            track.Declaration with { PrismaticValues = binding.PrismaticValues.HasValue ? null : new(0f, 0f, 0f, 0f, 0f, 0f) });
        CheckPayload(fixture, binding with { FiniteWorkValues = binding.FiniteWorkValues.HasValue ? null : new(0f, 0f, 0f, 0f, 0f, 0f) },
            track.Declaration with { FiniteWorkValues = binding.FiniteWorkValues.HasValue ? null : new(0f, 0f, 0f, 0f, 0f, 0f) });
    }

    private static void CheckPayload(Fixture fixture, PresentationBinding binding, CompiledPresentationBinding declaration)
    {
        Assert.Equal([Domain("Presentation.StateValues")], Diagnostics(fixture, binding));
        Reject(fixture, fixture.Track with { Declaration = declaration });
    }

    private static void CheckCurve(Fixture fixture, DriverClass kind, PresentationCurve curve, float duration, PresentationOverlap overlap)
    {
        var binding = fixture.Binding;
        var impulse = curve is PresentationCurve.LinearDecay or PresentationCurve.SineSquaredPulse or PresentationCurve.SmoothRiseFall;
        var changed = binding with
        {
            Curve = curve, Overlap = overlap, Duration = duration,
            Response = curve == PresentationCurve.ExponentialFollow ? 4f : 0f,
            ImpulsePeak = impulse ? new AnimationPeakPhase(curve == PresentationCurve.LinearDecay ? 0f : .5f) : null,
            ImpulseVisibility = impulse ? AnimationImpulseVisibility.AdvanceWhileHidden : null,
            ImpulseTiming = impulse ? AnimationImpulseTiming.EventTime : null
        };
        if (curve == PresentationCurve.IntegratedRate)
            changed = changed with { Property = PresentationProperty.LocalRotationZ, Mapping = PresentationValueMapping.Identity };
        if (curve == PresentationCurve.ExponentialFollow && kind == DriverClass.Physical)
            changed = changed with { Mapping = PresentationValueMapping.ClampToEndpoints,
                From = Math.Min(binding.From, binding.To), To = Math.Max(binding.From, binding.To) };
        var track = fixture.Track with { Declaration = fixture.Track.Declaration with
        {
            Property = changed.Property, Mapping = changed.Mapping, Curve = curve, Duration = duration, Overlap = overlap,
            From = changed.From, To = changed.To,
            Response = changed.Response, ImpulsePeak = changed.ImpulsePeak,
            ImpulseVisibility = changed.ImpulseVisibility, ImpulseTiming = changed.ImpulseTiming
        } };

        var expected = ExpectedCurve(kind, curve, duration, overlap);
        var errors = Diagnostics(fixture, changed);
        if (expected)
        {
            Assert.Empty(errors);
            _ = Recreate(fixture, track);
        }
        else
        {
            Assert.Contains(Domain("Presentation.DriverCurve"), errors);
            Reject(fixture, track);
        }
    }

    public enum InvalidField { RetiredDriver, Driver, Property, Mapping, Curve, Overlap, Event, Magnitude }

    [Theory]
    [InlineData(InvalidField.RetiredDriver)]
    [InlineData(InvalidField.Driver)]
    [InlineData(InvalidField.Property)]
    [InlineData(InvalidField.Mapping)]
    [InlineData(InvalidField.Curve)]
    [InlineData(InvalidField.Overlap)]
    [InlineData(InvalidField.Event)]
    [InlineData(InvalidField.Magnitude)]
    public void InvalidPresentationEnumsKeepDiagnostics(InvalidField field)
    {
        var fixture = field is InvalidField.Event or InvalidField.Magnitude
            ? ForDriver(PresentationDriver.Event) : ForDriver(PresentationDriver.CommittedSupply);
        var binding = fixture.Binding;
        var declaration = fixture.Track.Declaration;
        (BundleErrorCode Code, string Path)[] errors;
        switch (field)
        {
            case InvalidField.RetiredDriver:
            case InvalidField.Driver:
                var missing = (PresentationDriver)(field == InvalidField.RetiredDriver ? 4 : 255);
                Assert.False(PresentationDriverRules.LevelDriver(missing));
                Assert.False(PresentationDriverRules.ContinuousPhysical(missing));
                Assert.False(PresentationDriverRules.ContinuousNormalized(missing));
                Assert.False(PresentationDriverRules.Discrete3State(missing));
                Assert.False(PresentationDriverRules.Discrete4State(missing));
                Assert.False(PresentationDriverRules.SignalSource(missing, SimulationEventKind.TriggerActivated));
                Assert.False(PresentationDriverRules.Supports(missing, PresentationCurve.Linear, 0f, PresentationOverlap.Replace));
                Assert.True(PresentationDriverRules.SupportsMapping(missing, PresentationValueMapping.Identity));
                Assert.False(PresentationDriverRules.SupportsMapping(missing, PresentationValueMapping.StateValues));
                binding = binding with { Driver = missing };
                declaration = declaration with { Driver = missing };
                errors = [Undefined("Presentation.Driver"), Domain("Presentation.DriverCurve"), Domain("SupplyGraph.Presentation.Source")];
                break;
            case InvalidField.Property:
                var property = (PresentationProperty)255;
                Assert.True(PresentationDriverRules.AdmitsPropertyValue(property, -2f));
                Assert.False(PresentationDriverRules.AdmitsPropertyValue(property, float.NaN));
                binding = binding with { Property = property };
                declaration = declaration with { Property = property };
                errors = [Undefined("Presentation.Property")];
                break;
            case InvalidField.Mapping:
                binding = binding with { Mapping = (PresentationValueMapping)255 };
                declaration = declaration with { Mapping = binding.Mapping };
                errors = [Domain("Presentation.Mapping")];
                break;
            case InvalidField.Curve:
                binding = binding with { Curve = (PresentationCurve)255 };
                declaration = declaration with { Curve = binding.Curve };
                errors = [Undefined("Presentation.Curve"), Domain("Presentation.DriverCurve")];
                break;
            case InvalidField.Overlap:
                binding = binding with { Overlap = (PresentationOverlap)255 };
                declaration = declaration with { Overlap = binding.Overlap };
                errors = [Undefined("Presentation.Overlap"), Domain("Presentation.DriverCurve")];
                break;
            case InvalidField.Event:
                binding = binding with { Event = (SimulationEventKind)255 };
                declaration = declaration with { Event = binding.Event };
                errors = [Undefined("Presentation.Event"), Domain("Presentation.Event")];
                break;
            default:
                binding = binding with { EventMagnitude = (PresentationEventMagnitude)255 };
                declaration = declaration with { EventMagnitude = binding.EventMagnitude };
                errors = [Undefined("Presentation.EventMagnitude")];
                break;
        }
        Assert.Empty(Diagnostics(fixture, fixture.Binding));
        Assert.Equal(errors, Diagnostics(fixture, binding));
        Reject(fixture, fixture.Track with { Declaration = declaration });
    }

    public enum CompoundDefect { EventOrder, DuplicateReferences, DurationAndNoGraph }

    [Theory]
    [InlineData(CompoundDefect.EventOrder)]
    [InlineData(CompoundDefect.DuplicateReferences)]
    [InlineData(CompoundDefect.DurationAndNoGraph)]
    public void OrderedDiagnosticsPreserveMultiplicity(CompoundDefect defect)
    {
        var fixture = ForDriver(PresentationDriver.CommittedSupply);
        var baseline = fixture.Binding;
        Assert.Empty(Diagnostics(fixture, baseline));
        if (defect == CompoundDefect.EventOrder)
        {
            var binding = baseline with { Node = "", From = float.NaN, Event = (SimulationEventKind)255 };
            Assert.Equal([
                (BundleErrorCode.EmptyText, "Presentation.Node"), (BundleErrorCode.NonFinite, "Presentation.From"),
                Domain("Presentation.Value"), Domain("Presentation.Event"), Undefined("Presentation.Event"), Domain("Presentation.Event")
            ], Diagnostics(fixture, binding));
            Reject(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { From = float.NaN, Event = binding.Event } });
        }
        else if (defect == CompoundDefect.DuplicateReferences)
        {
            var binding = baseline with { Actuator = new(CoordinateKind.Revolute, -1), Transmission = new(0) };
            Assert.Equal([Domain("Presentation.Actuator"), Domain("Presentation.Actuator"),
                Domain("Presentation.Transmission"), Domain("Presentation.Transmission")], Diagnostics(fixture, binding));
            Reject(fixture, fixture.Track with { Actuator = SupplyConsumer.Revolute(new(1)), Transmission = new(1) });
        }
        else
        {
            Assert.Empty(Diagnostics(fixture, baseline with { Duration = 30f }));
            Assert.Equal([Domain("Presentation.Timing")], Diagnostics(fixture, baseline with { Duration = 31f }));
            _ = Recreate(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Duration = 30f } });
            _ = Recreate(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Duration = 31f } });

            var nonElectrical = ForDriver(PresentationDriver.CommittedWheelAngle);
            Assert.Empty(Diagnostics(nonElectrical, nonElectrical.Binding));
            RefuseLocal(nonElectrical, nonElectrical.Binding with { SupplyNode = new("foreign") }, "SupplyGraph.Presentation.Source");
            var required = nonElectrical.Binding with
            {
                Driver = PresentationDriver.CommittedSupply, GuidePort = null, SupplyNode = null
            };
            RefuseLocal(nonElectrical, required, "SupplyGraph.Presentation.Source");
            RefuseLocal(nonElectrical, required with { SupplyNode = new("absent") }, "SupplyGraph.Presentation.Source");
            Reject(nonElectrical, nonElectrical.Track with { Source = new(1) });
        }
    }

    [Theory]
    [InlineData(PresentationValueMapping.Identity, 1.25f, 1.25f, 3.5f)]
    [InlineData(PresentationValueMapping.SineCyclesToUnit, .25f, 1f, 3f)]
    [InlineData(PresentationValueMapping.ClampToEndpoints, 4f, 4f, 3f)]
    [InlineData(PresentationValueMapping.StateValues, .25f, .25f, 1.5f)]
    public void MappingProjectionAndMisses(PresentationValueMapping mapping, float input, float mapped, float expected)
    {
        if (mapping == PresentationValueMapping.StateValues) Assert.Throws<ArgumentOutOfRangeException>(() => PresentationDriverRules.Map(input, mapping));
        else Near(mapped, PresentationDriverRules.Map(input, mapping));
        Near(expected, PresentationDriverRules.Output(mapped, mapping, 1f, 3f));

        var undefined = (PresentationValueMapping)255;
        Assert.Throws<ArgumentOutOfRangeException>(() => PresentationDriverRules.Map(input, undefined));
        Assert.Throws<ArgumentException>(() => PresentationDriverRules.Map(float.PositiveInfinity, undefined));
        Assert.Equal(1.5f, PresentationDriverRules.Output(.25f, undefined, 1f, 3f));
        Assert.Throws<ArgumentOutOfRangeException>(() => PresentationDriverRules.Mapping(undefined));
    }

    [Theory]
    [InlineData(AnimationProperty.LocalRotationAngle, -1f)]
    [InlineData(AnimationProperty.LocalTranslation, -1f)]
    [InlineData(AnimationProperty.Opacity, 0f)]
    [InlineData(AnimationProperty.UniformScale, 2f)]
    [InlineData(AnimationProperty.ColourBlend, 1f)]
    [InlineData(AnimationProperty.ColourRed, 0f)]
    [InlineData(AnimationProperty.ColourGreen, .5f)]
    [InlineData(AnimationProperty.ColourBlue, 1f)]
    public void AnimationChannelPreservesItsQuantityAndGuards(AnimationProperty property, float amount)
    {
        var value = WorkshopAnimationWire.Value(property, amount);
        Assert.Equal(property, value.Property);
        Assert.Equal(amount, value.Number);
        Assert.Equal(amount, property switch
        {
            AnimationProperty.LocalRotationAngle => value.Radians.Value,
            AnimationProperty.LocalTranslation => value.Metres.Value,
            AnimationProperty.UniformScale => value.Scale.Value,
            AnimationProperty.Opacity => value.Opacity.Value,
            AnimationProperty.ColourBlend => value.ColourBlend.Value,
            _ => value.ColourChannel.Value
        });
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkshopAnimationWire.Value(property, float.NaN));
        Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.Value((AnimationProperty)255, amount));
        var batch = RuntimeTestServices.Animation.CreateBatch();
        var binding = new AnimationBinding(new(1), property);
        if (property is AnimationProperty.LocalRotationAngle or AnimationProperty.LocalTranslation)
        {
            var velocity = AnimationVelocity.FromScalar(property, -2f);
            Assert.Equal(-2f, property == AnimationProperty.LocalRotationAngle ? velocity.RadiansPerSecond.Value : velocity.MetresPerSecond.Value);
            var definition = new AnimationOscillationDefinition(new(1), new(4), AnimationVelocity.FromScalar(property, 2f), AnimationClock.Presentation);
            Assert.Equal(binding, batch.Binding(batch.RegisterOscillation(binding, definition)));
            var other = property == AnimationProperty.LocalRotationAngle ? AnimationProperty.LocalTranslation : AnimationProperty.LocalRotationAngle;
            Assert.Throws<ArgumentException>(() => batch.RegisterOscillation(new(new(2), other), definition));
        }
        else
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => AnimationValue.FromScalar(property, property == AnimationProperty.UniformScale ? 0f : 1.25f));
            Assert.Throws<ArgumentException>(() => AnimationVelocity.FromScalar(property, 2f));
            Assert.Throws<ArgumentException>(() => batch.RegisterOscillation(binding,
                new(new(1), new(4), new(new AnimationRadiansPerSecond(2)), AnimationClock.Presentation)));
        }
    }

    [Theory]
    [InlineData(AnimationImpulseCurve.LinearDecay, 0f, .25f)]
    [InlineData(AnimationImpulseCurve.SmoothDecay, 0f, .25f)]
    [InlineData(AnimationImpulseCurve.SineSquaredPulse, .5f, .25f)]
    [InlineData(AnimationImpulseCurve.SmoothRiseFall, .5f, 0f)]
    public void ImpulsePeakContract(AnimationImpulseCurve curve, float canonical, float invalid)
    {
        Assert.Equal(canonical, AnimationImpulseDefinition.CanonicalPeak(curve).Value);
        Assert.True(AnimationImpulseDefinition.SupportsPeak(curve, new(canonical)));
        Assert.False(AnimationImpulseDefinition.SupportsPeak(curve, new(invalid)));
        if (curve == AnimationImpulseCurve.SmoothRiseFall)
        {
            const float minimum = 1e-6f;
            const float maximum = 1f - 1e-6f;
            Assert.True(AnimationImpulseDefinition.SupportsPeak(curve, new(minimum)));
            Assert.True(AnimationImpulseDefinition.SupportsPeak(curve, new(maximum)));
            Assert.False(AnimationImpulseDefinition.SupportsPeak(curve, new(MathF.BitDecrement(minimum))));
            Assert.False(AnimationImpulseDefinition.SupportsPeak(curve, new(MathF.BitIncrement(maximum))));
        }
        Assert.False(AnimationImpulseDefinition.SupportsPeak((AnimationImpulseCurve)255, new(canonical)));
        Assert.Throws<ArgumentOutOfRangeException>(() => AnimationImpulseDefinition.CanonicalPeak((AnimationImpulseCurve)255));
        Assert.Throws<ArgumentOutOfRangeException>(() => PresentationDriverRules.ImpulseCurve(PresentationCurve.Linear));
        Assert.Throws<ArgumentOutOfRangeException>(() => PresentationDriverRules.ImpulseCurve((PresentationCurve)255));
        Assert.Throws<ArgumentOutOfRangeException>(() => PresentationDriverRules.ImpulseOverlap(PresentationOverlap.Replace));
        Assert.Throws<ArgumentOutOfRangeException>(() => PresentationDriverRules.ImpulseOverlap((PresentationOverlap)255));
    }

    [Fact]
    public void ImpulseStopRequiresExplicitCancel()
    {
        var batch = RuntimeTestServices.Animation.CreateBatch();
        var binding = new AnimationBinding(new(1), AnimationProperty.Opacity);
        var handle = batch.RegisterImpulses(binding,
            new(new(1f), AnimationImpulseCurve.LinearDecay, AnimationImpulseOverlap.Maximum, AnimationImpulseVisibility.AdvanceWhileHidden,
                AnimationClock.Simulation, AnimationImpulseTiming.EventTime, new(0f)),
            new(new AnimationOpacity(0f)), new(new AnimationOpacity(1f)));
        batch.EnqueueImpulse(handle, new(1), new(.5f), default);
        Assert.Throws<InvalidOperationException>(() => batch.StopPlayback(handle, AnimationStop.RestoreInitial, default));
        Assert.Equal(1, batch.ReadImpulses(handle).Pending);
        Assert.Equal(1, batch.Advance(1, default, AnimationTestTime.Seconds(.25)).Evaluated);
        Near(.375f, batch.Read(handle).Value.Opacity.Value);
        batch.CancelImpulses(handle);
        batch.Advance(2, default, AnimationTestTime.Seconds(.5));
        Assert.Equal(1UL, batch.ReadImpulses(handle).Cancelled);
        Assert.Equal(0f, batch.Read(handle).Value.Opacity.Value);
    }

    private static void Near(float expected, float value) =>
        Assert.InRange(value, expected - SampleAllowance, expected + SampleAllowance);

    public static TheoryData<PresentationProperty, AnimationProperty> PropertyCases => new()
    {
        { PresentationProperty.LocalX, AnimationProperty.LocalTranslation },
        { PresentationProperty.LocalY, AnimationProperty.LocalTranslation },
        { PresentationProperty.LocalZ, AnimationProperty.LocalTranslation },
        { PresentationProperty.LocalRotationZ, AnimationProperty.LocalRotationAngle },
        { PresentationProperty.UniformScale, AnimationProperty.UniformScale },
        { PresentationProperty.ScaleX, AnimationProperty.UniformScale },
        { PresentationProperty.ScaleY, AnimationProperty.UniformScale },
        { PresentationProperty.ScaleZ, AnimationProperty.UniformScale },
        { PresentationProperty.AlbedoRed, AnimationProperty.ColourRed },
        { PresentationProperty.AlbedoGreen, AnimationProperty.ColourGreen },
        { PresentationProperty.AlbedoBlue, AnimationProperty.ColourBlue },
        { PresentationProperty.EmissionRed, AnimationProperty.ColourRed },
        { PresentationProperty.EmissionGreen, AnimationProperty.ColourGreen },
        { PresentationProperty.EmissionBlue, AnimationProperty.ColourBlue },
        { PresentationProperty.Visible, AnimationProperty.ColourBlend }
    };

    [Theory, MemberData(nameof(PropertyCases))]
    public async Task EvaluatorIdentifiesAndMapsEachProperty(PresentationProperty property, AnimationProperty expected)
    {
        var pulley = ForDriver(PresentationDriver.CommittedWheelAngle);
        var from = expected == AnimationProperty.UniformScale ? 1f : 0f;
        var bounded = expected is not (AnimationProperty.LocalRotationAngle or AnimationProperty.LocalTranslation);
        var binding = pulley.Binding with
        {
            Property = property, From = from, To = from + 1f,
            Mapping = bounded ? PresentationValueMapping.ClampToEndpoints : PresentationValueMapping.Identity
        };
        var fixture = Installed(WithBinding(pulley.Entry, pulley.Index, binding), pulley.Index);
        Assert.Empty(Diagnostics(fixture, binding));
        var read = await Committed(fixture);
        var evaluator = Evaluator(fixture, WithGuide(read, fixture.Track, 0f));
        Assert.Equal(from, ReadSample(evaluator, fixture, Time(read)).Number);
        var moved = WithGuide(Next(read), fixture.Track, bounded ? from + .25f : .25f);
        evaluator.Accept(Response(moved, 2));
        var sample = ReadSample(evaluator, fixture, Time(moved));
        Assert.Equal(expected, sample.Property);
        Near(from + .25f, sample.Number);
    }

    private static PhysicalTime Time(WorkshopRead read) => new(checked(read.Tick.Value * 4));
    private static WorkshopRead Next(WorkshopRead read) =>
        read with { Tick = new(read.Tick.Value + 1), PhysicalRevision = new(read.PhysicalRevision.Value + 1) };

    private static WorkshopResponse Response(WorkshopRead read, ulong publication) =>
        new(default, WorkshopResponseKind.Read, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Running, read, new(101, 206), new(publication), new(1), new(1), new(read.Tick.Value));

    private static WorkshopDeclaredPresentation Evaluator(Fixture fixture, WorkshopRead read) =>
        new(RuntimeTestServices.Animation, fixture.Scene, Response(read, 1));

    private static AnimationValue ReadSample(WorkshopDeclaredPresentation evaluator, Fixture fixture, PhysicalTime time) =>
        Assert.Single(evaluator.Advance(time), row => row.Target == fixture.Track.Target && row.Owner == fixture.Track.Owner &&
            row.Binding == fixture.Index).Value;

    private static async Task<WorkshopRead> Committed(Fixture fixture)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(fixture.Construction.Settings);
        using var scope = DeclaredPhysics.Scoped([fixture.Entry]);
        await harness.Require(WorkshopCommandKind.Construct, fixture.Construction);
        await harness.Run();
        await harness.Advance(2);
        return harness.Committed;
    }

    private static WorkshopRead WithGuide(WorkshopRead read, CompiledPresentationTrack track, float angle)
    {
        var p = read.Presentation;
        var guides = p.Guides.ToArray();
        var selected = Array.FindIndex(guides, item => item.Guide == track.Guide);
        Assert.True(selected >= 0);
        guides[selected] = guides[selected] with { Angle = angle };
        return read with { Presentation = new(p.Actuators, p.Loads, p.Logic, p.Ropes, guides, p.Surfaces, p.Transmissions, p.Retentions) };
    }

    [Theory, MemberData(nameof(PropertyCases))]
    public void NativeNodeWritesEachProperty(PresentationProperty property, AnimationProperty channel)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var entry = DeclaredPhysics.Entries.Values.OrderBy(candidate => candidate.Metadata.Id, StringComparer.Ordinal)
            .FirstOrDefault(candidate => candidate.Presentation.Bindings.Any(binding => binding.Property == property));
        if (entry is null)
        {
            // These three properties have no indexed authored writer in the catalogue.
            Assert.Contains(property, new[] { PresentationProperty.LocalZ, PresentationProperty.ScaleY, PresentationProperty.ScaleZ });
            var pulley = DeclaredPhysics.Of(new("pulley"));
            var from = channel == AnimationProperty.UniformScale ? 1f : 0f;
            entry = WithBinding(pulley, 0, pulley.Presentation.Bindings[0] with
            {
                Property = property, From = from, To = from + 1f, Mapping = PresentationValueMapping.ClampToEndpoints
            });
            Assert.Empty(Diagnostics(entry));
            registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        }

        var index = Array.FindIndex(entry.Presentation.Bindings.ToArray(), binding => binding.Property == property);
        var path = entry.Presentation.Bindings[index].Node;
        var part = registry.Create(new PartId(entry.Metadata.Id));
        var sibling = registry.Create(new PartId(entry.Metadata.Id));
        godot.Tree.Root.AddChild(part);
        godot.Tree.Root.AddChild(sibling);
        try
        {
            var target = part.GetNode<Node3D>(path);
            var other = sibling.GetNode<Node3D>(path);
            target.Position = new(1f, 2f, 3f);
            target.Rotation = new(.125f, -.25f, 0f);
            target.Scale = new(1f, 2f, 3f);
            var before = NativeState.Capture(target);
            var siblingBefore = NativeState.Capture(other);
            var incompatible = channel == AnimationProperty.Opacity ? AnimationProperty.ColourBlend : AnimationProperty.Opacity;
            Assert.Throws<ArgumentException>(() => part.ApplyDeclaredProperty(index, AnimationValue.FromScalar(incompatible, .75f)));
            Assert.Equal(before, NativeState.Capture(target));

            part.ApplyDeclaredProperty(index, AnimationValue.FromScalar(channel, .75f));
            var expected = before.With(property, .75f);
            var observed = NativeState.Capture(target);
            // Godot extracts Euler angles and scale from the same transformed basis. Allow .001 rad
            // and .0001 scale for that local conversion. All components are observed: a missing write
            // or a .75 value spilling to another axis differs by at least .25 in that component.
            AssertComponents(expected.Rotation, observed.Rotation, .001f);
            AssertComponents(expected.Scale, observed.Scale, .0001f);
            Assert.Equal(expected with { Rotation = observed.Rotation, Scale = observed.Scale }, observed);
            Assert.Equal(siblingBefore, NativeState.Capture(other));
            if (property == PresentationProperty.Visible)
            {
                part.ApplyDeclaredProperty(index, new(new AnimationColourBlend(.49f)));
                Assert.False(target.Visible);
                part.ApplyDeclaredProperty(index, new(new AnimationColourBlend(.5f)));
                Assert.True(target.Visible);
            }
        }
        finally
        {
            sibling.Free();
            part.Free();
        }
    }

    private static void AssertComponents(Vector3 expected, Vector3 observed, float allowance)
    {
        Assert.InRange(observed.X, expected.X - allowance, expected.X + allowance);
        Assert.InRange(observed.Y, expected.Y - allowance, expected.Y + allowance);
        Assert.InRange(observed.Z, expected.Z - allowance, expected.Z + allowance);
    }

    private readonly record struct NativeState(Vector3 Position, Vector3 Rotation, Vector3 Scale, bool Visible,
        Color Albedo, Color Emission, bool EmissionEnabled)
    {
        public static NativeState Capture(Node3D node)
        {
            var material = (node as MeshInstance3D)?.MaterialOverride as StandardMaterial3D;
            return new(node.Position, node.Rotation, node.Scale, node.Visible, material?.AlbedoColor ?? default,
                material?.Emission ?? default, material?.EmissionEnabled ?? false);
        }

        public NativeState With(PresentationProperty property, float value) => property switch
        {
            PresentationProperty.LocalX => this with { Position = new(value, Position.Y, Position.Z) },
            PresentationProperty.LocalY => this with { Position = new(Position.X, value, Position.Z) },
            PresentationProperty.LocalZ => this with { Position = new(Position.X, Position.Y, value) },
            PresentationProperty.LocalRotationZ => this with { Rotation = new(Rotation.X, Rotation.Y, value) },
            PresentationProperty.UniformScale => this with { Scale = new(value, value, value) },
            PresentationProperty.ScaleX => this with { Scale = new(value, Scale.Y, Scale.Z) },
            PresentationProperty.ScaleY => this with { Scale = new(Scale.X, value, Scale.Z) },
            PresentationProperty.ScaleZ => this with { Scale = new(Scale.X, Scale.Y, value) },
            PresentationProperty.AlbedoRed => this with { Albedo = new(value, Albedo.G, Albedo.B, Albedo.A) },
            PresentationProperty.AlbedoGreen => this with { Albedo = new(Albedo.R, value, Albedo.B, Albedo.A) },
            PresentationProperty.AlbedoBlue => this with { Albedo = new(Albedo.R, Albedo.G, value, Albedo.A) },
            PresentationProperty.EmissionRed => this with { Emission = new(value, Emission.G, Emission.B, Emission.A), EmissionEnabled = true },
            PresentationProperty.EmissionGreen => this with { Emission = new(Emission.R, value, Emission.B, Emission.A), EmissionEnabled = true },
            PresentationProperty.EmissionBlue => this with { Emission = new(Emission.R, Emission.G, value, Emission.A), EmissionEnabled = true },
            PresentationProperty.Visible => this with { Visible = true },
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
    }

    [Theory]
    [InlineData(0f, PresentationCurve.Linear, 1f, 1f)]
    [InlineData(1f, PresentationCurve.Linear, .25f, .75f)]
    [InlineData(1f, PresentationCurve.SmoothStep, .103515625f, .896484375f)]
    [InlineData(1f, PresentationCurve.CubicSmoothStep, .15625f, .84375f)]
    public async Task TimedAndFollowCurvesProduceCanonicalSamples(float duration, PresentationCurve curve, float quarter, float threeQuarters)
    {
        var battery = ForDriver(PresentationDriver.CommittedSupply);
        var binding = battery.Binding with { Property = PresentationProperty.LocalX, From = 0f, To = 1f, Duration = duration, Curve = curve };
        var fixture = Installed(WithBinding(battery.Entry, battery.Index, binding), battery.Index);
        var read = await Committed(fixture);
        var source = Assert.Single(Enumerable.Range(0, read.Electrical.Count).Select(index => read.Electrical[index]));
        Assert.Equal(fixture.Track.Source, source.Id);
        var disabled = read with { Electrical = new([source with { Enabled = ElectricalEnable.Disabled }]) };
        var evaluator = Evaluator(fixture, disabled);
        Assert.Equal(0f, ReadSample(evaluator, fixture, Time(disabled)).Number);
        var enabled = Next(read);
        evaluator.Accept(Response(enabled, 2));
        var start = Time(enabled).Ordinal;
        Near(quarter, ReadSample(evaluator, fixture, new(start + 120)).Number);
        Near(threeQuarters, ReadSample(evaluator, fixture, new(start + 360)).Number);
        Assert.Equal(1f, ReadSample(evaluator, fixture, new(start + 480)).Number);
        if (duration == 0f) await CheckFollow();
    }

    private static async Task CheckFollow()
    {
        var pulley = ForDriver(PresentationDriver.CommittedWheelAngle);
        var binding = pulley.Binding with
        {
            Mapping = PresentationValueMapping.ClampToEndpoints, Curve = PresentationCurve.ExponentialFollow, Response = 4f
        };
        var fixture = Installed(WithBinding(pulley.Entry, pulley.Index, binding), pulley.Index);
        var read = await Committed(fixture);
        var evaluator = Evaluator(fixture, WithGuide(read, fixture.Track, 0f));
        Assert.Equal(0f, ReadSample(evaluator, fixture, Time(read)).Number);
        var changed = WithGuide(Next(read), fixture.Track, 1f);
        evaluator.Accept(Response(changed, 2));
        Assert.Equal(0f, ReadSample(evaluator, fixture, Time(changed)).Number);
        Near(1f - MathF.Exp(-1f), ReadSample(evaluator, fixture, new(Time(changed).Ordinal + 120)).Number);
    }

    [Theory]
    [InlineData(PresentationCurve.SmoothStep, .103515625f)]
    [InlineData(PresentationCurve.CubicSmoothStep, .15625f)]
    public async Task EventClipsUseOccurrenceTime(PresentationCurve curve, float quarter)
    {
        var receiver = DeclaredPhysics.Of(new("basket"));
        var binding = receiver.Presentation.Bindings[0] with
        {
            Property = PresentationProperty.LocalX, Curve = curve, From = 0f, To = 1f, Duration = 1f
        };
        var fixture = Installed(WithBinding(receiver, 0, binding), 0);
        var read = await Committed(fixture);
        var trigger = Evaluator(fixture, read);
        var control = Evaluator(fixture, read);
        var instant = (uint)Time(read).Ordinal + 48;
        trigger.AcceptEvents(new(read.Epoch.Value, 0,
            [new(1, read.Tick.Value + 12, SimulationEventKind.Captured, new(fixture.Track.Owner.Value), 2, instant, .5f, 0f, 0, 0)]),
            Projection(read));
        Assert.Equal(0f, ReadSample(trigger, fixture, new(instant)).Number);
        Near(quarter, ReadSample(trigger, fixture, new(instant + 120, .5f)).Number);
        Assert.Equal(0f, ReadSample(control, fixture, new(instant + 120, .5f)).Number);
        Assert.Equal(1f, ReadSample(trigger, fixture, new(instant + 500)).Number);
    }

    private static WorkshopWorldProjection Projection(WorkshopRead read) =>
        new(read.Epoch, new(1), new(0), WorldPlayback.Running);

    [Theory]
    [InlineData(PresentationDriver.CommittedActuatorState, .625f)]
    [InlineData(PresentationDriver.CommittedPrismaticPhase, .75f)]
    public async Task AdditionalDiscreteRoutesUseTheirDeclaredState(PresentationDriver driver, float expected)
    {
        var original = ForDriver(driver);
        var binding = original.Binding with { From = 0f, To = 1f };
        binding = driver == PresentationDriver.CommittedActuatorState
            ? binding with { StateValues = new(.125f, .625f, .875f) }
            : binding with { PrismaticValues = new(.25f, .75f, .5f, .625f, .375f, .125f) };
        var fixture = Installed(WithBinding(original.Entry, original.Index, binding), original.Index);
        var read = await Committed(fixture);
        var evaluator = Evaluator(fixture, read);
        Near(.125f, ReadSample(evaluator, fixture, Time(read)).Number);
        var p = read.Presentation;
        var changed = p.Actuators.ToArray().Select(row => row.Drive == fixture.Track.Actuator ? row with
        {
            SupplyClosed = true, MovingContact = false,
            Motor = row.Motor is { } motor ? motor with { Phase = PrismaticDrivePhase.Positive, Holding = false } : null
        } : row).ToArray();
        var next = Next(read) with { Presentation = new(changed, p.Loads, p.Logic, p.Ropes, p.Guides, p.Surfaces, p.Transmissions, p.Retentions) };
        evaluator.Accept(Response(next, 2));
        Near(expected, ReadSample(evaluator, fixture, Time(next)).Number);
    }

    private static Fixture IntegrityFixture(bool sibling)
    {
        var balloon = DeclaredPhysics.Of(new("balloon"));
        var bindings = balloon.Presentation.Bindings.ToList();
        bindings.Add(new("Envelope", PresentationProperty.LocalX, PresentationDriver.Event, PresentationValueMapping.Identity,
            0f, 1f, PresentationCurve.SmoothStep, 1f, PresentationOverlap.Replace, 0f,
            Event: SimulationEventKind.IntegrityBroken, Integrity: new(1)));
        return Installed(balloon with { Presentation = balloon.Presentation with { Bindings = bindings } }, bindings.Count - 1, sibling);
    }

    [Fact]
    public async Task IntegrityCueSelectsExactObserver()
    {
        var fixture = IntegrityFixture(true);
        Assert.Empty(Diagnostics(fixture, fixture.Binding));
        await using var harness = await WorkshopIntegrationHarness.Initialized(fixture.Construction.Settings);
        using var scope = DeclaredPhysics.Scoped([fixture.Entry]);
        await harness.Require(WorkshopCommandKind.Construct, fixture.Construction);
        await harness.Run();
        await harness.Advance(2);
        var read = harness.Committed;
        var evaluator = Assert.IsType<WorkshopDeclaredPresentation>(harness.Presentation);
        var foreign = Assert.Single(fixture.Scene.Physics.IntegrityObservers.ToArray(), row => row.Id != fixture.Track.Integrity);
        var tick = read.Tick.Value + 1;
        var at = checked((uint)(tick * 4));
        var occurrence = new SimulationEventRecord(1, tick, SimulationEventKind.IntegrityBroken, new(foreign.Id.Value), 43, at, 0, 0, 1, 0);
        evaluator.AcceptEvents(new(read.Epoch.Value, 0, [occurrence]), Projection(read));
        Assert.Equal(0f, ReadSample(evaluator, fixture, new(at + 120)).Number);
        occurrence = occurrence with { Sequence = 2, Source = new(fixture.Track.Integrity.Value), Ordinal = at + 121 };
        evaluator.AcceptEvents(new(read.Epoch.Value, 0, [occurrence]), Projection(read));
        Near(.103515625f, ReadSample(evaluator, fixture, new(at + 241)).Number);
        Assert.Throws<ArgumentException>(() => evaluator.AcceptEvents(new(read.Epoch.Value, 0, [occurrence]), Projection(read)));
        await harness.Reset();
        var restored = harness.Committed;
        var reset = Assert.IsType<WorkshopDeclaredPresentation>(harness.Presentation);
        Assert.NotSame(evaluator, reset);
        Assert.NotEqual(read.Epoch, restored.Epoch);
        Assert.Throws<ArgumentException>(() => reset.AcceptEvents(new(read.Epoch.Value, 0, [occurrence]), Projection(restored)));
        Assert.Equal(0f, ReadSample(reset, fixture, Time(restored)).Number);
    }

    public static TheoryData<PresentationDriver, SimulationEventKind> ReferenceCases
    {
        get
        {
            var cases = new TheoryData<PresentationDriver, SimulationEventKind>();
            foreach (var (driver, _) in DriverRows)
                cases.Add(driver, driver == PresentationDriver.Event ? SimulationEventKind.Impact : SimulationEventKind.None);
            cases.Add(PresentationDriver.Event, SimulationEventKind.TriggerActivated);
            cases.Add(PresentationDriver.Event, SimulationEventKind.FiniteWorkReleased);
            cases.Add(PresentationDriver.Event, SimulationEventKind.IntegrityBroken);
            return cases;
        }
    }

    [Theory, MemberData(nameof(ReferenceCases))]
    public void AdmissionPreservesReferences(PresentationDriver driver, SimulationEventKind occurrence)
    {
        var fixture = occurrence switch
        {
            SimulationEventKind.TriggerActivated => EventFixture("clock", occurrence),
            SimulationEventKind.FiniteWorkReleased => EventFixture("cannon", occurrence),
            SimulationEventKind.IntegrityBroken => IntegrityFixture(true),
            _ => ForDriver(driver, sibling: true)
        };
        Assert.Empty(Diagnostics(fixture, fixture.Binding));
        _ = Recreate(fixture, fixture.Track);
        var sibling = Assert.Single(fixture.Scene.Presentation, row => row.Owner == new GpuBodyId(2) && row.Binding == fixture.Index);

        switch (driver)
        {
            case PresentationDriver.CommittedActivation:
            case PresentationDriver.CommittedCount:
            case PresentationDriver.CommittedOscillatorPhase:
            case PresentationDriver.CommittedTimerProgress:
            case PresentationDriver.CommittedTimerRemaining:
            case PresentationDriver.CommittedTimerActive:
            case PresentationDriver.CommittedTimerPhase:
            case PresentationDriver.CommittedContactLoadPhase:
                CheckSignalReference(fixture, sibling, driver, occurrence);
                break;
            case PresentationDriver.CommittedElectricalSocket:
                RefuseLocal(fixture, fixture.Binding with { Socket = null }, "Presentation.Socket", "SupplyGraph.Presentation.Socket");
                RefuseLocal(fixture, fixture.Binding with { Socket = new PortId("Tie") }, "Presentation.Socket", "SupplyGraph.Presentation.Socket");
                Reject(fixture, fixture.Track with { SupplyNode = default });
                Reject(fixture, fixture.Track with { SupplyNode = sibling.SupplyNode });
                Reject(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Socket = null } });
                Reject(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Socket = new CompiledSupplySocket((SupplyTerminal)255, 0) } });
                // An input position past the node's declared inputs, and a position on a terminal that has none, are refused.
                Reject(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Socket = new CompiledSupplySocket(SupplyTerminal.Input, 2) } });
                Reject(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Socket = new CompiledSupplySocket(SupplyTerminal.Output, 1) } });
                _ = Recreate(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Socket = new CompiledSupplySocket(SupplyTerminal.Input, 1) } });
                break;
            case PresentationDriver.CommittedContactClosed:
                RefuseLocal(fixture, fixture.Binding with { SupplyNode = null }, "SupplyGraph.Presentation.Source");
                RefuseLocal(fixture, fixture.Binding with { SupplyNode = new("missing") }, "SupplyGraph.Presentation.Contact");
                Reject(fixture, fixture.Track with { SupplyNode = default });
                Reject(fixture, fixture.Track with { SupplyNode = sibling.SupplyNode });
                break;
            case PresentationDriver.CommittedSupply:
            case PresentationDriver.CommittedCharge:
                RefuseLocal(fixture, fixture.Binding with { SupplyNode = null }, "SupplyGraph.Presentation.Source");
                RefuseLocal(fixture, fixture.Binding with { SupplyNode = new("missing") }, "SupplyGraph.Presentation.Source");
                Reject(fixture, fixture.Track with { Source = default });
                Reject(fixture, fixture.Track with { Source = sibling.Source });
                Reject(fixture, fixture.Track with { SourceCapacity = fixture.Track.SourceCapacity + 1f });
                break;
            case PresentationDriver.CommittedWheelAngle:
                RefuseLocal(fixture, fixture.Binding with { GuidePort = null }, "Presentation.GuidePort");
                RefuseLocal(fixture, fixture.Binding with { SupplyNode = new("forbidden") }, "SupplyGraph.Presentation.Source");
                RefuseLocal(fixture, fixture.Binding with { GuidePort = new PortId("ActivationIn") }, "Presentation.GuidePort");
                Reject(fixture, fixture.Track with { Guide = default });
                Reject(fixture, fixture.Track with { Guide = sibling.Guide });
                break;
            case PresentationDriver.CommittedSurfaceDeflection:
                Assert.Contains(Domain("Presentation.CompliantSurface"), Diagnostics(fixture.Entry with
                {
                    Mechanical = fixture.Entry.Mechanical! with { CompliantSurface = null }
                }));
                // The dedicated exact-frame and wire test covers the noncompliant sibling within one package.
                Reject(fixture, fixture.Track with { Owner = new(ulong.MaxValue) });
                break;
            case PresentationDriver.CommittedFlowSpeed:
                RefuseLocal(fixture, fixture.Binding with { Airflow = null }, "Presentation.Airflow");
                RefuseLocal(fixture, fixture.Binding with { Airflow = new(0) }, "Presentation.Airflow");
                Reject(fixture, fixture.Track with { Airflow = default });
                Reject(fixture, fixture.Track with { Airflow = sibling.Airflow });
                break;
            case PresentationDriver.CommittedGasRadius:
                RefuseLocal(fixture, fixture.Binding with { GasShape = null }, "Presentation.GasShape");
                RefuseLocal(fixture, fixture.Binding with { GasShape = new(new(10), new(10)) }, "Presentation.GasShape");
                Reject(fixture, fixture.Track with { GasShape = default });
                Reject(fixture, fixture.Track with { GasShape = sibling.GasShape });
                break;
            case PresentationDriver.CommittedFiniteWorkState:
                CheckWorkReference(fixture, sibling, isEvent: false);
                break;
            case PresentationDriver.CommittedStoredFraction:
                RefuseLocal(fixture, fixture.Binding with { Store = null }, "Presentation.Store");
                RefuseLocal(fixture, fixture.Binding with { Store = new(0) }, "Presentation.Store");
                Reject(fixture, fixture.Track with { Store = default });
                Reject(fixture, fixture.Track with { Store = sibling.Store });
                break;
            case PresentationDriver.CommittedRetentionReleased:
                RefuseLocal(fixture, fixture.Binding with { Retention = null }, "Presentation.Retention");
                RefuseLocal(fixture, fixture.Binding with { Retention = new(0) }, "Presentation.Retention");
                Reject(fixture, fixture.Track with { Retention = default });
                Reject(fixture, fixture.Track with { Retention = sibling.Retention });
                break;
            case PresentationDriver.CommittedTransmissionClosure:
            case PresentationDriver.CommittedTransmissionPhase:
                RefuseLocal(fixture, fixture.Binding with { Transmission = null }, "Presentation.Transmission");
                RefuseLocal(fixture, fixture.Binding with { Transmission = new(0) }, "Presentation.Transmission");
                Reject(fixture, fixture.Track with { Transmission = default });
                Reject(fixture, fixture.Track with { Transmission = sibling.Transmission });
                break;
            case PresentationDriver.CommittedActuatorDrive:
            case PresentationDriver.CommittedActuatorState:
            case PresentationDriver.CommittedRevoluteAngle:
            case PresentationDriver.CommittedPrismaticPhase:
                RefuseLocal(fixture, fixture.Binding with { Actuator = null }, "Presentation.Actuator");
                RefuseLocal(fixture, fixture.Binding with { Actuator = new(CoordinateKind.Revolute, -1) }, "Presentation.Actuator");
                Reject(fixture, fixture.Track with { Actuator = null });
                Reject(fixture, fixture.Track with { Actuator = sibling.Actuator });
                break;
            case PresentationDriver.Event:
                CheckEventReference(fixture, sibling, occurrence);
                break;
        }

        var alternatives = fixture.Scene.Presentation.Where(row => row.Owner == fixture.Track.Owner && row.Binding != fixture.Index);
        foreach (var source in alternatives)
            CheckForbiddenReference(fixture, source);
    }

    private static Fixture EventFixture(string id, SimulationEventKind occurrence)
    {
        var entry = DeclaredPhysics.Of(new(id));
        var index = Array.FindIndex(entry.Presentation.Bindings.ToArray(), binding => binding.Event == occurrence);
        if (occurrence == SimulationEventKind.FiniteWorkReleased)
        {
            var mechanical = entry.Mechanical!;
            var stores = mechanical.EnergyStores.Append(mechanical.EnergyStores[0] with { Id = new(2) }).ToArray();
            entry = entry with { Mechanical = mechanical with { EnergyStores = stores } };
        }
        return Installed(entry, index, sibling: true);
    }

    private static void RefuseLocal(Fixture fixture, PresentationBinding binding, params string[] paths) =>
        Assert.Equal(paths.Select(Domain).ToArray(), Diagnostics(fixture, binding));

    private static void CheckSignalReference(Fixture fixture, CompiledPresentationTrack sibling,
        PresentationDriver driver, SimulationEventKind occurrence)
    {
        var errors = new List<string> { "Presentation.SignalNode" };
        if (driver == PresentationDriver.CommittedOscillatorPhase) errors.Add("Presentation.Oscillator");
        if (driver == PresentationDriver.CommittedCount) errors.Add("Presentation.PulseCount");
        if (occurrence == SimulationEventKind.TriggerActivated) errors.Add("Presentation.Event");
        errors.Add("Signal.Presentation.Source");
        RefuseLocal(fixture, fixture.Binding with { SignalNode = null }, errors.ToArray());
        RefuseLocal(fixture, fixture.Binding with { SignalNode = new("absent") }, errors.ToArray());
        Reject(fixture, fixture.Track with { Activation = default });
        Reject(fixture, fixture.Track with { Activation = sibling.Activation });
        Reject(fixture, fixture.Track with { Activation = fixture.Track.Activation with { DurationTicks = fixture.Track.Activation.DurationTicks + 1 } });

        if (driver is not (PresentationDriver.CommittedCount or PresentationDriver.CommittedOscillatorPhase or PresentationDriver.CommittedActivation))
            return;
        var alternate = new SignalIndicatorDescriptor(new("alternate"));
        var signal = fixture.Entry.Signal!;
        var entry = fixture.Entry with { Signal = signal with { Nodes = signal.Nodes.Append(alternate).ToArray() } };
        var binding = fixture.Binding with { SignalNode = alternate.Id };
        entry = WithBinding(entry, fixture.Index, binding);
        if (driver == PresentationDriver.CommittedActivation)
        {
            Assert.Empty(Diagnostics(entry));
            var declared = Installed(entry, fixture.Index);
            Assert.NotEqual(fixture.Track.Activation.Id, declared.Track.Activation.Id);
            Assert.Equal(ActivationNodeKind.StickyFirstInput, declared.Track.Activation.Kind);
            _ = Recreate(declared, declared.Track);
        }
        else
        {
            var descriptor = driver == PresentationDriver.CommittedOscillatorPhase ? "Presentation.Oscillator" : "Presentation.PulseCount";
            Assert.Equal([Domain(descriptor), Domain("Signal.Presentation.Source")], Diagnostics(entry));
        }
    }

    private static void CheckWorkReference(Fixture fixture, CompiledPresentationTrack sibling, bool isEvent)
    {
        var errors = isEvent ? new[] { "Presentation.FiniteWork", "Presentation.Event" } : ["Presentation.FiniteWork"];
        RefuseLocal(fixture, fixture.Binding with { FiniteWork = null }, errors);
        RefuseLocal(fixture, fixture.Binding with { FiniteWork = new(0) }, errors);
        Reject(fixture, fixture.Track with { FiniteWork = default });
        Reject(fixture, fixture.Track with { FiniteWork = sibling.FiniteWork });
        Reject(fixture, fixture.Track with { Store = default });
        Reject(fixture, fixture.Track with { Store = sibling.Store });
        if (isEvent)
        {
            var other = Assert.Single(fixture.Scene.Physics.EnergyStores.ToArray(),
                row => row.Owner == fixture.Track.Owner && row.Id != fixture.Track.Store);
            Reject(fixture, fixture.Track with { Store = other.Id });
        }
    }

    private static void CheckEventReference(Fixture fixture, CompiledPresentationTrack sibling, SimulationEventKind occurrence)
    {
        if (occurrence == SimulationEventKind.TriggerActivated)
            CheckSignalReference(fixture, sibling, PresentationDriver.Event, occurrence);
        else if (occurrence == SimulationEventKind.FiniteWorkReleased)
            CheckWorkReference(fixture, sibling, isEvent: true);
        else if (occurrence == SimulationEventKind.IntegrityBroken)
        {
            RefuseLocal(fixture, fixture.Binding with { Integrity = null }, "Presentation.Integrity", "Presentation.Event");
            RefuseLocal(fixture, fixture.Binding with { Integrity = new(0) }, "Presentation.Integrity", "Presentation.Event");
            Reject(fixture, fixture.Track with { Integrity = default });
            Reject(fixture, fixture.Track with { Integrity = sibling.Integrity });
        }
        else
        {
            RefuseLocal(fixture, fixture.Binding with { Event = SimulationEventKind.None }, "Presentation.Event");
            RefuseLocal(fixture, fixture.Binding with { Event = SimulationEventKind.Captured }, "Presentation.Event");
            Reject(fixture, fixture.Track with { Declaration = fixture.Track.Declaration with { Event = SimulationEventKind.None } });
        }
    }

    private static void CheckForbiddenReference(Fixture fixture, CompiledPresentationTrack source)
    {
        var track = fixture.Track;
        var binding = fixture.Binding;
        var local = fixture.Entry.Presentation.Bindings[source.Binding];
        if (!binding.SignalNode.HasValue && local.SignalNode.HasValue)
        {
            RefuseLocal(fixture, binding with { SignalNode = local.SignalNode }, EventErrors(binding, "Presentation.SignalNode"));
            Reject(fixture, track with { Activation = source.Activation });
        }
        if (!binding.GuidePort.HasValue && local.GuidePort.HasValue)
        {
            RefuseLocal(fixture, binding with { GuidePort = local.GuidePort }, "Presentation.GuidePort");
            Reject(fixture, track with { Guide = source.Guide });
        }
        if (!binding.Socket.HasValue && local.Socket.HasValue)
        {
            RefuseLocal(fixture, binding with { Socket = local.Socket }, "Presentation.Socket");
            Reject(fixture, track with { SupplyNode = source.SupplyNode });
            Reject(fixture, track with { Declaration = track.Declaration with { Socket = source.Declaration.Socket } });
        }
        if (!binding.SupplyNode.HasValue && local.SupplyNode.HasValue)
        {
            RefuseLocal(fixture, binding with { SupplyNode = local.SupplyNode }, "SupplyGraph.Presentation.Source");
            Reject(fixture, track with { Source = source.Source });
            Reject(fixture, track with { SourceCapacity = source.SourceCapacity });
        }
        if (!binding.Airflow.HasValue && local.Airflow.HasValue)
        {
            RefuseLocal(fixture, binding with { Airflow = local.Airflow }, "Presentation.Airflow");
            Reject(fixture, track with { Airflow = source.Airflow });
        }
        if (!binding.GasShape.HasValue && local.GasShape.HasValue)
        {
            RefuseLocal(fixture, binding with { GasShape = local.GasShape }, "Presentation.GasShape");
            Reject(fixture, track with { GasShape = source.GasShape });
        }
        if (!binding.Integrity.HasValue && local.Integrity.HasValue)
        {
            RefuseLocal(fixture, binding with { Integrity = local.Integrity }, EventErrors(binding, "Presentation.Integrity"));
            Reject(fixture, track with { Integrity = source.Integrity });
        }
        if (!binding.FiniteWork.HasValue && local.FiniteWork.HasValue)
        {
            RefuseLocal(fixture, binding with { FiniteWork = local.FiniteWork }, EventErrors(binding, "Presentation.FiniteWork"));
            Reject(fixture, track with { FiniteWork = source.FiniteWork });
        }
        if (!binding.Store.HasValue && local.Store.HasValue)
        {
            RefuseLocal(fixture, binding with { Store = local.Store }, "Presentation.Store");
            if (track.Store.Value == 0) Reject(fixture, track with { Store = source.Store });
        }
        if (!binding.Retention.HasValue && local.Retention.HasValue)
        {
            RefuseLocal(fixture, binding with { Retention = local.Retention }, "Presentation.Retention");
            Reject(fixture, track with { Retention = source.Retention });
        }
        if (!binding.Transmission.HasValue && local.Transmission.HasValue)
        {
            RefuseLocal(fixture, binding with { Transmission = local.Transmission }, "Presentation.Transmission");
            Reject(fixture, track with { Transmission = source.Transmission });
        }
        if (!binding.Actuator.HasValue && local.Actuator.HasValue)
        {
            // The same local hinge can be a valid passive angle source while a drive binding requires a powered hinge.
            var errors = Diagnostics(fixture, binding with { Actuator = local.Actuator });
            Assert.Contains(Domain("Presentation.Actuator"), errors);
            Assert.All(errors, error => Assert.Equal(Domain("Presentation.Actuator"), error));
            Reject(fixture, track with { Actuator = source.Actuator });
        }
    }

    private static string[] EventErrors(PresentationBinding binding, string field) =>
        binding.Event == SimulationEventKind.None ? [field] : [field, "Presentation.Event"];

    [Theory]
    [InlineData(PresentationDriver.CommittedActuatorDrive)]
    [InlineData(PresentationDriver.CommittedActuatorState)]
    public async Task CompiledActuatorTrackRequiresAnOwnedJoint(PresentationDriver driver)
    {
        var clutch = DeclaredPhysics.Of(new("clutch"));
        var mechanical = clutch.Mechanical!;
        var hinges = mechanical.Hinges.ToArray();
        var coordinate = new CoordinateReference(CoordinateKind.Revolute, 0);
        hinges[0] = hinges[0] with { Drive = new(MechanicalValue.Fixed(2f), MechanicalValue.Fixed(1f), MechanicalValue.Fixed(2f)) };
        var electrical = clutch.Electrical!;
        var graph = electrical.SupplyGraph!;
        var consumer = Assert.IsType<SupplyConsumerDescriptor>(Assert.Single(graph.Nodes));
        var binding = clutch.Presentation.Bindings[0] with
        {
            Driver = driver, Actuator = coordinate, Transmission = null,
            Mapping = driver == PresentationDriver.CommittedActuatorState ? PresentationValueMapping.StateValues : PresentationValueMapping.Identity,
            StateValues = driver == PresentationDriver.CommittedActuatorState ? new(0f, .5f, 1f) : null
        };
        var composition = WithBinding(clutch with
        {
            Mechanical = mechanical with { Hinges = hinges },
            Electrical = electrical with
            {
                SupplyGraph = graph with { Nodes = [consumer with { Targets = consumer.Targets.Append(new SupplyDriveTarget(coordinate)).ToArray() }] }
            }
        }, 0, binding);
        Assert.Empty(Diagnostics(composition));
        var fixture = Installed(composition, 0);
        var owner = Assert.Single(fixture.Scene.Physics.SupplyGraph.Nodes.ToArray(), row => row.Owner == fixture.Track.Owner);
        var accepted = Assert.Single(owner.Consumers, item => item.Kind == SupplyConsumerKind.RevoluteDrive);
        var transmission = Assert.Single(owner.Consumers, item => item.Kind == SupplyConsumerKind.MechanicalTransmission);
        Assert.Equal(accepted, fixture.Track.Actuator);
        _ = Recreate(fixture, fixture.Track);
        var read = await Committed(fixture);
        var evaluator = Evaluator(fixture, read);
        Near(binding.From, ReadSample(evaluator, fixture, Time(read)).Number);
        Reject(fixture, fixture.Track with { Actuator = transmission });
    }

    public enum ScaleWriterCase
    {
        Disjoint, UniformOverlap, Choice, DuplicateOption, ParameterOverlap, ParameterPair, ParameterDisjoint, MixedDisjoint
    }

    [Theory]
    [InlineData(ScaleWriterCase.Disjoint)]
    [InlineData(ScaleWriterCase.UniformOverlap)]
    [InlineData(ScaleWriterCase.Choice)]
    [InlineData(ScaleWriterCase.DuplicateOption)]
    [InlineData(ScaleWriterCase.ParameterOverlap)]
    [InlineData(ScaleWriterCase.ParameterPair)]
    [InlineData(ScaleWriterCase.ParameterDisjoint)]
    [InlineData(ScaleWriterCase.MixedDisjoint)]
    public async Task EffectiveScaleWriterSelection(ScaleWriterCase scenario)
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var original = Assert.Single(pulley.Presentation.Bindings);
        var parameter = new ParameterDescriptor("writer_choice", "Writer choice", ParameterUnit.None, ParameterKind.Choice, 0, 1, 0, ["Uniform", "Axes"]);
        PresentationBinding Scale(PresentationProperty property, float scale, int? option = null) =>
            original with { Property = property, From = scale, To = scale + 1f, Mapping = PresentationValueMapping.ClampToEndpoints,
                Selection = option is { } value ? new(new(parameter.Key), value) : null };
        var bindings = scenario switch
        {
            ScaleWriterCase.Disjoint => [Scale(PresentationProperty.ScaleX, 2), Scale(PresentationProperty.ScaleY, 3)],
            ScaleWriterCase.UniformOverlap => [Scale(PresentationProperty.UniformScale, 2), Scale(PresentationProperty.ScaleY, 3)],
            ScaleWriterCase.Choice => new[] { Scale(PresentationProperty.UniformScale, 2, 0), Scale(PresentationProperty.ScaleX, 3, 1),
                Scale(PresentationProperty.ScaleY, 4, 1), Scale(PresentationProperty.ScaleZ, 5, 1) },
            ScaleWriterCase.DuplicateOption => [Scale(PresentationProperty.UniformScale, 2, 0), Scale(PresentationProperty.UniformScale, 3, 1),
                Scale(PresentationProperty.ScaleZ, 4, 1)],
            ScaleWriterCase.ParameterOverlap => [Scale(PresentationProperty.UniformScale, 2)],
            ScaleWriterCase.MixedDisjoint => [Scale(PresentationProperty.ScaleX, 2)],
            ScaleWriterCase.ParameterPair or ScaleWriterCase.ParameterDisjoint => [],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters = [parameter] },
            Presentation = pulley.Presentation with
            {
                Bindings = bindings,
                Parameters = scenario switch
                {
                    ScaleWriterCase.ParameterOverlap => [new(original.Node, PresentationProperty.ScaleX, parameter.Key, 1, 1)],
                    ScaleWriterCase.ParameterPair => [new(original.Node, PresentationProperty.UniformScale, parameter.Key, 1, 2),
                        new(original.Node, PresentationProperty.ScaleY, parameter.Key, 1, 3)],
                    ScaleWriterCase.ParameterDisjoint => [new(original.Node, PresentationProperty.ScaleX, parameter.Key, 1, 2),
                        new(original.Node, PresentationProperty.ScaleY, parameter.Key, 1, 3)],
                    ScaleWriterCase.MixedDisjoint => [new(original.Node, PresentationProperty.ScaleY, parameter.Key, 1, 3)],
                    _ => []
                }
            }
        };
        foreach (var authored in BothWriterOrders(entry))
        {
            if (scenario is ScaleWriterCase.Disjoint or ScaleWriterCase.Choice or ScaleWriterCase.ParameterDisjoint or ScaleWriterCase.MixedDisjoint)
                Assert.Empty(Diagnostics(authored));
            else
                Assert.Equal([(BundleErrorCode.UnresolvedReference, "Presentation.Selection")], Diagnostics(authored));

            if (scenario == ScaleWriterCase.Choice)
                await CheckSelectedScaleWriters(authored, original.Node, parameter.Key);
        }
    }

    private static IEnumerable<BundleEntry> BothWriterOrders(BundleEntry entry)
    {
        yield return entry;
        yield return entry with { Presentation = entry.Presentation with
        {
            Bindings = entry.Presentation.Bindings.Reverse().ToArray(),
            Parameters = entry.Presentation.Parameters.Reverse().ToArray()
        } };
    }

    private async Task CheckSelectedScaleWriters(BundleEntry entry, string nodePath, string choice)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var id = new PartId(entry.Metadata.Id);
        var part = registry.Create(id);
        godot.Tree.Root.AddChild(part);
        try
        {
            var target = part.GetNode<Node3D>(nodePath);
            AssertComponents(new(2, 2, 2), target.Scale, .0001f);
            foreach (var option in new[] { 1, 0 })
            {
                await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
                using var scope = DeclaredPhysics.Scoped([entry]);
                var instance = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0, 4, 0, 0, 0, 0, 1,
                    new([new(new(choice), option)]));
                var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(instance));
                await harness.Require(WorkshopCommandKind.Construct, construction);
                await harness.Run();
                var expectedIds = Enumerable.Range(0, entry.Presentation.Bindings.Count)
                    .Where(index => entry.Presentation.Bindings[index].Selection!.Value.Option == option).ToArray();
                Assert.Equal(expectedIds, harness.Simulation.Scene.Presentation.Select(track => track.Binding));

                part.ApplyPresentationParameters(new Dictionary<string, float> { [choice] = option });
                var expected = option == 0 ? new Vector3(2, 2, 2) : new Vector3(3, 4, 5);
                AssertComponents(expected, target.Scale, .0001f);
                var evaluator = Assert.IsType<WorkshopDeclaredPresentation>(harness.Presentation);
                var moved = WithGuide(Next(harness.Committed), harness.Simulation.Scene.Presentation[0], 6f);
                evaluator.Accept(evaluator.Endpoint with { Read = moved, Publication = new(evaluator.Endpoint.Publication.Value + 1) });
                var samples = evaluator.Advance(Time(moved));
                Assert.Equal(expectedIds, samples.Select(sample => sample.Binding));
                foreach (var sample in samples)
                    part.ApplyDeclaredProperty(sample.Binding, sample.Value);
                var live = expected + Vector3.One;
                AssertComponents(live, target.Scale, .0001f);

                part.ApplyPresentationParameters(new Dictionary<string, float> { [choice] = option });
                var inactive = Enumerable.Range(0, entry.Presentation.Bindings.Count).First(index => !expectedIds.Contains(index));
                Assert.Equal("Unowned declared property.", Assert.Throws<ArgumentException>(() =>
                    part.ApplyDeclaredProperty(inactive, new(new AnimationScale(7)))).Message);
                AssertComponents(live, target.Scale, .0001f);
                // Leave the first selection live so changing to the second must initialize its new owners.
                if (option == 1) continue;
                await harness.Reset();
                part.ResetPhysicalVisuals();
                AssertComponents(expected, target.Scale, .0001f);
            }
        }
        finally
        {
            part.Free();
        }
    }

    public enum AliasWriters { ParameterPair, MixedPair, CommittedPair, Disjoint }

    [Theory]
    [InlineData(AliasWriters.ParameterPair)]
    [InlineData(AliasWriters.MixedPair)]
    [InlineData(AliasWriters.CommittedPair)]
    [InlineData(AliasWriters.Disjoint)]
    public void ResolvedNativeAliasesRespectEffectiveWriters(AliasWriters scenario)
    {
        const string node = "Visual/Wheel";
        const string alias = "Visual/../Visual/Wheel";
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var original = Assert.Single(pulley.Presentation.Bindings);
        var parameter = new ParameterDescriptor("resize_probe", "Resize probe", ParameterUnit.None, ParameterKind.Real, 1f, 4f, 2f, []);
        PresentationBinding Scale(string path, PresentationProperty property) =>
            original with { Node = path, Property = property, From = 3, To = 4, Mapping = PresentationValueMapping.ClampToEndpoints };
        var bindings = scenario switch
        {
            AliasWriters.ParameterPair => [original],
            AliasWriters.MixedPair => [Scale(node, PresentationProperty.UniformScale)],
            AliasWriters.CommittedPair => new[] { Scale(node, PresentationProperty.UniformScale), Scale(alias, PresentationProperty.ScaleY) },
            AliasWriters.Disjoint => [Scale(node, PresentationProperty.ScaleX)],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };
        var parameterWrites = scenario switch
        {
            AliasWriters.ParameterPair => new[] { new PresentationParameterBinding(node, PresentationProperty.UniformScale, parameter.Key, 1f, 0f),
                new PresentationParameterBinding(alias, PresentationProperty.ScaleY, parameter.Key, 1f, 1f) },
            AliasWriters.MixedPair or AliasWriters.Disjoint => [new(alias, PresentationProperty.ScaleY, parameter.Key, 1f, 2f)],
            _ => []
        };
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters = [parameter] },
            Presentation = pulley.Presentation with { Bindings = bindings, Parameters = parameterWrites }
        };
        foreach (var authored in BothWriterOrders(entry))
        {
            Assert.Empty(Diagnostics(authored));
            var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
            var id = new PartId("pulley");
            var json = RuntimeTestServices.Bundle.WriteEntries([authored]);
            if (scenario != AliasWriters.Disjoint)
            {
                registry.Load(RuntimeTestServices.Bundle.WriteEntries([pulley]));
                var before = registry.Definitions[id];
                var physics = registry.Physics;
                var ports = registry.Ports;
                var error = Assert.Throws<System.IO.InvalidDataException>(() => registry.Load(json));
                Assert.Contains("pulley.Presentation", error.Message);
                var reason = Assert.IsType<ArgumentException>(error.InnerException);
                Assert.Equal(scenario == AliasWriters.MixedPair ? "Parameter and committed presentation writers overlap." :
                    "duplicate property writer", reason.Message);
                Assert.Same(before, registry.Definitions[id]);
                Assert.Same(physics, registry.Physics);
                Assert.Same(ports, registry.Ports);
                var preserved = registry.Create(id);
                try { preserved.EnsureConstructed(); }
                finally { preserved.Free(); }
                continue;
            }

            registry.Load(json);
            var part = registry.Create(id);
            try
            {
                var target = part.GetNode<Node3D>(node);
                Assert.Equal(target.GetInstanceId(), part.GetNode<Node3D>(alias).GetInstanceId());
                part.EnsureConstructed();
                AssertComponents(new(3f, 4f, 1f), target.Scale, .0001f);
            }
            finally { part.Free(); }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CommittedWriterFailuresPrecedeParameterOverlap(bool malformedChoice)
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var original = Assert.Single(pulley.Presentation.Bindings);
        var committed = original with { Property = PresentationProperty.ScaleX, From = 1f, To = 2f,
            Mapping = PresentationValueMapping.ClampToEndpoints };
        var late = original with { Property = PresentationProperty.LocalX };
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters = [new("size", "Size", ParameterUnit.Metre, ParameterKind.Real, 1, 2, 1, [])] },
            Presentation = pulley.Presentation with
            {
                Bindings = malformedChoice ? [committed, late with { Selection = new(new("size"), 0) }] : [committed, late, late],
                Parameters = [new(original.Node, PresentationProperty.ScaleX, "size", 1f, 0f)]
            }
        };
        var detail = malformedChoice ? "Presentation selection requires a declared BuildOnly choice." : "duplicate property writer";
        Assert.Equal(new BundleError(BundleErrorCode.UnresolvedReference, $"pulley.Presentation.Selection: {detail}"),
            Assert.Single(BundleValidator.Validate([new NamedEntry("pulley", entry)])));
    }

    [Fact]
    public void MixedOverlapPrecedesParameterOnlyDuplicate()
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var binding = Assert.Single(pulley.Presentation.Bindings);
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters = [new("size", "Size", ParameterUnit.Metre, ParameterKind.Real, 1, 2, 1, [])] },
            Presentation = pulley.Presentation with
            {
                Parameters =
                [
                    new(binding.Node, PresentationProperty.ScaleX, "size", 1f, 0f),
                    new(binding.Node, PresentationProperty.ScaleX, "size", 1f, 1f),
                    new(binding.Node, binding.Property, "size", 1f, 0f)
                ]
            }
        };
        Assert.Equal(new BundleError(BundleErrorCode.UnresolvedReference,
            "pulley.Presentation.Selection: Parameter and committed presentation writers overlap."),
            Assert.Single(BundleValidator.Validate([new NamedEntry("pulley", entry)])));
    }

    [Fact]
    public void RegistryRequiresDistinctResolvedWheelTargets()
    {
        var id = new PartId("reverse_transmission");
        var entry = DeclaredPhysics.Of(id);
        var input = entry.Presentation.Bodies[0];
        var output = entry.Presentation.Bodies[1];
        var validAlias = entry with { Presentation = entry.Presentation with
        {
            Bodies = [input, output with { Node = "Visual/../" + output.Node }]
        } };
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([validAlias]));
        var previous = registry.Definitions[id];
        var invalidAlias = entry with { Presentation = entry.Presentation with
        {
            Bodies = [input, output with { Node = "Visual/../" + input.Node }]
        } };
        Assert.Empty(Diagnostics(invalidAlias));
        AssertRegistryArtworkRefusal(registry, invalidAlias, "Invalid owned physical visual binding.");
        Assert.Same(previous, registry.Definitions[id]);

        var part = registry.Create(id);
        try
        {
            part.EnsureConstructed();
            var placed = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0f, 4f, 0f, 0f, 0f, 0f, 1f);
            var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(placed));
            var identities = construction.Instances.Identities;
            var wheelIds = identities[placed.Id].Hinges;
            part.AuthoredId = placed.Id;
            var compiled = CompiledSceneFixture.Compile(construction);
            part.StageInstalledPresentation(placed, identities, WorkshopPhysicalPresentation.IndexInitialBodies(compiled.Physics), Transform3D.Identity)();
            var actualInput = part.GetNode<Node3D>("Visual/InputWheel");
            var actualOutput = part.GetNode<Node3D>("Visual/OutputWheel");
            Assert.NotEqual(actualInput.GetInstanceId(), actualOutput.GetInstanceId());
            Assert.Same(actualInput, part.PhysicalVisual(wheelIds[0].Body));
            Assert.Same(actualOutput, part.PhysicalVisual(wheelIds[1].Body));
        }
        finally { part.Free(); }
    }

    [Fact]
    public void DisplacedDependentHingeKeepsSignedSlotPoseInReadyPreviewAndInstalledArt()
    {
        var id = new PartId("reverse_transmission");
        var stock = DeclaredPhysics.Of(id);
        var existing = stock.Mechanical!;
        var dependent = existing.Hinges[0] with
        {
            Support = new(2), BaseFrame = new(new(.5f, 0f, 0f), System.Numerics.Quaternion.Identity),
            MovingFrame = new(new(.125f, 0f, 0f), System.Numerics.Quaternion.Identity),
            InitialAngle = MechanicalValue.Fixed(-90f)
        };
        var support = existing.Hinges[1] with
        {
            BaseFrame = new(new(.25f, 0f, 0f), System.Numerics.Quaternion.Identity),
            MovingFrame = new(new(.25f, 0f, 0f), System.Numerics.Quaternion.Identity),
            InitialAngle = MechanicalValue.Fixed(90f)
        };
        var bindings = stock.Presentation.Bodies;
        var entry = stock with
        {
            Mechanical = existing with { Hinges = [dependent, support] },
            Presentation = stock.Presentation with { Bodies = [bindings[1], bindings[0] with { RestOffset = new(.125f, 0f, 0f) }] }
        };
        Assert.Empty(Diagnostics(entry));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([stock]));
        var artwork = registry.Definitions[id].Scene!.Instantiate<Node3D>();
        var parent = new Node3D { RotationDegrees = new(0f, 35f, 0f), Position = new(2f, 0f, -3f) };
        using var packed = new PackedScene();
        try
        {
            var authoredFrame = artwork.GetNode<Node3D>("Visual");
            authoredFrame.RotationDegrees = new(0f, 0f, 90f);
            authoredFrame.Position = new(.375f, 0f, 0f);
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            var definition = new PartDefinition(RuntimeTestServices.Bundle, id, "Hinges", "Resolved two-wheel art", entry.Metadata.Category,
                Colors.White, entry.Metadata.IconPath, packed, entry);
            MachinePart.ValidateArtwork(packed, definition, RuntimeTestServices.Core.Presentation);
            var ready = MachinePart.InstantiateArtwork(packed);
            var preview = MachinePart.InstantiateArtwork(packed);
            try
            {
                ready.Configure(RuntimeTestServices.Core.Presentation, definition);
                preview.Configure(RuntimeTestServices.Core.Presentation, definition);
                godot.Tree.Root.AddChild(parent);
                parent.AddChild(ready);
                preview.PreparePreview();
                CheckWheels(ready, authoredOffset: true);
                CheckWheels(preview, authoredOffset: true);
                Assert.Equal(default, preview.AuthoredId);

                using var scoped = DeclaredPhysics.Scoped([entry]);
                var owner = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(4), 0f, 3f, 0f, 0f, 0f, 0f, 1f);
                var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(owner));
                var identities = construction.Instances.Identities;
                var scene = CompiledSceneFixture.Compile(construction);
                var bodyRows = WorkshopPhysicalPresentation.IndexInitialBodies(scene.Physics);
                var output = identities.Body(owner.Id, new(2));
                var input = identities.Body(owner.Id, new(1));
                var joint = scene.Physics.Revolutes.ToArray().Single(row => row.BodyB == input);
                Assert.Equal(output, joint.BodyA);
                ready.AuthoredId = owner.Id;
                ready.StageInstalledPresentation(owner, identities, bodyRows, parent.GlobalTransform)();
                Assert.Same(ready.GetNode<Node3D>(bindings[0].Node), ready.PhysicalVisual(input));
                Assert.Same(ready.GetNode<Node3D>(bindings[1].Node), ready.PhysicalVisual(output));
                CheckWheels(ready, authoredOffset: true);

                var poses = new PresentedBodySet(new[] { owner.Id, input, output }.OrderBy(body => body.Value)
                    .Select(body => new PresentedBody(body, bodyRows[body].Cell, bodyRows[body].Local, bodyRows[body].Rotation)).ToArray());
                new WorkshopPhysicalPresentation().Apply(new([ready], []), parent.GlobalTransform, poses);
                CheckWheels(ready, authoredOffset: false);
                ready.ResetPhysicalVisuals();
                CheckWheels(ready, authoredOffset: true);
                Assert.Empty(godot.Errors.Drain());
            }
            finally { ready.Free(); preview.Free(); }
        }
        finally { parent.Free(); artwork.Free(); }

        void CheckWheels(MachinePart part, bool authoredOffset)
        {
            var parentFrame = part.GetNode<Node3D>("Visual").Transform;
            var first = parentFrame * part.GetNode<Node3D>(bindings[0].Node).Transform;
            var second = parentFrame * part.GetNode<Node3D>(bindings[1].Node).Transform;
            // +90 degrees maps the support's moving +X anchor to +Y. The dependent's -90 cancels that
            // basis while its support anchor stays displaced along +Y. One millimetre detects any missing pivot or offset.
            Assert.InRange(second.Origin.DistanceTo(new(.25f, -.25f, 0f)), 0f, .001f);
            Assert.InRange(second.Basis.X.DistanceTo(Vector3.Up), 0f, .001f);
            Assert.InRange(first.Origin.DistanceTo(new(.125f, authoredOffset ? .375f : .25f, 0f)), 0f, .001f);
            Assert.InRange(first.Basis.X.DistanceTo(Vector3.Right), 0f, .001f);
        }
    }

    [Fact]
    public void PreparedBodyTargetRequiresNode3DParent()
    {
        var entry = DeclaredPhysics.Of(new("reverse_transmission"));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var definition = registry.Definitions[new("reverse_transmission")];
        var artwork = definition.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            var input = entry.Presentation.Bodies[0];
            var wheel = artwork.GetNode<Node3D>(input.Node);
            var visual = wheel.GetParent();
            var holder = new Node { Name = "NonSpatial" };
            visual.AddChild(holder);
            holder.Owner = artwork;
            MovePackedNode(wheel, holder, artwork);
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            var modified = entry with { Presentation = entry.Presentation with
            {
                Bodies = [input with { Node = "Visual/NonSpatial/InputWheel" }, entry.Presentation.Bodies[1]]
            } };
            var candidate = new PartDefinition(RuntimeTestServices.Bundle, definition.PartId, definition.Title, definition.Description,
                definition.Category, definition.Color, definition.IconPath, packed, modified);
            Assert.Equal("Invalid owned physical visual binding.", Assert.Throws<ArgumentException>(() =>
                MachinePart.ValidateArtwork(packed, candidate, RuntimeTestServices.Core.Presentation)).Message);
        }
        finally { artwork.Free(); }
    }

    private static void SetSceneOwner(Node node, Node? owner)
    {
        node.Owner = owner;
        foreach (var child in node.GetChildren()) SetSceneOwner(child, owner);
    }

    private static void MovePackedNode(Node node, Node parent, Node root)
    {
        SetSceneOwner(node, null);
        node.GetParent().RemoveChild(node);
        parent.AddChild(node);
        SetSceneOwner(node, root);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparedBodyHierarchyFollowsCompiledSlotOrder(bool ancestorLast)
    {
        var id = new PartId("reverse_transmission");
        var entry = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var definition = registry.Definitions[id];
        var artwork = definition.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            var input = entry.Presentation.Bodies[0];
            var output = entry.Presentation.Bodies[1];
            var frame = new Node3D { Name = "IntermediateFrame" };
            artwork.GetNode<Node3D>(input.Node).AddChild(frame);
            frame.Owner = artwork;
            MovePackedNode(artwork.GetNode<Node3D>(output.Node), frame, artwork);
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            var child = output with { Node = "Visual/InputWheel/IntermediateFrame/OutputWheel", Body = ancestorLast ? input.Body : output.Body };
            var parent = input with { Body = ancestorLast ? output.Body : input.Body };
            var changed = entry with { Presentation = entry.Presentation with { Bodies = ancestorLast ? [parent, child] : [child, parent] } };
            var candidate = new PartDefinition(RuntimeTestServices.Bundle, id, definition.Title, definition.Description,
                definition.Category, definition.Color, definition.IconPath, packed, changed);
            if (ancestorLast)
                Assert.Equal("Invalid owned physical visual binding.", Assert.Throws<ArgumentException>(() =>
                    MachinePart.ValidateArtwork(packed, candidate, RuntimeTestServices.Core.Presentation)).Message);
            else
                MachinePart.ValidateArtwork(packed, candidate, RuntimeTestServices.Core.Presentation);
        }
        finally { artwork.Free(); }
    }

    public enum AuthoredPoseFrame { Singular, Nonuniform, InheritedSingular, ComposedNonfinite }

    [Theory]
    [InlineData(AuthoredPoseFrame.Singular)]
    [InlineData(AuthoredPoseFrame.Nonuniform)]
    [InlineData(AuthoredPoseFrame.InheritedSingular)]
    [InlineData(AuthoredPoseFrame.ComposedNonfinite)]
    public void RegistryRequiresInvertibleAuthoredPoseFrame(AuthoredPoseFrame scenario)
    {
        var id = new PartId("reverse_transmission");
        var entry = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var prior = registry.Definitions[id];
        var artwork = prior.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        var fixture = "res://elements/.s6c-pose-frame-" + Guid.NewGuid().ToString("N") + ".tscn";
        try
        {
            var input = entry.Presentation.Bodies[0];
            var wheel = artwork.GetNode<Node3D>(input.Node);
            var frame = new Node3D { Name = "AuthoredFrame", Basis = new Basis(
                Vector3.Right * (scenario == AuthoredPoseFrame.ComposedNonfinite ? 1e25f : .25f),
                Vector3.Up * 2f, Vector3.Back * 1.5f) };
            var visual = wheel.GetParent();
            visual.AddChild(frame);
            frame.Owner = artwork;
            var parent = frame;
            if (scenario == AuthoredPoseFrame.Singular) frame.Basis = new(Vector3.Zero, Vector3.Up, Vector3.Back);
            if (scenario is AuthoredPoseFrame.InheritedSingular or AuthoredPoseFrame.ComposedNonfinite)
            {
                if (scenario == AuthoredPoseFrame.InheritedSingular) frame.Basis = new(Vector3.Zero, Vector3.Up, Vector3.Back);
                parent = new Node3D { Name = "InnerFrame", Basis = new Basis(
                    Vector3.Right * (scenario == AuthoredPoseFrame.ComposedNonfinite ? 1e25f : .5f), Vector3.Up, Vector3.Back) };
                frame.AddChild(parent);
                parent.Owner = artwork;
            }
            MovePackedNode(wheel, parent, artwork);
            var path = artwork.GetPathTo(wheel).ToString();
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            Assert.Equal(Error.Ok, ResourceSaver.Save(packed, fixture));
            var changed = entry with
            {
                Metadata = entry.Metadata with { ScenePath = fixture },
                Presentation = entry.Presentation with
                {
                    Bodies = [input with { Node = path }, entry.Presentation.Bodies[1]]
                }
            };
            Assert.Empty(Diagnostics(changed));
            var refused = scenario != AuthoredPoseFrame.Nonuniform;
            if (refused)
            {
                AssertRegistryArtworkRefusal(registry, changed, "Invalid owned physical pose frame.");
                Assert.Same(prior, registry.Definitions[id]);
            }
            else registry.Load(RuntimeTestServices.Bundle.WriteEntries([changed]));
            var part = registry.Create(id);
            try
            {
                part.EnsureConstructed();
                var restored = part.GetNode<Node3D>(refused ? input.Node : path);
                Assert.Equal(refused ? "Visual" : "AuthoredFrame", restored.GetParent().Name.ToString());
                if (!refused)
                    Assert.Equal(new Vector3(.25f, 2f, 1.5f), ((Node3D)restored.GetParent()).Scale);
            }
            finally { part.Free(); }
        }
        finally
        {
            System.IO.File.Delete(ProjectSettings.GlobalizePath(fixture));
            artwork.Free();
        }
    }

    [Fact]
    public void PreparedPoseOwnsTopLevelContributingParentButNoFrameAboveIt()
    {
        var id = new PartId("reverse_transmission");
        var entry = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var prior = registry.Definitions[id];
        var artwork = prior.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            var visual = artwork.GetNode<Node3D>("Visual");
            var detached = new Node3D { Name = "DetachedFrame", TopLevel = true };
            visual.AddChild(detached);
            detached.Owner = artwork;
            var bodies = entry.Presentation.Bodies.Select(binding =>
            {
                var wheel = artwork.GetNode<Node3D>(binding.Node);
                MovePackedNode(wheel, detached, artwork);
                return binding with { Node = "Visual/DetachedFrame/" + wheel.Name };
            }).ToArray();
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            BundleEntry Candidate(string target) => entry with
            {
                Metadata = entry.Metadata with { Parameters = [new("offset", "Offset", ParameterUnit.Metre, ParameterKind.Real, 0f, 1f, .5f, [])] },
                Presentation = entry.Presentation with
                {
                    Bodies = bodies, Parameters = [new(target, PresentationProperty.LocalX, "offset", 1f, 0f)]
                }
            };
            PartDefinition Definition(BundleEntry candidate) => new(RuntimeTestServices.Bundle, id, prior.Title,
                prior.Description, prior.Category, prior.Color, prior.IconPath, packed, candidate);
            var valid = Candidate("Visual");
            var invalid = Candidate("Visual/../Visual/DetachedFrame");
            Assert.Empty(Diagnostics(valid));
            Assert.Empty(Diagnostics(invalid));
            MachinePart.ValidateArtwork(packed, Definition(valid), RuntimeTestServices.Core.Presentation);
            Assert.Equal("Declared transform overlaps an owned physical pose.", Assert.Throws<ArgumentException>(() =>
                MachinePart.ValidateArtwork(packed, Definition(invalid), RuntimeTestServices.Core.Presentation)).Message);
        }
        finally { artwork.Free(); }
    }

    public enum InvalidFrame { BodyTopLevel, SpanInputTopLevel, SpanOutputTopLevel, NonSpatialSpanParent }

    [Theory]
    [InlineData(InvalidFrame.BodyTopLevel)]
    [InlineData(InvalidFrame.SpanInputTopLevel)]
    [InlineData(InvalidFrame.SpanOutputTopLevel)]
    [InlineData(InvalidFrame.NonSpatialSpanParent)]
    public void PreparedArtworkRejectsIncompatiblePhysicalFrames(InvalidFrame frame)
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var definition = registry.Definitions[id];
        var artwork = definition.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            var span = Assert.Single(entry.Presentation.Spans);
            var changed = ConfigureInvalidFrame(artwork, entry, span, frame);
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            var candidate = new PartDefinition(RuntimeTestServices.Bundle, id, definition.Title, definition.Description,
                definition.Category, definition.Color, definition.IconPath, packed, changed);
            var reason = frame == InvalidFrame.BodyTopLevel ? "Invalid owned physical visual binding." : "Invalid physical span binding.";
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
                MachinePart.ValidateArtwork(packed, candidate, RuntimeTestServices.Core.Presentation)).Message);
        }
        finally { artwork.Free(); }
    }

    private static BundleEntry ConfigureInvalidFrame(Node3D artwork, BundleEntry entry, PresentationSpanBinding span, InvalidFrame frame)
    {
        if (frame == InvalidFrame.NonSpatialSpanParent)
        {
            var holder = new Node { Name = "NonSpatial" };
            artwork.GetNode<Node3D>("Visual").AddChild(holder);
            holder.Owner = artwork;
            MovePackedNode(artwork.GetNode<Node3D>("Visual/Coil/Turn48"), holder, artwork);
            MovePackedNode(artwork.GetNode<Node3D>("Visual/Coil/Turn49"), holder, artwork);
            span = span with { MovingNode = "Visual/NonSpatial/Turn48", SpanNode = "Visual/NonSpatial/Turn49" };
        }
        else
        {
            var path = frame switch
            {
                InvalidFrame.BodyTopLevel => entry.Presentation.Bodies[1].Node,
                InvalidFrame.SpanInputTopLevel => "Visual/Mark0",
                InvalidFrame.SpanOutputTopLevel => span.SpanNode,
                _ => throw new ArgumentOutOfRangeException(nameof(frame))
            };
            artwork.GetNode<Node3D>(path).TopLevel = true;
            if (frame == InvalidFrame.SpanInputTopLevel)
                span = span with { MovingNode = path };
        }
        return entry with { Presentation = entry.Presentation with { Spans = [span] } };
    }

    public enum SpanOutput { SplitParent, MovingAlias, BodyAlias, SharedOutput }

    [Theory]
    [InlineData(SpanOutput.SplitParent)]
    [InlineData(SpanOutput.MovingAlias)]
    [InlineData(SpanOutput.BodyAlias)]
    [InlineData(SpanOutput.SharedOutput)]
    public void RegistryRefusesInvalidSpanOutput(SpanOutput output)
    {
        var entry = DeclaredPhysics.Of(new("wound_spring"));
        var span = Assert.Single(entry.Presentation.Spans);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var part = registry.Create(new("wound_spring"));
        try
        {
            part.EnsureConstructed();
            var moving = part.GetNode<Node3D>(span.MovingNode);
            var coil = part.GetNode<Node3D>(span.SpanNode);
            Assert.NotSame(moving, coil);
            Assert.Same(moving.GetParent(), coil.GetParent());
        }
        finally { part.Free(); }

        var path = output switch
        {
            SpanOutput.SplitParent => "Visual/Coil/Turn48",
            SpanOutput.MovingAlias => "Visual/../" + span.MovingNode,
            SpanOutput.BodyAlias => "Visual/../" + entry.Presentation.Bodies[1].Node,
            SpanOutput.SharedOutput => "Visual/../" + span.SpanNode,
            _ => throw new ArgumentOutOfRangeException(nameof(output))
        };
        var changed = span with { SpanNode = path };
        var invalid = entry with { Presentation = entry.Presentation with
        {
            Spans = output == SpanOutput.SharedOutput ? [span, changed] : [changed]
        } };
        Assert.Empty(Diagnostics(invalid));
        AssertRegistryArtworkRefusal(registry, invalid, "Invalid physical span binding.");
    }

    [Theory]
    [InlineData(true, PresentationProperty.ScaleY)]
    [InlineData(false, PresentationProperty.ScaleY)]
    [InlineData(true, PresentationProperty.LocalX)]
    [InlineData(false, PresentationProperty.LocalX)]
    public void RegistryReservesResolvedSpanTransforms(bool committed, PresentationProperty property)
    {
        var entry = DeclaredPhysics.Of(new("wound_spring"));
        var declaration = entry.Presentation;
        var span = Assert.Single(declaration.Spans);
        var alias = "Visual/../" + span.SpanNode;
        var original = Assert.Single(declaration.Bindings);
        var transform = original with { Node = alias, Property = property, From = 1f, To = 2f };
        var invalid = entry with { Presentation = committed
            ? declaration with { Bindings = [original, transform] }
            : declaration with { Parameters = [.. declaration.Parameters, new(alias, property, "stroke", 1f, 1f)] } };
        Assert.Empty(Diagnostics(invalid));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        AssertRegistryArtworkRefusal(registry, invalid, "Invalid physical span binding.");

        var admitted = entry with { Presentation = declaration with
        {
            Bindings = [original, transform with { Node = original.Node }],
            Parameters = [.. declaration.Parameters, new(alias, PresentationProperty.Visible, "stroke", 0f, 0f)]
        } };
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([admitted]));
        var part = registry.Create(new("wound_spring"));
        try
        {
            part.EnsureConstructed();
            Assert.False(part.GetNode<Node3D>(span.SpanNode).Visible);
            var latch = part.GetNode<Node3D>(original.Node);
            Assert.Equal(1f, property == PresentationProperty.ScaleY ? latch.Scale.Y : latch.Position.X);
        }
        finally { part.Free(); }
    }

    [Theory]
    [InlineData(".", PresentationProperty.LocalX, true)]
    [InlineData("Visual/..", PresentationProperty.LocalX, false)]
    [InlineData("Visual/../Visual/Head", PresentationProperty.LocalRotationZ, true)]
    [InlineData("Visual/Head", PresentationProperty.ScaleY, false)]
    [InlineData("Visual", PresentationProperty.ScaleY, true)]
    [InlineData("Visual/..", PresentationProperty.Visible, true)]
    [InlineData(".", PresentationProperty.Visible, false)]
    public void RegistryReservesPoseFramesAndRootVisibility(string path, PresentationProperty property, bool committed)
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var declaration = entry.Presentation;
        var latch = Assert.Single(declaration.Bindings);
        var head = declaration.Bodies[0].Node;
        var headVisibility = latch with { Node = head, Property = PresentationProperty.Visible, From = 0f, To = 1f };
        var admitted = entry with { Presentation = declaration with
        {
            Bindings = [latch, headVisibility, latch with { Property = PresentationProperty.LocalX, From = .25f, To = .5f }],
            Parameters = [.. declaration.Parameters, new(declaration.Spans[0].SpanNode, PresentationProperty.Visible, "stroke", 0f, 1f)]
        } };
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([admitted]));
        var previous = registry.Definitions[id];

        var writer = latch with { Node = path, Property = property, From = 1f, To = property == PresentationProperty.Visible ? 0f : 2f };
        var invalid = entry with { Presentation = committed
            ? declaration with { Bindings = [latch, writer] }
            : declaration with { Parameters = [.. declaration.Parameters, new(path, property, "stroke",
                property == PresentationProperty.Visible ? 0f : 1f, property == PresentationProperty.Visible ? 0f : 1f)] } };
        Assert.Empty(Diagnostics(invalid));
        var reason = property == PresentationProperty.Visible ? "Declared visibility cannot gate its owning part."
            : "Declared transform overlaps an owned physical pose.";
        AssertRegistryArtworkRefusal(registry, invalid, reason);
        Assert.Same(previous, registry.Definitions[id]);

        var part = registry.Create(id);
        try
        {
            part.EnsureConstructed();
            Assert.True(part.Visible);
            Assert.True(part.GetNode<Node3D>(declaration.Spans[0].SpanNode).Visible);
            Assert.False(part.GetNode<Node3D>(head).Visible);
            part.ApplyDeclaredProperty(1, new(new AnimationColourBlend(1f)));
            part.ApplyDeclaredProperty(2, new(new AnimationMetres(.5f)));
            Assert.True(part.GetNode<Node3D>(head).Visible);
            Assert.Equal(.5f, part.GetNode<Node3D>(latch.Node).Position.X);
        }
        finally { part.Free(); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RegistryRejectsSpanOutputFeedingSpanInputInEitherOrder(bool cycle, bool reverse)
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var declaration = entry.Presentation;
        var span = Assert.Single(declaration.Spans);
        var first = cycle ? span with { MovingNode = "Visual/Base" } : span;
        var second = cycle
            ? span with { MovingNode = "Visual/../" + span.SpanNode, SpanNode = "Visual/../Visual/Base" }
            : span with { MovingNode = span.SpanNode, SpanNode = "Visual/Base" };
        var invalid = entry with { Presentation = declaration with { Spans = reverse ? [second, first] : [first, second] } };
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var previous = registry.Definitions[id];
        Assert.Empty(Diagnostics(invalid));
        AssertRegistryArtworkRefusal(registry, invalid, "Invalid physical span binding.");
        Assert.Same(previous, registry.Definitions[id]);

        var part = registry.Create(id);
        try
        {
            part.EnsureConstructed();
            var head = part.GetNode<Node3D>(span.MovingNode);
            var coil = part.GetNode<Node3D>(span.SpanNode);
            var before = coil.Position;
            head.Position += Vector3.Up * .5f;
            new WorkshopPhysicalPresentation().Apply(new([part], []),Transform3D.Identity, default);
            // The centre must travel half the moving end's .5 m displacement. A stale span stays .25 m away.
            Assert.InRange(coil.Position.DistanceTo(before + Vector3.Up * .25f), 0f, .001f);
        }
        finally { part.Free(); }
    }

    [Fact]
    public void PreparedSpanCannotMoveAnAlreadyPosedDescendant()
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var definition = registry.Definitions[id];
        var span = Assert.Single(entry.Presentation.Spans);
        var shaft = entry.Presentation.Bodies[1];
        var artwork = definition.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            MovePackedNode(artwork.GetNode<Node3D>(shaft.Node), artwork.GetNode<Node3D>(span.SpanNode), artwork);
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            var nested = entry.Presentation with { Bodies = [entry.Presentation.Bodies[0], shaft with { Node = "Visual/Coil/Shaft" }] };
            PartDefinition Candidate(ElementPresentation presentation) => new(RuntimeTestServices.Bundle, id, definition.Title,
                definition.Description, definition.Category, definition.Color, definition.IconPath, packed,
                entry with { Presentation = presentation });
            MachinePart.ValidateArtwork(packed, Candidate(nested with { Spans = [] }), RuntimeTestServices.Core.Presentation);
            Assert.Equal("Invalid physical span binding.", Assert.Throws<ArgumentException>(() =>
                MachinePart.ValidateArtwork(packed, Candidate(nested), RuntimeTestServices.Core.Presentation)).Message);

            var restored = registry.Create(id);
            try
            {
                restored.EnsureConstructed();
                Assert.Same(restored.Visual, restored.GetNode<Node3D>(shaft.Node).GetParent());
            }
            finally { restored.Free(); }
        }
        finally { artwork.Free(); }
    }

    [Fact]
    public void RegistryAllowsStaticSpanInputButRefusesItsLateCommittedTransform()
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var declaration = entry.Presentation;
        var span = Assert.Single(declaration.Spans) with { MovingNode = "Visual/Mark0" };
        var parameters = declaration.Parameters.Select(parameter => parameter.Node == span.MovingNode
            ? parameter with { Multiplier = .5f, Offset = 0f } : parameter).ToArray();
        var admitted = entry with { Presentation = declaration with { Spans = [span], Parameters = parameters } };
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([admitted]));

        var latch = Assert.Single(declaration.Bindings);
        var late = latch with { Node = "Visual/../" + span.MovingNode, Property = PresentationProperty.LocalX, From = 0f, To = .5f };
        var invalid = admitted with { Presentation = admitted.Presentation with { Bindings = [latch, late] } };
        Assert.Empty(Diagnostics(invalid));
        AssertRegistryArtworkRefusal(registry, invalid, "A committed transform cannot write a physical span input after it is sampled.");

        var part = registry.Create(id);
        try
        {
            var marker = part.GetNode<Node3D>(span.MovingNode);
            Assert.Equal(.8f, marker.Position.Y);
            part.EnsureConstructed();
            var coil = part.GetNode<Node3D>(span.SpanNode);
            Assert.Equal(.4f, marker.Position.Y); // The compressed height is half the packed scene's .8 m.
            var expected = (marker.Transform * new Vector3(0f, -.32f, 0f) + new Vector3(0f, -.8f, 0f)) * .5f;
            // A millimetre allows the transform calculation while distinguishing a span using the original Head.
            Assert.InRange(coil.Position.DistanceTo(expected), 0f, .001f);
        }
        finally { part.Free(); }
    }

    [Fact]
    public void IndependentNativeSpansKeepMidpointsThroughCoincidenceAndRecovery()
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var declaration = entry.Presentation;
        var stock = Assert.Single(declaration.Spans);
        var extra = stock with
        {
            MovingNode = "Visual/Mark0", MovingAnchor = System.Numerics.Vector3.Zero,
            SpanNode = "Visual/Base", FixedAnchor = new(.25f, .25f, .25f), RestLength = 1f
        };
        var admitted = entry with { Presentation = declaration with { Spans = [stock, extra] } };
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([admitted]));
        var part = registry.Create(id);
        try
        {
            part.EnsureConstructed();
            var marker = part.GetNode<Node3D>(extra.MovingNode);
            var output = part.GetNode<Node3D>(extra.SpanNode);
            var head = part.GetNode<Node3D>(stock.MovingNode);
            var coil = part.GetNode<Node3D>(stock.SpanNode);
            var fixedEnd = new Vector3(.25f, .25f, .25f);
            var coilInitial = coil.Position;
            var outputInitial = output.Position;
            head.Position += Vector3.Up * .5f;
            new WorkshopPhysicalPresentation().Apply(new([part], []),Transform3D.Identity, default);
            // With a stationary fixed end, .5 m of head travel moves only its own midpoint by .25 m.
            Assert.InRange(coil.Position.DistanceTo(coilInitial + Vector3.Up * .25f), 0f, .001f);
            Assert.Equal(outputInitial, output.Position);
            var coilAfterHeadMoved = coil.Position;

            marker.Position = fixedEnd + Vector3.Right * .5f;
            new WorkshopPhysicalPresentation().Apply(new([part], []),Transform3D.Identity, default);
            Assert.InRange(output.Position.DistanceTo(fixedEnd + Vector3.Right * .25f), 0f, .001f);
            Assert.InRange(output.Basis.Y.Length(), .499f, .501f);
            var (cross, normal) = (output.Basis.X, output.Basis.Z);
            marker.Position = fixedEnd;
            new WorkshopPhysicalPresentation().Apply(new([part], []),Transform3D.Identity, default);
            Assert.Equal(fixedEnd, output.Position);
            Assert.Equal(Vector3.Zero, output.Basis.Y); // The exact coincident span must cease drawing its old length.
            // The remaining unit axes distinguish preserving the last direction from reorienting at collapse.
            Assert.InRange(output.Basis.X.DistanceTo(cross), 0f, .001f);
            Assert.InRange(output.Basis.Z.DistanceTo(normal), 0f, .001f);

            marker.Position = fixedEnd + Vector3.Forward * .75f;
            new WorkshopPhysicalPresentation().Apply(new([part], []),Transform3D.Identity, default);
            Assert.InRange(output.Position.DistanceTo(fixedEnd + Vector3.Forward * .375f), 0f, .001f);
            Assert.InRange(output.Basis.Y.DistanceTo(Vector3.Forward * .75f), 0f, .001f);
            Assert.Equal(coilAfterHeadMoved, coil.Position);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { part.Free(); }
    }

    [Fact]
    public void UnrepresentableSpanResizeLeavesEveryNativeWriteUnchanged()
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var declaration = entry.Presentation;
        const float large = 2e38f;
        const float rest = 1e-39f;
        var earlier = new PresentationSpanBinding("Visual/Mark1", System.Numerics.Vector3.Zero, "Visual/Coil",
            new(large, 0f, .1002f), 1f);
        var wide = new PresentationSpanBinding("Visual/Mark2", System.Numerics.Vector3.Zero, "Visual/ActivationSocket",
            new(-large, 0f, .1002f), large);
        var later = new PresentationSpanBinding("Visual/Mark0", System.Numerics.Vector3.Zero, "Visual/Base",
            new(.6f, .8f, .1002f), rest);
        var parameters = declaration.Parameters.Select(parameter => parameter.Node == later.MovingNode
            ? parameter with { Multiplier = 1f, Offset = 0f } : parameter).ToArray();
        var sized = entry with { Presentation = declaration with
        {
            Spans = [earlier, wide, later],
            Parameters = [.. parameters, new(earlier.MovingNode, PresentationProperty.LocalX, "stroke", 0f, large),
                new(wide.MovingNode, PresentationProperty.LocalX, "stroke", 0f, large)],
            ResizeAxes = PresentationAxes.X,
            Sizing = new(new(.8f, 1f, 1f), System.Numerics.Vector3.Zero, new(declaration.PickRadius, 0f, 0f),
                [new("stroke", PresentationAxes.X)])
        } };
        Assert.Empty(Diagnostics(sized));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([sized]));
        var part = registry.Create(id);
        try
        {
            part.EnsureConstructed();
            var marker = part.GetNode<Node3D>(later.MovingNode);
            var coil = part.GetNode<Node3D>(earlier.SpanNode);
            var secondary = part.GetNode<Node3D>(later.SpanNode);
            var across = part.GetNode<Node3D>(wide.SpanNode);
            Assert.Equal(large, coil.Position.X); // Adding the equal endpoints before halving would overflow f32.
            Assert.Equal(0f, across.Position.X);
            // Opposite endpoints span twice the declared rest length. Its axis is +X despite the overflowing raw delta.
            Assert.InRange(across.Basis.Y.DistanceTo(Vector3.Right * 2f), 0f, .001f);
            Assert.Equal(Vector3.Zero, secondary.Basis.Y);
            part.SetDimensions(part.Dimensions with { X = .75f });
            Assert.Equal(.75f, marker.Position.Y);
            // The midpoint Y is half the Mark1 height, independent of the large shared X.
            Assert.InRange(coil.Position.Y, .305f, .308f);
            Assert.True(secondary.Transform.IsFinite());
            Assert.InRange(MathF.Abs(secondary.Basis.Y.Y) / 1e37f, 4.9f, 5.1f);

            var previous = (part.Dimensions, marker.Transform, coil.Transform, across.Transform, secondary.Transform);
            Assert.True(float.IsPositiveInfinity(.4f / rest));
            var error = Assert.Throws<WorkshopEditRejectedException>(() => part.SetDimensions(part.Dimensions with { X = .4f }));
            Assert.Equal(WorkshopEditRejection.OutOfRange, error.Reason);
            Assert.Equal("Unrepresentable native physical span.", error.Message);
            Assert.Equal(previous, (part.Dimensions, marker.Transform, coil.Transform, across.Transform, secondary.Transform));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { part.Free(); }
    }

    [Fact]
    public async Task StagedEndpointRetainsAuthoredEulerOrderForTheTypedOverride()
    {
        var id = new PartId("wound_spring");
        var entry = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var definition = registry.Definitions[id];
        var artwork = definition.Scene!.Instantiate<Node3D>();
        var control = new Node3D();
        var canonicalized = new Node3D();
        var actualWriterControl = new Node3D();
        using var packed = new PackedScene();
        var fixture = "res://elements/.s6c-euler-span-" + Guid.NewGuid().ToString("N") + ".tscn";
        try
        {
            const string path = "Visual/Mark0";
            var moving = artwork.GetNode<Node3D>(path);
            moving.RotationOrder = EulerOrder.Xyz;
            moving.Rotation = new(.9f, .85f, .4f);
            var span = Assert.Single(entry.Presentation.Spans) with
            {
                MovingNode = path, MovingAnchor = new(.8f, .7f, .4f)
            };
            var changed = entry with
            {
                Metadata = entry.Metadata with { ScenePath = fixture },
                Presentation = entry.Presentation with { Spans = [span],
                    Parameters = [.. entry.Presentation.Parameters, new(path, PresentationProperty.LocalRotationZ, "stroke", 1f, 0f),
                        new(path, PresentationProperty.ScaleY, "stroke", .5f, 1f)] }
            };
            Assert.Empty(Diagnostics(changed));
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            Assert.Equal(Error.Ok, ResourceSaver.Save(packed, fixture));
            using var scope = DeclaredPhysics.Scoped([changed]);
            await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
            var world = RuntimeTestServices.CreateWorld();
            world.Registry.Load(RuntimeTestServices.Bundle.WriteEntries([changed]));
            godot.Tree.Root.AddChild(world);
            try
            {
                await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness)));
                var owner = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0f, 3f, 0f, 0f, 0f, 0f, 1f);
                var initial = TennisBallTests.Scene(owner);
                Assert.Equal(WorkshopCommandOutcome.Applied, (await world.ReplaceConstruction(initial)).Result.Outcome);
                var part = Assert.Single(world.Parts);
                var marker = part.GetNode<Node3D>(path);
                var coil = part.GetNode<Node3D>(span.SpanNode);
                Assert.NotEqual(control.RotationOrder, marker.RotationOrder);
                var unwrapped = new Vector3(.9f, 2.25f, .4f);
                marker.Rotation = unwrapped;
                actualWriterControl.RotationOrder = marker.RotationOrder;
                actualWriterControl.Position = marker.Position;
                actualWriterControl.Scale = marker.Scale;
                actualWriterControl.Rotation = unwrapped;
                const float installedStroke = .4f;
                var installed = owner with { Parameters = new(owner.Parameters.Select(pair => pair.Key == new ParameterId("stroke")
                    ? KeyValuePair.Create(pair.Key, installedStroke) : pair)) };
                var accepted = await world.ReplaceConstruction(TennisBallTests.Scene(installed));
                Assert.True(accepted.Applicable);
                Assert.Equal(WorkshopCommandOutcome.Applied, accepted.Result.Outcome);
                Assert.Same(part, Assert.Single(world.Parts));

                Write(actualWriterControl, installedStroke);
                var anchor = new Vector3(.8f, .7f, .4f);
                var fixedEnd = new Vector3(span.FixedAnchor.X, span.FixedAnchor.Y, span.FixedAnchor.Z);
                var authored = (actualWriterControl.Rotation, actualWriterControl.Scale,
                    Midpoint(actualWriterControl));
                Check(authored.Rotation, authored.Scale.Y, authored.Item3);

                control.Transform = marker.Transform;
                canonicalized.RotationOrder = marker.RotationOrder;
                canonicalized.Transform = marker.Transform;
                var start = coil.Position;
                foreach (var stroke in new[] { .3f, .65f })
                {
                    foreach (var oracle in new[] { actualWriterControl, control, canonicalized })
                        Write(oracle, stroke);
                    var values = changed.Metadata.Parameters.ToDictionary(parameter => parameter.Key,
                        parameter => parameter.Key == "stroke" ? stroke : parameter.Default);
                    part.ApplyPresentationParameters(values);
                    var expected = Midpoint(actualWriterControl);
                    // A misplaced visible anchor by centimetres separates wrong Euler order and decomposed angles.
                    Assert.True(coil.Position.DistanceTo(start) > .025f);
                    Assert.True(expected.DistanceTo(Midpoint(control)) > .025f);
                    Assert.True(expected.DistanceTo(Midpoint(canonicalized)) > .025f);
                    Check(actualWriterControl.Rotation, actualWriterControl.Scale.Y, expected);
                    start = coil.Position;
                }

                Assert.Equal(WorkshopCommandOutcome.Applied, (await world.RunWorkshop()).Result.Outcome);
                var reset = await world.ResetWorkshop();
                Assert.True(reset.Applicable);
                Assert.Equal(WorkshopCommandOutcome.Applied, reset.Result.Outcome);
                Assert.True(coil.Position.DistanceTo(start) > .025f);
                Check(authored.Rotation, authored.Scale.Y, authored.Item3);
                Assert.Empty(godot.Errors.Drain());

                Vector3 Midpoint(Node3D endpoint) => (endpoint.Transform * anchor + fixedEnd) * .5f;
                void Check(Vector3 angles, float scaleY, Vector3 midpoint)
                {
                    Assert.InRange(Midpoint(marker).DistanceTo(midpoint), 0f, .001f);
                    Assert.InRange(coil.Position.DistanceTo(midpoint), 0f, .001f);
                    // At the one-metre anchor, a milliradian or a .001 scale error moves the output by a millimetre.
                    Assert.InRange(marker.Rotation.DistanceTo(angles), 0f, .001f);
                    Assert.InRange(MathF.Abs(marker.Scale.Y - scaleY), 0f, .001f);
                }
                static void Write(Node3D oracle, float stroke)
                {
                    oracle.Rotation = oracle.Rotation with { Z = stroke };
                    oracle.Scale = oracle.Scale with { Y = 1f + .5f * stroke };
                }
            }
            finally { world.Free(); }
        }
        finally
        {
            System.IO.File.Delete(ProjectSettings.GlobalizePath(fixture));
            control.Free();
            canonicalized.Free();
            actualWriterControl.Free();
            artwork.Free();
        }
    }

    public enum SpanAncestorWriter { ParentScale, ParentTranslation, ParentRotation, DisjointScale, AboveTopLevel, TopLevelScale, SpanOutput }

    [Theory]
    [InlineData(SpanAncestorWriter.ParentScale, true, true)]
    [InlineData(SpanAncestorWriter.ParentScale, false, false)]
    [InlineData(SpanAncestorWriter.ParentTranslation, true, false)]
    [InlineData(SpanAncestorWriter.ParentRotation, true, true)]
    [InlineData(SpanAncestorWriter.ParentRotation, false, false)]
    [InlineData(SpanAncestorWriter.DisjointScale, true, false)]
    [InlineData(SpanAncestorWriter.AboveTopLevel, true, false)]
    [InlineData(SpanAncestorWriter.TopLevelScale, true, true)]
    [InlineData(SpanAncestorWriter.SpanOutput, true, true)]
    [InlineData(SpanAncestorWriter.SpanOutput, false, false)]
    public void ScaleDisabledSpanOwnsOnlyItsEffectiveAncestorBasis(SpanAncestorWriter writer, bool disabled, bool refuse)
    {
        var id = new PartId("wound_spring");
        var stock = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([stock]));
        var artwork = registry.Definitions[id].Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            const string outerPath = "Visual/Outer";
            const string parentPath = outerPath + "/SpanFrame";
            const string inputPath = parentPath + "/Mark0";
            const string outputPath = parentPath + "/Coil";
            var visual = artwork.GetNode<Node3D>("Visual");
            var outer = new Node3D { Name = "Outer", Scale = writer == SpanAncestorWriter.ParentRotation ? new(2f, 1f, 1f) : Vector3.One };
            var frame = new Node3D { Name = "SpanFrame", Scale = new(1f, 2f, 1f),
                TopLevel = writer is SpanAncestorWriter.AboveTopLevel or SpanAncestorWriter.TopLevelScale };
            visual.AddChild(outer); outer.Owner = artwork;
            outer.AddChild(frame); frame.Owner = artwork;
            ReparentSpanArtwork(artwork, frame, "Visual/Mark0");
            ReparentSpanArtwork(artwork, frame, "Visual/Coil");
            Assert.Equal(Error.Ok, packed.Pack(artwork));

            var property = writer switch
            {
                SpanAncestorWriter.ParentTranslation => PresentationProperty.LocalY,
                SpanAncestorWriter.ParentRotation => PresentationProperty.LocalRotationZ,
                _ => PresentationProperty.ScaleY
            };
            var node = writer switch
            {
                SpanAncestorWriter.DisjointScale => "Visual/Mark4",
                SpanAncestorWriter.AboveTopLevel => outerPath,
                _ => parentPath
            };
            var committed = Assert.Single(stock.Presentation.Bindings) with { Node = node, Property = property, From = 2f, To = 3f };
            var parameters = stock.Presentation.Parameters.Select(item => item.Node == "Visual/Mark0" ? item with { Node = inputPath } : item).ToArray();
            var span = new PresentationSpanBinding(inputPath, new(0f, .6f, 0f), outputPath, default, 1f);
            var entry = stock with { Presentation = stock.Presentation with
            {
                Bindings = writer == SpanAncestorWriter.SpanOutput ? stock.Presentation.Bindings : [committed],
                Parameters = parameters,
                Spans = writer == SpanAncestorWriter.SpanOutput
                    ? [span, new("Visual/Mark2", default, outerPath, new(.6f, -1.6f, .1002f), 1f)]
                    : [span]
            } };
            Assert.Empty(Diagnostics(entry));
            var definition = new PartDefinition(RuntimeTestServices.Bundle, id, "Span basis", "Packed ancestors",
                entry.Metadata.Category, Colors.White, entry.Metadata.IconPath, packed, entry);
            var part = MachinePart.InstantiateArtwork(packed);
            try
            {
                var moving = part.GetNode<Node3D>(inputPath);
                var output = part.GetNode<Node3D>(outputPath);
                var parent = part.GetNode<Node3D>(parentPath);
                moving.SetDisableScale(disabled);
                part.Configure(RuntimeTestServices.Core.Presentation, definition);
                if (refuse)
                {
                    var old = output.Transform;
                    var error = Assert.Throws<ArgumentException>(part.EnsureConstructed);
                    Assert.Equal(writer == SpanAncestorWriter.SpanOutput ? "Invalid physical span binding." :
                        "A committed transform cannot write a physical span input after it is sampled.", error.Message);
                    Assert.Equal(old, output.Transform);
                }
                else
                {
                    godot.Tree.Root.AddChild(part);
                    if (writer != SpanAncestorWriter.SpanOutput)
                    {
                        var target = part.GetNode<Node3D>(node);
                        part.ApplyDeclaredProperty(0, RuntimeTestServices.Core.Presentation.ValueFor(property, 2f));
                        Assert.InRange(MathF.Abs(Observed(target, property) - 2f), 0f, .001f);
                        part.ApplyDeclaredProperty(0, RuntimeTestServices.Core.Presentation.ValueFor(property, 3f));
                        Assert.InRange(MathF.Abs(Observed(target, property) - 3f), 0f, .001f);
                    }

                    var end = parent.ToLocal(moving.ToGlobal(new(0f, .6f, 0f)));
                    // The metre-scale authored coil distinguishes a stale or spilled anchor with 1 mm local clearance.
                    Assert.InRange(output.Position.DistanceTo(end * .5f), 0f, .001f);
                    Assert.InRange(output.Basis.Y.DistanceTo(end), 0f, .001f);
                }
                Assert.Empty(godot.Errors.Drain());
            }
            finally { part.Free(); }
        }
        finally { artwork.Free(); }

        static float Observed(Node3D target, PresentationProperty property) => property switch
        {
            PresentationProperty.LocalY => target.Position.Y,
            PresentationProperty.LocalRotationZ => target.Rotation.Z,
            _ => target.Scale.Y
        };
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(2e38f)]
    public void ScaleDisabledSpanIgnoresUnrepresentableUnusedWorldTranslation(float parentX)
    {
        var id = new PartId("wound_spring");
        var stock = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([stock]));
        var artwork = registry.Definitions[id].Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            const string parentPath = "Visual/LargeSpan";
            const string movingPath = parentPath + "/Mark0";
            const string outputPath = parentPath + "/Coil";
            const float localX = 3e38f;
            var parent = new Node3D { Name = "LargeSpan", Scale = new(.5f, 2f, 1f), Position = new(parentX, 0f, 0f) };
            artwork.GetNode<Node3D>("Visual").AddChild(parent);
            parent.Owner = artwork;
            ReparentSpanArtwork(artwork, parent, "Visual/Mark0");
            ReparentSpanArtwork(artwork, parent, "Visual/Coil");
            parent.GetNode<Node3D>("Mark0").Position = new(localX, .8f, 0f);
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            var parameters = stock.Presentation.Parameters.Select(binding => binding.Node == "Visual/Mark0"
                ? binding with { Node = movingPath } : binding).ToArray();
            var entry = stock with { Presentation = stock.Presentation with
            {
                Parameters = parameters,
                Spans = [new(movingPath, new(0f, .6f, 0f), outputPath, new(localX, 0f, 0f), 1f)]
            } };
            var definition = new PartDefinition(RuntimeTestServices.Bundle, id, "Span basis", "Packed large translation",
                entry.Metadata.Category, Colors.White, entry.Metadata.IconPath, packed, entry);
            var part = MachinePart.InstantiateArtwork(packed);
            try
            {
                part.GetNode<Node3D>(movingPath).SetDisableScale(true);
                part.Configure(RuntimeTestServices.Core.Presentation, definition);
                part.EnsureConstructed();

                Assert.Equal(parentX != 0f, float.IsInfinity(parentX / .5f));
                Assert.Equal(parentX != 0f, float.IsPositiveInfinity(parentX + localX * .5f));
                var output = part.GetNode<Node3D>(outputPath);
                // The common parent doubles Y. Its normalized endpoint contributes .6/2 m above .8 m.
                // The midpoint and 1 m rest-axis allowance catch an incorrectly inherited endpoint scale.
                Assert.InRange(output.Position.DistanceTo(new(localX, .55f, 0f)), 0f, .001f);
                Assert.InRange(output.Basis.Y.DistanceTo(new(0f, 1.1f, 0f)), 0f, .001f);
                Assert.Empty(godot.Errors.Drain());
            }
            finally { part.Free(); }
        }
        finally { artwork.Free(); }
    }

    private static void ReparentSpanArtwork(Node3D artwork, Node3D parent, string path)
    {
        var node = artwork.GetNode<Node3D>(path);
        node.Owner = null;
        node.Reparent(parent, false);
        node.Owner = artwork;
    }

    [Fact]
    public async Task ScaleDisabledSpanInputUsesItsEffectiveMovingParentFrame()
    {
        var id = new PartId("wound_spring");
        var stock = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([stock]));
        var artwork = registry.Definitions[id].Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        using var disableScale = new GDScript { SourceCode = """
            extends MeshInstance3D
            func _init() -> void:
                set_disable_scale(true)
            """ };
        var fixture = "res://elements/.s6c-scaled-span-" + Guid.NewGuid().ToString("N") + ".tscn";
        try
        {
            const string parentPath = "Visual/Head/SpanFrame";
            const string movingPath = parentPath + "/Mark0";
            const string coilPath = parentPath + "/Coil";
            var frame = new Node3D { Name = "SpanFrame", Scale = new(2f, 3f, 4f) };
            artwork.GetNode<Node3D>("Visual/Head").AddChild(frame);
            frame.Owner = artwork;
            ReparentSpanArtwork(artwork, frame, "Visual/Mark0");
            ReparentSpanArtwork(artwork, frame, "Visual/Coil");
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            Assert.Equal(Error.Ok, ResourceSaver.Save(packed, fixture));

            var anchor = new Vector3(0f, .6f, .25f);
            var fixedEnd = new Vector3(0f, -.8f, 0f);
            var parameters = stock.Presentation.Parameters.Select(item => item.Node == "Visual/Mark0"
                ? item with { Node = movingPath, Multiplier = 1f, Offset = 0f } : item);
            var entry = stock with { Metadata = stock.Metadata with { ScenePath = fixture }, Presentation = stock.Presentation with
            {
                Parameters = [.. parameters, new(parentPath, PresentationProperty.ScaleY, "stroke", 1f, 2f)],
                Spans = [new(movingPath, new(anchor.X, anchor.Y, anchor.Z), coilPath, new(0f, -.8f, 0f), 1f)]
            } };
            using var scope = DeclaredPhysics.Scoped([entry]);
            await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
            var world = RuntimeTestServices.CreateWorld();
            world.Scale = new(1.25f, 2f, 1.5f);
            try
            {
                world.Registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
                // The native scale flag has no stored scene property. Set it on instantiation in this private fixture.
                Assert.Equal(Error.Ok, disableScale.Reload());
                artwork.GetNode<Node3D>(movingPath).SetScript(disableScale);
                Assert.Equal(Error.Ok, world.Registry.Definitions[id].Scene!.Pack(artwork));
                godot.Tree.Root.AddChild(world);
                await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness)));
                var owner = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0f, 3f, 0f, 0f, 0f, 0f, 1f);
                var construction = TennisBallTests.Scene(owner);
                var accepted = await world.ReplaceConstruction(construction);
                Assert.True(accepted.Applicable);
                Assert.Equal(WorkshopCommandOutcome.Applied, accepted.Result.Outcome);
                var part = Assert.Single(world.Parts);
                var moving = part.GetNode<Node3D>(movingPath);
                var parent = part.GetNode<Node3D>(parentPath);
                var coil = part.GetNode<Node3D>(coilPath);
                Assert.True(moving.IsScaleDisabled());
                var initial = CheckArt();
                // Without the detached world's scale, the normalized Y anchor would travel twice as far locally.
                Assert.True(MathF.Abs(initial.Y - (moving.Position.Y + anchor.Y / parent.Scale.Y)) > .05f);
                var values = entry.Metadata.Parameters.ToDictionary(item => item.Key, item => item.Key == "stroke" ? .4f : item.Default);
                part.ApplyPresentationParameters(values);
                Assert.Equal(.4f, moving.Position.Y);
                Assert.Equal(2f + .4f, parent.Scale.Y);
                var resized = CheckArt();
                Assert.True(initial.DistanceTo(resized) > .05f);

                var presentation = new WorkshopPhysicalPresentation();
                var head = part.GetNode<Node3D>("Visual/Head");
                var headId = construction.Instances.Identities.Body(owner.Id, new(1));
                var turn = CanonicalRotation.Normalize(0f, 0f, 1f, 0f);
                var live = new PresentedBodySet([new(headId, new(32, 48, 0), default, turn)]);
                presentation.Apply(new([part], []),world.GlobalTransform, live);
                Assert.InRange(head.GlobalPosition.DistanceTo(world.ToGlobal(new(2f, 3f, 0f))), 0f, .001f);
                Assert.InRange(head.GlobalBasis.Y.DistanceTo(-world.GlobalBasis.Y), 0f, .001f);
                var disabled = CheckArt();
                Assert.True(disabled.DistanceTo(moving.Transform * anchor) > .25f);

                moving.SetDisableScale(false);
                // Godot takes the flag up when the node is written. The page writes no equal pose, and no part changes the flag while it lives.
                moving.Transform = moving.Transform;
                presentation.Apply(new([part], []),world.GlobalTransform, live);
                var enabled = CheckArt();
                Assert.InRange(enabled.DistanceTo(moving.Transform * anchor), 0f, .001f);
                Assert.True(disabled.DistanceTo(enabled) > .25f);

                coil.SetDisableScale(true);
                var old = (head.Transform, moving.Transform, coil.Transform);
                var refusal = Assert.Throws<ArgumentException>(() => presentation.Apply(new([part], []),world.GlobalTransform,
                    new PresentedBodySet([new(headId, new(64, 48, 0), default, turn)])));
                Assert.Equal("Scale-disabled native span output cannot represent its authored length.", refusal.Message);
                Assert.Equal(old, (head.Transform, moving.Transform, coil.Transform));

                moving.SetDisableScale(true);
                coil.SetDisableScale(false);
                Assert.Equal(WorkshopCommandOutcome.Applied, (await world.RunWorkshop()).Result.Outcome);
                world._Process(0);
                Assert.True(CheckArt().DistanceTo(initial) > .05f);
                var reset = await world.ResetWorkshop();
                Assert.True(reset.Applicable);
                Assert.Equal(WorkshopCommandOutcome.Applied, reset.Result.Outcome);
                Assert.InRange(CheckArt().DistanceTo(initial), 0f, .001f);
                Assert.Empty(godot.Errors.Drain());

                Vector3 CheckArt()
                {
                    var end = parent.ToLocal(moving.ToGlobal(anchor));
                    // A millimetre distinguishes inherited scale on this visible anchor and matching coil long axis.
                    Assert.InRange(coil.Position.DistanceTo((end + fixedEnd) * .5f), 0f, .001f);
                    Assert.InRange(coil.Basis.Y.DistanceTo(end - fixedEnd), 0f, .001f);
                    return end;
                }
            }
            finally { world.Free(); }
        }
        finally
        {
            artwork.Free();
            System.IO.File.Delete(ProjectSettings.GlobalizePath(fixture));
        }
    }

    [Fact]
    public void NestedLivePosesUseScaleDisabledFrameAndRefuseAnInvalidLaterSpanAtomically()
    {
        var id = new PartId("wound_spring");
        var stock = DeclaredPhysics.Of(id);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([stock]));
        var artwork = registry.Definitions[id].Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            const string framePath = "Visual/Head/Frame";
            const string shaftPath = framePath + "/Shaft";
            const string laterPath = framePath + "/LaterSpan";
            var head = artwork.GetNode<Node3D>("Visual/Head");
            var shaft = artwork.GetNode<Node3D>("Visual/Shaft");
            var frame = new Node3D { Name = "Frame", Scale = new(2f, 3f, 4f) };
            head.AddChild(frame); frame.Owner = artwork;
            shaft.Owner = null;
            shaft.Reparent(frame, false); shaft.Owner = artwork;
            var later = new Node3D { Name = "LaterSpan" };
            frame.AddChild(later); later.Owner = artwork;
            Assert.Equal(Error.Ok, packed.Pack(artwork));

            var mechanical = stock.Mechanical!;
            var slider = mechanical.Sliders[0];
            var hinge = mechanical.Hinges[0];
            var firstSpan = Assert.Single(stock.Presentation.Spans);
            var entry = stock with
            {
                Mechanical = mechanical with
                {
                    Sliders = [slider with { BaseFrame = slider.BaseFrame with { Position = new(0f, .875f, 0f) } }],
                    Hinges = [hinge with { BaseFrame = hinge.BaseFrame with { Position = new(-.625f, -.5f, .5f) } }]
                },
                Presentation = stock.Presentation with
                {
                    Bodies = [stock.Presentation.Bodies[0], stock.Presentation.Bodies[1] with { Node = shaftPath }],
                    Spans = [firstSpan, new(shaftPath, System.Numerics.Vector3.Zero, laterPath, new(-.625f, -1.375f, .5f), 3e-40f)]
                }
            };
            var definition = new PartDefinition(RuntimeTestServices.Bundle, id, "Native spans", "Packed nested frame",
                entry.Metadata.Category, Colors.White, entry.Metadata.IconPath, packed, entry);
            var part = MachinePart.InstantiateArtwork(packed);
            try
            {
                var liveFrame = part.GetNode<Node3D>(framePath);
                liveFrame.SetDisableScale(true);
                part.Configure(RuntimeTestServices.Core.Presentation, definition);
                godot.Tree.Root.AddChild(part);
                using var scoped = DeclaredPhysics.Scoped([entry]);
                var owner = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0f, 0f, 0f, 0f, 0f, 0f, 1f);
                var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(owner));
                var identities = construction.Instances.Identities;
                var compiled = CompiledSceneFixture.Compile(construction);
                part.AuthoredId = owner.Id;
                part.StageInstalledPresentation(owner, identities, WorkshopPhysicalPresentation.IndexInitialBodies(compiled.Physics), Transform3D.Identity)();
                var liveHead = part.GetNode<Node3D>("Visual/Head");
                var liveShaft = part.GetNode<Node3D>(shaftPath);
                var output = part.GetNode<Node3D>(laterPath);
                var coil = part.GetNode<Node3D>(firstSpan.SpanNode);
                Assert.Equal(Vector3.Zero, output.Basis.Y);
                var initialCoil = coil.Transform;

                var presentation = new WorkshopPhysicalPresentation();
                var headId = identities.Body(owner.Id, new(1));
                var shaftId = identities.Body(owner.Id, new(2));
                var halfTurn = CanonicalRotation.Normalize(0f, 0f, 1f, 0f);
                PresentedBodySet Update(float x, float shaftY) => new(
                [
                    Body(headId, new(x, 1f, 0f), halfTurn),
                    Body(shaftId, new(x + .625f, shaftY, .5f), CanonicalRotation.Identity)
                ]);
                presentation.Apply(new([part], []),Transform3D.Identity, Update(2f, 2.34375f));
                // A millimetre detects stale parent pose, inherited scale, and any world/local axis spill.
                Assert.InRange(liveFrame.GlobalBasis.X.DistanceTo(Vector3.Left), 0f, .001f);
                Assert.InRange(liveHead.GlobalPosition.DistanceTo(new(2f, 1f, 0f)), 0f, .001f);
                Assert.InRange(liveShaft.GlobalPosition.DistanceTo(new(2.625f, 2.34375f, .5f)), 0f, .001f);
                Assert.InRange(output.Position.DistanceTo(new(-.625f, -1.359375f, .5f)), 0f, .001f);
                Assert.NotEqual(initialCoil, coil.Transform);

                var before = (liveHead.Transform, liveShaft.Transform, coil.Transform, output.Transform);
                var refusal = Assert.Throws<WorkshopEditRejectedException>(() =>
                    presentation.Apply(new([part], []),Transform3D.Identity, Update(3f, 2.125f)));
                Assert.Equal(WorkshopEditRejection.OutOfRange, refusal.Reason);
                Assert.Equal("Unrepresentable native physical span.", refusal.Message);
                Assert.Equal(before, (liveHead.Transform, liveShaft.Transform, coil.Transform, output.Transform));
                Assert.Empty(godot.Errors.Drain());
            }
            finally { part.Free(); }
        }
        finally { artwork.Free(); }

        static PresentedBody Body(GpuBodyId id, Vector3 at, CanonicalRotation rotation)
        {
            var x = WorkshopInput.Position(at.X);
            var y = WorkshopInput.Position(at.Y);
            var z = WorkshopInput.Position(at.Z);
            return new(id, new(x.Cell, y.Cell, z.Cell), new(x.Local, y.Local, z.Local), rotation);
        }
    }

    [Fact]
    public void RegistryRefusesColourOnNativeNonMesh()
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var binding = Assert.Single(pulley.Presentation.Bindings);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([pulley]));
        var part = registry.Create(new("pulley"));
        try { Assert.IsType<Node3D>(part.GetNode(binding.Node)); }
        finally { part.Free(); }
        var invalid = WithBinding(pulley, 0, binding with
        {
            Property = PresentationProperty.AlbedoRed, Mapping = PresentationValueMapping.ClampToEndpoints
        });
        Assert.Empty(Diagnostics(invalid));
        AssertRegistryArtworkRefusal(registry, invalid, "Declared colour target lacks its material.");
    }

    private static void AssertRegistryArtworkRefusal(PartRegistry registry, BundleEntry entry, string reason)
    {
        var error = Assert.Throws<System.IO.InvalidDataException>(() => registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry])));
        Assert.Contains(entry.Metadata.Id + ".Presentation", error.Message);
        Assert.Equal(reason, Assert.IsType<ArgumentException>(error.InnerException).Message);
    }

    [Fact]
    public void MissingAuthoredVisualRefusesBeforeApplyingArtwork()
    {
        var entry = DeclaredPhysics.Of(new("balloon"));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var part = registry.Create(new("balloon"));
        try
        {
            var visual = part.GetNode<Node3D>("Visual");
            visual.Free();
            var envelope = part.GetNode<MeshInstance3D>("Envelope");
            envelope.Scale = Vector3.One * .875f;
            Assert.Equal("Declared scene requires an authored Visual node.", Assert.Throws<ArgumentException>(part.EnsureConstructed).Message);
            Assert.Null(part.GetNodeOrNull<Node3D>("Visual"));
            Assert.Equal(Vector3.One * .875f, envelope.Scale);
        }
        finally { part.Free(); }
    }

    [Fact]
    public void LatePackedCatalogueRefusalPreservesInstalledArtwork()
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var balloon = DeclaredPhysics.Of(new("balloon"));
        Assert.True(pulley.Metadata.PaletteOrder < balloon.Metadata.PaletteOrder);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([pulley, balloon]));
        var priorPhysics = registry.Physics;
        var priorPorts = registry.Ports;
        var priorFree = registry.Free;
        var priorElements = registry.Elements;
        var prior = registry.Definitions[new("balloon")];
        var livePart = registry.Create(prior.PartId);
        var artwork = prior.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        var fixture = "res://elements/.s6c-missing-visual-" + Guid.NewGuid().ToString("N") + ".tscn";
        try
        {
            livePart.EnsureConstructed();
            var envelope = livePart.GetNode<MeshInstance3D>("Envelope");
            var originalMesh = envelope.Mesh;
            artwork.GetNode<Node3D>("Visual").Free();
            Assert.Equal(Error.Ok, packed.Pack(artwork));
            Assert.Equal(Error.Ok, ResourceSaver.Save(packed, fixture));
            var bad = balloon with { Metadata = balloon.Metadata with { ScenePath = fixture } };
            Assert.Empty(Diagnostics(bad));

            var error = Assert.Throws<System.IO.InvalidDataException>(() =>
                registry.Load(RuntimeTestServices.Bundle.WriteEntries([bad, pulley])));
            Assert.Contains("balloon.Presentation", error.Message);
            Assert.Equal("Declared scene requires an authored Visual node.", Assert.IsType<ArgumentException>(error.InnerException).Message);
            Assert.Same(prior, registry.Definitions[prior.PartId]);
            Assert.Same(priorPhysics, registry.Physics);
            Assert.Same(priorPorts, registry.Ports);
            Assert.Same(priorFree, registry.Free);
            Assert.Same(priorElements, registry.Elements);
            Assert.Same(originalMesh, envelope.Mesh);
            Assert.NotNull(envelope.Mesh);
            var replacement = registry.Create(prior.PartId);
            try { replacement.EnsureConstructed(); }
            finally { replacement.Free(); }
        }
        finally
        {
            System.IO.File.Delete(ProjectSettings.GlobalizePath(fixture));
            artwork.Free();
            livePart.Free();
        }
    }

    public enum RootArtwork { Balloon, RopeAnchor }

    [Theory]
    [InlineData(RootArtwork.Balloon)]
    [InlineData(RootArtwork.RopeAnchor)]
    public void RootArtworkCastsItsAuthoredPlacementBounds(RootArtwork artwork)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var id = artwork == RootArtwork.Balloon ? new PartId("balloon") : new PartId("rope_anchor");
        var part = registry.Create(id);
        var shadows = new PlacementShadows();
        try
        {
            part.Position = new(2f, 3f, 4f);
            part.Quaternion = Quaternion.FromEuler(new(.29f, -.36f, .42f));
            godot.Tree.Root.AddChild(part);
            godot.Tree.Root.AddChild(shadows);
            var meshPath = artwork == RootArtwork.Balloon ? "Envelope" : "Visual_Eye";
            Assert.Same(part, part.GetNode<MeshInstance3D>(meshPath).GetParent());
            Assert.Same(part, part.GetNode<Node3D>("Loc_Port_Tie").GetParent());
            Assert.Same(part.GetNode<Node3D>("Visual"), part.Visual);
            Assert.Empty(part.Visual.GetChildren());
            if (artwork == RootArtwork.Balloon)
            {
                part.ApplyDeclaredProperty(0, new(new AnimationScale(.5f)));
                part.ApplyDeclaredProperty(1, new(new AnimationMetres(-.5f)));
            }

            string[] contributors = artwork == RootArtwork.Balloon
                ? ["Envelope", "Neck", "String", "Carrier"] : ["Visual_Mount", "Visual_Eye"];
            var expected = AuthoredRootBounds(part, contributors);
            AssertPlacementBounds(expected, Assert.IsType<Aabb>(PlacementShadows.ArtworkBounds(part)));
            shadows.Follow([part], null, null, true);
            var ends = PalettePlacementTests.DashEnds(shadows);
            Assert.NotEmpty(ends);
            var planeMinimum = new Vector3(-7.65f, -.42f, -4.65f);
            AssertPlacementBounds(new(planeMinimum, expected.End - planeMinimum),
                ends.Aggregate(new Aabb(ends[0], Vector3.Zero), (box, end) => box.Expand(end)));
        }
        finally { shadows.Free(); part.Free(); }
    }

    /// <summary>One part moves and is lost from the drawing, because another part cannot be measured in that picture. failure: the outline of
    /// the moved part stays at its old place in every later picture.</summary>
    [Fact]
    public void AnOutlineThatWasNotDrawnIsDrawnInTheNextPicture()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var (moved, other) = (registry.Create(new("rope_anchor")), registry.Create(new("rope_anchor")));
        var shadows = new PlacementShadows();
        try
        {
            foreach (var node in new Node[] { moved, other, shadows }) godot.Tree.Root.AddChild(node);
            shadows.Follow([moved, other], null, null, true);
            moved.Position = new(4f, 0f, 0f);
            godot.Tree.Root.RemoveChild(other);
            var eye = other.GetNode<MeshInstance3D>("Visual_Eye");
            other.MoveArtwork(eye, eye.Transform.Translated(Vector3.Up));
            Assert.Throws<ArgumentException>(() => shadows.Follow([moved, other], null, null, true));
            _ = godot.Errors.Drain(); // Godot reports the place of a part that hangs nowhere.
            godot.Tree.Root.AddChild(other);

            shadows.Follow([moved, other], null, null, true);

            var right = Assert.IsType<Aabb>(PlacementShadows.ArtworkBounds(moved)).End.X;
            Assert.InRange(PalettePlacementTests.DashEnds(shadows).Max(end => end.X), right - .001f, right + .001f);
        }
        finally { shadows.Free(); moved.Free(); other.Free(); }
    }

    private static Aabb AuthoredRootBounds(MachinePart part, IEnumerable<string> contributors)
    {
        Aabb? bounds = null;
        foreach (var path in contributors)
        {
            var mesh = part.GetNode<MeshInstance3D>(path);
            Assert.Same(part, mesh.GetParent());
            // The source vertices give tessellated extrema independently of the native instance AABB query.
            var vertices = mesh.Mesh!.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var local = new Aabb(vertices[0], Vector3.Zero);
            foreach (var vertex in vertices) local = local.Expand(vertex);
            var world = (part.GlobalTransform * mesh.Transform) * local;
            bounds = bounds is { } prior ? prior.Merge(world) : world;
        }
        return Assert.IsType<Aabb>(bounds);
    }

    private static Aabb CentreBox(Vector3 centre, Vector3 size) => new(centre - size * .5f, size);

    private static void AssertPlacementBounds(Aabb expected, Aabb actual)
    {
        // One millimetre allows native mesh extrema and transform round-off while detecting a lost or added outline contributor.
        Assert.InRange(expected.Position.DistanceTo(actual.Position), 0f, .001f);
        Assert.InRange(expected.End.DistanceTo(actual.End), 0f, .001f);
    }

    [Fact]
    public void HiddenAuthoredArtworkClearsDashesAndPreservesBothGizmoMinimums()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var part = registry.Create(new("rope_anchor"));
        var viewport = new SubViewport { Size = new(640, 480) };
        var shadows = new PlacementShadows();
        var gizmo = new RotationGizmo();
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 4f, Position = new(0, 0, 8) };
        godot.Tree.Root.AddChild(viewport);
        try
        {
            viewport.AddChild(part);
            viewport.AddChild(shadows);
            viewport.AddChild(gizmo);
            viewport.AddChild(camera);
            camera.MakeCurrent();
            gizmo.Show(PartHandles.Move);
            shadows.Follow([part], null, null, true);
            bool Dashed() => PalettePlacementTests.DashEnds(shadows).Length > 0;
            Assert.True(Dashed());

            var mount = part.GetNode<MeshInstance3D>("Visual_Mount");
            var eye = part.GetNode<MeshInstance3D>("Visual_Eye");
            mount.Hide();
            eye.Hide();
            // Every change of a part's artwork goes through the part, which counts it.
            part.MoveArtwork(eye, eye.Transform.Translated(Vector3.Up));
            var proxy = part.GetNode<MeshInstance3D>("col_visual_eye");
            proxy.Position += Vector3.One * 6f;
            proxy.Show();
            using var large = new BoxMesh { Size = Vector3.One * 8f };
            var generated = new MeshInstance3D { Mesh = large };
            part.Visual.AddChild(generated);
            Assert.True(proxy.IsVisibleInTree() && proxy.GetBase().IsValid);
            Assert.True(generated.IsVisibleInTree() && generated.GetBase().IsValid);

            Assert.Null(PlacementShadows.ArtworkBounds(part));
            shadows.Follow([part], null, null, true);
            Assert.False(Dashed());
            gizmo.Follow(part, true, camera);
            Assert.True(gizmo.Visible);
            var centre = camera.UnprojectPosition(part.GlobalPosition);
            var worldMinimum = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right * .85f).DistanceTo(centre);
            Assert.True(worldMinimum > 66f);
            AssertProjectedGizmoRadius(camera, part, gizmo, worldMinimum);

            camera.Size = 16f;
            gizmo.Follow(part, true, camera);
            Assert.True(camera.UnprojectPosition(part.GlobalPosition + Vector3.Right * .85f).DistanceTo(centre) < 64f);
            AssertProjectedGizmoRadius(camera, part, gizmo, 65f);

            mount.Show();
            part.MoveArtwork(eye, eye.Transform.Translated(Vector3.Down));
            var expected = CentreBox(new(0, 0, -.3f), new(.55f, .55f, .16f));
            AssertPlacementBounds(expected, Assert.IsType<Aabb>(PlacementShadows.ArtworkBounds(part)));
            shadows.Follow([part], null, null, true);
            Assert.True(Dashed());
        }
        finally { viewport.Free(); }
    }

    /// <summary>A press before the next frame takes no handle of the part chosen before, whether the player hid the handles or chose them for
    /// another part. failure: within one slow frame, a press turns a part that is no longer chosen. Control: once the handles stand around the
    /// new part, a press on them turns that part.</summary>
    [Theory]
    [InlineData(PartHandles.None)]
    [InlineData(PartHandles.Turn)]
    public void NoHandleOfThePartChosenBeforeIsTaken(PartHandles next)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var (before, now) = (registry.Create(new("rope_anchor")), registry.Create(new("rope_anchor")));
        (before.Position, now.Position) = (Vector3.Left * 1.2f, Vector3.Right * 1.2f);
        var viewport = new SubViewport { Size = new(640, 480) };
        var gizmo = new RotationGizmo();
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 4f, Position = new(0, 0, 8) };
        godot.Tree.Root.AddChild(viewport);
        try
        {
            viewport.AddChild(before);
            viewport.AddChild(now);
            viewport.AddChild(gizmo);
            viewport.AddChild(camera);
            camera.MakeCurrent();
            var (beforeStood, nowStood) = (before.Basis, now.Basis);
            gizmo.Show(PartHandles.Turn);
            gizmo.Follow(before, true, camera);
            var press = camera.UnprojectPosition(gizmo.HandlePosition(2));

            gizmo.Show(next); // No frame follows.
            Assert.False(gizmo.Begin(camera, press, 0f));
            Assert.False(gizmo.Dragging);

            gizmo.Show(PartHandles.Turn);
            gizmo.Follow(now, true, camera);
            var handle = gizmo.HandlePosition(2);
            Assert.True(gizmo.Begin(camera, camera.UnprojectPosition(handle), 0f));
            var turned = now.GlobalPosition + new Quaternion(Vector3.Back, .5f) * (handle - now.GlobalPosition);
            Assert.True(gizmo.Drag(camera, camera.UnprojectPosition(turned), false));
            Assert.True(now.Basis.X.DistanceTo(nowStood.X) > .2f); // A turn of .5 moves the end of the axis by about .5.
            Assert.Equal(beforeStood, before.Basis);
        }
        finally { viewport.Free(); }
    }

    [Fact]
    public void VisibleAuthoredArtworkSetsGizmoRadiusWithoutCollisionPolygonMeshes()
    {
        var id = new PartId("rope_anchor");
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var definition = registry.Definitions[id];
        var artwork = definition.Scene!.Instantiate<Node3D>();
        using var packed = new PackedScene();
        try
        {
            var body = new StaticBody3D { Name = "Physics" };
            var polygon = new CollisionPolygon3D { Name = "Polygon", Polygon = [new(0f, 0f), new(1f, 0f), new(0f, 1f)] };
            using var box = new BoxMesh();
            var proxy = new MeshInstance3D { Name = "ProxyDecoration", Mesh = box, Position = Vector3.Right * 6f };
            artwork.GetNode<Node3D>("Visual").AddChild(body);
            body.AddChild(polygon);
            polygon.AddChild(proxy);
            SetSceneOwner(body, artwork);
            Assert.Equal(Error.Ok, packed.Pack(artwork));
        }
        finally { artwork.Free(); }

        var part = MachinePart.InstantiateArtwork(packed);
        part.Configure(RuntimeTestServices.Core.Presentation, definition);
        part.Scale = Vector3.One * 3f;
        var viewport = new SubViewport { Size = new(640, 480) };
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 4f, Position = new(0f, 0f, 8f) };
        var gizmo = new RotationGizmo();
        godot.Tree.Root.AddChild(viewport);
        try
        {
            viewport.AddChild(part);
            viewport.AddChild(camera);
            viewport.AddChild(gizmo);
            camera.MakeCurrent();
            gizmo.Show(PartHandles.Move);
            var expected = AuthoredRootBounds(part, ["Visual_Mount", "Visual_Eye"]);
            var proxy = part.GetNode<MeshInstance3D>("Visual/Physics/Polygon/ProxyDecoration");
            Assert.True(proxy.IsVisibleInTree() && proxy.GetBase().IsValid);
            Assert.True((proxy.GlobalTransform * proxy.GetAabb()).End.X > expected.End.X + 1f);
            AssertPlacementBounds(expected, Assert.IsType<Aabb>(PlacementShadows.ArtworkBounds(part)));

            gizmo.Follow(part, true, camera);
            var centre = camera.UnprojectPosition(part.GlobalPosition);
            var radius = .55f * expected.Size.Length();
            var radiusPixels = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right * radius).DistanceTo(centre);
            var minimumPixels = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right * .85f).DistanceTo(centre);
            var capPixels = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right * 2.5f).DistanceTo(centre);
            Assert.InRange(radiusPixels, MathF.Max(65f, minimumPixels) + 2f, capPixels - 2f);
            AssertProjectedGizmoRadius(camera, part, gizmo, radiusPixels);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { viewport.Free(); }
    }

    private static void AssertProjectedGizmoRadius(Camera3D camera, MachinePart part, RotationGizmo gizmo, float expectedPixels)
    {
        var centre = camera.UnprojectPosition(part.GlobalPosition);
        var pixels = camera.UnprojectPosition(gizmo.HandlePosition(0)).DistanceTo(centre);
        // The pointer selects at whole-pixel coordinates. Allow one pixel for projection and input rounding.
        Assert.InRange(pixels, expectedPixels - 1f, expectedPixels + 1f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvalidNativeOverridePreservesInstalledWorkshop(bool zeroRadius)
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters =
            [
                new("size", "Size", ParameterUnit.Metre, ParameterKind.Real, 0f, 4f, 2f, []),
                new("tint", "Tint", ParameterUnit.None, ParameterKind.Real, 0f, 2f, .25f, [])
            ] },
            Presentation = pulley.Presentation with
            {
                ResizeAxes = PresentationAxes.X,
                Sizing = new(new(2, 1, 1), new(.5f, 0, 0), new(0, 0, 0), [new("size", PresentationAxes.X)]),
                Parameters = [new("Visual/Wheel/Visual_WheelBody", PresentationProperty.AlbedoRed, "tint", 1f, 0f)]
            }
        };
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        using var scope = DeclaredPhysics.Scoped([entry]);
        var world = RuntimeTestServices.CreateWorld();
        var id = new PartId("pulley");
        world.Registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        godot.Tree.Root.AddChild(world);
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness)));
            WorkshopGenericInstance Part(ulong owner, float x, InstanceParameterCollection? values) =>
                WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(owner), x, 4f, 0f, 0f, 0f, 0f, 1f, values);
            WorkshopConstruction Scene(InstanceParameterCollection? values = null, InstanceParameterCollection? earlier = null) =>
                TennisBallTests.Scene(Part(1, -5f, earlier), Part(2, 0f, values));
            static InstanceParameterCollection Values(float size, float tint) => new([new(new("size"), size), new(new("tint"), tint)]);

            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                (await world.ReplaceConstruction(Scene())).Result);
            var first = world.Parts.Single(candidate => candidate.AuthoredId == new GpuBodyId(1));
            var part = world.Parts.Single(candidate => candidate.AuthoredId == new GpuBodyId(2));
            var firstMesh = first.GetNode<MeshInstance3D>("Visual/Wheel/Visual_WheelBody");
            var firstMaterial = Assert.IsType<StandardMaterial3D>(firstMesh.MaterialOverride);
            var mesh = part.GetNode<MeshInstance3D>("Visual/Wheel/Visual_WheelBody");
            var material = Assert.IsType<StandardMaterial3D>(mesh.MaterialOverride);
            Assert.Equal(1f, part.PickRadius);
            Assert.Equal(.25f, material.AlbedoColor.R);

            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.ReplaceConstruction(Scene(Values(3f, .5f)))).Result.Outcome);
            var previous = world.Construction.Revision;
            var authority = world.WorkshopRead.Revision;
            var epoch = world.WorkshopRead.Epoch;
            Assert.Equal(new Vector3(3f, 1f, 1f), part.Dimensions);
            Assert.Equal(1.5f, part.PickRadius);
            Assert.Equal(.5f, material.AlbedoColor.R);

            var refused = await world.ReplaceConstruction(Scene(zeroRadius ? Values(0f, .625f) : Values(4f, 2f), Values(4f, .75f)));
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction), refused.Result);
            Assert.True(refused.Applicable);
            Assert.Equal(previous, world.Construction.Revision);
            Assert.Equal(authority, world.WorkshopRead.Revision);
            Assert.Equal(previous, harness.Simulation.Scene.Revision);
            Assert.Equal(epoch, world.WorkshopRead.Epoch);
            Assert.Equal(WorkshopSimulationPhase.Building, world.WorkshopPhase);
            Assert.Equal(WorkshopTransportState.Ready, world.TransportState);
            Assert.False(world.HasPendingCommand);
            Assert.Equal([first, part], world.Parts);
            Assert.Equal(new Vector3(2f, 1f, 1f), first.Dimensions);
            Assert.Equal(.25f, firstMaterial.AlbedoColor.R);
            Assert.Same(firstMaterial, firstMesh.MaterialOverride);
            Assert.Same(material, mesh.MaterialOverride);
            Assert.Equal(new Vector3(3f, 1f, 1f), part.Dimensions);
            Assert.Equal(1.5f, part.PickRadius);
            Assert.Equal(.5f, material.AlbedoColor.R);

            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.ReplaceConstruction(Scene(Values(4f, .625f)))).Result.Outcome);
            Assert.Equal(previous.Value + 1, world.Construction.Revision.Value);
            Assert.Equal(2f, part.PickRadius);
            Assert.Equal(.625f, material.AlbedoColor.R);
        }
        finally { world.Free(); godot.Engine.Iteration(); }
    }

    public enum SizingSource { Real, Whole, Boolean, Choice, ReusedKey, WrongFlags }

    [Theory]
    [InlineData(SizingSource.Real)]
    [InlineData(SizingSource.Whole)]
    [InlineData(SizingSource.Boolean)]
    [InlineData(SizingSource.Choice)]
    [InlineData(SizingSource.ReusedKey)]
    [InlineData(SizingSource.WrongFlags)]
    public void SizingRequiresDistinctPhysicalParametersAndMatchingAxes(SizingSource source)
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var kind = source switch
        {
            SizingSource.Whole => ParameterKind.WholeNumber,
            SizingSource.Boolean => ParameterKind.Boolean,
            SizingSource.Choice => ParameterKind.Choice,
            _ => ParameterKind.Real
        };
        var discreteControl = kind is ParameterKind.Boolean or ParameterKind.Choice;
        var key = new ParameterDescriptor("size", "Size", ParameterUnit.None, kind, 0, discreteControl ? 1 : 4, 1,
            kind == ParameterKind.Choice ? ["Short", "Long"] : []);
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters = [key] },
            Presentation = pulley.Presentation with
            {
                ResizeAxes = source is SizingSource.ReusedKey or SizingSource.WrongFlags ? PresentationAxes.XZ : PresentationAxes.X,
                Sizing = new(new(1, 1, 1), new(.5f, 0, 0), new(0, 0, 0), source == SizingSource.ReusedKey
                    ? [new(key.Key, PresentationAxes.X), new(key.Key, PresentationAxes.Z)] : [new(key.Key, PresentationAxes.X)])
            }
        };
        var actual = Diagnostics(entry);
        if (source is SizingSource.Real or SizingSource.Whole)
            Assert.Empty(actual);
        else
            Assert.Equal([Domain(source == SizingSource.WrongFlags ? "Presentation.Sizing.Axes" : "Presentation.Sizing.Parameter")], actual);
    }

    [Fact]
    public void AttachedPartCannotResolveSiblingAsOwnedArtwork()
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var entry = pulley with
        {
            Presentation = pulley.Presentation with
            {
                Bindings = [.. pulley.Presentation.Bindings, Assert.Single(pulley.Presentation.Bindings) with
                {
                    Node = "../Victim", Property = PresentationProperty.EmissionRed,
                    Mapping = PresentationValueMapping.ClampToEndpoints, From = .75f, To = 1f
                }]
            }
        };
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([pulley]));
        var part = DirectPart(registry, entry);
        var holder = new Node3D();
        var material = new StandardMaterial3D { EmissionEnabled = false, Emission = new(.125f, .25f, .5f) };
        using var box = new BoxMesh();
        var victim = new MeshInstance3D { Name = "Victim", Mesh = box, MaterialOverride = material };
        holder.AddChild(victim);
        holder.AddChild(part);
        try
        {
            Assert.Equal(victim.GetInstanceId(), part.GetNode<Node3D>("../Victim").GetInstanceId());
            var before = NativeState.Capture(victim);
            var error = Assert.Throws<ArgumentException>(part.EnsureConstructed);
            Assert.Contains("outside its part", error.Message);
            Assert.Same(material, victim.MaterialOverride);
            Assert.Equal(before, NativeState.Capture(victim));
        }
        finally { holder.Free(); }
    }

    [Fact]
    public void InvalidLaterParameterDefaultLeavesArtworkUntouched()
    {
        const string node = "Visual/Wheel/Visual_WheelBody";
        const string parameter = "tint";
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters = [new(parameter, "Tint", ParameterUnit.None, ParameterKind.Real, 0, 2, 2, [])] },
            Presentation = pulley.Presentation with
            {
                Parameters =
                [
                    new("Visual/Wheel", PresentationProperty.LocalY, parameter, 1f, 0f),
                    new(node, PresentationProperty.EmissionGreen, parameter, .25f, 0f),
                    new(node, PresentationProperty.AlbedoRed, parameter, 1f, 0f)
                ]
            }
        };
        Assert.Empty(Diagnostics(entry));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([pulley]));
        var previous = registry.Definitions[new("pulley")];
        var refused = Assert.Throws<System.IO.InvalidDataException>(() => registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry])));
        Assert.Equal("value", Assert.IsType<ArgumentOutOfRangeException>(refused.InnerException).ParamName);
        Assert.Same(previous, registry.Definitions[new("pulley")]);

        var part = DirectPart(registry, entry);
        try
        {
            var mesh = part.GetNode<MeshInstance3D>(node);
            var wheel = part.GetNode<Node3D>("Visual/Wheel");
            var existing = new StandardMaterial3D { AlbedoColor = new(.125f, .25f, .5f), EmissionEnabled = false };
            mesh.MaterialOverride = existing;
            wheel.Position = new(0, .125f, 0);
            var before = NativeState.Capture(mesh);
            var error = Assert.Throws<ArgumentOutOfRangeException>(part.EnsureConstructed);
            Assert.Equal("value", error.ParamName);
            Assert.Same(existing, mesh.MaterialOverride);
            Assert.Equal(before, NativeState.Capture(mesh));
            Assert.Equal(new Vector3(0, .125f, 0), wheel.Position);
        }
        finally { part.Free(); }
    }

    private static MachinePart DirectPart(PartRegistry registry, BundleEntry entry)
    {
        var source = registry.Definitions[new PartId(entry.Metadata.Id)];
        var definition = new PartDefinition(RuntimeTestServices.Bundle, source.PartId, source.Title, source.Description,
            source.Category, source.Color, source.IconPath, source.Scene, entry);
        var part = MachinePart.InstantiateArtwork(source.Scene!);
        part.Configure(RuntimeTestServices.Core.Presentation, definition);
        return part;
    }

    [Fact]
    public void NativeWholeNumberResizeRetainsCurrentParameters()
    {
        var pulley = DeclaredPhysics.Of(new("pulley"));
        const string node = "Visual/Wheel";
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters =
            [
                new("width_probe", "Width probe", ParameterUnit.Metre, ParameterKind.WholeNumber, 2f, 6f, 2f, []),
                new("offset_probe", "Offset probe", ParameterUnit.Metre, ParameterKind.Real, 0f, 1f, .25f, [])
            ] },
            Presentation = pulley.Presentation with
            {
                ResizeAxes = PresentationAxes.X,
                Sizing = new(new(2, 1, 1), new(.5f, 0, 0), new(0, 0, 0), [new("width_probe", PresentationAxes.X)]),
                Parameters =
                [
                    new(node, PresentationProperty.ScaleX, "width_probe", 1, 0),
                    new(node, PresentationProperty.LocalY, "offset_probe", 1, 0)
                ]
            }
        };
        Assert.Empty(Diagnostics(entry));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var part = registry.Create(new("pulley"));
        try
        {
            part.EnsureConstructed();
            var target = part.GetNode<Node3D>(node);
            Assert.Equal(.25f, target.Position.Y);
            part.ApplyPresentationParameters(new Dictionary<string, float> { ["width_probe"] = 2, ["offset_probe"] = .75f });
            part.SetDimensions(new(2.5f, 1f, 1f));
            Assert.Equal(new Vector3(3, 1, 1), part.Dimensions);
            AssertComponents(new(3, 1, 1), target.Scale, .0001f);
            Assert.Equal(.75f, target.Position.Y);
            part.SetDimensions(new(.75f, 1f, 1f));
            Assert.Equal(2f, part.Dimensions.X);
            AssertComponents(new(2, 1, 1), target.Scale, .0001f);
            Assert.Equal(.75f, target.Position.Y);
            part.SetDimensions(new(9.25f, 1f, 1f));
            Assert.Equal(6f, part.Dimensions.X);
            AssertComponents(new(6, 1, 1), target.Scale, .0001f);
            Assert.Equal(.75f, target.Position.Y);
        }
        finally { part.Free(); }
    }

    [Fact]
    public async Task PresentationOutputDomainsUseActualGuideRead()
    {
        var pulley = ForDriver(PresentationDriver.CommittedWheelAngle);
        var guide = Assert.Single(pulley.Entry.Ports);
        var owner = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(1), 0, 6, 0, 0, 0, 0, 1);
        var light = WeightTests.Placed(2, -1, 3, 0, 2);
        var heavy = WeightTests.Placed(3, 1, 3, 0, 6);
        // Same loaded-guide setup as GuideBench: tangent path length from both authored weight ties.
        var left = new System.Numerics.Vector3(-1, 3, 0) + DeclaredPorts.Current.LocalPosition(light, new PortId("Tie"));
        var right = new System.Numerics.Vector3(1, 3, 0) + DeclaredPorts.Current.LocalPosition(heavy, new PortId("Tie"));
        var length = UprightWheels.Lay(left, right,
            new RouteGuide(new System.Numerics.Vector3(0, 6, 0) + guide.GuideOffset, guide.GuideRadius)).TotalLength;
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(owner, light, heavy),
            Connections: new(new WorkshopConnection(light.Id, new PortId("Tie"), owner.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, length / 2),
                new WorkshopConnection(owner.Id, new PortId("Tie"), heavy.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, length / 2)));
        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        var scene = harness.Simulation.Scene;
        var track = Assert.Single(scene.Presentation);
        var fixture = new Fixture(pulley.Entry, pulley.Index, construction, scene, track);
        var initial = harness.Committed;
        // A 3-second stall guard allows ordinary loaded motion to leave the unit range on either signed side.
        for (var tick = 0; tick < 360 && MathF.Abs(GuideAngle(harness.Committed, track)) <= 1.25f; tick++)
            await harness.AdvanceOne();
        var moving = harness.Committed;
        var angle = GuideAngle(moving, track);
        Assert.True(MathF.Abs(angle) > 1.25f, "A loaded guide must turn far enough to exceed the unit output range.");

        CheckGuideOutput(fixture, initial, moving, PresentationProperty.AlbedoRed, PresentationCurve.Linear, 0, 1, Math.Clamp(angle, 0, 1));
        CheckGuideOutput(fixture, initial, moving, PresentationProperty.UniformScale, PresentationCurve.Linear, 1, 2, Math.Clamp(angle, 1, 2));
        var endpoint = angle > 0 ? .5f : -.5f;
        CheckGuideOutput(fixture, initial, moving, PresentationProperty.LocalRotationZ, PresentationCurve.ExponentialFollow, -.5f, .5f,
            endpoint * (1f - MathF.Exp(-1f)));
        var signed = Evaluator(fixture, initial);
        signed.Accept(Response(moving, 2));
        Near(angle, ReadSample(signed, fixture, Time(moving)).Number);
    }

    private static float GuideAngle(WorkshopRead read, CompiledPresentationTrack track) =>
        Assert.Single(read.Presentation.Guides.ToArray(), row => row.Guide == track.Guide).Angle;

    private static void CheckGuideOutput(Fixture fixture, WorkshopRead initial, WorkshopRead moving,
        PresentationProperty property, PresentationCurve curve, float from, float to, float expected)
    {
        var response = curve == PresentationCurve.ExponentialFollow ? 4f : 0f;
        var binding = fixture.Binding with { Property = property, From = from, To = to, Curve = curve, Response = response };
        RefuseLocal(fixture, binding, "Presentation.Value");
        var invalid = fixture.Track with { Declaration = fixture.Track.Declaration with
            { Property = property, From = from, To = to, Curve = curve, Response = response } };
        Reject(fixture, invalid);

        Assert.Empty(Diagnostics(fixture, binding with { Mapping = PresentationValueMapping.ClampToEndpoints }));
        var track = invalid with { Declaration = invalid.Declaration with { Mapping = PresentationValueMapping.ClampToEndpoints } };
        var clamped = fixture with { Scene = Recreate(fixture, track), Track = track };
        var evaluator = Evaluator(clamped, initial);
        evaluator.Accept(Response(moving, 2));
        var time = new PhysicalTime(Time(moving).Ordinal + 120);
        Near(expected, ReadSample(evaluator, clamped, time).Number);
    }

    [Fact]
    public void CoordinateTravelPresentationCueIsRefused()
    {
        var windmill = DeclaredPhysics.Of(new("windmill"));
        Assert.Contains(windmill.Events, item => item.Kind == SimulationEventKind.CoordinateTravelReached && item.CoordinateTravel.HasValue);
        var fixture = Installed(windmill, 0);
        Assert.Empty(Diagnostics(windmill));
        var cue = fixture.Binding with
        {
            Driver = PresentationDriver.Event, Curve = PresentationCurve.SmoothStep, Duration = .25f,
            Event = SimulationEventKind.CoordinateTravelReached, Actuator = null
        };
        RefuseLocal(fixture, cue, "Presentation.Event");
        Reject(fixture, fixture.Track with
        {
            Actuator = null, Declaration = fixture.Track.Declaration with
            {
                Driver = cue.Driver, Curve = cue.Curve, Duration = cue.Duration,
                Event = cue.Event
            }
        });
    }

    [Fact]
    public void DirectResetRequiresSingleStatePayload()
    {
        const PresentationValueMapping state = PresentationValueMapping.StateValues;
        var three = new PresentationStateValues(.125f, 0, 0);
        var four = new PresentationFourStateValues(.25f, 0, 0, 0);
        var phases = new PrismaticPhaseValues(0, 0, 0, 0, 0, .5f);
        var work = new PresentationFiniteWorkValues(.75f, 0, 0, 0, 0, 0);
        Assert.Equal(.125f, PresentationDriverRules.InitialValue(state, 0, 1, three, null));
        Assert.Equal(.25f, PresentationDriverRules.InitialValue(state, 0, 1, null, four));
        Assert.Equal(.5f, PresentationDriverRules.InitialValue(state, 0, 1, null, null, phases));
        Assert.Equal(.75f, PresentationDriverRules.InitialValue(state, 0, 1, null, null, null, work));
        Assert.Throws<ArgumentException>(() => PresentationDriverRules.InitialValue(state, 0, 1, null, null));
        Assert.Throws<ArgumentException>(() => PresentationDriverRules.InitialValue(state, 0, 1, three, four));
    }

    [Fact]
    public async Task MissingSourceDoesNotPublishStagedRead()
    {
        var pulley = ForDriver(PresentationDriver.CommittedWheelAngle);
        var follow = pulley.Binding with
        {
            Mapping = PresentationValueMapping.ClampToEndpoints, Curve = PresentationCurve.ExponentialFollow, Response = 4f
        };
        var battery = ForDriver(PresentationDriver.CommittedSupply);
        var endpoint = battery.Binding with { Property = PresentationProperty.LocalX, From = 0f, To = 1f, Duration = .5f };
        var pulleyEntry = WithBinding(pulley.Entry, pulley.Index, follow);
        var immediate = pulley.Binding with { Property = PresentationProperty.LocalX, From = -.5f, To = .5f };
        pulleyEntry = pulleyEntry with { Presentation = pulleyEntry.Presentation with { Bindings = [.. pulleyEntry.Presentation.Bindings, immediate] } };
        var batteryEntry = WithBinding(battery.Entry, battery.Index, endpoint);
        var fan = FanIntegrationTests.Fan();
        var pulleyOwner = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(2), 4, 4, 0, 0, 0, 0, 1);
        var early = PlacedParts.Battery(new(3), 8, 4, 0);
        var late = PlacedParts.Battery(new(4), 12, 4, 0);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(fan, pulleyOwner, early, late));
        await using var harness = await WorkshopIntegrationHarness.Initialized(construction.Settings);
        using var scope = DeclaredPhysics.Scoped([pulleyEntry, batteryEntry]);
        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();
        var scene = harness.Simulation.Scene;
        var rateTrack = Assert.Single(scene.Presentation, track => track.Owner == fan.Id);
        var followTrack = Assert.Single(scene.Presentation, track => track.Owner == pulleyOwner.Id && track.Binding == pulley.Index);
        var immediateTrack = Assert.Single(scene.Presentation, track => track.Owner == pulleyOwner.Id && track.Binding != pulley.Index);
        var endpointTrack = Assert.Single(scene.Presentation, track => track.Owner == early.Id && track.Binding == battery.Index);
        var omitted = Assert.Single(scene.Presentation, track => track.Owner == late.Id && track.Binding == battery.Index);
        Assert.Equal(PresentationCurve.IntegratedRate, rateTrack.Declaration.Curve);
        Assert.Equal(new[] { fan.Id, pulleyOwner.Id, early.Id, late.Id }, scene.Presentation.Select(track => track.Owner).Distinct());

        var read = harness.Committed;
        var initial = read with { Electrical = new(ElectricalSources(read).Select(source => source.Id == endpointTrack.Source
            ? source with { Enabled = ElectricalEnable.Disabled } : source).ToArray()) };
        var evaluator = new WorkshopDeclaredPresentation(RuntimeTestServices.Animation, scene, Response(initial, 1));
        Assert.Equal(-.5f, AtTrack(evaluator.Advance(Time(read)), immediateTrack));
        await harness.Advance(30); // One quarter second of committed flow, less than a full cycle at the Fan's declared rate.
        var update = WithGuide(harness.Committed, followTrack, 1f);
        Assert.True(update.Airflow[0].FlowSpeed > 0f);
        var missing = update with { Electrical = new(ElectricalSources(update).Where(source => source.Id != omitted.Source).ToArray()) };
        var error = Assert.Throws<ArgumentException>(() => evaluator.Accept(Response(missing, 2)));
        Assert.Equal("Declared presentation query is absent from the committed read.", error.Message);
        var afterRefusal = new PhysicalTime(Time(update).Ordinal + 120);
        var refused = evaluator.Advance(afterRefusal);
        Assert.Equal(0f, AtTrack(refused, rateTrack));
        Assert.Equal(0f, AtTrack(refused, followTrack));
        Assert.Equal(0f, AtTrack(refused, endpointTrack));
        Assert.Equal(-.5f, AtTrack(refused, immediateTrack));
        Assert.Equal(read.Tick, evaluator.Endpoint.Read.Tick);
        Assert.Equal(1UL, evaluator.Endpoint.Publication.Value);

        evaluator.Accept(Response(update, 2));
        var admitted = evaluator.Advance(new(afterRefusal.Ordinal + 120));
        var seconds = (Time(update).Ordinal - Time(read).Ordinal) / 480f;
        Near(18f * seconds, AtTrack(admitted, rateTrack)); // Fan's authored 18 rad/s, no wrap in this interval.
        Near(1f - MathF.Exp(-1f), AtTrack(admitted, followTrack));
        Near(.5f, AtTrack(admitted, endpointTrack));
        Assert.Equal(.5f, AtTrack(admitted, immediateTrack));
    }

    private static IEnumerable<ElectricalSourceRead> ElectricalSources(WorkshopRead read) =>
        Enumerable.Range(0, read.Electrical.Count).Select(index => read.Electrical[index]);

    private static float AtTrack(IReadOnlyList<DeclaredPresentationSample> samples, CompiledPresentationTrack track) =>
        Assert.Single(samples, sample => sample.Target == track.Target && sample.Owner == track.Owner && sample.Binding == track.Binding).Value.Number;

    [Fact]
    public async Task UnrepresentableGuideProjectionRefusesBeforePublication()
    {
        var pulley = ForDriver(PresentationDriver.CommittedWheelAngle);
        var signed = pulley.Binding with { Property = PresentationProperty.LocalX, From = 0f, To = MathF.ScaleB(float.MaxValue, -1) };
        var entry = WithBinding(pulley.Entry, pulley.Index, signed);
        Assert.Empty(Diagnostics(entry));
        var fixture = Installed(entry, pulley.Index);
        var read = await Committed(fixture);
        var evaluator = Evaluator(fixture, WithGuide(read, fixture.Track, .25f));
        var initial = ReadSample(evaluator, fixture, Time(read));
        Assert.Equal(AnimationProperty.LocalTranslation, initial.Property);
        Assert.Equal(MathF.ScaleB(float.MaxValue, -3), initial.Number);

        var update = Next(read);
        // Four radians is finite and valid for this real compiled guide, but projects to twice float.MaxValue.
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            evaluator.Accept(Response(WithGuide(update, fixture.Track, 4f), 2)));
        Assert.Equal("value", error.ParamName);
        Assert.Equal(1UL, evaluator.Endpoint.Publication.Value);
        Assert.Equal(read.Tick, evaluator.Endpoint.Read.Tick);
        Assert.Equal(initial, ReadSample(evaluator, fixture, Time(update)));

        evaluator.Accept(Response(WithGuide(update, fixture.Track, .5f), 2));
        var admitted = ReadSample(evaluator, fixture, Time(update));
        Assert.Equal(AnimationProperty.LocalTranslation, admitted.Property);
        Assert.Equal(MathF.ScaleB(float.MaxValue, -2), admitted.Number);
        Assert.Equal(2UL, evaluator.Endpoint.Publication.Value);
        Assert.Equal(update.Tick, evaluator.Endpoint.Read.Tick);

        var next = Next(update);
        var rebound = Response(WithGuide(next, fixture.Track, 1f), 0) with
        {
            Kind = WorkshopResponseKind.Acknowledgement,
            Projection = new(2)
        };
        var malformed = rebound with { Read = WithGuide(next, fixture.Track, 4f) };
        Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(() => evaluator.ValidateRebind(fixture.Scene, malformed)).ParamName);
        Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(() => evaluator.Rebind(fixture.Scene, malformed)).ParamName);
        Assert.Equal(1UL, evaluator.Endpoint.Projection.Value);
        Assert.Equal(2UL, evaluator.Endpoint.Publication.Value);
        Assert.Equal(update.Tick, evaluator.Endpoint.Read.Tick);
        Assert.Equal(admitted, ReadSample(evaluator, fixture, Time(next)));

        evaluator.ValidateRebind(fixture.Scene, rebound);
        Assert.Equal(1UL, evaluator.Endpoint.Projection.Value);
        Assert.Equal(2UL, evaluator.Endpoint.Publication.Value);
        Assert.Equal(update.Tick, evaluator.Endpoint.Read.Tick);
        Assert.Equal(admitted, ReadSample(evaluator, fixture, Time(next)));

        evaluator.Rebind(fixture.Scene, rebound);
        Assert.Equal(2UL, evaluator.Endpoint.Projection.Value);
        Assert.Equal(0UL, evaluator.Endpoint.Publication.Value);
        Assert.Equal(next.Tick, evaluator.Endpoint.Read.Tick);
        var reset = ReadSample(evaluator, fixture, Time(next));
        Assert.Equal(AnimationProperty.LocalTranslation, reset.Property);
        Assert.Equal(MathF.ScaleB(float.MaxValue, -1), reset.Number);
    }

    [Fact]
    public async Task CannonCueUsesAuthoredReturnStroke()
    {
        var cannon = DeclaredPhysics.Of(new("cannon"));
        var index = Array.FindIndex(cannon.Presentation.Bindings.ToArray(), binding => binding.Event == SimulationEventKind.FiniteWorkReleased);
        var construction = Build(cannon);
        var payload = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(2), 6, 4, 0, 0, 0, 0, 1);
        construction = construction with { Instances = construction.Instances.With(payload) };
        var scene = CompiledSceneFixture.Compile(construction);
        var track = Assert.Single(scene.Presentation, row => row.Binding == index && row.Owner == new GpuBodyId(1));
        var fixture = new Fixture(cannon, index, construction, scene, track);
        var read = await Committed(fixture);
        var evaluator = Evaluator(fixture, read);
        var start = new PhysicalTime(Time(read).Ordinal + 4);
        var occurrence = new SimulationEventRecord(1, read.Tick.Value + 1, SimulationEventKind.FiniteWorkReleased,
            new(fixture.Track.FiniteWork.Value), payload.Id.Value, (uint)start.Ordinal, 0f, 1f, 1, 0);
        evaluator.AcceptEvents(new(read.Epoch.Value, 0, [occurrence]), Projection(read));
        const float neutral = -.22f;
        const float recoil = -.38f;
        Assert.Equal(neutral, ReadSample(evaluator, fixture, start).Number);
        // The return phase is three quarters of the authored .45-second return after .08 seconds of rise.
        var returning = start.AddElapsed(default, AnimationTestTime.Seconds(.08 + .45 * .75));
        Near(neutral + (recoil - neutral) * MathF.Tanh(.103515625f), ReadSample(evaluator, fixture, returning).Number);
        Assert.Equal(neutral, ReadSample(evaluator, fixture, start.AddElapsed(default, AnimationTestTime.Seconds(.6))).Number);
    }

    [Fact]
    public void ParameterOnlyColourAndEmissionShareAnOwnedCopyPerMesh()
    {
        const string node = "Visual/Wheel/Visual_WheelBody";
        const string alias = "Visual/Wheel/../Wheel/Visual_WheelBody";
        const string tint = "tint_probe";
        const string glow = "emission_probe";
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var entry = pulley with
        {
            Metadata = pulley.Metadata with { Parameters =
            [
                new(tint, "Tint", ParameterUnit.None, ParameterKind.Real, 0f, 1f, .25f, []),
                new(glow, "Glow", ParameterUnit.None, ParameterKind.Real, 0f, 1f, .125f, [])
            ] },
            Presentation = pulley.Presentation with { Parameters =
            [
                new(node, PresentationProperty.AlbedoRed, tint, 1f, 0f),
                new(alias, PresentationProperty.EmissionGreen, glow, 1f, 0f)
            ] }
        };
        Assert.Empty(Diagnostics(entry));
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var first = registry.Create(new("pulley"));
        var sibling = registry.Create(new("pulley"));
        try
        {
            var firstMesh = first.GetNode<MeshInstance3D>(node);
            var siblingMesh = sibling.GetNode<MeshInstance3D>(node);
            Assert.Equal(firstMesh.GetInstanceId(), first.GetNode<MeshInstance3D>(alias).GetInstanceId());
            var authored = Assert.IsType<StandardMaterial3D>(firstMesh.GetActiveMaterial(0));
            Assert.Same(authored, siblingMesh.GetActiveMaterial(0));
            Assert.False(authored.EmissionEnabled);
            var authoredAlbedo = authored.AlbedoColor;
            var authoredEmission = authored.Emission;
            first.EnsureConstructed();
            Assert.Same(authored, siblingMesh.GetActiveMaterial(0));
            sibling.EnsureConstructed();
            var firstCopy = Assert.IsType<StandardMaterial3D>(firstMesh.MaterialOverride);
            var siblingCopy = Assert.IsType<StandardMaterial3D>(siblingMesh.MaterialOverride);
            Assert.NotSame(authored, firstCopy);
            Assert.NotSame(authored, siblingCopy);
            Assert.NotSame(firstCopy, siblingCopy);

            first.ApplyPresentationParameters(new Dictionary<string, float> { [tint] = .75f, [glow] = .625f });
            Assert.Equal(.75f, firstCopy.AlbedoColor.R);
            Assert.Equal(.625f, firstCopy.Emission.G);
            Assert.True(firstCopy.EmissionEnabled);
            Assert.Equal(.25f, siblingCopy.AlbedoColor.R);
            Assert.Equal(.125f, siblingCopy.Emission.G);
            Assert.True(siblingCopy.EmissionEnabled);
            Assert.Equal(authoredAlbedo, authored.AlbedoColor);
            Assert.Equal(authoredEmission, authored.Emission);
            Assert.False(authored.EmissionEnabled);
        }
        finally
        {
            sibling.Free();
            first.Free();
        }
    }

    [Fact]
    public void OwnedEmissionCopyEnablesDisabledAuthoredMaterial()
    {
        const string nodePath = "Visual/Wheel/Visual_WheelBody";
        var pulley = DeclaredPhysics.Of(new("pulley"));
        var original = Assert.Single(pulley.Presentation.Bindings);
        var entry = WithBinding(pulley, 0, original with
        {
            Node = nodePath, Property = PresentationProperty.EmissionRed, Mapping = PresentationValueMapping.ClampToEndpoints
        });
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load(RuntimeTestServices.Bundle.WriteEntries([entry]));
        var part = registry.Create(new("pulley"));
        var mesh = part.GetNode<MeshInstance3D>(nodePath);
        var authored = Assert.IsType<StandardMaterial3D>(mesh.GetActiveMaterial(0));
        Assert.False(authored.EmissionEnabled);
        godot.Tree.Root.AddChild(part);
        try
        {
            var owned = Assert.IsType<StandardMaterial3D>(mesh.MaterialOverride);
            Assert.NotSame(authored, owned);
            Assert.True(owned.EmissionEnabled);
            Assert.False(authored.EmissionEnabled);
            part.ApplyDeclaredProperty(0, AnimationValue.Channel(AnimationProperty.ColourRed, new(.75f)));
            Assert.Equal(.75f, owned.Emission.R);
            Assert.False(authored.EmissionEnabled);
        }
        finally
        {
            part.Free();
        }
    }
}
