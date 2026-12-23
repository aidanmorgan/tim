using System.Numerics;
using System.Collections.Frozen;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using MechanicalValueSources = CuriousContraptions.Gpu.MechanicalValueSources;
using TargetSelectors = CuriousContraptions.Gpu.TargetSelectors;
using ClosedSet = CuriousContraptions.Gpu.ClosedSet;

namespace CuriousContraptions.Bundle;

/// <summary>Admits bundle entries, at generation and again at load: unique ids and palette orders, non-empty text, res:// asset paths,
/// finite f32 values, defined enum values, a collider for every body and every value inside its declared range; a slider's parameter
/// keys must name declared Real parameters.</summary>
public static class BundleValidator
{
    public static IReadOnlyList<BundleError> Validate(IReadOnlyList<NamedEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var errors = new List<BundleError>(4);
        foreach (var duplicate in entries.GroupBy(entry => entry.Entry.Metadata.Id, StringComparer.Ordinal)
                     .Where(group => group.Count() > 1).OrderBy(group => group.Key, StringComparer.Ordinal))
            errors.Add(new(BundleErrorCode.DuplicateId,
                $"duplicate id '{duplicate.Key}' ({string.Join(", ", duplicate.Select(entry => entry.Source))})"));
        foreach (var duplicate in entries.GroupBy(entry => entry.Entry.Metadata.PaletteOrder)
                     .Where(group => group.Count() > 1).OrderBy(group => group.Key))
            errors.Add(new(BundleErrorCode.DuplicatePaletteOrder,
                $"duplicate palette order {duplicate.Key} ({string.Join(", ", duplicate.Select(entry => entry.Source))})"));
        foreach (var entry in entries) new EntryCheck(entry.Source, errors).Check(entry.Entry);
        return errors;
    }

    private sealed class EntryCheck(string source, List<BundleError> errors)
    {
        public void Check(BundleEntry entry)
        {
            Metadata(entry.Metadata);
            foreach (var domain in entry.Domains)
                if (!SimulationDomains.TryGet(domain, out _))
                    Undefined("SupportedDomains");
            CheckPhysicalOwnership(entry);
            var childBodies = (entry.Mechanical?.Sliders.Count ?? 0) + (entry.Mechanical?.Hinges.Count ?? 0);
            var portsSeen = new HashSet<PortId>(4);
            for (var i = 0; i < entry.Ports.Count; i++)
            {
                Port($"Ports[{i}]", entry.Ports[i], entry.Metadata.Parameters, childBodies, entry.Mechanical);
                if (entry.Ports[i].Availability is { } selection)
                {
                    try { _ = ChoiceDomain.Parameter(entry, selection); }
                    catch (ArgumentException) { OutOfRange($"Ports[{i}].Availability"); }
                }
                if (!portsSeen.Add(entry.Ports[i].Id))
                    errors.Add(new(BundleErrorCode.DuplicatePort, $"{source}.Ports[{i}].Id: {entry.Ports[i].Id} is declared more than once"));
            }
            for (var i = 0; i < entry.Colliders.Count; i++) Collider($"Colliders[{i}]", entry.Colliders[i]);
            Geometry(entry);
            try { BundleMaterial.Validate(entry); }
            catch (ArgumentException) { OutOfRange("MaterialBindings"); }
            if (entry.Mechanical?.IntegrityObservers is { } observers)
                for (var i = 0; i < observers.Count; i++)
                {
                    Defined($"Mechanical.IntegrityObservers[{i}].Form", observers[i].Form);
                    Defined($"Mechanical.IntegrityObservers[{i}].Repeat", observers[i].Repeat);
                }
            try { GasCouplingDomain.Validate(entry); }
            catch (AdmissionRefusedException refused)
            {
                errors.Add(new(BundleErrorCode.AdmissionRefused, $"{source}.GasCoupling: {refused.Reason}") { Refusal = refused.Reason });
            }
            catch (ArgumentException) { OutOfRange("GasCoupling"); }
            if (entry.Mechanical?.ContactTouches is { } touches)
                for (var i = 0; i < touches.Count; i++) Defined($"Mechanical.ContactTouches[{i}].Form", touches[i].Form);
            try { ContactTouchDomain.Validate(entry); }
            catch (AdmissionRefusedException refused)
            {
                errors.Add(new(BundleErrorCode.AdmissionRefused, $"{source}.ContactTouches: {refused.Reason}") { Refusal = refused.Reason });
            }
            catch (ArgumentException) { OutOfRange("ContactTouches"); }
            try { AirflowDomain.Validate(entry); }
            catch (ArgumentException) { OutOfRange("Airflow"); }
            try { RotaryAirflowDomain.Validate(entry); }
            catch (ArgumentException) { OutOfRange("RotaryAirflow"); }
            try { CoordinateTravelDomain.Validate(entry); }
            catch (ArgumentException) { OutOfRange("CoordinateTravel"); }
            errors.AddRange(DrivenSurfaceValidation.Validate(entry));
            errors.AddRange(ClippedExtrusionValidation.Validate(entry));
            errors.AddRange(MechanicalTransmissionValidation.Validate(entry));
            errors.AddRange(PrismaticRetentionValidation.Validate(entry));
            errors.AddRange(EnergyStoreValidation.Validate(entry));
            errors.AddRange(ChamberActuatorValidation.Validate(entry));
            Presentation(entry.Presentation, entry.Metadata.Parameters, entry.Ports, entry.Mechanical, entry.Electrical, entry.Signal, entry.Events, childBodies);
            CheckEvents(entry.Events, entry.Mechanical);
            if (entry.Mechanical is { } mechanical) Mechanical(mechanical, entry.Metadata.Parameters);
            CheckRunControls(entry);
            foreach (var passage in entry.Signal?.Nodes?.OfType<SignalPassageDescriptor>() ?? [])
                CaptureValue("Signal.Passage.MinimumCrossingSpeed", passage.MinimumCrossingSpeed, entry.Metadata.Parameters,
                    ParameterUnit.MetrePerSecond, 0f, CuriousContraptions.Gpu.LinearVelocity.MaximumSpeed);
            errors.AddRange(SignalBundleValidation.Validate(entry));
            errors.AddRange(SupplyBundleValidation.Validate(entry));
            if (entry.Fluid is { } fluid) Fluid(fluid);
        }

        private void Presentation(ElementPresentation value, IReadOnlyList<ParameterDescriptor> parameters, IReadOnlyList<PortDescriptor> ports,
            MechanicalPayload? mechanical, ElectricalPayload? electrical, SignalPayload? signal, IReadOnlyList<EventDescriptor> events, int childBodies)
        {
            PresentationSizing(value, parameters);
            try { PresentationSelection.Validate(value, parameters, static path => path); }
            catch (ArgumentException error) { errors.Add(new(BundleErrorCode.UnresolvedReference, $"{source}.Presentation.Selection: {error.Message}")); }
            foreach (var binding in value.Bindings)
            {
                var route = PresentationDriverRules.Route(binding.Driver);
                var references = route?.RequiredReferences(binding.Event) ?? PresentationReference.None;
                PresentationBindingIdentity(binding, signal, references);
                PresentationBindingValues(binding, route?.Payload ?? PresentationStatePayload.None);
                PresentationBindingSocket(binding, electrical, ports, references);
                PresentationBindingCapabilities(binding, signal, mechanical, references, route);
                PresentationBindingEvents(binding, events, route?.IsEvent == true);
            }
            PresentationBodies(value, childBodies);
            foreach (var span in value.Spans)
            {
                Text("Presentation.Span.MovingNode", span.MovingNode); Text("Presentation.Span.Node", span.SpanNode);
                Finite("Presentation.Span.MovingAnchor", span.MovingAnchor); Finite("Presentation.Span.FixedAnchor", span.FixedAnchor);
                if (!Finite("Presentation.Span.RestLength", span.RestLength) || span.RestLength <= 0)
                    OutOfRange("Presentation.Span.RestLength");
            }
            foreach (var parameter in value.Parameters)
            {
                if (!parameters.Any(p => p.Key == parameter.Parameter)) OutOfRange("Presentation.Parameter.Key");
                Text("Presentation.Parameter.Node", parameter.Node); Text("Presentation.Parameter", parameter.Parameter);
                Defined("Presentation.Parameter.Property", parameter.Property);
                Finite("Presentation.Parameter.Multiplier", parameter.Multiplier);
                Finite("Presentation.Parameter.Offset", parameter.Offset);
            }
        }

