using CuriousContraptions.Abstractions.Mechanical;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.BundleElements.Tests;

/// <summary>Story 9A.4 AC4: generation fails naming the package and the field (the spec's edge-case matrix).</summary>
public sealed class BundleValidatorTests
{

    [Fact]
    public void ResidenceCapabilityRejectsMalformedRegionsBindingsAndParticipationWithoutThrowing()
    {
        var entry = FixtureBake.Entry(new Fixture
        {
            Parameters = [new("participation", "Participation", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"])]
        });
        var capturePayloads = TargetSelector.OfClasses(new TargetClassId("capture-payload"));
        var residence = new Abstractions.Mechanical.ResidenceSensorDescriptor(
            new(1), new(0),
            new(-.66f, -.4f, -.66f), new(.66f, .45f, .66f),
            Abstractions.Mechanical.MechanicalValue.Fixed(1.5f),
            Abstractions.Mechanical.MechanicalValue.Fixed(.35f),
            Abstractions.Mechanical.MechanicalValue.Fixed(.02f), "participation",
            CuriousContraptions.Gpu.ResidenceOccupancy.CentreInVolume,
            Target: capturePayloads,
            Position: Vector3.Zero,
            Rotation: Quaternion.Identity);
        var guide = new Abstractions.Mechanical.PlanarGuideDescriptor(
            new(1), new(0),
            new(-1.1f, .5f, -1.1f), new(1.1f, 1.5f, 1.1f), .5f,
            Abstractions.Mechanical.MechanicalValue.Fixed(0f), Abstractions.Mechanical.MechanicalValue.Fixed(0f),
            Target: capturePayloads,
            Position: Vector3.Zero,
            Rotation: Quaternion.Identity);

        IReadOnlyList<Bundle.BundleError> CheckResidence(Abstractions.Mechanical.ResidenceSensorDescriptor value) =>
            Bundle.BundleValidator.Validate([new("Fixture", entry with { Mechanical = entry.Mechanical! with { ResidenceSensors = [value] } })]);
        IReadOnlyList<Bundle.BundleError> CheckGuide(Abstractions.Mechanical.PlanarGuideDescriptor value) =>
            Bundle.BundleValidator.Validate([new("Fixture", entry with { Mechanical = entry.Mechanical! with { PlanarGuides = [value] } })]);

        Assert.Empty(CheckResidence(residence));
        Assert.Empty(CheckGuide(guide));
        // ENGINE-SENSOR-VOLUMES V12: the capture floors admit their own values (1/64 m margin, 1.125 m/s limit) and refuse below them.
        Assert.Empty(CheckResidence(residence with
        {
            UpperMargin = Abstractions.Mechanical.MechanicalValue.Fixed(1f / 64f), SpeedLimit = Abstractions.Mechanical.MechanicalValue.Fixed(1.125f)
        }));

        foreach (var invalid in new[]
        {
            residence with { ParticipationParameter = null! },
            residence with { ParticipationParameter = "" },
            residence with { ParticipationParameter = "unknown" },
            residence with { Minimum = new(float.NaN, 0f, 0f) },
            residence with { Maximum = residence.Minimum },
            residence with { UpperMargin = Abstractions.Mechanical.MechanicalValue.Fixed(-1f) },
            residence with { UpperMargin = Abstractions.Mechanical.MechanicalValue.Fixed(.015f) },
            residence with { SpeedLimit = Abstractions.Mechanical.MechanicalValue.Fixed(0f) },
            residence with { SpeedLimit = Abstractions.Mechanical.MechanicalValue.Fixed(1.12f) },
            residence with { Occupancy = (CuriousContraptions.Gpu.ResidenceOccupancy)0 },
            residence with { Occupancy = (CuriousContraptions.Gpu.ResidenceOccupancy)3 },
            residence with { Dwell = Abstractions.Mechanical.MechanicalValue.FromParameter("unknown") },
            residence with { Position = new(float.NaN, 0f, 0f) },
            residence with { Rotation = new(1f, 1f, 1f, 1f) },
            residence with { Target = new((TargetSelectorKind)99) },
            residence with { Target = new(TargetSelectorKind.Classes) },
            residence with { Target = TargetSelector.OfClasses(new TargetClassId("Capture payload")) }
        }) Assert.NotEmpty(CheckResidence(invalid));

        foreach (var invalid in new[]
        {
            guide with { Minimum = new(float.PositiveInfinity, 0f, 0f) },
            guide with { Maximum = guide.Minimum },
            guide with { SupportHeight = 17f },
            guide with { SupportMargin = Abstractions.Mechanical.MechanicalValue.Fixed(1.01f) },
            guide with { MaximumAcceleration = Abstractions.Mechanical.MechanicalValue.Fixed(12.01f) },
            guide with { Position = new(float.NaN, 0f, 0f) },
            guide with { Rotation = new(1f, 1f, 1f, 1f) },
            guide with { Target = new((TargetSelectorKind)99) },
            guide with { Target = TargetSelector.OfClasses(new TargetClassId("capture-payload"), new TargetClassId("capture-payload")) },
            guide with { Target = new(TargetSelectorKind.Classes, "named", [new TargetClassId("capture-payload")]) }
        }) Assert.NotEmpty(CheckGuide(invalid));

        Assert.NotEmpty(Bundle.BundleValidator.Validate([new("Fixture", entry with
        {
            Metadata = entry.Metadata with { Parameters = [] },
            Mechanical = entry.Mechanical! with { ResidenceSensors = [residence] }
        })]));

        // D11: list members carry distinct nonzero local ids and frames among the package's bodies (this fixture has one body).
        IReadOnlyList<Bundle.BundleError> CheckLists(Abstractions.Mechanical.ResidenceSensorDescriptor[] sensors,
            Abstractions.Mechanical.PlanarGuideDescriptor[] guides) =>
            Bundle.BundleValidator.Validate([new("Fixture", entry with
            {
                Mechanical = entry.Mechanical! with { ResidenceSensors = sensors, PlanarGuides = guides }
            })]);
        Assert.Empty(CheckLists([residence, residence with { Id = new(2) }], [guide, guide with { Id = new(2) }]));
        Assert.Contains(CheckLists([residence, residence], []), error => error.Detail.Contains("ResidenceSensors[1].Id"));
        Assert.Contains(CheckLists([residence with { Id = default }], []), error => error.Detail.Contains("ResidenceSensors[0].Id"));
        Assert.Contains(CheckLists([residence with { Frame = new(1) }], []), error => error.Detail.Contains("ResidenceSensors[0].Frame"));
        Assert.Contains(CheckLists([], [guide, guide]), error => error.Detail.Contains("PlanarGuides[1].Id"));
        Assert.Contains(CheckLists([], [guide with { Frame = new(1) }]), error => error.Detail.Contains("PlanarGuides[0].Frame"));
    }

    // D13: a part's own target classes are valid, distinct names, and only a dynamic part carries them.
    [Fact]
    public void TargetClassesAreValidDistinctNamesOnADynamicPartOnly()
    {
        var ball = FixtureBake.Entry(new Fixture());
        IReadOnlyList<Bundle.BundleError> Check(KinematicMode mode, params TargetClassId[] classes) =>
            Bundle.BundleValidator.Validate([new("Fixture", ball with
            {
                Mechanical = ball.Mechanical! with { KinematicMode = mode, TargetClasses = classes }
            })]);
        var staticErrors = Check(KinematicMode.Static, new TargetClassId("capture-payload"));
        Assert.Contains(staticErrors, error => error.Detail.Contains("TargetClasses.Owner"));
        Assert.DoesNotContain(Check(KinematicMode.Static), error => error.Detail.Contains("TargetClasses"));
        Assert.DoesNotContain(Check(KinematicMode.Dynamic, new TargetClassId("capture-payload"), new TargetClassId("class-37")),
            error => error.Detail.Contains("TargetClasses"));
        foreach (var invalid in new[] { "", "Capture", "capture-", "-capture", "capture--payload", "7class", new string('a', 65) })
            Assert.Contains(Check(KinematicMode.Dynamic, new TargetClassId(invalid)), error => error.Detail.Contains("TargetClasses[0]"));
        Assert.Contains(Check(KinematicMode.Dynamic, new TargetClassId("capture-payload"), new TargetClassId("capture-payload")),
            error => error.Detail.Contains("TargetClasses[1]"));
    }

    // PLAY-CONNECT-1a: the player reads a setting's label. Failure excluded: a part delivered with a nameless setting, an identifier
    // for a name, a name too long for its row, or two settings that read the same.
    [Theory]
    [InlineData("", BundleErrorCode.EmptyText)]
    [InlineData(" Speed", BundleErrorCode.EmptyText)]
    [InlineData("top_speed", BundleErrorCode.OutOfRange)]
    [InlineData("Speed of the wheel", BundleErrorCode.OutOfRange)]
    [InlineData("Torque", BundleErrorCode.DuplicateId)]
    public void ASettingLabelIsUpToThreePlainWordsAndUniqueInItsPart(string label, BundleErrorCode expected)
    {
        var speed = new ParameterDescriptor("speed", "Top wheel speed", ParameterUnit.None, ParameterKind.Real, 0f, 1f, .5f, []);
        var torque = speed with { Key = "torque", Label = "Torque" };
        var entry = FixtureBake.Entry(new Fixture());
        IReadOnlyList<Bundle.BundleError> Labels(string text) => [.. Bundle.BundleValidator.Validate([new("Fixture",
            entry with { Metadata = entry.Metadata with { Parameters = [torque, speed with { Label = text }] } })])
            .Where(error => error.Detail.Contains(".Label", StringComparison.Ordinal))];
        Assert.Empty(Labels(speed.Label));
        Assert.Equal(expected, Assert.Single(Labels(label)).Code);
    }

    // Discharge owns qualification and speed; an independently identified store owns its capacity and charge.
    [Fact]
    public void ContactDischargeRequiresExactStoreAndTypedSpeed()
    {
        var strength = new ParameterDescriptor("strength", "Strength", ParameterUnit.MetrePerSecond, ParameterKind.Real, 0f, 20f, 8f, [], ParameterEditorPolicy.Clamp);
        var entry = FixtureBake.Entry(new Fixture { Parameters = [strength] });
        var work = new ContactWorkDescriptor(new("work"), new(0), new(1), MechanicalValue.FromParameter("strength"), .05f, 72);
        var energy = CuriousContraptions.Gpu.EnergyExpression.Direct(MechanicalValue.Fixed(400f));
        var store = new CuriousContraptions.Gpu.EnergyStoreDescriptor(new(1), new(0), energy, energy, MechanicalValue.Fixed(100f));
        Bundle.BundleEntry With(ContactWorkDescriptor value, params ParameterDescriptor[] parameters) =>
            entry with { Metadata = entry.Metadata with { Parameters = parameters },
                Mechanical = entry.Mechanical! with { ContactWorks = [value], EnergyStores = [store] } };
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate) => Bundle.BundleValidator.Validate([new("Fixture", candidate)]);
        Assert.Empty(Check(With(work, strength)));
        Assert.Empty(Check(With(work, strength with { Maximum = 64f })));
        // The longest cooldown is the longest Run a level may declare: 300 s of 480 Hz physical steps.
        foreach (var edge in new[] { work with { CooldownPhysicalSteps = 9 }, work with { CooldownPhysicalSteps = 144000 },
                     work with { Threshold = 0f }, work with { Threshold = 64f } })
            Assert.Empty(Check(With(edge, strength)));
        foreach (var (name, candidate) in new[]
        {
            ("missing parameter", With(work)),
            ("unknown key", With(work with { TargetSpeed = MechanicalValue.FromParameter("unknown") }, strength)),
            ("wrong unit", With(work, strength with { Unit = ParameterUnit.Metre })),
            ("negative minimum", With(work, strength with { Minimum = -1f })),
            ("maximum above admitted speed", With(work, strength with { Maximum = 65f })),
            ("absent store", With(work with { Store = new(2) }, strength)),
            ("absent owner", With(work with { Owner = new(1) }, strength)),
            ("negative threshold", With(work with { Threshold = -.01f }, strength)),
            ("threshold above admitted speed", With(work with { Threshold = 64.5f }, strength)),
            ("nonfinite threshold", With(work with { Threshold = float.PositiveInfinity }, strength)),
            ("short cooldown", With(work with { CooldownPhysicalSteps = 8 }, strength)),
            ("long cooldown", With(work with { CooldownPhysicalSteps = 144001 }, strength)),
            ("duplicate identity", With(work, strength) with { Mechanical = With(work, strength).Mechanical! with { ContactWorks = [work, work] } })
        }) Assert.True(Check(candidate).Any(error => error.Detail.Contains(".ContactWorks.", StringComparison.Ordinal)), name);
        // ENGINE-CONTACT-OBSERVATIONS D2: a work may be owned by a dynamic body; the same work on a dynamic element has no work error.
        var dynamicOwner = With(work, strength) with { Mechanical = With(work, strength).Mechanical! with { KinematicMode = KinematicMode.Dynamic } };
        Assert.DoesNotContain(Check(dynamicOwner), error => error.Detail.Contains(".ContactWorks.", StringComparison.Ordinal));
    }

    // ENGINE-CONTACT-OBSERVATIONS C12: a work without a store is the repeating qualified hit. It is admitted at TargetSpeed 0 and
    // refused with its typed reason when its TargetSpeed can exceed 0 anywhere in its parameter's range (a parameter of range 0–20 m/s).
    // Failure excluded: a store-less work refused, or one admitted that could release speed it never pays for.
    [Fact]
    public void AStorelessContactWorkIsAdmittedOnlyAtTargetSpeedZero()
    {
        var strength = new ParameterDescriptor("strength", "Strength", ParameterUnit.MetrePerSecond, ParameterKind.Real, 0f, 20f, 8f, [], ParameterEditorPolicy.Clamp);
        var entry = FixtureBake.Entry(new Fixture { Parameters = [strength] });
        var hit = new ContactWorkDescriptor(new("hit"), new(0), null, MechanicalValue.Fixed(0f), .5f, 72);
        Bundle.BundleEntry With(ContactWorkDescriptor value) =>
            entry with { Metadata = entry.Metadata with { Parameters = [strength] },
                Mechanical = entry.Mechanical! with { ContactWorks = [value], EnergyStores = [] } };
        Assert.Empty(Bundle.BundleValidator.Validate([new("Fixture", With(hit))]));
        var refused = Assert.Single(Bundle.BundleValidator.Validate([new("Fixture",
            With(hit with { TargetSpeed = MechanicalValue.FromParameter("strength") }))]));
        Assert.Equal(AdmissionRefusal.StorelessWorkWithTargetSpeed, refused.Refusal);
    }

    // Story 10.5: a compliant surface admits exactly the runtime declaration's domain (CompliantSurfaceDeclaration.Validate): half
    // extents and stroke 1/1024–16 m, rest height within ±16 m, arrival depth finite in (0, stroke/2), tension 120–1200 N/m, damping
    // ratio 0.08–0.8, on a static owner.
    [Fact]
    public void CompliantSurfaceCapabilityAdmitsTheRuntimeDomainAndRefusesOutsideIt()
    {
        var entry = FixtureBake.Entry(new CompliantFixture(), FixtureBake.Bed, []);
        var surface = entry.Mechanical!.CompliantSurface!.Value;
        Bundle.BundleEntry With(CompliantSurfaceDescriptor value, KinematicMode mode = KinematicMode.Static) =>
            entry with { Mechanical = entry.Mechanical! with { KinematicMode = mode, CompliantSurface = value } };
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate) => Bundle.BundleValidator.Validate([new("Fixture", candidate)]);
        const float least = 1f / 1024f;
        foreach (var admitted in new[]
        {
            surface,
            surface with { Tension = MechanicalValue.Fixed(120f), DampingRatio = MechanicalValue.Fixed(.08f) },
            surface with { Tension = MechanicalValue.Fixed(1200f), DampingRatio = MechanicalValue.Fixed(.8f) },
            surface with { HalfExtents = new(least, least), MaxStroke = least, ArrivalDepth = least / 4f },
            surface with { HalfExtents = new(16f, 16f), MaxStroke = 16f, RestHeight = 16f },
            surface with { RestHeight = -16f },
        }) Assert.Empty(Check(With(admitted)));
        var below = MathF.BitDecrement(least);
        foreach (var (name, invalid, field) in new[]
        {
            ("half x below 1/1024 m", surface with { HalfExtents = new(below, .9f) }, "HalfExtents"),
            ("half z below 1/1024 m", surface with { HalfExtents = new(1.2f, below) }, "HalfExtents"),
            ("half x above 16 m", surface with { HalfExtents = new(MathF.BitIncrement(16f), .9f) }, "HalfExtents"),
            ("zero half z", surface with { HalfExtents = new(1.2f, 0f) }, "HalfExtents"),
            ("nonfinite half z", surface with { HalfExtents = new(1.2f, float.NaN) }, "HalfExtents"),
            ("rest above 16 m", surface with { RestHeight = MathF.BitIncrement(16f) }, "RestHeight"),
            ("nonfinite rest", surface with { RestHeight = float.NaN }, "RestHeight"),
            ("stroke below 1/1024 m", surface with { MaxStroke = below }, "MaxStroke"),
            ("negative stroke", surface with { MaxStroke = -.5f }, "MaxStroke"),
            ("stroke above 16 m", surface with { MaxStroke = MathF.BitIncrement(16f) }, "MaxStroke"),
            ("zero arrival depth", surface with { ArrivalDepth = 0f }, "ArrivalDepth"),
            ("negative arrival depth", surface with { ArrivalDepth = -.1f }, "ArrivalDepth"),
            ("nonfinite arrival depth", surface with { ArrivalDepth = float.NaN }, "ArrivalDepth"),
            ("arrival depth at half the stroke", surface with { ArrivalDepth = surface.MaxStroke / 2f }, "ArrivalDepth"),
            ("tension below 120", surface with { Tension = MechanicalValue.Fixed(119.9f) }, "Tension"),
            ("tension above 1200", surface with { Tension = MechanicalValue.Fixed(1200.1f) }, "Tension"),
            ("damping below 0.08", surface with { DampingRatio = MechanicalValue.Fixed(.079f) }, "DampingRatio"),
            ("damping above 0.8", surface with { DampingRatio = MechanicalValue.Fixed(.801f) }, "DampingRatio"),
            ("unknown tension parameter", surface with { Tension = MechanicalValue.FromParameter("unknown") }, "Tension"),
            ("unknown damping parameter", surface with { DampingRatio = MechanicalValue.FromParameter("unknown") }, "DampingRatio"),
        }) Assert.True(Check(With(invalid)).Any(error => error.Detail.Contains($".CompliantSurface.{field}", StringComparison.Ordinal)), name);
        Assert.Contains(Check(With(surface, KinematicMode.Dynamic)), error => error.Detail.Contains(".CompliantSurface.Owner", StringComparison.Ordinal));
    }

