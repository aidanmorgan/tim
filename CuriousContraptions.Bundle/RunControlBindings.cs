using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>The one resolver of run-controllable lanes (engine-run-control-table). The validator, the declaration lookup and the
/// compiler all ask it which lanes a declared parameter binds; a RunControl parameter must bind exactly one.</summary>
public static class RunControlBindings
{
    /// <summary>Every run-controllable lane the declaration binds to the parameter <paramref name="key"/>: a Source store's enable
    /// state is the SourceEnable lane, and each hinge drive whose target speed is the parameter is one RevoluteDriveTarget lane.</summary>
    public static IReadOnlyList<RunControlLane> Lanes(BundleEntry entry, string key)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var lanes = new List<RunControlLane>(1);
        foreach (var (lane, bindings) in LaneBinders)
            for (var count = bindings(entry, key); count > 0; count--) lanes.Add(lane);
        return lanes;
    }

    /// <summary>The lane binder rows, in the order <see cref="Lanes"/> reports them: how many times each lane binds a parameter. A lane
    /// has exactly one row; a second is refused when the rows are built.</summary>
    private static readonly (RunControlLane Lane, Func<BundleEntry, string, int> Bindings)[] LaneBinders = OneRowPerLane(
    [
        (RunControlLane.SourceEnable, static (entry, key) =>
            (entry.Electrical?.SupplyGraph.Nodes ?? []).OfType<CuriousContraptions.Abstractions.Electrical.SupplySourceDescriptor>()
                .Count(source => source.Payment.Enable.Value == key)),
        (RunControlLane.RevoluteDriveTarget, static (entry, key) => entry.Mechanical is { } mechanical
            ? mechanical.Hinges.Count(hinge => hinge.Drive is { } drive && MechanicalValueSources.ReadsPlainParameter(drive.TargetSpeed, key))
            : 0),
    ]);

    private static (RunControlLane Lane, Func<BundleEntry, string, int> Bindings)[] OneRowPerLane(
        (RunControlLane Lane, Func<BundleEntry, string, int> Bindings)[] rows) =>
        rows.DistinctBy(row => row.Lane).Count() == rows.Length ? rows
            : throw new InvalidOperationException("A run-control lane has more than one binder row.");

    private static bool Matches(MechanicalValue value, string key) =>
        (MechanicalValueSources.ReadsParameter(value.Source) && value.Parameter == key) ||
        (value.Product is { } product &&
            ((MechanicalValueSources.ReadsPlainParameter(product.Left.Source) && product.Left.Parameter == key) ||
             (MechanicalValueSources.ReadsPlainParameter(product.Right.Source) && product.Right.Parameter == key)));

    private static bool Matches(MassScalar scalar, string key) =>
        scalar.Parameter?.Value == key;

    private static bool Matches(MassVector vector, string key) =>
        Matches(vector.X, key) || Matches(vector.Y, key) || Matches(vector.Z, key);

    private static bool Matches(MassFrameDeclaration frame, string key) =>
        Matches(frame.Source.InitialMass, key) || Matches(frame.CentreOfMass, key) || Matches(frame.Source.DeclaredMoments.Polynomial, key) ||
        frame.Source.DeclaredMoments.Mass.Parameter?.Value == key || frame.Source.DeclaredMoments.Length.Parameter?.Value == key ||
        Matches(frame.LinearDrag, key) || frame.Gravity.Parameter?.Value == key;

    /// <summary>Whether the parameter <paramref name="key"/> is bound to any property that is not a run-control lane.
    /// RunControl parameters must bind strictly to their run-control lane.</summary>
    public static bool IsBoundToNonLane(BundleEntry entry, string key)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        return IsBoundToDeclarations(entry, key) ||
               IsBoundToElectrical(entry.Electrical, key) ||
               IsBoundToMechanical(entry.Mechanical, key) ||
               IsBoundToSignal(entry.Signal, new ParameterId(key));
    }

    private static bool IsBoundToDeclarations(BundleEntry entry, string key) =>
        entry.MaterialBindings.Any(b => b.Parameter.Value == key) ||
        entry.ColliderBindings.Any(b => b.Parameter == key) ||
        entry.SnapSockets?.Bindings.Any(b => b.Parameter == key) == true ||
        entry.Presentation.Parameters.Any(p => p.Parameter == key) ||
        entry.Presentation.Sizing?.Parameters.Any(p => p.Parameter == key) == true ||
        entry.Ports.Any(p => p.PositionBinding?.Parameter.Value == key);

    /// <summary>Whether <paramref name="key"/> is one of a source's payment parameters other than its enable: a store-paid source's
    /// capacity, power limit or initial charge, an unlimited source's power limit, or a shaft-paid source's power limit, torque,
    /// cut-in speed or efficiency.</summary>
    private static bool IsBoundToElectrical(ElectricalPayload? electrical, string key)
    {
        if (electrical is null) return false;
        foreach (var node in electrical.SupplyGraph.Nodes)
        {
            if (node is not CuriousContraptions.Abstractions.Electrical.SupplySourceDescriptor { Payment: var payment }) continue;
            if (payment.PowerLimit.Value == key ||
                payment is CuriousContraptions.Abstractions.Electrical.SupplySourceStoreDescriptor store &&
                (store.Capacity.Value == key || store.InitialCharge.Value == key) ||
                payment is CuriousContraptions.Abstractions.Electrical.SupplySourceShaftDescriptor shaft &&
                (shaft.MaxTorque.Value == key || shaft.CutInSpeed.Value == key || shaft.Efficiency.Value == key))
                return true;
        }
        return false;
    }

    private static bool IsBoundToMechanical(MechanicalPayload? mechanical, string key)
    {
        if (mechanical is null) return false;
        if (Matches(mechanical.MassFrame, key)) return true;
        if (mechanical.GasStores.Any(s => Matches(s.ReferenceVolume, key)) ||
            mechanical.AmbientLoads.Any(load => Matches(load.LinearDrag, key) || load.Acceleration.Parameter?.Value == key))
            return true;
        if (mechanical.Hinges.Any(hinge => IsBoundToHinge(hinge, key))) return true;
        if (mechanical.Sliders.Any(slider => IsBoundToSlider(slider, key))) return true;
        return IsBoundToMechanicalFeatures(mechanical, key);
    }

    private static bool IsBoundToHinge(RevoluteHingeDescriptor hinge, string key) =>
        Matches(hinge.MovingBody.MassFrame, key) ||
        Matches(hinge.Stiffness, key) ||
        Matches(hinge.Damping, key) ||
        Matches(hinge.FrictionTorque, key) ||
        Matches(hinge.InitialAngle, key) ||
        (hinge.Drive is { } drive && (Matches(drive.MaxTorque, key) || Matches(drive.MaxSpeed, key) ||
            (!MechanicalValueSources.ReadsPlainParameter(drive.TargetSpeed.Source) && Matches(drive.TargetSpeed, key))));

    private static bool IsBoundToSlider(PrismaticSliderDescriptor slider, string key)
    {
        if (Matches(slider.MovingBody.MassFrame, key) ||
            Matches(slider.LowerLimit, key) || Matches(slider.UpperLimit, key) ||
            Matches(slider.Stiffness, key) ||
            Matches(slider.Damping, key) ||
            Matches(slider.Compression, key))
            return true;

        if (slider.Drive is { } drive)
        {
            return Matches(drive.Target, key) ||
                   Matches(drive.MaxSpeed, key) ||
                   Matches(drive.StoppingAcceleration, key) ||
                   Matches(drive.MaxEffort, key) ||
                   Matches(drive.MaxPower, key);
        }
        return false;
    }

    private static bool IsBoundToMechanicalFeatures(MechanicalPayload mechanical, string key)
    {
        if (mechanical.ResidenceSensors.Any(residence =>
                Matches(residence.SpeedLimit, key) ||
                Matches(residence.Dwell, key) ||
                residence.ParticipationParameter == key ||
                Matches(residence.UpperMargin, key)))
            return true;

        if (mechanical.PlanarGuides.Any(guide =>
                Matches(guide.SupportMargin, key) ||
                Matches(guide.MaximumAcceleration, key)))
            return true;

        if (mechanical.ContactWorks.Any(work => Matches(work.TargetSpeed, key)) || mechanical.EnergyStores.Any(store =>
            Matches(store.Capacity.Value, key) || Matches(store.Capacity.Speed, key) ||
            Matches(store.InitialEnergy.Value, key) || Matches(store.InitialEnergy.Speed, key) || Matches(store.MaximumChargePower, key)))
            return true;

        if (mechanical.CompliantSurface is { } surface &&
            (Matches(surface.Tension, key) ||
             Matches(surface.DampingRatio, key)))
            return true;

        if (mechanical.Transmissions is { } transmissions &&
            transmissions.Any(transmission => Matches(transmission.Ratio, key) ||
                (transmission.CloseSeconds is { } closeSeconds && Matches(closeSeconds, key))))
            return true;

        return mechanical.DrivenSurfaces.Any(driven => Matches(driven.TravelPerRadian, key));
    }

    private static bool IsBoundToSignal(SignalPayload? signal, ParameterId parameter) =>
        signal?.Nodes?.Any(node => node?.BoundParameters().Contains(parameter) == true) == true;
}