        private void CheckPhysicalOwnership(BundleEntry entry)
        {
            var footprint = entry.Footprint;
            if (footprint.Bodies < 0) OutOfRange("Footprint.Bodies");
            if (footprint.MovingBodies < 0 || footprint.MovingBodies > footprint.Bodies) OutOfRange("Footprint.MovingBodies");
            if (footprint.PrismaticConstraints < 0) OutOfRange("Footprint.PrismaticConstraints");
            if (footprint.RevoluteConstraints < 0) OutOfRange("Footprint.RevoluteConstraints");
            // Any entry with a body (a declared footprint body, or a mechanical payload) needs a collider, whatever its domains.
            if ((footprint.Bodies > 0 || entry.Mechanical is not null) && entry.Colliders.Count == 0)
                errors.Add(new(BundleErrorCode.BodyWithoutCollider, $"{source}.Colliders: a body declares no collider"));
            if (footprint.Bodies == 0 && (entry.Mechanical is not null || entry.Colliders.Count != 0 ||
                entry.ColliderBindings.Count != 0 || entry.Presentation.Bodies.Count != 0 ||
                footprint.MovingBodies != 0 || footprint.PrismaticConstraints != 0 || footprint.RevoluteConstraints != 0))
                OutOfRange("Footprint.PhysicalOwnership");
        }

        private void CheckEvents(IReadOnlyList<EventDescriptor> events, MechanicalPayload? mechanical)
        {
            // Story 9A.22: each declared event kind is a defined record kind (None is no record), declared once.
            var kinds = new HashSet<EventDescriptor>();
            for (var i = 0; i < events.Count; i++)
            {
                if (events[i].Kind == SimulationEventKind.None) Undefined($"Events[{i}].Kind");
                else Defined($"Events[{i}].Kind", events[i].Kind);
                CheckEventReferences(events[i], mechanical, i);
                if (!kinds.Add(events[i])) OutOfRange($"Events[{i}].Kind");
            }
        }

        private readonly record struct EventReferenceRule(EventSourceIdentity Source, string Field,
            Func<EventDescriptor, bool> Present, Func<EventDescriptor, MechanicalPayload?, bool> Resolves);

        // This order is part of the bundle diagnostic contract, including entries with several invalid lanes.
        private static readonly EventReferenceRule[] EventReferences =
        [
            new(EventSourceIdentity.FiniteWorkActuator, "FiniteWork", static row => row.FiniteWork.HasValue,
                static (row, mechanical) => mechanical?.FiniteWorkActuators?.Any(value => value.Id == row.FiniteWork) == true),
            new(EventSourceIdentity.IntegrityObserver, "Integrity", static row => row.Integrity.HasValue,
                static (row, mechanical) => mechanical?.IntegrityObservers?.Any(value => value.Id == row.Integrity) == true),
            new(EventSourceIdentity.CoordinateTravelObserver, "CoordinateTravel", static row => row.CoordinateTravel.HasValue,
                static (row, mechanical) => mechanical?.CoordinateTravelObservers?.Any(value => value.Id == row.CoordinateTravel) == true),
            new(EventSourceIdentity.ContactTouch, "Touch", static row => row.Touch.HasValue,
                static (row, mechanical) => mechanical?.ContactTouches?.Any(value => value.Id == row.Touch) == true),
        ];

        private void CheckEventReferences(EventDescriptor row, MechanicalPayload? mechanical, int index)
        {
            var known = SimulationEvents.TryGet(row.Kind, out var route);
            foreach (var reference in EventReferences)
            {
                var present = reference.Present(row);
                if ((known && route.Source == reference.Source) != present || present && !reference.Resolves(row, mechanical))
                    OutOfRange($"Events[{index}].{reference.Field}");
            }
        }

        private void CheckRunControls(BundleEntry entry)
        {
            // A run-time control is declared only on a parameter bound to exactly one run-controllable lane: the lane its compiled
            // run-control row drives. It must not be bound to non-lane properties.
            for (var i = 0; i < entry.Metadata.Parameters.Count; i++)
            {
                if (entry.Metadata.Parameters[i].RunEdit != ParameterRunEdit.RunControl) continue;
                var lanes = RunControlBindings.Lanes(entry, entry.Metadata.Parameters[i].Key);
                if (lanes.Count != 1 || RunControlBindings.IsBoundToNonLane(entry, entry.Metadata.Parameters[i].Key))
                    OutOfRange($"Metadata.Parameters[{i}].RunEdit");
            }
        }

        private void PresentationSizing(ElementPresentation value, IReadOnlyList<ParameterDescriptor> parameters)
        {
            if (!Finite("Presentation.PickRadius", value.PickRadius) || value.PickRadius <= 0)
                OutOfRange("Presentation.PickRadius");
            Defined("Presentation.ResizeAxes", value.ResizeAxes);
            if ((value.ResizeAxes == PresentationAxes.None) != (value.Sizing is null)) OutOfRange("Presentation.Sizing");
            if (value.Sizing is { } sizing)
            {
                Finite("Presentation.Sizing.Dimensions", sizing.Dimensions);
                Finite("Presentation.Sizing.RadiusScale", sizing.RadiusScale);
                Finite("Presentation.Sizing.RadiusOffset", sizing.RadiusOffset);
                if (sizing.Dimensions.X <= 0 || sizing.Dimensions.Y <= 0 || sizing.Dimensions.Z <= 0 ||
                    (sizing.Dimensions * sizing.RadiusScale + sizing.RadiusOffset).Length() <= 0) OutOfRange("Presentation.Sizing");
                CheckSizingParameters(sizing, parameters, value.ResizeAxes);
            }
        }

        private void CheckSizingParameters(PresentationSizing sizing, IReadOnlyList<ParameterDescriptor> parameters, PresentationAxes declaredAxes)
        {
            var axes = PresentationAxes.None;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var resize in sizing.Parameters)
            {
                if (resize.Axis is not (PresentationAxes.X or PresentationAxes.Y or PresentationAxes.Z) ||
                    (axes & resize.Axis) != 0 || !keys.Add(resize.Parameter) ||
                    !parameters.Any(parameter => parameter.Key == resize.Parameter && parameter.Kind is ParameterKind.Real or ParameterKind.WholeNumber))
                    OutOfRange("Presentation.Sizing.Parameter");
                axes |= resize.Axis;
            }
            if (axes != declaredAxes) OutOfRange("Presentation.Sizing.Axes");
        }

        private void PresentationBindingIdentity(PresentationBinding binding, SignalPayload? signal, PresentationReference references)
        {
                Text("Presentation.Node", binding.Node);
                Defined("Presentation.Property", binding.Property);
                Defined("Presentation.Driver", binding.Driver);
                if (!PresentationDriverRules.SupportsMapping(binding.Driver, binding.Mapping)) OutOfRange("Presentation.Mapping");
                if (references.HasFlag(PresentationReference.Signal) != binding.SignalNode.HasValue ||
                    binding.SignalNode is { } selected && signal?.Nodes?.Any(node => node?.Id == selected) != true)
                    OutOfRange("Presentation.SignalNode");
                Defined("Presentation.Curve", binding.Curve);
                Defined("Presentation.Overlap", binding.Overlap);
        }

        private void PresentationBindingValues(PresentationBinding binding, PresentationStatePayload payload)
        {
                Finite("Presentation.From", binding.From); Finite("Presentation.To", binding.To);
                Finite("Presentation.Duration", binding.Duration); Finite("Presentation.Threshold", binding.Threshold);
                Finite("Presentation.Response", binding.Response);
                if (!PresentationDriverRules.AdmitsPayload(payload, binding.StateValues, binding.FourStateValues,
                    binding.PrismaticValues, binding.FiniteWorkValues) ||
                    (binding.Mapping == PresentationValueMapping.ClampToEndpoints && binding.From > binding.To))
                    OutOfRange("Presentation.StateValues");
                if (binding.Duration < 0 || binding.Duration > 30 || binding.Response < 0 ||
                    (binding.Curve == PresentationCurve.ExponentialFollow && binding.Response <= 0))
                    OutOfRange("Presentation.Timing");
                if (!PresentationDriverRules.ValidImpulsePeak(binding.Curve, binding.ImpulsePeak))
                    OutOfRange("Presentation.ImpulsePeak");
                if (!PresentationDriverRules.ValidImpulseChoices(binding.Curve, binding.ImpulseVisibility, binding.ImpulseTiming))
                    OutOfRange("Presentation.ImpulseChoices");
                PresentationStateDomains(binding);
        }

        private void PresentationStateDomains(PresentationBinding binding)
        {
            if (!PresentationDriverRules.AdmitsPropertyValue(binding.Property, binding.From) ||
                !PresentationDriverRules.AdmitsPropertyValue(binding.Property, binding.To) ||
                !PresentationDriverRules.AdmitsOutput(binding.Driver, binding.Property, binding.Mapping, binding.Curve))
                OutOfRange("Presentation.Value");
            if (!PresentationDriverRules.AdmitsStateValues(binding.Property, binding.From, binding.To, binding.StateValues))
                OutOfRange("Presentation.StateValues");
            if (!PresentationDriverRules.AdmitsStateValues(binding.Property, binding.From, binding.To, binding.FourStateValues))
                OutOfRange("Presentation.FourStateValues");
            if (!PresentationDriverRules.AdmitsStateValues(binding.Property, binding.From, binding.To, binding.FiniteWorkValues))
                OutOfRange("Presentation.FiniteWorkValues");
            if (!PresentationDriverRules.AdmitsStateValues(binding.Property, binding.From, binding.To, binding.PrismaticValues))
                OutOfRange("Presentation.PrismaticValues");
        }

