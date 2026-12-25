using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>A shaft payer this substep (Physics Core §5.5, shaft-paid row): its source table and L1 slot, the revolute coordinate it
/// brakes, its declared τ_max (N·m) and the energy E (J) its shaft may give up this substep, which bound its resisting row on that
/// coordinate, and the floor speed (rad/s) below which the row does not brake it. The airflow L2S step lists every enabled, connected
/// shaft-paid jet with E = P_shaft·h and floor 0 (Multi-Domain §4, Airflow source), and the supply step lists every shaft-paid supply
/// source with room for collected work, with E the shaft work that fills it and its cut-in speed as floor (ENGINE-SUPPLY-SHAFT-SOURCE
/// S2); L4 adds its row.</summary>
internal readonly record struct ShaftInput(RowSourceTable Table, int Source, SimRevoluteJoint Shaft, float MaximumTorque, float FloorSpeed,
    float Energy);

/// <summary>The source tables L4 reads in one substep (Physics Core §5.5; canonical row order's tables): the dynamic bodies in
/// ascending slot, the colliders (for the Joint Rest Error radius), L3's contact points and the driven surfaces their patches read,
/// the prismatic and revolute joints (<c>Joints</c>, <c>Drives</c>), the transmissions and their retentions (<c>Couplings</c>) and
/// the span routes (<c>Spans</c>), each in its L1 slot order, and the substep's L2S row-source records (<c>RowSources</c>) with the
/// consumer column their consumer sets index, and L1's <c>ContactWork</c> table (<see cref="ContactWorks"/>), whose latched releases
/// add their release rows on their contacts, and the shaft inputs (<c>AirflowSources</c>, <c>ElectricalSources</c>), in slot order.
/// <see cref="BodySlots"/> is the L1 body table's size.</summary>
internal sealed class RowSources
{
    public int BodySlots;
    public IReadOnlyList<SimBody> DynamicBodies = [];
    public IReadOnlyList<SimCollider> Colliders = [];
    public IReadOnlyList<ContactPoint> Contacts = [];
    public IReadOnlyList<SimDrivenSurface> Surfaces = [];
    public IReadOnlyList<SimJoint> Prismatics = [];
    public IReadOnlyList<SimRevoluteJoint> Revolutes = [];
    public IReadOnlyList<SimMechanicalTransmission> Transmissions = [];
    public IReadOnlyList<SimTensileRoute> Spans = [];
    public IReadOnlyList<RowSourceRecord> RowSourceRecords = [];
    public List<LedgerConsumer> RowSourceConsumers = [];
    public IContactWorkReleases? ContactWorks;
    public IReadOnlyList<ShaftInput> ShaftInputs = [];
}

/// <summary>L4 (Physics Core §5.5; engine layer model): writes one substep's <see cref="RowTable"/> and <see cref="RowBodyTable"/>
/// from the source tables, every family by its own assembly, then sorts the table into the canonical row order. Assembly reads the
/// bodies' substep-start poses and their velocities after the L2S loads.</summary>
internal sealed class RowAssembler
{
    private readonly ContactRowAssembly _contacts = new();
    private readonly JointRowAssembly _joints = new();
    private readonly CouplingRowAssembly _couplings = new();
    /// <summary>The last assembly's driven surfaces, substep and next unused <c>Coulomb</c> block, which an append continues.</summary>
    private IReadOnlyList<SimDrivenSurface> _surfaces = [];
    private float _step;
    private int _block;

    /// <summary>The contact points of the last assembly, in the canonical pair order.</summary>
    public IReadOnlyList<ContactPoint> SortedContacts => _contacts.SortedPoints;

    /// <summary>Each sorted contact's normal row, and the substep's <c>ContactWork</c> release rows, for L8's contact observations.</summary>
    public ReadOnlySpan<int> ContactNormalRows => _contacts.NormalRows;
    public IReadOnlyList<ContactReleaseRow> ContactReleases => _contacts.Releases;

    /// <summary>Adds to the last assembly the contact rows of <paramref name="points"/> from <paramref name="first"/> on, a returned
    /// island's (<see cref="ContactRowAssembly.Append"/>). The table then needs its order again.</summary>
    public void Append(RowTable table, IReadOnlyList<ContactPoint> points, int first) =>
        _contacts.Append(table, points, first, _surfaces, _step, ref _block);

    public void Assemble(RowTable table, RowBodyTable bodies, RowSources sources, float step)
    {
        (_surfaces, _step, _block) = (sources.Surfaces, step, 0);
        table.Clear();
        bodies.Clear();
        foreach (var body in sources.DynamicBodies)
        {
            var i = bodies.Add(BodyEntries.Handle(body), body.InvMass, Quaternion.Multiply(body.Rotation, body.Principal), body.InvI,
                body.LinearVelocity, body.AngularVelocity, body.V0, body.W0);
            var load = body.Mass * MathF.Max(new Vector3(body.Gx, body.Gy, body.Gz).Length(), IslandSleep.ReferenceGravity);
            bodies.SetSleep(i, body.Asleep, body.SleepSubsteps, body.SleepForce, body.SleepTorque, body.SleepMidSpeed, body.SleepMidSpin, load, 0f);
            bodies.SetDeliveries(i, body.SleepDeliveries, body.SleepDeliveredImpulse, body.SleepDeliveredMoment, body.Deliveries,
                body.DeliveredImpulse, body.DeliveredMoment);
        }
        // r_body of each body's torque scale m·g_ref·r_body: the farthest of its colliders' reaches about its centre of mass.
        foreach (var collider in sources.Colliders)
        {
            if (collider.Body.Motion != RigidMotionKind.Dynamic) continue;
            var i = bodies.IndexOf(BodyEntries.Handle(collider.Body));
            bodies.TorqueScale[i] = MathF.Max(bodies.TorqueScale[i], bodies.LoadScale[i] * WorkshopCollisionKernels.SweepReach(collider));
        }
        _joints.IndexColliders(sources.Colliders, sources.BodySlots);
        for (var i = 0; i < sources.Prismatics.Count; i++) _joints.Prismatic(table, sources.Prismatics[i], i, step);
        for (var i = 0; i < sources.Revolutes.Count; i++) _joints.Revolute(table, sources.Revolutes[i], i, step);
        for (var i = 0; i < sources.Transmissions.Count; i++) _couplings.Transmission(table, sources.Transmissions[i], i, step);
        for (var i = 0; i < sources.Spans.Count; i++) CouplingRowAssembly.Span(table, sources.Spans[i], i, step);
        foreach (var input in sources.ShaftInputs)
            CouplingRowAssembly.ShaftPaidRow(table, input, step);
        var consumers = CollectionsMarshal.AsSpan(sources.RowSourceConsumers);
        for (var i = 0; i < sources.RowSourceRecords.Count; i++)
            RowSourceAssembly.Add(table, bodies, sources.RowSourceRecords[i], consumers, step);
        _contacts.Assemble(table, sources.Contacts, sources.Surfaces, step, ref _block, sources.ContactWorks);
        table.Sort();
    }
}