    // The bundle's compliant-surface key is required, its value nullable: a mechanical payload written without the key is refused,
    // and one that names it null (no surface) is read.
    [Fact]
    public void TheMechanicalPayloadRequiresTheCompliantSurfaceKeyAndAdmitsANullValue()
    {
        var json = Bundle.BundleSchema.WriteEntries([FixtureBake.Entry(new Fixture())]);
        Assert.Contains("\"CompliantSurface\": null,", json, StringComparison.Ordinal);
        Assert.Null(Assert.Single(Bundle.BundleSchema.Read(json).Elements).Mechanical!.CompliantSurface);
        var missing = json.Replace("\"CompliantSurface\": null,", "", StringComparison.Ordinal);
        Assert.NotEqual(json, missing);
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => Bundle.BundleSchema.Read(missing));
    }

    // A committed deflection binding reads the row only a declared compliant surface compiles: admitted on the compliant fixture,
    // refused on an element without one.
    [Fact]
    public void ASurfaceDeflectionBindingRequiresADeclaredCompliantSurface()
    {
        var sag = new PresentationBinding("Visual/Bed", PresentationProperty.LocalY, PresentationDriver.CommittedSurfaceDeflection, PresentationValueMapping.Identity,
            .19f, -.81f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f);
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate, PresentationBinding binding) => Bundle.BundleValidator.Validate(
            [new("Fixture", candidate with { Presentation = candidate.Presentation with { Bindings = [binding] } })]);
        Assert.Empty(Check(FixtureBake.Entry(new CompliantFixture(), FixtureBake.Bed, []), sag));
        Assert.Contains(Check(FixtureBake.Entry(new Fixture()), sag),
            error => error.Detail.Contains(".Presentation.CompliantSurface", StringComparison.Ordinal));
        // The deflection is a committed state, read untimed and linear: a timed binding and a curved one are each refused, even on a
        // compliant surface.
        foreach (var invalid in new[] { sag with { Duration = .2f }, sag with { Curve = PresentationCurve.SmoothStep } })
            Assert.Contains(Check(FixtureBake.Entry(new CompliantFixture(), FixtureBake.Bed, []), invalid),
                error => error.Detail.Contains(".Presentation.DriverCurve", StringComparison.Ordinal));
    }

    // A committed endpoint level supports instantaneous Linear or timed Linear/SmoothStep transitions.
    // SmoothStep needs positive duration; negative durations never describe a valid simulation-clock transition.
    [Fact]
    public void ACommittedDriveBindingSupportsInstantOrTimedEndpointCurves()
    {
        var lamp = new PresentationBinding("Visual/Lamp", PresentationProperty.AlbedoRed, PresentationDriver.CommittedActuatorDrive, PresentationValueMapping.Identity,
            85f / 255f, 247f / 255f, PresentationCurve.SmoothStep, .1f, PresentationOverlap.Replace, 0f,
            Actuator: new(CoordinateKind.Prismatic, 0));
        static IReadOnlyList<Bundle.BundleError> Check(PresentationBinding binding, PrismaticDriveDescriptor? drive)
        {
            var targets = drive is not null ? new SupplyTarget[] { new SupplyDriveTarget(new(CoordinateKind.Prismatic, 0)) } : [];
            var candidate = FixtureBake.Entry(new Fixture
            {
                Parameters = Fixture.SpringParameters, Ports = [Fixture.PowerIn], Sliders = [Fixture.Slider() with { Drive = drive }]
            }) with
            {
                Electrical = new(
                    new SupplyGraphDescriptor(
                        [new SupplyConsumerDescriptor(new("consumer"), targets)], [],
                        [new(new PortId("PowerIn"), new(new("consumer"), SupplyTerminal.PowerIn))]))
            };
            return Bundle.BundleValidator.Validate([new("Fixture", candidate with { Presentation = candidate.Presentation with { Bindings = [binding] } })]);
        }
        Assert.Empty(Check(lamp, Fixture.Drive()));
        Assert.Empty(Check(lamp with { Curve = PresentationCurve.Linear, Duration = 0f }, Fixture.Drive()));
        Assert.Empty(Check(lamp with { Curve = PresentationCurve.Linear }, Fixture.Drive()));
        foreach (var invalid in new[] { lamp with { Duration = 0f }, lamp with { Curve = PresentationCurve.Linear, Duration = -.1f } })
            Assert.Contains(Check(invalid, Fixture.Drive()), error => error.Detail.Contains(".Presentation.DriverCurve", StringComparison.Ordinal));
        // The binding reads only a driven slot of its owner: on an owner with no driven slider or hinge it would read nothing.
        Assert.Contains(Check(lamp, null), error => error.Detail.Contains(".Presentation.Actuator", StringComparison.Ordinal));
    }

    // Story 11.1a: a drive value bound to a parameter reads it in the drive value's own unit; a slider's maximum effort is in newtons.
    [Fact]
    public void AParameterBoundSliderDriveValueMustBeInItsOwnUnit()
    {
        static IReadOnlyList<Bundle.BundleError> UnitErrors(ParameterUnit unit) => Bundle.BundleValidator.Validate([new("FixtureDrive", FixtureBake.Entry(new Fixture
        {
            Parameters = [.. Fixture.SpringParameters, new("effort", "Effort", unit, ParameterKind.Real, 1f, 60f, 20f, [])],
            Ports = [Fixture.PowerIn],
            Sliders = [Fixture.Slider() with { Drive = Fixture.Drive() with { MaxEffort = MechanicalValue.FromParameter("effort") } }]
        }) with
        {
            Electrical = new(
                new SupplyGraphDescriptor(
                    [new SupplyConsumerDescriptor(new("consumer"), [new SupplyDriveTarget(new(CoordinateKind.Prismatic, 0))])], [],
                    [new(new PortId("PowerIn"), new(new("consumer"), SupplyTerminal.PowerIn))]))
        })]);
        Assert.Empty(UnitErrors(ParameterUnit.Newton));
        var refused = Assert.Single(UnitErrors(ParameterUnit.Watt));
        Assert.Equal((Bundle.BundleErrorCode.OutOfRange, "FixtureDrive.Sliders[0].Drive.MaxEffort: outside its declared range"), (refused.Code, refused.Detail));
    }

    // A committed state binding selects its declared driven slider and maps its three states explicitly.
    // Removing that slider's drive makes the exact actuator reference invalid.
    [Fact]
    public void ACommittedActuatorStateBindingNeedsADrivenSlider()
    {
        var state = new PresentationBinding("Visual/Lamp", PresentationProperty.AlbedoRed, PresentationDriver.CommittedActuatorState, PresentationValueMapping.StateValues,
            0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
            Actuator: new(CoordinateKind.Prismatic, 0), StateValues: new(85f / 255f, 247f / 255f, 232f / 255f));
        static IReadOnlyList<Bundle.BundleError> Check(PrismaticDriveDescriptor? drive, PresentationBinding binding)
        {
            var targets = drive is not null ? new SupplyTarget[] { new SupplyDriveTarget(new(CoordinateKind.Prismatic, 0)) } : [];
            var candidate = FixtureBake.Entry(new Fixture
            {
                Parameters = Fixture.SpringParameters, Ports = [Fixture.PowerIn], Sliders = [Fixture.Slider() with { Drive = drive }]
            }) with
            {
                Electrical = new(
                    new SupplyGraphDescriptor(
                        [new SupplyConsumerDescriptor(new("consumer"), targets)], [],
                        [new(new PortId("PowerIn"), new(new("consumer"), SupplyTerminal.PowerIn))]))
            };
            return Bundle.BundleValidator.Validate([new("Fixture", candidate with { Presentation = candidate.Presentation with { Bindings = [binding] } })]);
        }
        Assert.Empty(Check(Fixture.Drive(), state));
        Assert.Contains(Check(null, state), error => error.Detail.Contains(".Presentation.Actuator", StringComparison.Ordinal));
    }

    [Fact]
    public void ACommittedElectricalSocketBindingNeedsALogicNodeSocket()
    {
        var binding = new PresentationBinding("Visual/Socket", PresentationProperty.AlbedoRed,
            PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,
            0f, 1f, PresentationCurve.SmoothStep, .2f, PresentationOverlap.Replace, 0f,
            Socket: new PortId("PowerIn"));

        var logicGate = Bundle.BundleSchema.Entry(new CuriousContraptions.Elements.BothGate.BothGateElementDeclaration());
        var validErrors = Bundle.BundleValidator.Validate([new("both_gate", logicGate with { Presentation = logicGate.Presentation with { Bindings = [binding] } })]);
        Assert.DoesNotContain(validErrors, e => e.Detail.Contains("Presentation.Socket"));

        var motor = Bundle.BundleSchema.Entry(new CuriousContraptions.Elements.Motor.MotorElementDeclaration());
        var nonLogicErrors = Bundle.BundleValidator.Validate([new("motor", motor with { Presentation = motor.Presentation with { Bindings = [binding] } })]);
        var nonLogic = Assert.Single(nonLogicErrors, e => e.Detail.Contains("SupplyGraph.Presentation.Socket"));
        Assert.Equal(Bundle.BundleErrorCode.OutOfRange, nonLogic.Code);

        var unboundBinding = binding with { Socket = new PortId("unbound_socket") };
        var unboundErrors = Bundle.BundleValidator.Validate([new("both_gate", logicGate with { Presentation = logicGate.Presentation with { Bindings = [unboundBinding] } })]);
        var unbound = Assert.Single(unboundErrors, e => e.Detail.Contains("SupplyGraph.Presentation.Socket"));
        Assert.Equal(Bundle.BundleErrorCode.OutOfRange, unbound.Code);
    }

    // Story 10.2a (CAT-067 D3): a body mass bound to a parameter names one declared Real kilogram parameter whose whole range lies in
    // the compiled mass domain [1/1024, 1024] kg, on a dynamic body, and the fixed declared mass is that parameter's default (one truth).
    // A cylinder's radial lanes are bound together or not at all, so every evaluation keeps X = Z.
    [Fact]
    public void AMassPolynomialNamesARealParameterAndRejectsInvalidEvaluatedFrames()
    {
        var mass = new ParameterDescriptor("mass", "Mass", ParameterUnit.Kilogram, ParameterKind.Real, .25f, 8f, 4f, [], ParameterEditorPolicy.Clamp);
        var entry = FixtureBake.Entry(new Fixture
        {
            Parameters = [mass],
            KinematicMode = Abstractions.Mechanical.KinematicMode.Dynamic,
            Footprint = new(1, 1, 0, 0),
            MassFrame = MassFrameDeclaration.Constant(4f, new(0f, .28f, 0f), new(.23f, .25f, .23f), Quaternion.Identity, 0f, new(0f, -9.81f, 0f))
        }, [new(ColliderShapeKind.Cylinder, new(.35f, .28f, .35f), new(0f, .28f, 0f), Quaternion.Identity, new MaterialProperties(.08f, .3f, .03f, .1f), 0f)], []);
        var bound = new MassScalar(new ParameterId("mass"), 0f, 1f, 0f, 0f);
        Bundle.BundleEntry With(MassScalar value, params ParameterDescriptor[] parameters) =>
            entry with { Metadata = entry.Metadata with { Parameters = parameters }, Mechanical = entry.Mechanical! with
                { MassFrame = entry.Mechanical.MassFrame with { Source = entry.Mechanical.MassFrame.Source with { InitialMass = value } } } };
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate) => Bundle.BundleValidator.Validate([new("Fixture", candidate)]);
        Assert.Empty(Check(With(bound, mass)));
        Assert.Empty(Check(With(MassScalar.Constant(4f), mass)));
        Assert.Empty(Check(With(bound, mass with { Minimum = 1f / 1024f, Maximum = 1024f })));
        foreach (var (name, candidate) in new[]
        {
            ("missing parameter", With(bound)),
            ("unknown key", With(bound with { Parameter = new ParameterId("load") }, mass)),
            ("nonfinite coefficient", With(bound with { C2 = float.NaN }, mass)),
            ("constant with variable coefficients", With(bound with { Parameter = null }, mass)),
            ("whole number", With(bound, mass with { Kind = ParameterKind.WholeNumber, Minimum = 1f })),
            ("below mass domain", With(bound, mass with { Minimum = 1f / 2048f })),
            ("above mass domain", With(bound, mass with { Maximum = 1025f })),
            ("static body", With(bound, mass) with { Mechanical = entry.Mechanical! with
                { MassFrame = entry.Mechanical.MassFrame with { Source = entry.Mechanical.MassFrame.Source with { InitialMass = bound } }, KinematicMode = KinematicMode.Static } })
        }) Assert.Contains(Check(candidate), error => error.Detail.Contains(".MassFrame", StringComparison.Ordinal));

        // Endpoints .25/8 and default4 are valid; x=1 is the interior minimum.
        Assert.Contains(Check(With(new(new("mass"), .75f, -2, 1, 0), mass)), e => e.Detail.Contains(".MassFrame", StringComparison.Ordinal));
        Assert.Empty(Check(With(new(new("mass"), 1.25f, -2, 1, 0), mass)));
        // Each individual moment stays positive, but Ix+Iy-Iz has a negative interior minimum.
        var coupled = entry.Mechanical!.MassFrame with { Source = entry.Mechanical.MassFrame.Source with { DeclaredMoments = PrincipalMomentDeclaration.FromPolynomial(new(
            new(new("mass"), 1.25f, -1, .5f, 0), new(new("mass"), 1.25f, -1, .5f, 0), MassScalar.Constant(2))) } };
        Assert.Contains(Check(entry with { Mechanical = entry.Mechanical with { MassFrame = coupled } }),
            e => e.Detail.Contains(".MassFrame", StringComparison.Ordinal));
        Assert.Empty(Check(entry with { Mechanical = entry.Mechanical with { MassFrame = coupled with
            { Source = coupled.Source with { DeclaredMoments = PrincipalMomentDeclaration.FromPolynomial(coupled.Source.DeclaredMoments.Polynomial with { Z = MassScalar.Constant(1) }) } } } }));
        // Different parameters must be considered together, not one at a time at the other's default.
        var second = mass with { Key = "second", Minimum = 1, Maximum = 2, Default = 2 };
        var first = mass with { Minimum = 1, Maximum = 2, Default = 2 };
        var independent = coupled with { Source = coupled.Source with { DeclaredMoments = PrincipalMomentDeclaration.FromPolynomial(new(bound, bound with { Parameter = new("second") }, MassScalar.Constant(2.5f))) } };
        Assert.Contains(Check(entry with { Metadata = entry.Metadata with { Parameters = [first, second] },
            Mechanical = entry.Mechanical with { MassFrame = independent } }), e => e.Detail.Contains(".MassFrame", StringComparison.Ordinal));

        var radial = new GeometryParameterBinding(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentX, new("mass"), .05f, .15f);
        var paired = radial with { Component = GeometryComponent.HalfExtentZ };
        Bundle.BundleEntry Bound(params GeometryParameterBinding[] bindings) => With(bound, mass) with { GeometryBindings = bindings };
        Assert.Empty(Check(Bound()));
        Assert.Empty(Check(Bound(radial, paired, new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentY, new("mass"), .04f, .12f))));
        foreach (var unequal in new GeometryParameterBinding[][]
        {
            [radial], [paired], [radial, paired with { Multiplier = .06f }], [radial, paired with { Offset = .16f }],
            [radial, paired with { Parameter = new("size") }]
        }) Assert.Contains(Check(Bound(unequal) with { Metadata = entry.Metadata with { Parameters =
            [mass, new("size", "Size", ParameterUnit.Metre, ParameterKind.Real, .25f, 8f, 4f, [])] } }),
            error => error.Detail.Contains("GeometryBindings.Body[0].Collider[0].CylinderRadius", StringComparison.Ordinal));
        // Control: a box's radial lanes are independent.
        var box = Bound(radial) with { Colliders = [Fixture.Box(new(.35f, .28f, .35f))] };
        Assert.DoesNotContain(Check(box), error => error.Detail.Contains("CylinderRadius", StringComparison.Ordinal));
    }

    /// <summary>engine-hollow-shapes: only a hollow kind uses the radius lane. A solid kind keeps its radius in its half-extents, so a
    /// solid collider declaring a radius lane is refused, and a hollow one declaring it is admitted (its dimensions are the physics
    /// admission's).</summary>
    [Fact]
    public void OnlyAHollowColliderDeclaresTheRadiusLane()
    {
        static IReadOnlyList<Bundle.BundleError> Check(ColliderDescriptor collider) =>
            Bundle.BundleValidator.Validate([new("Fixture", FixtureBake.Entry(new Fixture(), [collider], []))]);
        var box = Fixture.Box(new(.35f, .28f, .35f));
        Assert.DoesNotContain(Check(box), error => error.Detail.Contains("Colliders[0].Radius", StringComparison.Ordinal));
        Assert.Contains(Check(box with { Radius = .1f }), error => error.Detail.Contains("Colliders[0].Radius", StringComparison.Ordinal));
        Assert.Contains(Check(box with { Radius = float.NaN }), error => error.Detail.Contains("Colliders[0].Radius", StringComparison.Ordinal));
        var tube = box with { ShapeKind = ColliderShapeKind.Tube, Radius = .7f, HalfExtents = new(.65f, 1.8f, 0f) };
        Assert.DoesNotContain(Check(tube), error => error.Detail.Contains("Colliders[0].Radius", StringComparison.Ordinal));
    }

    /// <summary>ENGINE-ROW-KERNEL step 3 (acceptance :4649): a parameter-driven collider dimension is checked against its floor at its
    /// parameters' extremes by the declaration's one rule, and refused with admission's typed reason (failure: a part admitted with a
    /// setting that Run would refuse). A box's half-depth is half its "depth" parameter: a minimum of 1/512 m gives a 1/1024 m half-depth,
    /// below the 1/512 m half-extent floor (refused); a minimum of 1/256 m gives exactly the floor (admitted, the boundary; both are
    /// exact in f32); a minimum of 0.1 m stays above it (admitted, the control).</summary>
    [Fact]
    public void AParameterDrivenColliderBelowItsFloorAtAParameterExtremeIsRefusedWithItsTypedReason()
    {
        static IReadOnlyList<Bundle.BundleError> Check(float minimum)
        {
            var depth = new ParameterDescriptor("depth", "Depth", ParameterUnit.Metre, ParameterKind.Real, minimum, .5f, .25f, []);
            return Bundle.BundleValidator.Validate([new("Fixture", FixtureBake.Entry(new Fixture { Parameters = [depth] },
                [Fixture.Box(new(.35f, .28f, .25f))], []) with
                { GeometryBindings = [new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentZ, new("depth"), .5f, 0f)] })]);
        }
        var refused = Assert.Single(Check(1f / 512));
        Assert.Equal(Bundle.BundleErrorCode.AdmissionRefused, refused.Code);
        Assert.Equal(AdmissionRefusal.ColliderHalfExtentBelowFloor, refused.Refusal);
        Assert.Empty(Check(1f / 256));
        Assert.Empty(Check(.1f));
    }

    /// <summary>The extremes are taken together, not one parameter at a time: a tube's wall is its outer radius ("outer", 0.5–0.7 m) less
    /// its bore ("bore"). With the bore's range 0.3–0.6 m, each extreme alone at the other's default (0.7 m, 0.4 m) leaves a wall, but
    /// the corner outer 0.5 m, bore 0.6 m has none, so the part is refused with the wall floor's reason; with the bore's range 0.3–0.45 m
    /// every corner leaves at least 0.05 m of wall, over the 1/256 m floor (admitted, the control).</summary>
    [Fact]
    public void AParameterDrivenTubeWallIsCheckedAtEveryCornerOfItsParametersTogether()
    {
        static IReadOnlyList<Bundle.BundleError> Check(float boreMaximum)
        {
            var outer = new ParameterDescriptor("outer", "Outer", ParameterUnit.Metre, ParameterKind.Real, .5f, .7f, .7f, []);
            var bore = new ParameterDescriptor("bore", "Bore", ParameterUnit.Metre, ParameterKind.Real, .3f, boreMaximum, .4f, []);
            var tube = Fixture.Box(default) with { ShapeKind = ColliderShapeKind.Tube, Radius = .7f, HalfExtents = new(.4f, 1.8f, 0f) };
            return Bundle.BundleValidator.Validate([new("Fixture", FixtureBake.Entry(new Fixture { Parameters = [outer, bore] }, [tube], []) with
            {
                GeometryBindings = [new(GeometryTarget.ForCollider(0), GeometryComponent.Radius, new("outer"), 1f, 0f),
                    new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentX, new("bore"), 1f, 0f)]
            })]);
        }
        var refused = Assert.Single(Check(.6f));
        Assert.Equal(Bundle.BundleErrorCode.AdmissionRefused, refused.Code);
        Assert.Equal(AdmissionRefusal.ColliderWallBelowFloor, refused.Refusal);
        Assert.Empty(Check(.45f));
    }

    /// <summary>A frustum's end radii must differ (Physics Core §3.1, the hollow kinds: equal radii are a tube), and a parameter-driven
    /// frustum is checked over its whole range, not only at its corners (failure: a part admitted with a setting at which Run refuses
    /// its collider). The frustum's bottom radius r_0 is its "bottom" parameter and its top radius r_1 a fixed 0.5 m (wall 0.05 m,
    /// half-height 0.9 m). With "bottom" over 0.4–0.7 m both corners taper (r_0 − r_1 = −0.1 m and +0.2 m) but the taper passes zero
    /// at 0.5 m inside the range, so the part is refused with <see cref="AdmissionRefusal.FrustumWithoutTaper"/>; with 0.5–0.7 m the
    /// lower corner itself has equal radii (the boundary, refused with the same reason); with 0.55–0.7 m every value tapers the same
    /// way (admitted, the control).</summary>
    [Fact]
    public void AParameterDrivenFrustumWhoseTaperReachesZeroInsideItsRangeIsRefusedWithItsTypedReason()
    {
        static IReadOnlyList<Bundle.BundleError> Check(float bottomMinimum)
        {
            var bottom = new ParameterDescriptor("bottom", "Bottom", ParameterUnit.Metre, ParameterKind.Real, bottomMinimum, .7f, .7f, []);
            var frustum = Fixture.Box(default) with { ShapeKind = ColliderShapeKind.Frustum, Radius = .7f, HalfExtents = new(.05f, .9f, .5f) };
            return Bundle.BundleValidator.Validate([new("Fixture", FixtureBake.Entry(new Fixture { Parameters = [bottom] }, [frustum], []) with
            {
                GeometryBindings = [new(GeometryTarget.ForCollider(0), GeometryComponent.Radius, new("bottom"), 1f, 0f)]
            })]);
        }
        foreach (var minimum in new[] { .4f, .5f })
        {
            var refused = Assert.Single(Check(minimum));
            Assert.Equal(Bundle.BundleErrorCode.AdmissionRefused, refused.Code);
            Assert.Equal(AdmissionRefusal.FrustumWithoutTaper, refused.Refusal);
        }
        Assert.Empty(Check(.55f));
    }

    /// <summary>A setting may move or resize any declared geometry of its part: here "reach" (0.1–1 m, default 0.5 m) sizes the plate on
    /// the hinge's body (half width 1.3 · 0.5 = 0.65 m) and raises the hinge, its turning port and that port's link rim, all declared at
    /// y = 0.6 · 0.5 = 0.3 m (admitted, the control). Each misdeclaration is refused with one error that names its field (failure: a
    /// setting that moves nothing, two writers of one place, or a default part that differs from its scene).</summary>
    [Fact]
    public void AMisdeclaredGeometryBindingIsRefusedNamingItsField()
    {
        var turning = new PortId("Turning");
        var reach = new ParameterDescriptor("reach", "Reach", ParameterUnit.Metre, ParameterKind.Real, .1f, 1f, .5f, []);
        var fixture = SliderAndHinge();
        fixture = fixture with
        {
            Metadata = fixture.Metadata with { Parameters = [.. fixture.Metadata.Parameters, reach] },
            Ports = [new(turning, SimulationDomain.Mechanical, PortDirection.Input, PortRole.DriveIn, new("Turning"), null, new(0f, .3f, .4f),
                Vector3.UnitZ, Coordinate: new(CoordinateKind.Revolute, 0), CoordinatePerRadian: 1f,
                MechanicalRim: new(new(0), new(0f, .3f, .4f), Quaternion.Identity, .2f, 1f))]
        };
        static GeometryParameterBinding Raises(GeometryTarget target) => new(target, GeometryComponent.OffsetY, new("reach"), .6f, 0f);
        var hinge = Raises(GeometryTarget.ForHinge(0));
        var plate = new GeometryParameterBinding(GeometryTarget.ForCollider(0, body: 2), GeometryComponent.HalfExtentX, new("reach"), 1.3f, 0f);
        IReadOnlyList<Bundle.BundleError> Check(params GeometryParameterBinding[] bindings) =>
            Bundle.BundleValidator.Validate([new("Fixture", fixture with { GeometryBindings = bindings })]);

        Assert.Empty(Check(plate, hinge, Raises(GeometryTarget.ForPort(turning)), Raises(GeometryTarget.ForRim(turning))));

        foreach (var (bindings, code, field) in new (GeometryParameterBinding[], Bundle.BundleErrorCode, string)[]
        {
            ([Raises(GeometryTarget.ForHinge(1))], Bundle.BundleErrorCode.UnresolvedReference, ".Target"),
            ([Raises(GeometryTarget.ForPort(new("Other")))], Bundle.BundleErrorCode.UnresolvedReference, ".Target"),
            ([Raises(GeometryTarget.ForRim(new("Other")))], Bundle.BundleErrorCode.UnresolvedReference, ".Target"),
            ([plate with { Target = GeometryTarget.ForCollider(1, body: 2) }], Bundle.BundleErrorCode.UnresolvedReference, ".Target"),
            ([plate with { Target = GeometryTarget.ForCollider(0, body: 3) }], Bundle.BundleErrorCode.UnresolvedReference, ".Target"),
            ([hinge with { Target = hinge.Target with { Port = turning } }], Bundle.BundleErrorCode.UnresolvedReference, ".Target"),
            ([hinge with { Target = default }], Bundle.BundleErrorCode.UndefinedEnum, ".Target.Kind"),
            ([plate with { Component = (GeometryComponent)255 }], Bundle.BundleErrorCode.UndefinedEnum, ".Component"),
            ([hinge with { Component = GeometryComponent.HalfExtentY }], Bundle.BundleErrorCode.GeometryBindingComponentNotOffset, ".Component"),
            ([hinge with { Parameter = new("missing") }], Bundle.BundleErrorCode.UnresolvedReference, ".Parameter"),
            ([hinge with { Multiplier = float.NaN }], Bundle.BundleErrorCode.NonFinite, ""),
            ([hinge, hinge], Bundle.BundleErrorCode.OutOfRange, ".DuplicateTarget"),
            // Declared at 0.3 m, and 0.6 · 0.5 + 0.1 = 0.4 m by its binding.
            ([hinge with { Offset = .1f }], Bundle.BundleErrorCode.OutOfRange, ".Default"),
        })
            Assert.Equal(new Bundle.BundleError(code, "fixture.GeometryBindings" + field), Assert.Single(Check(bindings)));

        // A literal null in place of the list is refused when the bundle is read; an empty list is read (the control).
        var json = System.Text.Json.Nodes.JsonNode.Parse(Bundle.BundleSchema.WriteEntries([fixture with { GeometryBindings = [] }]))!;
        Assert.Empty(Assert.Single(Bundle.BundleSchema.Read(json.ToJsonString()).Elements).GeometryBindings);
        json["Elements"]![0]!["GeometryBindings"] = null;
        Assert.Throws<System.Text.Json.JsonException>(() => Bundle.BundleSchema.Read(json.ToJsonString()));
    }

    [Fact]
    public void ContactCapabilityRequiresOneTypedParameterAndPulseOutput()
    {
        var entry = FixtureBake.Entry(new Fixture
        {
            Parameters = [new("speed", "Speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, 0f, 64f, .8f, [], ParameterEditorPolicy.Clamp)],
            Ports = [new(new PortId("ActivationOut"), SimulationDomain.Signal, PortDirection.Output, PortRole.ActivationOut, new("ActivationOut"), PortSignalKind.Pulse, Vector3.Zero, Vector3.UnitX)]
        }) with { Domains = [SimulationDomain.Signal], Mechanical = null,
            Signal = new([new SignalContactDescriptor(new("signal"), new(0), new("speed"), new(TargetSelectorKind.AllDynamic))], [], [new(new PortId("ActivationOut"), new(new("signal"), SignalTerminal.Output))]) };
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate) => Bundle.BundleValidator.Validate([new("Fixture", candidate)]);
        Assert.Empty(Check(entry));
        Assert.NotEmpty(Check(entry with { Signal = entry.Signal! with { Nodes = [new SignalContactDescriptor(new("signal"), new(0), new("unknown"), new(TargetSelectorKind.AllDynamic))] } }));
        Assert.NotEmpty(Check(entry with { Ports = [] }));
        // An internal memory can coexist without public ports.
        Assert.Empty(Check(entry with { Signal = entry.Signal! with { Nodes = [.. entry.Signal.Nodes, new SignalMemoryDescriptor(new("memory"))] } }));
        foreach (var parameter in new[]
        {
            entry.Metadata.Parameters[0] with { Unit = ParameterUnit.Second },
            entry.Metadata.Parameters[0] with { Minimum = -1f },
            entry.Metadata.Parameters[0] with { Maximum = 65f },
            entry.Metadata.Parameters[0] with { EditorPolicy = (ParameterEditorPolicy)255 }
        }) Assert.NotEmpty(Check(entry with { Metadata = entry.Metadata with { Parameters = [parameter] } }));
    }

    [Fact]
    public void TimerAndSupplyCapabilitiesRejectUnresolvedOrWrongTypedDeclarations()
    {
        var timer = FixtureBake.Entry(new Fixture
        {
            Parameters = [new("seconds", "Seconds", ParameterUnit.Second, ParameterKind.Real, .1f, 12f, 1f, [])],
            Ports = [
                new(new PortId("ActivationIn"), SimulationDomain.Signal, PortDirection.Input, PortRole.ActivationIn, new("ActivationIn"), PortSignalKind.Pulse, Vector3.Zero, Vector3.UnitX),
                new(new PortId("ActivationOut"), SimulationDomain.Signal, PortDirection.Output, PortRole.ActivationOut, new("ActivationOut"), PortSignalKind.Pulse, Vector3.Zero, Vector3.UnitX)]
        }) with
        {
            Domains = [SimulationDomain.Signal], Mechanical = null,
            Signal = new([new SignalTimerDescriptor(new("signal"), new("seconds"), TimerCompletionPolicy.Latch, TimerBoundary.BeforePhysics, TimerElapsedSignal.Activation)], [], [new(new PortId("ActivationIn"), new(new("signal"), SignalTerminal.Input)), new(new PortId("ActivationOut"), new(new("signal"), SignalTerminal.Output))])
        };
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry entry) =>
            Bundle.BundleValidator.Validate([new("Fixture", entry)]);
        Assert.Empty(Check(timer));
        foreach (var policy in new[]
        {
            new SignalTimerDescriptor(new("signal"), new("seconds"), (TimerCompletionPolicy)255, TimerBoundary.BeforePhysics, TimerElapsedSignal.Activation),
            new SignalTimerDescriptor(new("signal"), new("seconds"), TimerCompletionPolicy.Latch, (TimerBoundary)255, TimerElapsedSignal.Activation),
            new SignalTimerDescriptor(new("signal"), new("seconds"), TimerCompletionPolicy.Latch, TimerBoundary.BeforePhysics, (TimerElapsedSignal)255),
            new SignalTimerDescriptor(new("signal"), new("seconds"), TimerCompletionPolicy.Rearm, TimerBoundary.BeforePhysics, TimerElapsedSignal.None),
            new SignalTimerDescriptor(new("signal"), new("seconds"), TimerCompletionPolicy.Rearm, TimerBoundary.BeforeNetworks, TimerElapsedSignal.Activation)
        })
            Assert.NotEmpty(Check(timer with { Signal = timer.Signal! with { Nodes = [policy] } }));
        var silent = timer with
        {
            Ports = timer.Ports.Where(port => port.Id != new PortId("ActivationOut")).ToArray(),
            Signal = timer.Signal! with { Nodes = [new SignalTimerDescriptor(new("signal"), new("seconds"), TimerCompletionPolicy.Rearm, TimerBoundary.BeforeNetworks, TimerElapsedSignal.None)], Ports = [new(new PortId("ActivationIn"), new(new("signal"), SignalTerminal.Input))] }
        };
        Assert.Empty(Check(silent));
        Assert.NotEmpty(Check(silent with { Ports = [] }));
        Assert.NotEmpty(Check(timer with { Signal = timer.Signal! with { Nodes = [((SignalTimerDescriptor)timer.Signal.Nodes[0]) with { DurationParameter = new("missing") }] } }));
        Assert.NotEmpty(Check(timer with { Ports = [] }));
        Assert.NotEmpty(Check(timer with { Metadata = timer.Metadata with
            { Parameters = [new("seconds", "Seconds", ParameterUnit.Metre, ParameterKind.Real, .1f, 12f, 1f, [])] } }));
        var supply = timer with
        {
            Domains = [SimulationDomain.Electrical], Signal = null,
            Metadata = timer.Metadata with { Parameters = StoreParameters },
            Ports = [new(new PortId("Supply"), SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Supply"), null, Vector3.Zero, Vector3.UnitX)],
            Electrical = new(
                new SupplyGraphDescriptor([new SupplySourceDescriptor(new("source"), Store)], [], [new(new PortId("Supply"), new(new("source"), SupplyTerminal.Output))]))
        };
        PortId first = new("FirstIn"), second = new("SecondIn");
        LocalSupplyInputId[] inputs = [new("first"), new("second")];
        var logic=supply with
        {
            Metadata=timer.Metadata,
            Ports=[
                new(first,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("FirstIn"),null,Vector3.Zero,Vector3.UnitX),
                new(second,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("SecondIn"),null,Vector3.Zero,Vector3.UnitX),
                new(new PortId("PowerIn"),SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("PowerIn"),null,Vector3.Zero,Vector3.UnitX),
                new(new PortId("Supply"),SimulationDomain.Electrical,PortDirection.Output,PortRole.Supply, new("Supply"),null,Vector3.Zero,Vector3.UnitX)],
            Electrical=new(
                new SupplyGraphDescriptor(
                    [new SupplyLogicDescriptor(new("logic"), Abstractions.Electrical.LogicGateOperation.And, inputs)], [],
                    [
                        new(new PortId("PowerIn"), new(new("logic"), SupplyTerminal.PowerIn)),
                        new(first, new(new("logic"), SupplyTerminal.Input, inputs[0])),
                        new(second, new(new("logic"), SupplyTerminal.Input, inputs[1])),
                        new(new PortId("Supply"), new(new("logic"), SupplyTerminal.Output))
                    ]))
        };
        Assert.Empty(Check(logic));
        static Bundle.BundleEntry WithOp(Bundle.BundleEntry e, Abstractions.Electrical.LogicGateOperation op) => e with
        {
            Electrical = e.Electrical! with
            {
                SupplyGraph = e.Electrical.SupplyGraph! with { Nodes = [((SupplyLogicDescriptor)e.Electrical.SupplyGraph.Nodes[0]) with { Operation = op }] }
            }
        };
        Assert.Empty(Check(WithOp(logic, Abstractions.Electrical.LogicGateOperation.Nand)));
        Assert.Empty(Check(WithOp(logic, Abstractions.Electrical.LogicGateOperation.Nor)));
        Assert.Empty(Check(WithOp(logic, Abstractions.Electrical.LogicGateOperation.Or)));
        Assert.Empty(Check(WithOp(logic, Abstractions.Electrical.LogicGateOperation.Xor)));
        Assert.NotEmpty(Check(WithOp(logic, (Abstractions.Electrical.LogicGateOperation)5)));
        Assert.NotEmpty(Check(WithOp(logic, (Abstractions.Electrical.LogicGateOperation)255)));
        Assert.NotEmpty(Check(logic with {Ports=logic.Ports.Where(port=>port.Id!=second).ToArray()}));
        Assert.NotEmpty(Check(supply with {Electrical=supply.Electrical! with {SupplyGraph=supply.Electrical.SupplyGraph! with {Nodes=[new SupplyLogicDescriptor(new("source"), Abstractions.Electrical.LogicGateOperation.And, inputs)]}}}));
        Assert.Empty(Check(supply));
        Assert.NotEmpty(Check(supply with { Electrical = supply.Electrical! with
            { SupplyGraph = new([new CustomDescriptor(new("custom"))], [], []) } }));
        Assert.NotEmpty(Check(supply with { Ports = [] }));
        Assert.NotEmpty(Check(supply with { Electrical = supply.Electrical! with { SupplyGraph = new([], [], []) } }));
    }
    private sealed record CustomDescriptor(Abstractions.Electrical.LocalSupplyNodeId Id) : Abstractions.Electrical.SupplyNodeDescriptor(Id);
    /// <summary>The bundle entry validator's errors for the fixtures' baked entries (<see cref="FixtureBake.Entry(Fixture)"/>).</summary>
    private static string[] Errors(params (string Package, Fixture Declaration)[] packages) =>
        EntryErrors([.. packages.Select(package => (package.Package, FixtureBake.Entry(package.Declaration)))]);

    /// <summary>The bundle entry validator's errors for these entries.</summary>
    private static string[] EntryErrors(params (string Package, Bundle.BundleEntry Entry)[] entries) =>
        [.. new CuriousContraptions.Bundle.BundleServices().Validate([.. entries.Select(entry => new NamedEntry(entry.Package, entry.Entry))])
            .Select(error => error.ToString())];

    // Story 9A.39: a Source declares its finite store by four of its own parameters, inside the electrical source envelope.
    private static readonly ParameterDescriptor[] StoreParameters =
    [
        new("capacity", "Capacity", ParameterUnit.Joule, ParameterKind.Real, 60f, 14400f, 3600f, [], ParameterEditorPolicy.Clamp),
        new("power_limit", "Power limit", ParameterUnit.Watt, ParameterKind.Real, 10f, 480f, 120f, [], ParameterEditorPolicy.Clamp),
        new("initial_charge", "Initial charge", ParameterUnit.None, ParameterKind.Real, 0f, 1f, 1f, [], ParameterEditorPolicy.Clamp),
        new("enabled", "Enabled", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"], RunEdit: ParameterRunEdit.RunControl)
    ];
    private static readonly Abstractions.Electrical.SupplySourceStoreDescriptor Store = new(new("capacity"), new("power_limit"), new("initial_charge"), new("enabled"));

    private static Bundle.BundleEntry Source(IReadOnlyList<ParameterDescriptor> parameters, Abstractions.Electrical.SupplySourceStoreDescriptor? store)
    {
        var entry = FixtureBake.Entry(new Fixture { Parameters = parameters });
        return entry with
        {
            Domains = [SimulationDomain.Mechanical, SimulationDomain.Electrical],
            Ports = [new(new PortId("Supply"), SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Supply"), null, Vector3.Zero, Vector3.UnitX)],
            Electrical = store is null ? null : new(
                new SupplyGraphDescriptor([new SupplySourceDescriptor(new("source"), store)], [], [new(new PortId("Supply"), new(new("source"), SupplyTerminal.Output))]))
        };
    }

    private static IReadOnlyList<Bundle.BundleError> CheckSource(IReadOnlyList<ParameterDescriptor> parameters,
        Abstractions.Electrical.SupplySourceStoreDescriptor? store) => Bundle.BundleValidator.Validate([new("Fixture", Source(parameters, store))]);

    private static ParameterDescriptor[] Replace(string key, Func<ParameterDescriptor, ParameterDescriptor> change) =>
        StoreParameters.Select(parameter => parameter.Key == key ? change(parameter) : parameter).ToArray();

    [Fact]
    public void ASourceStoreNamesFourDistinctTypedParametersInsideTheFiniteDomain()
    {
        Assert.Empty(CheckSource(StoreParameters, Store));
        Assert.Empty(CheckSource(StoreParameters.Select(parameter => parameter.Key switch
        {
            "capacity" => parameter with { Minimum = 30f, Maximum = 20000f, Default = 30f },
            "power_limit" => parameter with { Minimum = 5f, Maximum = 1200f, Default = 5f },
            _ => parameter
        }).ToArray(), Store));
        // Product parameter bounds are declaration data, within the generic finite domain.
        Assert.Empty(CheckSource(Replace("power_limit", p => p with { Minimum = 10f, Maximum = 480f, Default = 10f }), Store));
        foreach (var (name, parameters, store) in new (string, ParameterDescriptor[], Abstractions.Electrical.SupplySourceStoreDescriptor?)[]
        {
            ("missing store", StoreParameters, null),
            ("absent capacity key", StoreParameters.Where(p => p.Key != "capacity").ToArray(), Store),
            ("unknown key", StoreParameters, Store with { PowerLimit = new("power") }),
            ("duplicated key", [.. StoreParameters, StoreParameters[0]], Store),
            ("two roles share one key", StoreParameters, Store with { InitialCharge = new("capacity") }),
            ("capacity in watts", Replace("capacity", p => p with { Unit = ParameterUnit.Watt }), Store),
            ("zero source capacity", Replace("capacity", p => p with { Minimum = 0f }), Store),
            ("nonfinite capacity", Replace("capacity", p => p with { Maximum = float.PositiveInfinity }), Store),
            ("power in joules", Replace("power_limit", p => p with { Unit = ParameterUnit.Joule }), Store),
            ("zero source power", Replace("power_limit", p => p with { Minimum = 0f }), Store),
            ("nonfinite power", Replace("power_limit", p => p with { Maximum = float.PositiveInfinity }), Store),
            ("charge above 1", Replace("initial_charge", p => p with { Maximum = 1.5f }), Store),
            ("charge with a unit", Replace("initial_charge", p => p with { Unit = ParameterUnit.Metre }), Store),
            ("whole-number capacity", Replace("capacity", p => p with { Kind = ParameterKind.WholeNumber }), Store),
            ("enable is Real", Replace("enabled", p => p with { Kind = ParameterKind.Real, Options = [] }), Store),
            ("enable is Boolean", Replace("enabled", p => p with { Kind = ParameterKind.Boolean, Options = [] }), Store),
            ("enable options inverted", Replace("enabled", p => p with { Options = ["Enabled", "Disabled"] }), Store),
            ("enable option misnamed", Replace("enabled", p => p with { Options = ["Off", "On"] }), Store),
            ("enable with three options", Replace("enabled", p => p with { Maximum = 2f, Options = ["Disabled", "Enabled", "Boost"] }), Store),
        })
            Assert.True(CheckSource(parameters, store).Count > 0, name);
        // An unadmitted capability descriptor on a fixture is refused.
        var gate = Source(StoreParameters, Store);
        Assert.NotEmpty(Bundle.BundleValidator.Validate([new("Fixture", gate with { Electrical = gate.Electrical! with
            { SupplyGraph = new([new CustomDescriptor(new("custom"))], [], []) } })]));
    }

    // ENGINE-SUPPLY-DEMAND D12: an Unlimited source holds no balance, so a presentation binding that reads its committed charge is
    // refused (failure: a charge gauge on an endless source shows a meaningless or constant level). Control: the authored Battery,
    // whose Store source holds its charge, and an Unlimited Battery without its charge bindings, are not refused for charge.
    [Fact]
    public void AChargeBindingOnAnUnlimitedSourceIsRefused()
    {
        var battery = Bundle.BundleSchema.Read(BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), TestRepository.Root).Json!)
            .Elements.Single(entry => entry.Metadata.Id == "battery");
        static bool RefusesCharge(Bundle.BundleEntry entry) => Bundle.BundleValidator.Validate([new("Candidate", entry)])
            .Any(error => error.Detail.EndsWith(".Presentation.Charge", StringComparison.Ordinal));
        var graph = battery.Electrical!.SupplyGraph;
        var source = Assert.IsType<SupplySourceDescriptor>(Assert.Single(graph.Nodes));
        var unlimited = battery with
        {
            Electrical = new(graph with { Nodes = [source with { Payment = new SupplySourceUnlimitedDescriptor(source.Payment.PowerLimit, source.Payment.Enable) }] })
        };
        Assert.Contains(battery.Presentation.Bindings, binding => binding.Driver == PresentationDriver.CommittedCharge);
        Assert.False(RefusesCharge(battery));
        Assert.True(RefusesCharge(unlimited));
        Assert.False(RefusesCharge(unlimited with { Presentation = unlimited.Presentation with
            { Bindings = unlimited.Presentation.Bindings.Where(binding => binding.Driver != PresentationDriver.CommittedCharge).ToArray() } }));
    }

    // ENGINE-SUPPLY-SHAFT-SOURCE S5, S6: a source its shaft pays names five of its own typed parameters and one of its own hinges. Each
    // out-of-domain rating, repeated or missing parameter, missing or sliding coordinate and charge binding is refused at its field
    // (failures: a generator that creates energy, never brakes, brakes nothing, or shows a charge it does not hold); control, the
    // Motor's hinge without its drive carrying a valid shaft source. Its ratings are fixed at build, its enable is the run-controlled lane.
    [Fact]
    public void AShaftSourceNamesFiveTypedParametersAndOneOfItsHinges()
    {
        ParameterDescriptor[] parameters =
        [
            new("rating", "Rating", ParameterUnit.Watt, ParameterKind.Real, 1f, 200f, 60f, []),
            new("brake", "Brake", ParameterUnit.NewtonMetre, ParameterKind.Real, .1f, 100f, 10f, []),
            new("cut_in", "Cut in", ParameterUnit.RadianPerSecond, ParameterKind.Real, .1f, 20f, 1f, []),
            new("efficiency", "Efficiency", ParameterUnit.None, ParameterKind.Real, .1f, 1f, .8f, []),
            new("enabled", "Enabled", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"], RunEdit: ParameterRunEdit.RunControl)
        ];
        var shaft = new SupplySourceShaftDescriptor(new(CoordinateKind.Revolute, 0), new("rating"), new("brake"), new("cut_in"), new("efficiency"), new("enabled"));
        var motor = Bundle.BundleSchema.Read(BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), TestRepository.Root).Json!)
            .Elements.Single(entry => entry.Metadata.Id == "motor");
        var charge = motor.Presentation.Bindings[0] with { Driver = PresentationDriver.CommittedCharge, Actuator = null, SupplyNode = new("source") };
        Bundle.BundleEntry Generator(IReadOnlyList<ParameterDescriptor> declared, SupplySourceShaftDescriptor payment) => motor with
        {
            Metadata = motor.Metadata with { Parameters = declared },
            Mechanical = motor.Mechanical! with { Hinges = [motor.Mechanical.Hinges[0] with { Drive = null }] },
            Electrical = new(new SupplyGraphDescriptor([new SupplySourceDescriptor(new("source"), payment)], [],
                [new(new PortId("Supply"), new(new("source"), SupplyTerminal.Output))])),
            Ports = [new(new PortId("Supply"), SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Supply"), null, new(.55f, 0f, 0f), Vector3.UnitX)],
            Presentation = motor.Presentation with { Bindings = [] }
        };
        ParameterDescriptor[] With(string key, Func<ParameterDescriptor, ParameterDescriptor> change) =>
            [.. parameters.Select(parameter => parameter.Key == key ? change(parameter) : parameter)];
        void Refused(string field, Bundle.BundleEntry entry) => Assert.Contains(Bundle.BundleValidator.Validate([new("Generator", entry)]),
            error => error.Detail.Contains(field, StringComparison.Ordinal));

        var valid = Generator(parameters, shaft);
        Assert.Empty(Bundle.BundleValidator.Validate([new("Generator", valid)]));
        Refused("Shaft.Efficiency", Generator(With("efficiency", p => p with { Minimum = 0f }), shaft));
        Refused("Store.Domain", Generator(With("efficiency", p => p with { Maximum = 1.5f }), shaft));
        Refused("Store.Domain", Generator(With("brake", p => p with { Minimum = 0f }), shaft));
        Refused("Store.Domain", Generator(With("cut_in", p => p with { Minimum = 0f }), shaft));
        Refused("Store.Domain", Generator(With("cut_in", p => p with { Unit = ParameterUnit.NewtonMetre }), shaft));
        // Admission refuses a cut-in above the angular speed clamp, so a range that reaches past it is refused before a part can be placed.
        Refused("Shaft.CutInSpeed", Generator(With("cut_in", p => p with { Maximum = 129f }), shaft));
        Assert.Empty(Bundle.BundleValidator.Validate([new("Generator", Generator(With("cut_in", p => p with { Maximum = 128f }), shaft))]));
        Refused("Store.Parameters", Generator(parameters, shaft with { CutInSpeed = new("brake") }));
        Refused("Store.Reference", Generator(parameters, shaft with { MaxTorque = new("missing") }));
        Refused("Shaft.Coordinate", Generator(parameters, shaft with { Coordinate = new(CoordinateKind.Revolute, 1) }));
        Refused("Shaft.Coordinate", Generator(parameters, shaft with { Coordinate = new(CoordinateKind.Prismatic, 0) }));
        Refused("Presentation.Charge", valid with { Presentation = valid.Presentation with { Bindings = [charge] } });
        Assert.Equal([RunControlLane.SourceEnable], Bundle.RunControlBindings.Lanes(valid, "enabled"));
        foreach (var rating in new[] { "rating", "brake", "cut_in", "efficiency" })
            Assert.True(Bundle.RunControlBindings.IsBoundToNonLane(valid, rating), rating);
        Assert.False(Bundle.RunControlBindings.IsBoundToNonLane(valid, "enabled"));
    }

    // engine-run-control-table: a RunControl parameter binds exactly one run-controllable lane, found by the one generic resolver
    // (a Source store's enable state is the SourceEnable lane). A RunControl parameter bound to no lane, such as the store's capacity or
    // the enable of a part without a store, is refused. Several bindings: ADriveTargetRunControlBindsOneLaneOnAPartWithExactlyOneDrivenHinge.
    [Fact]
    public void ARunControlParameterBindsExactlyOneRunControllableLane()
    {
        var source = Source(StoreParameters, Store);
        Assert.Equal([RunControlLane.SourceEnable], Bundle.RunControlBindings.Lanes(source, "enabled"));
        Assert.Empty(Bundle.RunControlBindings.Lanes(source, "capacity"));
        Assert.Empty(Bundle.RunControlBindings.Lanes(Source(StoreParameters, null), "enabled"));
        Assert.Empty(CheckSource(StoreParameters, Store));
        Assert.Contains(CheckSource(Replace("capacity", p => p with { RunEdit = ParameterRunEdit.RunControl }), Store), error =>
            error.Code == Bundle.BundleErrorCode.OutOfRange && error.Detail.Contains("Metadata.Parameters[0].RunEdit", StringComparison.Ordinal));
        // A RunControl enable on a part without a store binds no lane and is refused by the validator.
        Assert.Contains(CheckSource(StoreParameters, null), error =>
            error.Code == Bundle.BundleErrorCode.OutOfRange && error.Detail.Contains("Metadata.Parameters[3].RunEdit", StringComparison.Ordinal));
    }

    // engine-revolute-drive-target: a hinge drive whose TargetSpeed is a parameter binds that parameter to the RevoluteDriveTarget lane,
    // once per such hinge. The shipped Motor's RunControl speed binds exactly one lane and is admitted; its torque binds none, so a
    // RunControl torque is refused. A speed bound by two hinges binds two lanes and is refused, and a part whose RunControl drive target
    // sits beside a second driven hinge is refused because its owner's drive slot would not be unique. Each refusal's control is the same
    // part with the parameter BuildOnly.
    [Fact]
    public void ADriveTargetRunControlBindsOneLaneOnAPartWithExactlyOneDrivenHinge()
    {
        var generated = BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), TestRepository.Root);
        var motor = Bundle.BundleSchema.Read(generated.Json!).Elements.Single(entry => entry.Metadata.Id == "motor");
        static bool RunEditRefused(Bundle.BundleEntry candidate, int parameter) => Bundle.BundleValidator.Validate([new("Motor", candidate)])
            .Any(error => error.Code == Bundle.BundleErrorCode.OutOfRange &&
                error.Detail.Contains($"Metadata.Parameters[{parameter}].RunEdit", StringComparison.Ordinal));
        static Bundle.BundleEntry RunEdit(Bundle.BundleEntry entry, string key, ParameterRunEdit edit) => entry with
        {
            Metadata = entry.Metadata with { Parameters = entry.Metadata.Parameters.Select(p => p.Key == key ? p with { RunEdit = edit } : p).ToArray() }
        };
        Assert.Equal(("speed", ParameterRunEdit.RunControl), (motor.Metadata.Parameters[0].Key, motor.Metadata.Parameters[0].RunEdit));
        Assert.Equal([RunControlLane.RevoluteDriveTarget], Bundle.RunControlBindings.Lanes(motor, "speed"));
        Assert.Empty(Bundle.RunControlBindings.Lanes(motor, "torque"));
        Assert.Empty(Bundle.BundleValidator.Validate([new("Motor", motor)]));
        Assert.True(RunEditRefused(RunEdit(motor, "torque", ParameterRunEdit.RunControl), 1));

        var hinge = motor.Mechanical!.Hinges[0];
        var twice = motor with { Mechanical = motor.Mechanical with { Hinges = [hinge, hinge] } };
        Assert.Equal([RunControlLane.RevoluteDriveTarget, RunControlLane.RevoluteDriveTarget], Bundle.RunControlBindings.Lanes(twice, "speed"));
        Assert.True(RunEditRefused(twice, 0));
        Assert.False(RunEditRefused(RunEdit(twice, "speed", ParameterRunEdit.BuildOnly), 0));

        var beside = motor with { Mechanical = motor.Mechanical with
        {
            Hinges = [hinge, hinge with { Drive = new(MechanicalValue.Fixed(6f), MechanicalValue.FromParameter("torque"), MechanicalValue.Fixed(6f)) }]
        } };
        Assert.Equal([RunControlLane.RevoluteDriveTarget], Bundle.RunControlBindings.Lanes(beside, "speed"));
        Assert.False(RunEditRefused(beside, 0));

        var nonLaneBound = beside with { Mechanical = beside.Mechanical with
        {
            Hinges = [hinge with { Stiffness = MechanicalValue.FromParameter("speed") }]
        } };
        Assert.True(RunEditRefused(nonLaneBound, 0));
        Assert.False(RunEditRefused(RunEdit(beside, "speed", ParameterRunEdit.BuildOnly), 0));
    }

    // Recorded rename (engine-revolute-drive-target): formerly ARunControlIsDeclaredOnlyOnASourceStoreEnableAndAChoiceIsNeverClamped. A
    // second lane exists, so the rule is "only on a parameter bound to a lane"; the assertions are unchanged.
    [Fact]
    public void ARunControlIsDeclaredOnlyOnABoundParameterAndAChoiceIsNeverClamped()
    {
        Assert.Empty(CheckSource(StoreParameters, Store));
        // The enable state may also be build-only: the package then offers no run-time control.
        Assert.Empty(CheckSource(Replace("enabled", p => p with { RunEdit = ParameterRunEdit.BuildOnly }), Store));
        Assert.Contains(CheckSource(Replace("capacity", p => p with { RunEdit = ParameterRunEdit.RunControl }), Store),
            error => error.Detail.Contains("Metadata.Parameters[0].RunEdit", StringComparison.Ordinal));
        Assert.NotEmpty(CheckSource(Replace("enabled", p => p with { RunEdit = (ParameterRunEdit)7 }), Store));
        Assert.Contains(CheckSource(Replace("enabled", p => p with { EditorPolicy = ParameterEditorPolicy.Clamp }), Store),
            error => error.Detail.Contains("Metadata.Parameters[3].EditorPolicy", StringComparison.Ordinal));
        // A parameter bound to no lane (here a Choice on a part without a store or drive) may not be run-editable.
        Assert.NotEmpty(Errors(("Fixture", new Fixture { Parameters =
            [new("participation", "Participation", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"], RunEdit: ParameterRunEdit.RunControl)] })));
        Assert.NotEmpty(Errors(("Fixture", new Fixture { Parameters =
            [new("participation", "Participation", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"], ParameterEditorPolicy.Clamp)] })));
    }

    [Fact]
    public void AValidPackageIsAdmitted() => Assert.Empty(Errors(("Fixture", new Fixture())));

    [Fact]
    public void ADuplicateIdNamesBothPackages() =>
        Assert.Equal(["BUNDLE001 duplicate id 'x' (FixtureA, FixtureB)"],
            Errors(("FixtureA", new Fixture { Id = "x" }), ("FixtureB", new Fixture { Id = "x", PaletteOrder = 2 })));

    [Fact]
    public void ADuplicatePaletteOrderNamesBothPackages() =>
        Assert.Equal(["BUNDLE008 duplicate palette order 4 (FixtureA, FixtureB)"],
            Errors(("FixtureA", new Fixture { Id = "a", PaletteOrder = 4 }), ("FixtureB", new Fixture { Id = "b", PaletteOrder = 4 })));

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void APaletteOrderMustBePositive(int order) =>
        Assert.Equal(["BUNDLE006 FixtureOrder.Metadata.PaletteOrder: outside its declared range"],
            Errors(("FixtureOrder", new Fixture { PaletteOrder = order })));

    [Theory]
    [InlineData("", "Fixture")]
    [InlineData(" Fixture", "Fixture")]
    [InlineData("Fixture", "")]
    public void TitlesAndDescriptionsMustBeText(string title, string description) =>
        Assert.Equal([$"BUNDLE010 FixtureText.Metadata.{(title.Trim() == title && title.Length > 0 ? "Description" : "DisplayName")}: empty or padded text"],
            Errors(("FixtureText", new Fixture { DisplayName = title, Description = description })));

    [Theory]
    [InlineData(-0.01f)]
    [InlineData(1.01f)]
    public void AColourChannelMustLieInUnitRange(float red) =>
        Assert.Equal(["BUNDLE006 FixtureColour.Metadata.Color.R: outside its declared range"],
            Errors(("FixtureColour", new Fixture { Color = new(red, .5f, .5f, 1f) })));

    [Theory]
    [InlineData("res://parts/scenes/fixture.tscn")]
    [InlineData("res://elements/../fixture.tscn")]
    [InlineData("elements/Fixture/fixture.tscn")]
    public void AnAssetPathMustBeAPackagePath(string path) =>
        Assert.Equal([$"BUNDLE007 FixturePath.Metadata.ScenePath: '{path}' is not a package asset path"],
            Errors(("FixturePath", new Fixture { ScenePath = path })));

    [Fact]
    public void APortNormalMustBeAUnitDirection()
    {
        PortDescriptor Port(Vector3 normal) => new(new PortId("PowerIn"), SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("PowerIn"), null,
            Vector3.Zero, normal);
        var entry = FixtureBake.Entry(new Fixture { Ports = [Port(-Vector3.UnitY)] }) with
        {
            Electrical = new(
                new SupplyGraphDescriptor([new SupplyConsumerDescriptor(new("c"), [])], [],
                    [new(new PortId("PowerIn"), new(new("c"), SupplyTerminal.PowerIn))]))
        };
        Assert.Empty(Bundle.BundleValidator.Validate([new("Fixture", entry)]));
        Assert.Equal(["BUNDLE006 FixtureNormal.Ports[0].Normal: outside its declared range"],
            Bundle.BundleValidator.Validate([new("FixtureNormal", entry with { Ports = [Port(new(0f, 2f, 0f))] })])
                .Select(e => e.ToString()));
    }

    /// <summary>Stories 9A.14 and 9A.18: a missing icon (or scene) fails the bundle build, and an asset outside the package's own
    /// directory is refused even when the file exists.</summary>
    [Fact]
    public void AMissingOrForeignPackageAssetFailsTheBuild()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "elements", "Fixture"));
        Directory.CreateDirectory(Path.Combine(root, "elements", "Other"));
        try
        {
            File.WriteAllText(Path.Combine(root, "elements", "Fixture", "fixture.tscn"), "");
            File.WriteAllText(Path.Combine(root, "elements", "Other", "icon.svg"), "");
            BundlePackage[] packages = [new("Fixture", new Fixture())];
            Assert.Equal(["BUNDLE009 Fixture.Metadata.IconPath: 'res://elements/Fixture/icon.svg' is not a file in elements/Fixture/"],
                PackageValidator.Assets(root, packages).Select(error => error.ToString()));
            File.WriteAllText(Path.Combine(root, "elements", "Fixture", "icon.svg"), "");
            Assert.Empty(PackageValidator.Assets(root, packages));
            Assert.Equal(["BUNDLE009 Fixture.Metadata.IconPath: 'res://elements/Other/icon.svg' is not a file in elements/Fixture/"],
                PackageValidator.Assets(root, [new("Fixture", new Fixture { IconPath = "res://elements/Other/icon.svg" })])
                    .Select(error => error.ToString()));
            // A rooted segment after the package prefix (an empty segment, then the absolute path of another package's existing icon)
            // names a file outside the package, which a bare file-exists check would find.
            var rooted = "res://elements/Fixture/" + Path.Combine(root, "elements", "Other", "icon.svg");
            Assert.Equal([$"BUNDLE009 Fixture.Metadata.IconPath: '{rooted}' is not a file in elements/Fixture/"],
                PackageValidator.Assets(root, [new("Fixture", new Fixture { IconPath = rooted })])
                    .Select(error => error.ToString()));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>The bundle refuses an icon path outside res://elements/, one that steps to a parent and one with a backslash. failure: a
    /// package names a file that the exported game does not have, and no player can start it.</summary>
    [Theory]
    [InlineData("res://assets/icons/icon.svg")]
    [InlineData("res://elements/Fixture/../Other/icon.svg")]
    [InlineData("res://elements/Fixture\\icon.svg")]
    public void AnIconPathOutsideThePackagesIsRefusedByTheBundle(string icon)
    {
        static Bundle.BundleError[] IconErrors(string icon) => [.. Bundle.BundleValidator.Validate([new("Fixture", FixtureBake.Entry(new Fixture { IconPath = icon }))])
            .Where(error => error.Detail.Contains("Metadata.IconPath", StringComparison.Ordinal))];
        Assert.Contains(IconErrors(icon), error => error.Code == Bundle.BundleErrorCode.UnresolvedReference);
        Assert.Empty(IconErrors("res://elements/Fixture/icon.svg"));
    }

    [Fact]
    public void EveryRealPackageShipsItsIconAndScene() =>
        Assert.Empty(PackageValidator.Assets(TestRepository.Root, PackageDiscovery.Discover(TestRepository.Root).Packages));

    [Fact]
    public void ANonFiniteValueNamesThePackageAndTheField() =>
        Assert.Equal(["BUNDLE002 FixtureNaN.Colliders[0].HalfExtents.x: not finite"],
            EntryErrors(("FixtureNaN", FixtureBake.Entry(new Fixture(), [Fixture.Box(new(float.NaN, .5f, .5f))], []))));

    [Fact]
    public void AnInfiniteMassIsNonFinite() =>
        Assert.Equal(["BUNDLE006 FixtureMass.MassFrame: outside its declared range"],
            Errors(("FixtureMass", new Fixture { MassFrame = MassFrameDeclaration.Constant(float.PositiveInfinity, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero) })));

    [Fact]
    public void AnUnknownEnumNamesThePackageAndTheField() =>
        Assert.Equal(["BUNDLE003 FixtureEnum.Metadata.Category: undefined enum value"],
            Errors(("FixtureEnum", new Fixture { Category = (ElementCategory)99 })));

    [Fact]
    public void ACombinedDomainSetIsDefinedButAnUnknownDomainBitIsNot()
    {
        Assert.Empty(Errors(("Fixture", new Fixture { SupportedDomains = SimulationDomain.Mechanical | SimulationDomain.Signal })));
        Assert.Equal(["BUNDLE003 FixtureDomain.SupportedDomains: undefined enum value"],
            Errors(("FixtureDomain", new Fixture { SupportedDomains = (SimulationDomain)(1u << 9) })));
    }

    [Fact]
    public void ABodyWithoutAColliderIsRefused() =>
        Assert.Equal(["BUNDLE004 FixtureBody.Colliders: a body declares no collider"],
            EntryErrors(("FixtureBody", FixtureBake.Entry(new Fixture(), [], []))));

    [Fact]
    public void ANonMechanicalBodyWithoutAColliderIsRefused() =>
        Assert.Equal(["BUNDLE004 FixtureLamp.Colliders: a body declares no collider"],
            EntryErrors(("FixtureLamp", FixtureBake.Entry(new SignalFixture { Footprint = new(1, 0, 0, 0) }, [], []))));

    [Fact]
    public void ANonMechanicalPackageWithColliderOrWithoutBodyIsAdmitted()
    {
        Assert.Empty(EntryErrors(("FixtureLamp", FixtureBake.Entry(new SignalFixture { Footprint = new(1, 0, 0, 0) }, FixtureBake.Lamp, []))));
        Assert.Empty(EntryErrors(("FixtureSignal", FixtureBake.Entry(new SignalFixture { Footprint = new(0, 0, 0, 0) }, [], []))));
    }

    // Story 9A.22: a declared event kind is a defined record kind, declared once; None is no record.
    [Fact]
    public void AnEventKindThatIsNoneUndefinedOrRepeatedIsRefused()
    {
        Assert.Empty(Errors(("FixtureEvents", new Fixture { Events = [new(SimulationEventKind.Impact), new(SimulationEventKind.Captured)] })));
        Assert.Equal(["BUNDLE003 FixtureEvents.Events[0].Kind: undefined enum value"],
            Errors(("FixtureEvents", new Fixture { Events = [new(SimulationEventKind.None)] })));
        var undefined = (SimulationEventKind)uint.MaxValue;
        Assert.False(Enum.IsDefined(undefined));
        Assert.Equal(["BUNDLE003 FixtureEvents.Events[0].Kind: undefined enum value"],
            Errors(("FixtureEvents", new Fixture { Events = [new(undefined)] })));
        Assert.Equal(["BUNDLE006 FixtureEvents.Events[1].Kind: outside its declared range"],
            Errors(("FixtureEvents", new Fixture { Events = [new(SimulationEventKind.Impact), new(SimulationEventKind.Impact)] })));
    }

    [Fact]
    public void ADefaultOutsideItsBoundsIsRefused() =>
        Assert.Equal(["BUNDLE006 FixtureRange.Metadata.Parameters[0].Default: outside its declared range"],
            Errors(("FixtureRange", new Fixture { Parameters = [new("length", "Length", ParameterUnit.Metre, ParameterKind.Real, 1f, 2f, 3f, [])] })));

    [Fact]
    public void AChoiceMustSpanItsOptions()
    {
        Assert.Empty(Errors(("Fixture", new Fixture { Parameters = [new("enabled", "Enabled", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"])] })));
        Assert.Equal(["BUNDLE006 FixtureChoice.Metadata.Parameters[0].Options: outside its declared range"],
            Errors(("FixtureChoice", new Fixture { Parameters = [new("enabled", "Enabled", ParameterUnit.None, ParameterKind.Choice, 0f, 2f, 1f, ["Disabled", "Enabled"])] })));
    }

    [Fact]
    public void AValidSliderIsAdmitted() =>
        Assert.Empty(Errors(("Fixture", new Fixture { Parameters = Fixture.SpringParameters, Sliders = [Fixture.Slider()] })));

    [Fact]
    public void ASliderNamingAnUndeclaredParameterIsRefused() =>
        Assert.Equal(["BUNDLE007 FixtureSlider.Sliders[0].Stiffness.Parameter: 'spring_rate' names no declared Real parameter"],
            Errors(("FixtureSlider", new Fixture { Parameters = Fixture.SpringParameters, Sliders = [Fixture.Slider(stiffness: "spring_rate")] })));

    [Fact]
    public void ASliderWhoseMovingBodyHasNoColliderIsRefused() =>
        Assert.Equal(["BUNDLE004 FixtureSlider.Mechanical.MovingBodyColliders[0]: a body declares no collider"],
            EntryErrors(("FixtureSlider", FixtureBake.Entry(new Fixture { Parameters = Fixture.SpringParameters, Sliders = [Fixture.Slider()] },
                FixtureBake.Block, [[]]))));

    /// <summary>A fixture with a slider (body 1) and a hinge (body 2), each with its baked plate, and a restitution binding on the
    /// hinge's body: admitted as it stands.</summary>
    private static Bundle.BundleEntry SliderAndHinge()
    {
        var hinge = new RevoluteHingeDescriptor(new(0), new(new(0f, .3f, 0f), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity),
            -.5f, .5f, RevoluteTravel.Limited, MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f),
            MechanicalValue.Fixed(0f), false, new(Fixture.Slider().MovingBody.MassFrame), null);
        var surface = new ParameterDescriptor("surface", "Surface", ParameterUnit.None, ParameterKind.Real, 0f, 1f, .4f, []);
        var entry = FixtureBake.Entry(new Fixture { Parameters = [.. Fixture.SpringParameters, surface], Sliders = [Fixture.Slider()],
            Footprint = new(3, 2, 1, 1) }, FixtureBake.Block, [FixtureBake.Plate, FixtureBake.Plate]);
        return entry with
        {
            Mechanical = entry.Mechanical! with { Hinges = [hinge] },
            MaterialBindings = [new(new(2), MaterialComponent.Restitution, new("surface"))],
            Presentation = entry.Presentation with { Bodies = [.. entry.Presentation.Bodies, new("Visual/Body2", new(2), Vector3.Zero)] }
        };
    }

    /// <summary>R3: a mechanical payload carries exactly one baked collider list per moving body (sliders, then hinges). Fewer lists
    /// (one list for a slider and a hinge, whose material binding names the hinge body that has none), none for one moving body, and one
    /// too many are each refused as <see cref="Bundle.BundleErrorCode.SceneColliderOwnership"/>, and validation returns its errors
    /// rather than throwing. Control: one list per moving body is admitted.</summary>
    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 0)]
    [InlineData(2, 3)]
    public void MovingBodyColliderListsThatDoNotNumberTheMovingBodiesAreRefused(int movingBodies, int lists)
    {
        var admitted = SliderAndHinge();
        if (movingBodies == 1)
            admitted = admitted with
            {
                Mechanical = admitted.Mechanical! with { Hinges = [], MovingBodyColliders = [FixtureBake.Plate] }, MaterialBindings = [],
                Footprint = new(2, 1, 1, 0), Presentation = admitted.Presentation with { Bodies = [admitted.Presentation.Bodies[0]] }
            };
        Assert.Empty(EntryErrors(("FixtureLists", admitted)));
        var refused = admitted with { Mechanical = admitted.Mechanical! with { MovingBodyColliders = [.. Enumerable.Repeat(FixtureBake.Plate, lists)] } };
        Assert.Contains($"BUNDLE019 FixtureLists.Mechanical.MovingBodyColliders: {lists} collider lists for {movingBodies} moving bodies",
            EntryErrors(("FixtureLists", refused)));
    }

    /// <summary>R3 through a bundle-text round trip: an entry with one moving-body collider list for a slider and a hinge, written to
    /// bundle text with <c>WriteEntries</c> and read back with <c>Read</c>, is refused as
    /// <see cref="Bundle.BundleErrorCode.SceneColliderOwnership"/>. Control: the entry with one list per moving body round-trips and
    /// is admitted.</summary>
    [Fact]
    public void AMovingBodyListCountRoundTrippedThroughBundleTextIsRefused()
    {
        static Bundle.BundleEntry RoundTrip(Bundle.BundleEntry entry) =>
            Assert.Single(Bundle.BundleSchema.Read(Bundle.BundleSchema.WriteEntries([entry])).Elements);
        var admitted = SliderAndHinge();
        Assert.Empty(EntryErrors(("FixtureLists", RoundTrip(admitted))));
        var refused = admitted with { Mechanical = admitted.Mechanical! with { MovingBodyColliders = [FixtureBake.Plate] } };
        Assert.Contains("BUNDLE019 FixtureLists.Mechanical.MovingBodyColliders: 1 collider lists for 2 moving bodies",
            EntryErrors(("FixtureLists", RoundTrip(refused))));
    }

    /// <summary>Each baked moving-body collider is validated like a base collider and named by its list: a non-finite half extent on
    /// the hinge's body is refused at <c>Mechanical.MovingBodyColliders[1][0]</c>. Control: <see cref="SliderAndHinge"/> is
    /// admitted.</summary>
    [Fact]
    public void AMalformedMovingBodyColliderIsRefusedAtItsList()
    {
        var admitted = SliderAndHinge();
        Assert.Empty(EntryErrors(("FixtureLists", admitted)));
        var refused = admitted with { Mechanical = admitted.Mechanical! with
            { MovingBodyColliders = [FixtureBake.Plate, [Fixture.Box(new(float.NaN, .075f, .6f))]] } };
        Assert.Equal(["BUNDLE002 FixtureLists.Mechanical.MovingBodyColliders[1][0].HalfExtents.x: not finite"],
            EntryErrors(("FixtureLists", refused)));
    }

    [Fact]
    public void ASliderMustTravelThroughItsRestFrame() =>
        Assert.Equal(["BUNDLE006 FixtureSlider.Sliders[0].Travel: outside its declared range"],
            Errors(("FixtureSlider", new Fixture { Parameters = Fixture.SpringParameters, Sliders = [Fixture.Slider() with { LowerLimit = MechanicalValue.Fixed(.1f) }] })));

    [Fact]
    public void ASliderWithANonFiniteMovingMassIsRefused() =>
        Assert.Equal(["BUNDLE006 FixtureSlider.Sliders[0].MovingBody.MassFrame: outside its declared range"],
            Errors(("FixtureSlider", new Fixture
            {
                Parameters = Fixture.SpringParameters,
                Sliders = [Fixture.Slider() with { MovingBody = Fixture.Slider().MovingBody with { MassFrame = Fixture.Slider().MovingBody.MassFrame with { Source = Fixture.Slider().MovingBody.MassFrame.Source with { InitialMass = MassScalar.Constant(float.NaN) } } } }]
            })));

    // C-Gate (9A.19): a supplied drive is declaration data; the bundle refuses one the runtime could not admit.
    private static string[] DriveErrors(Abstractions.Mechanical.PrismaticDriveDescriptor drive, bool hasConsumer = true, int sliders = 1)
    {
        var targets = hasConsumer
            ? Enumerable.Range(0, sliders).Select(i => (SupplyTarget)new SupplyDriveTarget(new(CoordinateKind.Prismatic, i))).ToArray()
            : [];
        var entry = FixtureBake.Entry(new Fixture
        {
            Parameters = Fixture.SpringParameters,
            Ports = [Fixture.PowerIn],
            Sliders = Enumerable.Repeat(Fixture.Slider() with { Drive = drive }, sliders).ToArray()
        }) with
        {
            Electrical = new(
                new SupplyGraphDescriptor(
                    [new SupplyConsumerDescriptor(new("consumer"), targets)], [],
                    [new(new PortId("PowerIn"), new(new("consumer"), SupplyTerminal.PowerIn))]))
        };
        return Bundle.BundleValidator.Validate([new("FixtureDrive", entry)])
            .Select(error => error.ToString()).ToArray();
    }

    [Fact]
    public void ADrivenSliderWithAPowerInIsAdmitted() => Assert.Empty(DriveErrors(Fixture.Drive()));

    [Fact]
    public void ADrivenSliderRequiresAConsumerTarget() =>
        Assert.Equal(["BUNDLE006 fixture.SupplyGraph.Drive.MissingConsumer"],
            DriveErrors(Fixture.Drive(), hasConsumer: false));

    [Fact]
    public void OnePowerInEnablesEveryDeclaredSlider() =>
        Assert.Empty(DriveErrors(Fixture.Drive(), sliders: 2));

    [Theory]
    [InlineData("Target", .1f)]                     // above the slider's 0 upper limit
    [InlineData("Target", -.3f)]                    // below its -0.25 lower limit
    [InlineData("MaxSpeed", 0f)]
    [InlineData("MaxSpeed", 65f)]                   // beyond the envelope's 64 m/s
    [InlineData("StoppingAcceleration", -1f)]
    [InlineData("MaxEffort", float.NaN)]
    [InlineData("MaxPower", float.PositiveInfinity)]
    public void ADriveValueOutsideItsDomainIsRefused(string field, float value)
    {
        var fixedValue = Abstractions.Mechanical.MechanicalValue.Fixed(value);
        var drive = field switch
        {
            "Target" => Fixture.Drive() with { Target = fixedValue },
            "MaxSpeed" => Fixture.Drive() with { MaxSpeed = fixedValue },
            "StoppingAcceleration" => Fixture.Drive() with { StoppingAcceleration = fixedValue },
            "MaxEffort" => Fixture.Drive() with { MaxEffort = fixedValue },
            "MaxPower" => Fixture.Drive() with { MaxPower = fixedValue },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        var error = Assert.Single(DriveErrors(drive));
        Assert.Contains(field == "Target" ? "FixtureDrive.Sliders[0].Travel" : $"FixtureDrive.Sliders[0].Drive.{field}", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ADriveValueNamingAnUndeclaredParameterIsRefused() =>
        Assert.Equal(["BUNDLE007 FixtureDrive.Sliders[0].Drive.MaxEffort.Parameter: 'effort' names no declared Real parameter"],
            DriveErrors(Fixture.Drive() with { MaxEffort = Abstractions.Mechanical.MechanicalValue.FromParameter("effort") }));

    [Fact]
    public void AnAssemblyWithTwoDeclarationsIsRefused() =>
        Assert.Equal(["BUNDLE005 FixturePair: declares 2 elements; a package declares exactly one"],
            PackageDiscovery.FromAssembly("FixturePair", typeof(Fixture).Assembly).Errors.Select(error => error.ToString()));

    // C-Lamp+Detector (D3): the indicator names a declared Signal input admitting a level; the passage aperture is finite and in range
    // (radius 0.01–10 m, clearance 0.001–10 m) on a static frame with a pulse ActivationOut; and at most one node-selecting capability
    [Fact]
    public void HingeCapabilityValidatesLimitsFramesMovingBodyCollidersInitialAngleAndFrictionTorque()
    {
        var generated = BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), TestRepository.Root);
        var bundle = Bundle.BundleSchema.Read(generated.Json!).Elements;
        var lever = bundle.Single(entry => entry.Metadata.Id == "impact_lever");

        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate) =>
            Bundle.BundleValidator.Validate([new("Candidate", candidate)]);
        static void Refused(Bundle.BundleEntry candidate, string field, Bundle.BundleErrorCode code = Bundle.BundleErrorCode.OutOfRange)
        {
            var error = Assert.Single(Check(candidate));
            Assert.Equal((code, true), (error.Code, error.Detail.StartsWith("Candidate." + field + ":", StringComparison.Ordinal)));
        }

        Assert.Empty(Check(lever));
        var hinge = lever.Mechanical!.Hinges[0];

        // Inverted limits Lower >= Upper
        Refused(lever with
        {
            Mechanical = lever.Mechanical with
            {
                Hinges = [hinge with { LowerLimit = 0.5f, UpperLimit = -0.5f }]
            }
        }, "Hinges[0].UpperLimit");

        // Non-unit quaternion
        Refused(lever with
        {
            Mechanical = lever.Mechanical with
            {
                Hinges = [hinge with { BaseFrame = new(Vector3.Zero, new Quaternion(1f, 1f, 1f, 1f)) }]
            }
        }, "Hinges[0].BaseFrame.Rotation");

        // Moving body without colliders
        Refused(lever with
        {
            Mechanical = lever.Mechanical with
            {
                MovingBodyColliders = [[]]
            }
        }, "Mechanical.MovingBodyColliders[0]", Bundle.BundleErrorCode.BodyWithoutCollider);

        // Port body index out of bounds
        Refused(lever with
        {
            Ports = [lever.Ports[0] with { Body = new PackageBodyIndex(99) }, lever.Ports[1]]
        }, "Ports[0].Body");

        // InitialAngle is authored degrees; the limits are ±pi/6 radians (±30 degrees).
        Assert.Empty(Check(lever with { Mechanical = lever.Mechanical with
            { Hinges = [hinge with { InitialAngle = MechanicalValue.Fixed(1.5f) }] } }));
        Refused(lever with
        {
            Mechanical = lever.Mechanical with
            {
                Hinges = [hinge with { InitialAngle = MechanicalValue.Fixed(31f) }]
            }
        }, "Hinges[0].InitialAngle");

        // Friction torque (Story 10.3b): finite and at least 0; 0 is admitted (frictionless through the same law). Negative infinity
        // breaks both rules, so it is refused for both, on the same field.
        Bundle.BundleEntry WithFriction(float value) => lever with
        {
            Mechanical = lever.Mechanical with { Hinges = [hinge with { FrictionTorque = MechanicalValue.Fixed(value) }] }
        };
        Assert.Empty(Check(WithFriction(0f)));
        Refused(WithFriction(-1f), "Hinges[0].FrictionTorque");
        Refused(WithFriction(float.NaN), "Hinges[0].FrictionTorque.Constant", Bundle.BundleErrorCode.NonFinite);
        Refused(WithFriction(float.PositiveInfinity), "Hinges[0].FrictionTorque.Constant", Bundle.BundleErrorCode.NonFinite);
        var negativeInfinity = Check(WithFriction(float.NegativeInfinity));
        Assert.Equal([Bundle.BundleErrorCode.NonFinite, Bundle.BundleErrorCode.OutOfRange], negativeInfinity.Select(error => error.Code).Order());
        Assert.All(negativeInfinity, error => Assert.StartsWith("Candidate.Hinges[0].FrictionTorque", error.Detail, StringComparison.Ordinal));
    }

    // engine-revolute-drive: a hinge's travel is a defined RevoluteTravel. Continuous travel requires exactly the full-turn limits
    // [−π, π] and no axial spring. A supplied drive requires the owner's electrical PowerIn input, a target speed within ±128 rad/s (the
    // angular envelope) and a positive maximum torque; each boundary value is admitted and the value one step beyond it refused.
    [Fact]
    public void HingeCapabilityValidatesTravelAndTheSuppliedDrive()
    {
        var generated = BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), TestRepository.Root);
        var lever = Bundle.BundleSchema.Read(generated.Json!).Elements.Single(entry => entry.Metadata.Id == "impact_lever");
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate) =>
            Bundle.BundleValidator.Validate([new("Candidate", candidate)]);
        static void Refused(Bundle.BundleEntry candidate, string field, Bundle.BundleErrorCode code = Bundle.BundleErrorCode.OutOfRange)
        {
            var error = Assert.Single(Check(candidate));
            Assert.Equal((code, true), (error.Code, error.Detail.StartsWith("Candidate." + field + ":", StringComparison.Ordinal)));
        }
        var hinge = lever.Mechanical!.Hinges[0];
        Bundle.BundleEntry With(Bundle.BundleEntry entry, RevoluteHingeDescriptor value) =>
            entry with { Mechanical = entry.Mechanical! with { Hinges = [value] } };
        var full = hinge with { LowerLimit = -MathF.PI, UpperLimit = MathF.PI, Travel = RevoluteTravel.Continuous };

        Assert.Empty(Check(With(lever, full)));
        Refused(With(lever, hinge with { Travel = RevoluteTravel.Continuous }), "Hinges[0].Travel");
        Refused(With(lever, full with { UpperLimit = MathF.BitDecrement(MathF.PI) }), "Hinges[0].Travel");
        Refused(With(lever, full with { Stiffness = MechanicalValue.Fixed(1f) }), "Hinges[0].Stiffness");
        Refused(With(lever, hinge with { Travel = (RevoluteTravel)2 }), "Hinges[0].Travel", Bundle.BundleErrorCode.UndefinedEnum);

        var driven = full with { Drive = new(MechanicalValue.Fixed(6f), MechanicalValue.Fixed(2f), MechanicalValue.Fixed(6f)) };
        Assert.Contains(Check(With(lever, driven)), error => error.Code == Bundle.BundleErrorCode.OutOfRange && (error.Detail.EndsWith("SupplyGraph.Missing", StringComparison.Ordinal) || error.Detail.EndsWith("Drive.MissingConsumer", StringComparison.Ordinal)));
        var powered = lever with
        {
            Ports = [.. lever.Ports, new(new PortId("PowerIn"), SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("PowerIn"), null, Vector3.Zero, Vector3.UnitZ)],
            Electrical = new(
                new SupplyGraphDescriptor(
                    [new SupplyConsumerDescriptor(new("consumer"), [new SupplyDriveTarget(new(CoordinateKind.Revolute, 0))])], [],
                    [new(new PortId("PowerIn"), new(new("consumer"), SupplyTerminal.PowerIn))]))
        };
        RevoluteHingeDescriptor Drive(float target, float torque, float maxSpeed = 128f) =>
            full with { Drive = new(MechanicalValue.Fixed(target), MechanicalValue.Fixed(torque), MechanicalValue.Fixed(maxSpeed)) };
        Assert.Empty(Check(With(powered, Drive(128f, 2f))));
        Assert.Empty(Check(With(powered, Drive(-128f, float.Epsilon))));
        Refused(With(powered, Drive(MathF.BitIncrement(128f), 2f)), "Hinges[0].Drive.TargetSpeed");
        Refused(With(powered, Drive(MathF.BitDecrement(-128f), 2f)), "Hinges[0].Drive.TargetSpeed");
        Refused(With(powered, Drive(6f, 0f)), "Hinges[0].Drive.MaxTorque");
        Refused(With(powered, Drive(float.NaN, 2f)), "Hinges[0].Drive.TargetSpeed.Constant", Bundle.BundleErrorCode.NonFinite);
        // ENGINE-ROW-KERNEL, the revolute drive's required maximum speed (Multi-Domain §1, drive request; failure excluded: a drive
        // whose rating cannot pay for the speed it is told to reach, or one requesting no supply): a maximum speed equal to |target| and
        // one of 128 rad/s are admitted; one f32 step below |target|, 0, one step beyond 128 rad/s and a non-finite one are refused.
        Assert.Empty(Check(With(powered, Drive(6f, 2f, 6f))));
        Assert.Empty(Check(With(powered, Drive(-6f, 2f, 6f))));
        Refused(With(powered, Drive(6f, 2f, MathF.BitDecrement(6f))), "Hinges[0].Drive.MaxSpeed");
        Refused(With(powered, Drive(-6f, 2f, MathF.BitDecrement(6f))), "Hinges[0].Drive.MaxSpeed");
        Refused(With(powered, Drive(0f, 2f, 0f)), "Hinges[0].Drive.MaxSpeed");
        Refused(With(powered, Drive(6f, 2f, MathF.BitIncrement(128f))), "Hinges[0].Drive.MaxSpeed");
        Refused(With(powered, Drive(6f, 2f, float.PositiveInfinity)), "Hinges[0].Drive.MaxSpeed.Constant", Bundle.BundleErrorCode.NonFinite);

        // Story 11.1a: a drive bound to parameters reads a target in rad/s and a torque in N·m; a parameter in any other unit is refused.
        // A target bound to a parameter is rated at least the largest |target| the parameter admits (0–20 rad/s here): 20 rad/s is
        // admitted, one f32 step below it refused.
        var bound = full with { Drive = new(MechanicalValue.FromParameter("speed"), MechanicalValue.FromParameter("torque"), MechanicalValue.Fixed(20f)) };
        Bundle.BundleEntry Parameterised(ParameterUnit speed, ParameterUnit torque) => powered with
        {
            Metadata = powered.Metadata with
            {
                Parameters = [.. powered.Metadata.Parameters, new("speed", "Speed", speed, ParameterKind.Real, 0f, 20f, 6f, []),
                    new("torque", "Torque", torque, ParameterKind.Real, .1f, 100f, 20f, [])]
            }
        };
        Assert.Empty(Check(With(Parameterised(ParameterUnit.RadianPerSecond, ParameterUnit.NewtonMetre), bound)));
        Refused(With(Parameterised(ParameterUnit.RadianPerSecond, ParameterUnit.NewtonMetre),
            bound with { Drive = bound.Drive!.Value with { MaxSpeed = MechanicalValue.Fixed(MathF.BitDecrement(20f)) } }), "Hinges[0].Drive.MaxSpeed");
        Refused(With(Parameterised(ParameterUnit.MetrePerSecond, ParameterUnit.NewtonMetre), bound), "Hinges[0].Drive.TargetSpeed");
        Refused(With(Parameterised(ParameterUnit.RadianPerSecond, ParameterUnit.Joule), bound), "Hinges[0].Drive.MaxTorque");
    }

    // engine-revolute-drive: a drive is supplied through an explicit consumer target in its supply graph.
    [Fact]
    public void ADriveRequiresAConsumerTargetForEitherJointKind()
    {
        var bundle = Bundle.BundleSchema.Read(BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), TestRepository.Root).Json!).Elements;
        var contact = bundle.Single(entry => entry.Metadata.Id == "pressure_plate").Electrical;
        Assert.IsType<SupplyContactDescriptor>(contact!.SupplyGraph!.Nodes.Single());
        static IReadOnlyList<Bundle.BundleError> Check(Bundle.BundleEntry candidate) => Bundle.BundleValidator.Validate([new("Candidate", candidate)]);
        static bool RefusesDrive(Bundle.BundleEntry candidate) => Check(candidate).Any(error =>
            error.Code == Bundle.BundleErrorCode.OutOfRange && error.Detail.EndsWith("Drive.MissingConsumer", StringComparison.Ordinal));

        var gate = bundle.Single(entry => entry.Metadata.Id == "powered_gate");
        Assert.NotNull(gate.Mechanical!.Sliders[0].Drive);
        Assert.False(RefusesDrive(gate));
        Assert.True(RefusesDrive(gate with { Electrical = contact }));

        var lever = bundle.Single(entry => entry.Metadata.Id == "impact_lever");
        var hinge = lever.Mechanical!.Hinges[0] with
        {
            LowerLimit = -MathF.PI, UpperLimit = MathF.PI, Travel = RevoluteTravel.Continuous,
            Drive = new(MechanicalValue.Fixed(6f), MechanicalValue.Fixed(2f), MechanicalValue.Fixed(6f))
        };
        var driven = lever with
        {
            Ports = [.. lever.Ports, new(new PortId("PowerIn"), SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("PowerIn"), null, Vector3.Zero, Vector3.UnitZ)],
            Mechanical = lever.Mechanical with { Hinges = [hinge] },
            Electrical = new(
                new SupplyGraphDescriptor(
                    [new SupplyConsumerDescriptor(new("consumer"), [new SupplyDriveTarget(new(CoordinateKind.Revolute, 0))])],
                    [],
                    [new(new PortId("PowerIn"), new(new("consumer"), SupplyTerminal.PowerIn))]))
        };
        Assert.Empty(Check(driven));
        Assert.True(RefusesDrive(driven with { Electrical = contact }));
    }

    [Fact]
    public void AnAssemblyWithNoDeclarationIsRefused() =>
        Assert.Equal(["BUNDLE005 FixtureNone: declares 0 elements; a package declares exactly one"],
            PackageDiscovery.FromAssembly("FixtureNone", typeof(IPuzzleElementDeclaration).Assembly).Errors.Select(error => error.ToString()));

    /// <summary>AC6: a body moves only as a static or a dynamic body. An entry whose mechanical payload carries the value 2, once
    /// <c>Kinematic</c> and now no member, is refused with the undefined-enum code. Controls: the same fixture static, and dynamic
    /// with a dynamic mass frame, are admitted.</summary>
    [Fact]
    public void AKinematicModeOtherThanStaticOrDynamicIsRefusedAsUndefined()
    {
        Assert.Empty(Errors(("FixtureMode", new Fixture())));
        Assert.Empty(Errors(("FixtureMode", new Fixture { KinematicMode = KinematicMode.Dynamic, Footprint = new(1, 1, 0, 0),
            MassFrame = MassFrameDeclaration.Constant(.25f, Vector3.Zero, new(.03f, .06f, .04f), Quaternion.Identity, 0f, new(0f, -9.81f, 0f)) })));
        Assert.Contains("BUNDLE003 FixtureMode.KinematicMode: undefined enum value",
            Errors(("FixtureMode", new Fixture { KinematicMode = (KinematicMode)2 })));
    }
}