        private void PresentationBindingSocket(PresentationBinding binding, ElectricalPayload? electrical, IReadOnlyList<PortDescriptor> ports,
            PresentationReference references)
        {
                if (references.HasFlag(PresentationReference.Socket) != binding.Socket.HasValue ||
                    (binding.Socket is { } socket &&
                        (electrical?.SupplyGraph is null ||
                         !ports.Any(port => port.Id == socket && port.Domain == SimulationDomain.Electrical))))
                    OutOfRange("Presentation.Socket");
                if (references.HasFlag(PresentationReference.Guide) != binding.GuidePort.HasValue ||
                    binding.GuidePort is { } guide && !ports.Any(port => port.Id == guide &&
                        port.Domain == SimulationDomain.Rope && port.AttachmentRole == RopeAttachmentRole.Guide))
                    OutOfRange("Presentation.GuidePort");
        }

        private void PresentationBindingCapabilities(PresentationBinding binding, SignalPayload? signal, MechanicalPayload? mechanical,
            PresentationReference references, PresentationDriverRoute? route)
        {
            PresentationBindingDescriptors(binding, signal, mechanical, references, route?.SignalKind);
            PresentationBindingActuator(binding, mechanical, route?.Actuator ?? PresentationActuator.None);
            PresentationBindingRetention(binding, mechanical, references);
            PresentationBindingFiniteWork(binding, mechanical, references);
            PresentationBindingGas(binding, mechanical, references);
            PresentationBindingAirflow(binding, mechanical, references);
            PresentationBindingTransmission(binding, mechanical, references);
        }

        private readonly record struct DescriptorRule(string Diagnostic, Func<SignalNodeDescriptor?, bool> Matches);

        private static readonly FrozenDictionary<SignalNodeKind, DescriptorRule> PresentationDescriptors =
            new Dictionary<SignalNodeKind, DescriptorRule>
            {
                [SignalNodeKind.Oscillator] = new("Presentation.Oscillator", static node => node is SignalOscillatorDescriptor),
                [SignalNodeKind.PulseCount] = new("Presentation.PulseCount", static node => node is SignalPulseCountDescriptor)
            }.ToFrozenDictionary();

        private void PresentationBindingDescriptors(PresentationBinding binding, SignalPayload? signal, MechanicalPayload? mechanical,
            PresentationReference references, SignalNodeKind? kind)
        {
            if (kind is { } required && PresentationDescriptors.TryGetValue(required, out var descriptor) &&
                signal?.Nodes?.Any(node => descriptor.Matches(node) && node!.Id == binding.SignalNode) != true)
                OutOfRange(descriptor.Diagnostic);
            if (references.HasFlag(PresentationReference.Surface) && mechanical?.CompliantSurface is null)
                OutOfRange("Presentation.CompliantSurface");
        }

        private void PresentationBindingTransmission(PresentationBinding binding, MechanicalPayload? mechanical, PresentationReference references)
        {
            if (references.HasFlag(PresentationReference.Transmission) != binding.Transmission.HasValue)
                OutOfRange("Presentation.Transmission");
            if (binding.Transmission is { } id && (id.Value == 0 || mechanical?.Transmissions?.Any(item => item.Id == id) != true))
                OutOfRange("Presentation.Transmission");
        }

        private void PresentationBindingAirflow(PresentationBinding binding, MechanicalPayload? mechanical, PresentationReference references)
        {
            if (references.HasFlag(PresentationReference.Airflow) != binding.Airflow.HasValue ||
                binding.Airflow is { } airflow && mechanical?.AirflowSources.Any(value => value.Id == airflow) != true)
                OutOfRange("Presentation.Airflow");
            if (binding.Curve == PresentationCurve.IntegratedRate &&
                (binding.Property != PresentationProperty.LocalRotationZ || binding.Mapping != PresentationValueMapping.Identity))
                OutOfRange("Presentation.IntegratedRate");
        }

        private void PresentationBindingGas(PresentationBinding binding, MechanicalPayload? mechanical, PresentationReference references)
        {
            if (references.HasFlag(PresentationReference.GasShape) != binding.GasShape.HasValue ||
                binding.GasShape is { } shape && mechanical?.GasShapes.Any(value => value.Body == shape.Body && value.Collider == shape.Collider) != true)
                OutOfRange("Presentation.GasShape");
            if (references.HasFlag(PresentationReference.Integrity) != binding.Integrity.HasValue ||
                binding.Integrity is { } observation && mechanical?.IntegrityObservers?.Any(value => value.Id == observation) != true)
                OutOfRange("Presentation.Integrity");
        }

        private void PresentationBindingFiniteWork(PresentationBinding binding, MechanicalPayload? mechanical, PresentationReference references)
        {
            if (references.HasFlag(PresentationReference.Work) != binding.FiniteWork.HasValue || binding.FiniteWork is { } actuator &&
                mechanical?.FiniteWorkActuators?.Any(value => value.Id == actuator) != true)
                OutOfRange("Presentation.FiniteWork");
            if (references.HasFlag(PresentationReference.Store) != binding.Store.HasValue ||
                binding.Store is { } store && mechanical?.EnergyStores.Any(value => value.Id == store) != true)
                OutOfRange("Presentation.Store");
        }

        private void PresentationBindingRetention(PresentationBinding binding, MechanicalPayload? mechanical, PresentationReference references)
        {
                var retentionDriver = references.HasFlag(PresentationReference.Retention);
                if (retentionDriver != binding.Retention.HasValue || binding.Retention is { } retained &&
                    (retained.Value == 0 || mechanical?.Retentions?.Any(item => item.Id == retained) != true))
                    OutOfRange("Presentation.Retention");
        }

        private void PresentationBindingActuator(PresentationBinding binding, MechanicalPayload? mechanical, PresentationActuator flavor)
        {
                if ((flavor != PresentationActuator.None) != binding.Actuator.HasValue) OutOfRange("Presentation.Actuator");
                if (binding.Actuator is { } actuator)
                {
                    var valid = actuator.Index >= 0 && mechanical is not null &&
                        PackageCoordinates.TryGet(actuator.Kind, out var coordinate) && flavor != coordinate.ExcludedActuator &&
                        actuator.Index < coordinate.Count(mechanical) &&
                        (flavor == coordinate.DriveOptionalActuator || coordinate.HasDrive(mechanical, actuator.Index));
                    if (!valid) OutOfRange("Presentation.Actuator");
                }
        }

        private void PresentationBindingEvents(PresentationBinding binding, IReadOnlyList<EventDescriptor> events, bool isEvent)
        {
                if (!PresentationDriverRules.Supports(binding.Driver, binding.Curve, binding.Duration, binding.Overlap) || (binding.Curve != PresentationCurve.ExponentialFollow && binding.Response != 0))
                    OutOfRange("Presentation.DriverCurve");
                // Story 9A.25b: exactly an event-driven binding names a record kind, and only a kind its package declares it produces.
                if (isEvent != (binding.Event != SimulationEventKind.None)) OutOfRange("Presentation.Event");
                Defined("Presentation.EventMagnitude", binding.EventMagnitude);
                if (!isEvent && binding.EventMagnitude != PresentationEventMagnitude.Any)
                    OutOfRange("Presentation.EventMagnitude");
                if (binding.Event != SimulationEventKind.None)
                {
                    Defined("Presentation.Event", binding.Event);
                    if (!PresentationDriverRules.AdmitsEvent(binding.Event) || !events.Any(declared => declared.Kind == binding.Event && declared.SignalNode == binding.SignalNode && declared.FiniteWork == binding.FiniteWork && declared.Integrity == binding.Integrity)) OutOfRange("Presentation.Event");
                }
        }

        private void PresentationBodies(ElementPresentation value, int childBodies)
        {
            var bodies = new HashSet<PackageBodyIndex>(4);
            var bodyNodes = new HashSet<string>(4, StringComparer.Ordinal);
            foreach (var body in value.Bodies)
            {
                Text("Presentation.Body.Node", body.Node);
                if (body.Body.Value < 1 || body.Body.Value > childBodies || !bodyNodes.Add(body.Node)) OutOfRange("Presentation.Body");
                Finite("Presentation.Body.RestOffset", body.RestOffset);
                if (!bodies.Add(body.Body)) OutOfRange("Presentation.Body");
            }
            if (bodies.Count != childBodies) OutOfRange("Presentation.Body.Missing");
        }

        /// <summary>A port of a rope-attaching domain declares a rope role in its direction and an attachment role; no other port
        /// declares either.</summary>
        private void RopePort(string path, PortDescriptor port)
        {
            var ropeRole = PortRoles.TryGet(port.Role, out var role) && SimulationDomains.CarriesRopeAttachment(role.Domain);
            if (SimulationDomains.CarriesRopeAttachment(port.Domain))
            {
                if (!ropeRole || port.Direction != role.Direction || port.AttachmentRole == RopeAttachmentRole.None)
                    OutOfRange(path + ".AttachmentRole");
            }
            else if (port.AttachmentRole != RopeAttachmentRole.None || ropeRole)
                OutOfRange(path + ".AttachmentRole");
        }

        private void MechanicalPort(string path, PortDescriptor port, MechanicalPayload? mechanical)
        {
            if (SimulationDomains.CarriesCoordinate(port.Domain))
            {
                if (!PortRoles.TryGet(port.Role, out var role) || role.Domain != port.Domain)
                    OutOfRange(path + ".Role");
                else if (port.Direction != role.Direction)
                    OutOfRange(path + ".Direction");
                if (port.Coordinate is not { } coordinate)
                {
                    OutOfRange(path + ".Coordinate");
                }
                else
                {
                    if (coordinate.Kind != CoordinateKind.Revolute)
                        OutOfRange(path + ".Coordinate.Kind");
                    if (coordinate.Index < 0 || coordinate.Index >= (mechanical?.Hinges.Count ?? 0))
                        OutOfRange(path + ".Coordinate.Index");
                }
                if (!float.IsFinite(port.CoordinatePerRadian) || port.CoordinatePerRadian == 0f)
                    OutOfRange(path + ".CoordinatePerRadian");
            }
            else
            {
                if (PortRoles.TryGet(port.Role, out var role) && SimulationDomains.CarriesCoordinate(role.Domain))
                    OutOfRange(path + ".Role");
                if (port.Coordinate.HasValue)
                    OutOfRange(path + ".Coordinate");
                if (port.CoordinatePerRadian != 0f)
                    OutOfRange(path + ".CoordinatePerRadian");
            }
        }

        private void Geometry(BundleEntry entry)
        {
            var before = errors.Count;
            var targets = new HashSet<(int, GeometryComponent)>(4);
            foreach (var binding in entry.ColliderBindings)
            {
                const string path = "ColliderBindings";
                Defined(path + ".Component", binding.Component);
                if (binding.Collider < 0 || binding.Collider >= entry.Colliders.Count) OutOfRange(path + ".Collider");
                if (!targets.Add((binding.Collider, binding.Component))) OutOfRange(path + ".DuplicateTarget");
                Finite(path + ".Multiplier", binding.Multiplier);
                Finite(path + ".Offset", binding.Offset);
                Real(path + ".Parameter", binding.Parameter, entry.Metadata.Parameters);
                var parameter = entry.Metadata.Parameters.FirstOrDefault(p => p.Key == binding.Parameter);
                foreach (var value in new[] { parameter.Minimum, parameter.Maximum })
                    if (!float.IsFinite(value * binding.Multiplier + binding.Offset)) OutOfRange(path + ".EvaluatedBoundary");
            }
            // A cylinder is (r, h, r): its radial lanes are bound together or not at all, so every evaluation keeps X = Z.
            for (var i = 0; i < entry.Colliders.Count; i++)
            {
                if (entry.Colliders[i].ShapeKind != ColliderShapeKind.Cylinder) continue;
                var x = entry.ColliderBindings.Where(binding => binding.Collider == i && binding.Component == GeometryComponent.HalfExtentX)
                    .Select(binding => (binding.Parameter, binding.Multiplier, binding.Offset)).ToArray();
                var z = entry.ColliderBindings.Where(binding => binding.Collider == i && binding.Component == GeometryComponent.HalfExtentZ)
                    .Select(binding => (binding.Parameter, binding.Multiplier, binding.Offset)).ToArray();
                if (!x.SequenceEqual(z)) OutOfRange($"ColliderBindings[{i}].CylinderRadius");
            }
            if (errors.Count == before) ParameterDrivenFloors(entry);
            var ends = new HashSet<TubeEnd>(4);
            foreach (var mouth in entry.TubeMouths)
            {
                Defined("TubeMouths.End", mouth.End);
                if (!ends.Add(mouth.End)) OutOfRange("TubeMouths.DuplicateEnd");
                Finite("TubeMouths.Position", mouth.Position);
                Finite("TubeMouths.Rotation", mouth.Rotation);
                if (MathF.Abs(mouth.Rotation.LengthSquared() - 1f) > 1e-5f) OutOfRange("TubeMouths.Rotation");
                if (Finite("TubeMouths.BoreRadius", mouth.BoreRadius) && mouth.BoreRadius <= 0f) OutOfRange("TubeMouths.BoreRadius");
            }
            var boundEnds = new HashSet<TubeEnd>(4);
            foreach (var binding in entry.TubeMouthBindings)
            {
                Defined("TubeMouthBindings.End", binding.End);
                if (!ends.Contains(binding.End) || !boundEnds.Add(binding.End)) OutOfRange("TubeMouthBindings.End");
                Finite("TubeMouthBindings.Multiplier", binding.Multiplier);
                Finite("TubeMouthBindings.Offset", binding.Offset);
                Real("TubeMouthBindings.Parameter", binding.Parameter, entry.Metadata.Parameters);
                var parameter = entry.Metadata.Parameters.FirstOrDefault(p => p.Key == binding.Parameter);
                foreach (var value in new[] { parameter.Minimum, parameter.Maximum })
                    Finite("TubeMouthBindings.EvaluatedBoundary", value * binding.Multiplier + binding.Offset);
            }
        }

        /// <summary>Every parameter-driven collider dimension against its floor at its parameters' extremes: the base colliders are
        /// evaluated (<see cref="BundleGeometry.Shapes"/>, the runtime's one evaluator and the declaration's one dimension rule) at every
        /// corner of the bound parameters' declared ranges, all of them together, since one dimension can couple two lanes bound to
        /// different parameters (a tube's wall is its outer radius less its bore). Corners suffice: each bound lane is affine in its
        /// parameter, every floor is a linear inequality in the lanes (a frustum's bore against its narrower end takes the larger of two),
        /// and the partial torus's inner arc is a product of two positive affine factors, monotone or concave along each parameter, so a
        /// breach anywhere in the ranges is a breach at a corner. A dimension below its floor at any corner is refused with admission's
        /// typed reason (Physics Core §3.1, Thinnest Admitted Solid), so a part is never admitted with a setting Run would refuse. A
        /// frustum's taper r_0 − r_1 is refused where it is zero, an equality a corner check alone can miss: the taper is affine over
        /// the ranges (a difference of two affine lanes), so its values over them span exactly the interval between its smallest and
        /// largest corner values, and it reaches zero inside the ranges exactly when its corner values do not all share one strict
        /// sign; such a frustum is refused with <see cref="AdmissionRefusal.FrustumWithoutTaper"/>.</summary>
        private void ParameterDrivenFloors(BundleEntry entry)
        {
            var bound = entry.ColliderBindings.Select(binding => binding.Parameter).Distinct(StringComparer.Ordinal).ToArray();
            if (bound.Length == 0) return;
            var ranges = bound.Select(key => entry.Metadata.Parameters.First(p => p.Key == key)).ToArray();
            var defaults = BundleGeometry.Parameters(entry);
            var driven = entry.ColliderBindings.Select(binding => binding.Collider).ToHashSet();
            var tapers = new Dictionary<int, (bool Rising, bool Falling)>();
            for (var corner = 0; corner < 1 << bound.Length; corner++)
            {
                var values = new Dictionary<string, float>(defaults, StringComparer.Ordinal);
                for (var p = 0; p < bound.Length; p++) values[bound[p]] = (corner >> p & 1) == 0 ? ranges[p].Minimum : ranges[p].Maximum;
                var at = string.Join(", ", bound.Select(key => $"{key} = {values[key]}"));
                ColliderDescriptor[] shapes;
                try { shapes = BundleGeometry.Shapes(entry, values); }
                catch (AdmissionRefusedException refused)
                {
                    errors.Add(new(BundleErrorCode.AdmissionRefused, $"{source}.ColliderBindings: {refused.Reason} at {at}") { Refusal = refused.Reason });
                    return;
                }
                catch (ArgumentException)
                {
                    OutOfRange($"ColliderBindings.EvaluatedGeometry at {at}");
                    return;
                }
                foreach (var c in driven)
                {
                    if (shapes[c].ShapeKind != ColliderShapeKind.Frustum) continue;
                    var taper = shapes[c].Radius - shapes[c].HalfExtents.Z;
                    tapers.TryGetValue(c, out var seen);
                    tapers[c] = (seen.Rising || taper > 0f, seen.Falling || taper < 0f);
                }
            }
            foreach (var (c, seen) in tapers)
                if (seen.Rising && seen.Falling)
                {
                    errors.Add(new(BundleErrorCode.AdmissionRefused,
                        $"{source}.ColliderBindings: {AdmissionRefusal.FrustumWithoutTaper} for collider {c}, whose taper changes sign across its parameters' ranges")
                        { Refusal = AdmissionRefusal.FrustumWithoutTaper });
                    return;
                }
        }

        private void Metadata(ElementMetadata metadata)
        {
            Text("Metadata.Id", metadata.Id);
            Text("Metadata.DisplayName", metadata.DisplayName);
            Text("Metadata.Description", metadata.Description);
            Defined("Metadata.Category", metadata.Category);
            Channel("Metadata.Color.R", metadata.Color.R);
            Channel("Metadata.Color.G", metadata.Color.G);
            Channel("Metadata.Color.B", metadata.Color.B);
            Channel("Metadata.Color.A", metadata.Color.A);
            if (metadata.PaletteOrder <= 0) OutOfRange("Metadata.PaletteOrder");
            Resource("Metadata.IconPath", metadata.IconPath);
            Resource("Metadata.ScenePath", metadata.ScenePath);
            for (var i = 0; i < metadata.Parameters.Count; i++) Parameter($"Metadata.Parameters[{i}]", metadata.Parameters[i]);
        }

        private void Channel(string path, float value)
        {
            if (Finite(path, value) && (value < 0f || value > 1f)) OutOfRange(path);
        }

        private void Text(string path, string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim() != value)
                errors.Add(new(BundleErrorCode.EmptyText, $"{source}.{path}: empty or padded text"));
        }

        private void Resource(string path, string value)
        {
            if (!value.StartsWith("res://elements/", StringComparison.Ordinal) || value.Contains("..", StringComparison.Ordinal) ||
                value.Contains('\\', StringComparison.Ordinal))
                errors.Add(new(BundleErrorCode.UnresolvedReference, $"{source}.{path}: '{value}' is not a package asset path"));
        }

        private void Parameter(string path, ParameterDescriptor parameter)
        {
            Defined(path + ".Unit", parameter.Unit);
            Defined(path + ".Kind", parameter.Kind);
            Defined(path + ".EditorPolicy", parameter.EditorPolicy);
            Defined(path + ".RunEdit", parameter.RunEdit);
            // A Choice is picked from its options; there is no typed value to clamp.
            if (parameter.Kind == ParameterKind.Choice && parameter.EditorPolicy != ParameterEditorPolicy.Reject) OutOfRange(path + ".EditorPolicy");
            var finite = Finite(path + ".Minimum", parameter.Minimum) & Finite(path + ".Maximum", parameter.Maximum) &
                Finite(path + ".Default", parameter.Default);
            if (!finite) return;
            if (parameter.Minimum > parameter.Maximum) OutOfRange(path + ".Maximum");
            else if (parameter.Default < parameter.Minimum || parameter.Default > parameter.Maximum) OutOfRange(path + ".Default");
            var whole = parameter.Kind is ParameterKind.WholeNumber or ParameterKind.Boolean or ParameterKind.Choice;
            if (whole && (!float.IsInteger(parameter.Minimum) || !float.IsInteger(parameter.Maximum) || !float.IsInteger(parameter.Default)))
                OutOfRange(path + ".Default");
            if (parameter.Kind == ParameterKind.Boolean && (parameter.Minimum != 0f || parameter.Maximum != 1f)) OutOfRange(path + ".Maximum");
            if (parameter.Kind == ParameterKind.Choice
                    ? parameter.Options.Count == 0 || parameter.Minimum != 0f || parameter.Maximum != parameter.Options.Count - 1
                    : parameter.Options.Count != 0)
                OutOfRange(path + ".Options");
        }

        private void Port(string path, PortDescriptor port, IReadOnlyList<ParameterDescriptor> parameters, int childBodies, MechanicalPayload? mechanical)
        {
            Text(path + ".Id", port.Id.Value);
            if (port.MechanicalRim is { } rim)
            {
                try { rim.Validate(); }
                catch (ArgumentException) { OutOfRange(path + ".MechanicalRim"); }
                if (!SimulationDomains.CarriesCoordinate(port.Domain) || rim.Support.Value > childBodies)
                    OutOfRange(path + ".MechanicalRim.Support");
            }
            Defined(path + ".Role", port.Role);
            Text(path + ".Presentation.Label", port.Presentation.Label);
            if (port.Presentation.GlyphPath is { } glyph)
            {
                Text(path + ".Presentation.GlyphPath", glyph);
                Resource(path + ".Presentation.GlyphPath", glyph);
                if (!glyph.EndsWith(".svg", StringComparison.Ordinal))
                    errors.Add(new(BundleErrorCode.UnresolvedReference, $"{source}.{path}.Presentation.GlyphPath: '{glyph}' is not an SVG"));
            }
            Defined(path + ".Domain", port.Domain);
            Defined(path + ".Direction", port.Direction);
            if (port.Signal is { } signal) Defined(path + ".Signal", signal);
            if (SimulationDomains.CarriesSignalKind(port.Domain) != port.Signal.HasValue)
                errors.Add(new(BundleErrorCode.PortSignalKind, $"{source}.{path}.Signal: a Signal port declares its signal kind and no other port does"));
            Finite(path + ".LocalPosition", port.LocalPosition);
            Finite(path + ".Normal", port.Normal);
            Defined(path + ".AttachmentRole", port.AttachmentRole);
            RopePort(path, port);
            MechanicalPort(path, port, mechanical);
            if (port.AttachmentRole == RopeAttachmentRole.Guide)
            {
                if (!float.IsFinite(port.GuideRadius) || port.GuideRadius <= 0f)
                    OutOfRange(path + ".GuideRadius");
                Finite(path + ".GuideOffset", port.GuideOffset);
            }
            else
            {
                if (port.GuideRadius != 0f) OutOfRange(path + ".GuideRadius");
                if (port.GuideOffset != Vector3.Zero) OutOfRange(path + ".GuideOffset");
            }
            if (port.Body.Value < 0 || port.Body.Value > childBodies)
                OutOfRange(path + ".Body");
            if (port.PositionBinding is { } binding)
            {
                Finite(path + ".PositionBinding.Multiplier", binding.Multiplier);
                Finite(path + ".PositionBinding.Offset", binding.Offset);
                var matches = parameters.Where(p => new ParameterId(p.Key) == binding.Parameter).ToArray();
                if (matches.Length != 1 || matches[0].Kind != ParameterKind.Real)
                    OutOfRange(path + ".PositionBinding.Parameter");
                else
                {
                    var parameter = matches[0];
                    Finite(path + ".PositionBinding.Minimum", binding.Evaluate(parameter.Minimum));
                    Finite(path + ".PositionBinding.Maximum", binding.Evaluate(parameter.Maximum));
                    if (binding.Evaluate(parameter.Default) != port.LocalPosition)
                        OutOfRange(path + ".PositionBinding.Default");
                }
            }
            // A port normal is a direction: unit length within f32 rounding.
            var length = port.Normal.LengthSquared();
            if (float.IsFinite(length) && MathF.Abs(length - 1f) > 1e-5f) OutOfRange(path + ".Normal");
        }

        private void Collider(string path, ColliderDescriptor collider)
        {
            Defined(path + ".ShapeKind", collider.ShapeKind);
            Defined(path + ".Participation", collider.Participation);
            try { CuriousContraptions.Gpu.ColliderDeclaration.ValidateStressConcentration(collider.StressConcentration); }
            catch (AdmissionRefusedException refused)
            {
                errors.Add(new(BundleErrorCode.AdmissionRefused, $"{source}.{path}.StressConcentration: {refused.Reason}") { Refusal = refused.Reason });
            }
            Finite(path + ".HalfExtents", collider.HalfExtents);
            Finite(path + ".Radius", collider.Radius);
            // A solid kind keeps its radius in its half-extents; only the hollow kinds use the radius lane.
            if (float.IsFinite(collider.Radius) && ClosedSet.IsDefined(collider.ShapeKind) && !ColliderDescriptor.Hollow(collider.ShapeKind) &&
                collider.Radius != 0f)
                OutOfRange(path + ".Radius");
            Finite(path + ".Offset", collider.Offset);
            Finite(path + ".Rotation", collider.Rotation);
            Finite(path + ".Material.Restitution", collider.Material.Restitution);
            Finite(path + ".Material.Friction", collider.Material.Friction);
            Finite(path + ".Material.RollingResistance", collider.Material.RollingResistance);
            Finite(path + ".Material.BounceThreshold", collider.Material.BounceThreshold);
        }

        private void Mechanical(MechanicalPayload mechanical, IReadOnlyList<ParameterDescriptor> parameters)
        {
            Defined("KinematicMode", mechanical.KinematicMode);
            try { GasStoreDomain.Validate(mechanical, parameters); }
            catch (ArgumentException) { OutOfRange("GasStores"); }
            TargetClasses(mechanical);
            MassFrame("MassFrame", mechanical.MassFrame, mechanical.KinematicMode, parameters, new(0), mechanical.GasStores);
            for (var i = 0; i < mechanical.AnchorPoints.Count; i++)
            {
                var anchor = mechanical.AnchorPoints[i];
                Finite($"AnchorPoints[{i}].LocalPosition", anchor.LocalPosition);
                Finite($"AnchorPoints[{i}].LocalRotation", anchor.LocalRotation);
                Finite($"AnchorPoints[{i}].Axis", anchor.Axis);
            }
            for (var i = 0; i < mechanical.Sliders.Count; i++) Slider($"Sliders[{i}]", mechanical.Sliders[i], parameters, new(1 + i), mechanical.GasStores);
            try { _ = HingeSupportOrder.Resolve(mechanical.Sliders.Count, mechanical.Hinges); }
            catch (ArgumentException) { OutOfRange("Hinges.Support"); }
            for (var i = 0; i < mechanical.Hinges.Count; i++) Hinge($"Hinges[{i}]", mechanical.Hinges[i], parameters, new(1 + mechanical.Sliders.Count + i), mechanical.GasStores);
            MovingBodyColliders(mechanical);
            MechanicalResidenceSensor(mechanical, parameters);
            MechanicalPlanarGuide(mechanical, parameters);
            MechanicalContactWork(mechanical, parameters);
            MechanicalSurface(mechanical, parameters);
        }

        /// <summary>The baked moving-body colliders: exactly one list per moving body (sliders, then hinges), each with a collider, and
        /// every collider valid.</summary>
        private void MovingBodyColliders(MechanicalPayload mechanical)
        {
            var lists = mechanical.MovingBodyColliders;
            var moving = mechanical.Sliders.Count + mechanical.Hinges.Count;
            if (lists.Count != moving)
                errors.Add(new(BundleErrorCode.SceneColliderOwnership,
                    $"{source}.Mechanical.MovingBodyColliders: {lists.Count} collider lists for {moving} moving bodies"));
            for (var b = 0; b < lists.Count; b++)
            {
                for (var i = 0; i < lists[b].Count; i++) Collider($"Mechanical.MovingBodyColliders[{b}][{i}]", lists[b][i]);
                if (lists[b].Count == 0)
                    errors.Add(new(BundleErrorCode.BodyWithoutCollider, $"{source}.Mechanical.MovingBodyColliders[{b}]: a body declares no collider"));
            }
        }

        /// <summary>The part's own target classes (D13): admitted, distinct names, carried only by a dynamic body.</summary>
        private void TargetClasses(MechanicalPayload mechanical)
        {
            if (mechanical.TargetClasses is null) { OutOfRange("TargetClasses"); return; }
            var names = new HashSet<string>(mechanical.TargetClasses.Count, StringComparer.Ordinal);
            for (var i = 0; i < mechanical.TargetClasses.Count; i++)
                if (!mechanical.TargetClasses[i].IsValid || !names.Add(mechanical.TargetClasses[i].Value)) OutOfRange($"TargetClasses[{i}]");
            if (mechanical.TargetClasses.Count != 0 && mechanical.KinematicMode != KinematicMode.Dynamic) OutOfRange("TargetClasses.Owner");
        }

        /// <summary>A capability list's local ids (D11): each nonzero and distinct, and each frame a declared package body.</summary>
        private void LocalInstances<TId>(string list, MechanicalPayload mechanical, IReadOnlyList<(TId Id, PackageBodyIndex Frame)> instances)
            where TId : struct
        {
            var ids = new HashSet<TId>(instances.Count);
            var bodies = 1 + mechanical.Sliders.Count + mechanical.Hinges.Count;
            for (var i = 0; i < instances.Count; i++)
            {
                if (EqualityComparer<TId>.Default.Equals(instances[i].Id, default) || !ids.Add(instances[i].Id)) OutOfRange($"{list}[{i}].Id");
                if (instances[i].Frame.Value < 0 || instances[i].Frame.Value >= bodies) OutOfRange($"{list}[{i}].Frame");
            }
        }

        private void MechanicalResidenceSensor(MechanicalPayload mechanical, IReadOnlyList<ParameterDescriptor> parameters)
        {
            if (mechanical.ResidenceSensors is null) { OutOfRange("ResidenceSensors"); return; }
            LocalInstances("ResidenceSensors", mechanical, [.. mechanical.ResidenceSensors.Select(sensor => (sensor.Id, sensor.Frame))]);
            for (var i = 0; i < mechanical.ResidenceSensors.Count; i++)
                ResidenceSensor($"ResidenceSensors[{i}]", mechanical.ResidenceSensors[i], parameters);
        }

        private void ResidenceSensor(string path, ResidenceSensorDescriptor residence, IReadOnlyList<ParameterDescriptor> parameters)
        {
            Volume(path, residence.Minimum, residence.Maximum);
            // Sensors §3, capture admission: the margin and speed limit floors are the one CaptureAdmission pair.
            CaptureValue($"{path}.UpperMargin", residence.UpperMargin, parameters, ParameterUnit.Metre, CaptureAdmission.MarginFloor, 1f);
            CaptureValue($"{path}.SpeedLimit", residence.SpeedLimit, parameters, ParameterUnit.MetrePerSecond, CaptureAdmission.SpeedLimitFloor, 64f);
            Defined($"{path}.Occupancy", residence.Occupancy);
            CaptureValue($"{path}.Dwell", residence.Dwell, parameters, ParameterUnit.Second, 1f / 1024f, 30f);
            var participation = parameters.SingleOrDefault(parameter => parameter.Key == residence.ParticipationParameter);
            if (string.IsNullOrWhiteSpace(residence.ParticipationParameter) || participation.Options is null ||
                participation.Key != residence.ParticipationParameter || participation.Kind != ParameterKind.Choice || participation.Minimum != 0f ||
                participation.Maximum != 1f || participation.Options.Count != 2 ||
                participation.Options[0] != "Disabled" || participation.Options[1] != "Enabled")
                OutOfRange($"{path}.ParticipationParameter");
            ValidateTargetSelector($"{path}.Target", residence.Target);
            Pose(path, residence.Position, residence.Rotation);
        }

        private void MechanicalPlanarGuide(MechanicalPayload mechanical, IReadOnlyList<ParameterDescriptor> parameters)
        {
            if (mechanical.PlanarGuides is null) { OutOfRange("PlanarGuides"); return; }
            LocalInstances("PlanarGuides", mechanical, [.. mechanical.PlanarGuides.Select(guide => (guide.Id, guide.Frame))]);
            for (var i = 0; i < mechanical.PlanarGuides.Count; i++)
            {
                var (path, guide) = ($"PlanarGuides[{i}]", mechanical.PlanarGuides[i]);
                Volume(path, guide.Minimum, guide.Maximum);
                if (Finite($"{path}.SupportHeight", guide.SupportHeight) && MathF.Abs(guide.SupportHeight) > 16f)
                    OutOfRange($"{path}.SupportHeight");
                CaptureValue($"{path}.SupportMargin", guide.SupportMargin, parameters, ParameterUnit.Metre, 0f, 1f);
                CaptureValue($"{path}.MaximumAcceleration", guide.MaximumAcceleration, parameters, ParameterUnit.MetrePerSecondSquared, 0f, 12f);
                ValidateTargetSelector($"{path}.Target", guide.Target);
                Pose(path, guide.Position, guide.Rotation);
            }
        }

        private void Pose(string path, Vector3 position, Quaternion rotation)
        {
            Finite($"{path}.Position", position);
            Finite($"{path}.Rotation", rotation);
            if (float.IsFinite(rotation.LengthSquared()) && MathF.Abs(rotation.LengthSquared() - 1f) > 1e-4f)
                OutOfRange($"{path}.Rotation");
        }

        private void MechanicalContactWork(MechanicalPayload mechanical, IReadOnlyList<ParameterDescriptor> parameters)
        {
            if (mechanical.ContactWorks is null) { OutOfRange("ContactWorks"); return; }
            var ids = new HashSet<CuriousContraptions.Abstractions.Electrical.LocalContactWorkId>();
            foreach (var work in mechanical.ContactWorks)
            {
                if (work.Id == default || !ids.Add(work.Id)) OutOfRange("ContactWorks.Identity");
                if (work.Store is { } store && !(mechanical.EnergyStores ?? []).Any(declared => declared.Id == store))
                    OutOfRange("ContactWorks.Store");
                if (!MechanicalValueDomain.TryRange(work.TargetSpeed, parameters, ParameterUnit.MetrePerSecond,
                    out var minimum, out var maximum) || minimum < 0f || maximum > CuriousContraptions.Gpu.LinearVelocity.MaximumSpeed)
                    OutOfRange("ContactWorks.TargetSpeed");
                else if (work.Store is null && maximum > 0f)
                    errors.Add(new(BundleErrorCode.AdmissionRefused,
                        $"{source}.ContactWorks: {AdmissionRefusal.StorelessWorkWithTargetSpeed} for work {work.Id}")
                        { Refusal = AdmissionRefusal.StorelessWorkWithTargetSpeed });
                if (Finite("ContactWorks.Threshold", work.Threshold) && (work.Threshold < 0f || work.Threshold > CuriousContraptions.Gpu.LinearVelocity.MaximumSpeed))
                    OutOfRange("ContactWorks.Threshold");
                if (!CuriousContraptions.Gpu.ContactWorkDeclaration.AdmitsCooldown(work.CooldownPhysicalSteps)) OutOfRange("ContactWorks.CooldownPhysicalSteps");
                // A work's owner is any body of the element, static or dynamic (ENGINE-CONTACT-OBSERVATIONS D2).
                if (work.Owner.Value < 0 || work.Owner.Value > mechanical.Sliders.Count + mechanical.Hinges.Count)
                    OutOfRange("ContactWorks.Owner");
                ValidateTargetSelector("ContactWorks.Target", work.Target);
            }
        }

        private void MechanicalSurface(MechanicalPayload mechanical, IReadOnlyList<ParameterDescriptor> parameters)
        {
            if (mechanical.CompliantSurface is { } surface)
            {
                // The runtime surface's domain (CompliantSurfaceDeclaration): half extents and stroke 1/1024–16 m, rest height within
                // ±16 m, arrival depth finite, positive and under half the stroke, tension 120–1200 N/m and damping ratio 0.08–0.8, on
                // one static owner body.
                if (mechanical.KinematicMode != KinematicMode.Static)
                    OutOfRange("CompliantSurface.Owner");
                Finite("CompliantSurface.HalfExtents", surface.HalfExtents);
                if (float.IsFinite(surface.HalfExtents.X) && float.IsFinite(surface.HalfExtents.Y) &&
                    (!InSurfaceRange(surface.HalfExtents.X) || !InSurfaceRange(surface.HalfExtents.Y)))
                    OutOfRange("CompliantSurface.HalfExtents");
                if (Finite("CompliantSurface.RestHeight", surface.RestHeight) && MathF.Abs(surface.RestHeight) > 16f)
                    OutOfRange("CompliantSurface.RestHeight");
                if (Finite("CompliantSurface.MaxStroke", surface.MaxStroke) && !InSurfaceRange(surface.MaxStroke))
                    OutOfRange("CompliantSurface.MaxStroke");
                if (Finite("CompliantSurface.ArrivalDepth", surface.ArrivalDepth) &&
                    (surface.ArrivalDepth <= 0f || !float.IsFinite(surface.MaxStroke) || surface.ArrivalDepth >= surface.MaxStroke / 2f))
                    OutOfRange("CompliantSurface.ArrivalDepth");
                CaptureValue("CompliantSurface.Tension", surface.Tension, parameters, ParameterUnit.NewtonPerMetre, 120f, 1200f);
                CaptureValue("CompliantSurface.DampingRatio", surface.DampingRatio, parameters, ParameterUnit.None, 0.08f, 0.8f);
            }
        }

        private static bool InSurfaceRange(float metres) => metres >= 1f / 1024f && metres <= 16f;

        private void MassFrame(string path, MassFrameDeclaration frame, KinematicMode mode, IReadOnlyList<ParameterDescriptor> parameters,
            PackageBodyIndex body, IReadOnlyList<CuriousContraptions.Gpu.GasStoreDescriptor> stores)
        {
            try { MassFrameDomain.Validate(frame, mode, parameters, body, stores); }
            catch (ArgumentException) { OutOfRange(path); }
        }

        private void Volume(string path,Vector3 minimum,Vector3 maximum)
        {
            Finite(path+".Minimum",minimum);Finite(path+".Maximum",maximum);
            if (minimum.X>=maximum.X || minimum.Y>=maximum.Y || minimum.Z>=maximum.Z ||
                Vector3.Abs(minimum).X>16f || Vector3.Abs(minimum).Y>16f || Vector3.Abs(minimum).Z>16f ||
                Vector3.Abs(maximum).X>16f || Vector3.Abs(maximum).Y>16f || Vector3.Abs(maximum).Z>16f)
                OutOfRange(path);
        }

        private void CaptureValue(string path,MechanicalValue value,IReadOnlyList<ParameterDescriptor> parameters,
            ParameterUnit unit,float minimum,float maximum)
        {
            // One refusal per field: a malformed source or unresolved key is already reported, so its range is not checked again.
            var before = errors.Count;
            Value(path,value,parameters);
            if(errors.Count!=before) return;
            if(MechanicalValueSources.ReadsConstant(value.Source))
            {
                if(value.Constant<minimum || value.Constant>maximum) OutOfRange(path);
            }
            else if(parameters.SingleOrDefault(parameter=>parameter.Key==value.Parameter) is { } parameter &&
                (parameter.Unit!=unit || parameter.Minimum<minimum || parameter.Maximum>maximum))
                OutOfRange(path);
        }

        /// <summary>A hinge's own spring stiffness and damping are constants: no rotational stiffness or damping parameter unit
        /// exists, so a parameter source has no unit to check and is refused (Pass 3 F7 decision).</summary>
        private void HingeConstant(string path, MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters)
        {
            if (MechanicalValueSources.ReadsParameter(value.Source)) { OutOfRange(path); return; }
            Value(path, value, parameters);
        }

        private void Slider(string path, PrismaticSliderDescriptor slider, IReadOnlyList<ParameterDescriptor> parameters,
            PackageBodyIndex bodyIndex, IReadOnlyList<CuriousContraptions.Gpu.GasStoreDescriptor> stores)
        {
            Finite(path + ".BaseFrame.Position", slider.BaseFrame.Position);
            Finite(path + ".BaseFrame.Rotation", slider.BaseFrame.Rotation);
            if (float.IsFinite(slider.BaseFrame.Rotation.LengthSquared()) && MathF.Abs(slider.BaseFrame.Rotation.LengthSquared() - 1f) > 1e-4f) OutOfRange(path + ".BaseFrame.Rotation");
            Finite(path + ".MovingFrame.Position", slider.MovingFrame.Position);
            Finite(path + ".MovingFrame.Rotation", slider.MovingFrame.Rotation);
            if (float.IsFinite(slider.MovingFrame.Rotation.LengthSquared()) && MathF.Abs(slider.MovingFrame.Rotation.LengthSquared() - 1f) > 1e-4f) OutOfRange(path + ".MovingFrame.Rotation");
            if (!MechanicalValueDomain.SliderTravel(slider, parameters)) OutOfRange(path + ".Travel");
            // The ordinary slider owns its finite non-negative spring domain, constants and whole parameter ranges, in its units.
            CaptureValue(path + ".Stiffness", slider.Stiffness, parameters, ParameterUnit.NewtonPerMetre, 0f, float.MaxValue);
            CaptureValue(path + ".Damping", slider.Damping, parameters, ParameterUnit.NewtonSecondPerMetre, 0f, float.MaxValue);
            Value(path + ".Compression", slider.Compression, parameters);
            var body = slider.MovingBody;
            MassFrame(path + ".MovingBody.MassFrame", body.MassFrame, KinematicMode.Dynamic, parameters, bodyIndex, stores);
            if (slider.Drive is { } drive)
            {
                // The target lies within the travel; every bound is a finite positive f32 (a zero bound is a drive that cannot move).
                // Correlated target/limit domains are checked together by SliderTravel.
                // 64 m/s: the game-grade envelope's linear speed bound.
                DriveValue(path + ".Drive.MaxSpeed", drive.MaxSpeed, parameters, 0f, 64f, positive: true, ParameterUnit.MetrePerSecond);
                DriveValue(path + ".Drive.StoppingAcceleration", drive.StoppingAcceleration, parameters, 0f, float.MaxValue, positive: true,
                    ParameterUnit.MetrePerSecondSquared);
                DriveValue(path + ".Drive.MaxEffort", drive.MaxEffort, parameters, 0f, float.MaxValue, positive: true, ParameterUnit.Newton);
                DriveValue(path + ".Drive.MaxPower", drive.MaxPower, parameters, 0f, float.MaxValue, positive: true, ParameterUnit.Watt);
            }
        }

        private void Hinge(string path, RevoluteHingeDescriptor hinge, IReadOnlyList<ParameterDescriptor> parameters,
            PackageBodyIndex bodyIndex, IReadOnlyList<CuriousContraptions.Gpu.GasStoreDescriptor> stores)
        {
            Finite(path + ".BaseFrame.Position", hinge.BaseFrame.Position);
            Finite(path + ".BaseFrame.Rotation", hinge.BaseFrame.Rotation);
            if (float.IsFinite(hinge.BaseFrame.Rotation.LengthSquared()) && MathF.Abs(hinge.BaseFrame.Rotation.LengthSquared() - 1f) > 1e-4f) OutOfRange(path + ".BaseFrame.Rotation");
            Finite(path + ".MovingFrame.Position", hinge.MovingFrame.Position);
            Finite(path + ".MovingFrame.Rotation", hinge.MovingFrame.Rotation);
            if (float.IsFinite(hinge.MovingFrame.Rotation.LengthSquared()) && MathF.Abs(hinge.MovingFrame.Rotation.LengthSquared() - 1f) > 1e-4f) OutOfRange(path + ".MovingFrame.Rotation");
            if (Finite(path + ".LowerLimit", hinge.LowerLimit) & Finite(path + ".UpperLimit", hinge.UpperLimit))
            {
                if (hinge.LowerLimit < -MathF.PI || hinge.LowerLimit > MathF.PI) OutOfRange(path + ".LowerLimit");
                if (hinge.UpperLimit < -MathF.PI || hinge.UpperLimit > MathF.PI || hinge.UpperLimit <= hinge.LowerLimit) OutOfRange(path + ".UpperLimit");
            }
            HingeConstant(path + ".Stiffness", hinge.Stiffness, parameters);
            HingeConstant(path + ".Damping", hinge.Damping, parameters);
            CaptureValue(path + ".FrictionTorque", hinge.FrictionTorque, parameters, ParameterUnit.NewtonMetre, 0f, float.MaxValue);
            Value(path + ".InitialAngle", hinge.InitialAngle, parameters, allowNegative: true);
            if (MechanicalValueSources.ReadsConstant(hinge.InitialAngle.Source) && float.IsFinite(hinge.InitialAngle.Constant))
            {
                var radians = hinge.InitialAngle.Constant * (MathF.PI / 180f);
                if (radians < hinge.LowerLimit || radians > hinge.UpperLimit)
                    OutOfRange(path + ".InitialAngle");
            }
            var body = hinge.MovingBody;
            MassFrame(path + ".MovingBody.MassFrame", body.MassFrame, KinematicMode.Dynamic, parameters, bodyIndex, stores);
            Defined(path + ".Travel", hinge.Travel);
            // Continuous travel turns without end: its limits are exactly the full turn [−π, π] and it carries no axial spring, whose
            // pull toward a wrapped angle would reverse at ±π.
            if (hinge.Travel == RevoluteTravel.Continuous)
            {
                if (hinge.LowerLimit != -MathF.PI || hinge.UpperLimit != MathF.PI) OutOfRange(path + ".Travel");
                if (!MechanicalValueSources.ReadsConstant(hinge.Stiffness.Source) || hinge.Stiffness.Constant != 0f) OutOfRange(path + ".Stiffness");
            }
            if (hinge.Drive is { } drive) HingeDrive(path + ".Drive", drive, parameters);
        }

        /// <summary>A hinge's supplied drive: a signed target within the game-grade angular speed envelope (128 rad/s), a positive finite
        /// torque bound, and a rated speed above 0 within the envelope, at least the largest |target| the target admits (Multi-Domain §1,
        /// drive request): a drive whose rating cannot pay for the speed it is told to reach is refused.</summary>
        private void HingeDrive(string path, RevoluteDriveDescriptor drive, IReadOnlyList<ParameterDescriptor> parameters)
        {
            var before = errors.Count;
            DriveValue(path + ".TargetSpeed", drive.TargetSpeed, parameters, -128f, 128f, positive: false, ParameterUnit.RadianPerSecond);
            DriveValue(path + ".MaxTorque", drive.MaxTorque, parameters, 0f, float.MaxValue, positive: true, ParameterUnit.NewtonMetre);
            DriveValue(path + ".MaxSpeed", drive.MaxSpeed, parameters, 0f, 128f, positive: true, ParameterUnit.RadianPerSecond);
            if (errors.Count == before &&
                MechanicalValueDomain.TryRange(drive.TargetSpeed, parameters, ParameterUnit.RadianPerSecond, out var lowest, out var highest) &&
                MechanicalValueDomain.TryRange(drive.MaxSpeed, parameters, ParameterUnit.RadianPerSecond, out var rated, out _) &&
                MathF.Max(MathF.Abs(lowest), MathF.Abs(highest)) > rated)
                OutOfRange(path + ".MaxSpeed");
        }

        /// <summary>One drive value inside [minimum, maximum] (excluding a zero bound when <paramref name="positive"/>): a constant
        /// directly, a parameter by its whole declared range and in the drive value's own <paramref name="unit"/>.</summary>
        private void DriveValue(string path, MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters, float minimum, float maximum, bool positive,
            ParameterUnit unit)
        {
            var before = errors.Count;
            Defined(path + ".Source", value.Source);
            Finite(path + ".Constant", value.Constant);
            if (MechanicalValueSources.ReadsParameter(value.Source))
                Real(path + ".Parameter", value.Parameter ?? "", parameters);
            if (errors.Count != before) return;
            if (!MechanicalValueDomain.TryRange(value, parameters, unit, out var lower, out var upper) ||
                lower < minimum || upper > maximum || (positive && lower <= 0f)) OutOfRange(path);
        }

        private void Value(string path, MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters, bool allowNegative = false)
        {
            // A source outside the plain scalars (a product or a negated parameter) is refused; an undefined source is Defined's.
            if ((MechanicalValueSources.TryGet(value.Source, out var source) && !source.Plain) || value.Product is not null) { OutOfRange(path); return; }
            Defined(path + ".Source", value.Source);
            Finite(path + ".Constant", value.Constant);
            if (MechanicalValueSources.ReadsParameter(value.Source))
            {
                if (value.Constant != 0f) OutOfRange(path + ".Constant");
                Real(path + ".Parameter", value.Parameter ?? "", parameters);
            }
            else if (value.Parameter is not null || (!allowNegative && value.Constant < 0f)) OutOfRange(path);
        }

        /// <summary>A key must name one of the element's declared Real parameters.</summary>
        private void Real(string path, string key, IReadOnlyList<ParameterDescriptor> parameters)
        {
            if (!parameters.Any(parameter => parameter.Key == key && parameter.Kind == ParameterKind.Real))
                errors.Add(new(BundleErrorCode.UnresolvedReference, $"{source}.{path}: '{key}' names no declared Real parameter"));
        }

        private void Fluid(FluidPayload fluid)
        {
            Finite("FluidProperties.BuoyancyCoefficient", fluid.Properties.BuoyancyCoefficient);
            Finite("FluidProperties.Volume", fluid.Properties.Volume);
            Finite("FluidProperties.FlowResistance", fluid.Properties.FlowResistance);
            for (var i = 0; i < fluid.Ports.Count; i++)
            {
                var port = fluid.Ports[i];
                Defined($"FluidPorts[{i}].Role", port.Role);
                Finite($"FluidPorts[{i}].MaxFlowRate", port.MaxFlowRate);
                Finite($"FluidPorts[{i}].OperatingPressure", port.OperatingPressure);
            }
        }

        private void ValidateTargetSelector(string path, TargetSelector selector)
        {
            Defined($"{path}.Kind", selector.Kind);
            if (ClosedSet.IsDefined(selector.Kind) && !TargetSelectors.IsWellFormed(selector)) OutOfRange(path);
        }

        private void Defined<TEnum>(string path, TEnum value) where TEnum : struct, Enum
        {
            if (!ClosedSet.IsDefined(value)) Undefined(path);
        }

        private void Undefined(string path) =>
            errors.Add(new(BundleErrorCode.UndefinedEnum, $"{source}.{path}: undefined enum value"));

        private void OutOfRange(string path) =>
            errors.Add(new(BundleErrorCode.OutOfRange, $"{source}.{path}: outside its declared range"));

        private bool Finite(string path, float value)
        {
            if (float.IsFinite(value)) return true;
            errors.Add(new(BundleErrorCode.NonFinite, $"{source}.{path}: not finite"));
            return false;
        }

        private void Finite(string path, Vector2 value)
        {
            Finite(path + ".x", value.X);
            Finite(path + ".y", value.Y);
        }

        private void Finite(string path, Vector3 value)
        {
            Finite(path + ".x", value.X);
            Finite(path + ".y", value.Y);
            Finite(path + ".z", value.Z);
        }

        private void Finite(string path, Quaternion value)
        {
            Finite(path + ".x", value.X);
            Finite(path + ".y", value.Y);
            Finite(path + ".z", value.Z);
            Finite(path + ".w", value.W);
        }
    }
}
