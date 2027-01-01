using System;
using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private readonly RowAssembler _rowAssembler = new();
    private readonly RowSources _rowSources = new();
    private readonly RowTable _rowTable = new();
    private readonly RowBodyTable _rowBodies = new();
    private readonly SubstepPasses _rowPasses = new();
    private readonly List<RowSourceRecord> _rowSourceRecords = [];
    private readonly List<LedgerConsumer> _rowSourceConsumers = [];
    private readonly BudgetResolver _rowBudgets = new();
    private readonly LedgerPayers _ledgerPayers = new();
    private readonly LedgerProvision _ledgerProvision = new();
    private readonly CaptureReactions _captureReactions = new();
    private readonly ContactWorkReleases _contactWorkReleases = new();
    private float[] _storeBalances = [], _storeCapacities = [];
    private Vector3[] _integratedVelocity = [], _integratedSpin = [];
    private PhysicsWorldLayout _rowLayout = new(default);
    private PhysicsTickInputs _rowInputs = null!;
    private int _rowSubstepsPerTick, _rowTickSubstep;
    private uint _rowSourceOrdinal;

    /// <summary>The solver diagnostics read of the row substeps this engine ran (story ENGINE-ROW-KERNEL; test interface only).</summary>
    internal SolverDiagnostics RowDiagnostics => Spatial.Diagnostics;

    /// <summary>The captured-view side of the solver kernel test interface (testing guidance, defined interfaces): called in every row
    /// substep of the production step (<see cref="AdvanceRowSubstep"/>) once its prologue (<see cref="PrepareRowSubstep"/>: L2S, L3,
    /// L4's assembly) has assembled the substep's tables, its <c>ContactWork</c> release rows among them with their store payers, and
    /// before the <c>FiniteWorkActuator</c> release rows join them (<see cref="AddFiniteWorkRows"/>), the ledger provision gives the
    /// drive rows their lane payers and L4's budget resolution sets the rows' caps and bounds, with the tick's substep index and the
    /// row and body tables; <see cref="CapturedSources"/> and L3's counters hold that substep's sources while it runs. A reader copies
    /// what it reads and changes nothing a Run reads. Null outside a test.</summary>
    internal Action<int, RowTable, RowBodyTable>? RowAssembled { get; set; }

    /// <summary>Loads L1's <c>ContactWork</c> table into the row path's release reader: each work in slot order with its owner, speeds,
    /// store, cooldown and target selector; the contact-row index finds a point's works and the qualification admits its target.
    /// Committed occurrences join the reader at the switch, from the device's committed ledger.</summary>
    private void LoadContactWorks(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        _contactWorkReleases.Clear();
        for (var w = 0; w < layout.ContactWorks; w++)
        {
            var offset = layout.ContactWorkOffset(w);
            var target = new ContactRowTarget(PhysicsGpuAbi.TargetRoute(ReadU32(world, offset + PhysicsGpuAbi.ContactWorkTargetKindOffset)),
                ReadU32(world, offset + PhysicsGpuAbi.ContactWorkNamedTargetOffset), _targetClasses);
            _contactWorkReleases.Add(new((ulong)w, BinaryPrimitives.ReadUInt64LittleEndian(world.Slice(offset + PhysicsGpuAbi.RecordIdentityOffset, 8)),
                (int)ReadU32(world, offset + PhysicsGpuAbi.ContactWorkOwnerOffset), ReadF32(world, offset + PhysicsGpuAbi.ContactWorkAdmissionSpeedOffset),
                ReadF32(world, offset + PhysicsGpuAbi.ContactWorkTargetSpeedOffset), (int)ReadU32(world, offset + PhysicsGpuAbi.ContactWorkStoreOffset),
                ReadU32(world, offset + PhysicsGpuAbi.ContactWorkCooldownOffset), target));
        }
    }

    /// <summary>One row substep in the step scheduler's order (Physics Core §4): the <c>FiniteWorkActuator</c> admission with its
    /// full-shot reservations at the head of L2S, before the airflow step draws on any store (<see cref="AdmitFiniteWork"/>), the
    /// prologue (L2S, L3, L4), the admitted release rows joining L4's table, L5 and Push, L7's
    /// integration of positions with the Push velocities and Clamp 1 and the bodies' gravity work over that displacement, then Relax,
    /// PostBounce with its energy cap and Clamp 2, then
    /// L8: the ledger charge, the capture reactions' records, the airflow receivers' debits, the shaft allowances' records, the
    /// <c>ContactWork</c> occurrences, the contact points' and work windows' observations, the payments to the world's
    /// stores and sources (<see cref="CommitRowLedger"/>) and the joints' impulse observations; the committed velocities, each body's
    /// spin carried across its free rotation (<see cref="CarryMomentum"/>), and at the edge of the world nothing of its velocity
    /// pointing outwards and the rest of its motion faded while the edge holds it (<see cref="PositionEdge"/>), are written back to the
    /// bodies; and the components that have come to rest are
    /// set aside (<see cref="StoreSettledIslands"/>). Its ledger payers are the world's stores and the tick's lane grants, opened before
    /// L2S.</summary>
    private void AdvanceRowSubstep(Span<byte> world)
    {
        var dt = WorkshopConstraintSolver.SubstepSeconds;
        RowDiagnostics.BeginSubstep();
        OpenRowPayers(world);
        AdmitFiniteWork(world, _rowLayout);
        PrepareRowSubstep(world, _rowLayout, dt, _rowTable, _rowBodies);
        RowAssembled?.Invoke(_rowTickSubstep, _rowTable, _rowBodies);
        AddFiniteWorkRows();
        _ledgerProvision.Assign(_rowTable, _ledgerPayers);
        _sleepRows.Compare(_rowTable, _rowBodies, _ledgerPayers);
        _rowBudgets.Resolve(_rowTable, _ledgerPayers, dt);
        RowDiagnostics.RecordPairs(CapturedCandidatePairs, CapturedContactsProduced);
        _wakes.Mark(_rowBodies);
        _rowPasses.Push(_rowTable, _rowBodies, dt, RowDiagnostics, _resting);
        CompleteContacts();
        CommitSleep();
        WriteRowVelocities(_rowPasses.PushVelocity, _rowPasses.PushSpin);
        IntegrateBodies(dt);
        CaptureIntegratedVelocities();
        ObserveRest(dt);
        WakeAroundMovedColliders();
        Spatial.Sync();
        RecordGravityWork();
        _rowPasses.Finish(_rowTable, _rowBodies, dt, RowDiagnostics, _ledgerPayers);
        _rowBudgets.Charge(_rowTable, _rowBodies, _rowPasses.Impulse, _rowPasses.ReleaseWorks, _ledgerPayers, RowDiagnostics);
        _captureReactions.Commit(_rowTable, _rowPasses.Impulse, _rowBudgets.RowDebits);
        DebitAirflowReceivers(world, _rowLayout, dt);
        RecordShaftAllowances();
        var points = _rowAssembler.SortedContacts;
        _contactWorkReleases.Commit(points, _rowAssembler.ContactNormalRows, _rowAssembler.ContactReleases, _rowTable.Approach,
            _rowPasses.Impulse, _contactWorkMarks);
        CarryMomentum();
        for (var i = 0; i < _dynamicBodies.Count; i++)
            (_rowBodies.Velocity[i], _rowBodies.Spin[i]) = PositionEdge.Kept(_dynamicBodies[i], _rowBodies.Velocity[i], _rowBodies.Spin[i], dt);
        WriteRowVelocities(_rowBodies.Velocity, _rowBodies.Spin);
        ContactObservations.CommitPoints(points, _rowAssembler.ContactNormalRows, _rowAssembler.ContactReleases, _rowTable,
            _rowPasses.Impulse, _rowBodies, _integratedVelocity, _integratedSpin, dt);
        ContactObservations.AccumulateWindows(_rowTable, _rowPasses.Impulse, _bodyPool);
        CouplingRowAssembly.AccumulateWindows(_rowTable, _rowPasses.Impulse, _transmissions);
        CommitRowLedger(world, _rowLayout, _rowTickSubstep, dt);
        CollectShaftWork(world, _rowLayout);
        WriteRowImpulses();
        StoreSettledIslands();
    }

    /// <summary>The joints', spans' and transmissions' committed impulse observations (the world's impulse slots), each its rows'
    /// committed impulses this substep: a prismatic joint's rows by their index (its held coordinate's hold in its axial slot) and its
    /// drive's as its motor impulse; a revolute joint's rows by their index, its drive's in its drive slot; a span route's row; a
    /// transmission's ratio row, negated back for a non-positive-velocity coupling. A row absent this substep leaves 0. A drive's
    /// committed work (its Run's and, for a prismatic drive, its tick's) adds <see cref="DriveWork"/>, read from L8's charge.</summary>
    private void WriteRowImpulses()
    {
        foreach (var joint in _joints) { Array.Clear(joint.Impulses); joint.MotorImpulse = 0f; }
        foreach (var joint in _revoluteJoints) Array.Clear(joint.Impulses);
        foreach (var route in _tensile) route.Impulse = 0f;
        foreach (var transmission in _transmissions) transmission.Impulse = 0f;
        var impulses = _rowPasses.Impulse;
        foreach (var r in _rowTable.Rows)
        {
            var key = _rowTable.Key[r];
            var slot = (int)(uint)key.Source;
            var prismatic = (JointSourceKind)(key.Source >> 32) == JointSourceKind.Prismatic;
            switch (key.Table)
            {
                case RowSourceTable.Joints when prismatic:
                    _joints[slot].Impulses[key.RowIndex == JointRowAssembly.HeldRowIndex ? (int)PrismaticRowKind.Spring : key.RowIndex] +=
                        impulses[r];
                    break;
                case RowSourceTable.Joints:
                    _revoluteJoints[slot].Impulses[key.RowIndex] += impulses[r];
                    break;
                case RowSourceTable.Drives when prismatic:
                    _joints[slot].MotorImpulse = impulses[r];
                    _joints[slot].Work += DriveWork(r);
                    _joints[slot].TickWork += DriveWork(r);
                    break;
                case RowSourceTable.Drives:
                    _revoluteJoints[slot].Impulses[(int)RevoluteRowKind.Drive] = impulses[r];
                    _revoluteJoints[slot].Work += DriveWork(r);
                    break;
                case RowSourceTable.Spans:
                    _tensile[slot].Impulse = impulses[r];
                    break;
                case RowSourceTable.Couplings when key.Family == RowFamily.RatioRow:
                    var transmission = _transmissions[slot];
                    transmission.Impulse = transmission.ConstraintKind == TransmissionConstraintKind.NonPositiveVelocity
                        ? -impulses[r] : impulses[r];
                    break;
                // No owner reads the impulse of these rows.
                case RowSourceTable.Couplings:
                case RowSourceTable.Actuators:
                case RowSourceTable.ContactWorks:
                case RowSourceTable.AirflowSources:
                case RowSourceTable.ElectricalSources:
                case RowSourceTable.Blades:
                case RowSourceTable.Surfaces:
                case RowSourceTable.ContactPairs:
                case RowSourceTable.RowSources:
                    break;
                default:
                    throw new InvalidOperationException($"Undefined row source table {key.Table}.");
            }
        }
    }

    /// <summary>A drive row's committed work this substep (J): the positive part of its L8 charge λ·J·v_after (Multi-Domain §1, drive
    /// ledger), the one computation of a drive's work; braking (a negative charge) and a stall add nothing.</summary>
    private float DriveWork(int r) => MathF.Max(0f, _rowBudgets.RowCharges[r]);

    /// <summary>L7, once positions are integrated: each body's gravity work over the substep's displacement, m·g·(c − c₀) (J), which
    /// the restitution energy cap adds to its start kinetic energy (Physics Core §5.6 item 4).</summary>
    private void RecordGravityWork()
    {
        for (var i = 0; i < _dynamicBodies.Count; i++)
        {
            var body = _dynamicBodies[i];
            _rowBodies.GravityWork[i] = Vector3.Dot(new(body.Gx, body.Gy, body.Gz), body.CentreOfMass - body.Cm0) / body.InvMass;
        }
    }

    /// <summary>Opens the substep's payer table from <paramref name="world"/>'s energy stores, in store-handle order, and the tick's
    /// grants. A balance that is non-finite, negative or above its capacity cannot come from a validated world and is reported, never
    /// read as an empty or a full store.</summary>
    private void OpenRowPayers(ReadOnlySpan<byte> world)
    {
        var stores = _rowLayout.EnergyStores;
        var balances = Scratch(ref _storeBalances, stores); var capacities = Scratch(ref _storeCapacities, stores);
        for (var store = 0; store < stores; store++)
        {
            var offset = _rowLayout.EnergyStoreOffset(store);
            var balance = StoreBalance(world, offset);
            var capacity = ReadF32(world, offset + PhysicsGpuAbi.EnergyStoreCapacityOffset);
            balance.Validate(capacity);
            balances[store] = balance.Available;
            capacities[store] = capacity;
        }
        _ledgerProvision.Open(_ledgerPayers, balances, capacities, _rowSubstepsPerTick);
    }

    /// <summary>The rest rule on the movement L7 has just made (<see cref="IslandSleep.Observe"/>), and each dynamic body's running window
    /// and verdict carried to the world body record.</summary>
    private void ObserveRest(float dt)
    {
        IslandSleep.Observe(_rowBodies, _integratedVelocity, _integratedSpin, dt);
        for (var i = 0; i < _dynamicBodies.Count; i++)
        {
            _dynamicBodies[i].SleepSubsteps = _rowBodies.SleepSubsteps[i];
            _dynamicBodies[i].SleepWindow = _rowBodies.Window[i];
        }
    }

    /// <summary>L5's sleep state after the partition, carried on each dynamic body to the world body record (its sleep lanes): whether
    /// it is asleep, its recorded loads, and its recorded source deliveries and delivered magnitudes. The wake requests L5 has now read
    /// are cleared.</summary>
    private void CommitSleep()
    {
        for (var i = 0; i < _dynamicBodies.Count; i++)
        {
            var body = _dynamicBodies[i];
            body.Asleep = _rowBodies.Asleep[i];
            body.SleepForce = _rowBodies.SleepForce[i]; body.SleepTorque = _rowBodies.SleepTorque[i];
            body.SleepDeliveries = _rowBodies.SleepDeliveries[i];
            body.SleepDeliveredImpulse = _rowBodies.SleepDeliveredImpulse[i];
            body.SleepDeliveredMoment = _rowBodies.SleepDeliveredMoment[i];
        }
        _wakes.Clear();
    }

    /// <summary>Each row body's velocity and spin as L7 integrated its pose with (<see cref="SimBody.MotionV"/>,
    /// <see cref="SimBody.MotionW"/>: Push's, as clamped; zero for a sleeping body, which L7 does not integrate), indexed as the body table, from which the contact points' end-of-substep
    /// gaps are predicted to first order. Exact for translation; the angular term uses the spin before the midpoint turn
    /// (GyroscopicStep.Turn applies ω+½hω̇), an O(h²) difference of the same order as the linear prediction's own error for a rotating
    /// point (R29). The arrays grow with the body count and are reused.</summary>
    private void CaptureIntegratedVelocities()
    {
        if (_integratedVelocity.Length < _dynamicBodies.Count)
        {
            Array.Resize(ref _integratedVelocity, _dynamicBodies.Count);
            Array.Resize(ref _integratedSpin, _dynamicBodies.Count);
        }
        for (var i = 0; i < _dynamicBodies.Count; i++)
            (_integratedVelocity[i], _integratedSpin[i]) = (_dynamicBodies[i].MotionV, _dynamicBodies[i].MotionW);
    }

    private void WriteRowVelocities(Vector3[] velocity, Vector3[] spin)
    {
        for (var i = 0; i < _dynamicBodies.Count; i++)
        {
            var body = _dynamicBodies[i];
            body.Vx = velocity[i].X; body.Vy = velocity[i].Y; body.Vz = velocity[i].Z;
            body.Wx = spin[i].X; body.Wy = spin[i].Y; body.Wz = spin[i].Z;
        }
    }

    /// <summary>L7's momentum carry (Physics Core §5.4, Euler's gyroscopic term): each dynamic body's solved spin carried across the
    /// substep's free rotation, from its principal frame at the substep's start (the body table's, with which the rows were solved) to
    /// its integrated one (<see cref="GyroscopicStep.Carry"/>), then held to the spin clamp (§7 Max Speeds), since a carried spin can
    /// move towards a smaller principal moment.</summary>
    private void CarryMomentum()
    {
        for (var i = 0; i < _dynamicBodies.Count; i++)
        {
            var body = _dynamicBodies[i];
            _rowBodies.Spin[i] = GyroscopicStep.CarryWithinClamp(_rowBodies.Spin[i], _rowBodies.PrincipalFrame[i],
                Quaternion.Multiply(body.Rotation, body.Principal), body.InvI, WorkshopConstraintSolver.SpinClamp);
        }
    }

    /// <summary>The row substep's prologue, its one order (Physics Core §4 steps 1–3): L2S (the servo commands, the bodies' substep-start
    /// velocities, the body loads: guides, membranes, gravity and drag, then the airflow step
    /// (<see cref="RowAirflowStep"/>), which writes the rotary captures' row-source records and the jets' shaft inputs, then the
    /// shaft-paid supply sources' shaft inputs (<see cref="AddShaftSourceInputs"/>)), L3 on the
    /// substep-start poses (collider refresh, broadphase, narrowphase) and L4's row and body tables, with L3's counters for the diagnostics read.</summary>
    private void PrepareRowSubstep(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, float dt, RowTable table, RowBodyTable bodies)
    {
        foreach (var joint in _joints) ServoCommands.Begin(joint, dt);
        foreach (var body in _dynamicBodies)
        {
            body.V0 = body.LinearVelocity;
            body.W0 = body.AngularVelocity;
            // The substep-start pose CommitMotion's displacement reads.
            body.Cm0 = body.CentreOfMass;
            body.Q0 = body.Rotation;
        }
        ApplyBodyLoads(world, layout, dt);
        _rowSourceRecords.Clear();
        _rowSourceConsumers.Clear();
        RowAirflowStep(world, layout, _rowInputs, dt);
        AddShaftSourceInputs(world, layout);
        Spatial.Sync();
        _contactWorkReleases.BeginSubstep(_rowTickSubstep);
        Spatial.Pairs(_candidatePairs);
        GenerateContacts(dt);
        _rowSources.BodySlots = layout.Bodies;
        _rowSources.DynamicBodies = _dynamicBodies;
        _rowSources.Colliders = _colliders;
        _rowSources.Contacts = _contacts;
        _rowSources.Surfaces = _surfaces;
        _rowSources.Prismatics = _joints;
        _rowSources.Revolutes = _revoluteJoints;
        _rowSources.Transmissions = _transmissions;
        _rowSources.Spans = _tensile;
        _rowSources.RowSourceRecords = _rowSourceRecords;
        _rowSources.RowSourceConsumers = _rowSourceConsumers;
        _rowSources.ShaftInputs = _rowShaftInputs;
        _rowSources.ContactWorks = _contactWorkReleases;
        _rowAssembler.Assemble(table, bodies, _rowSources, dt);
        CapturedCandidatePairs = _candidatePairs.Count;
        CapturedContactsProduced = TouchingPairs(_rowAssembler.SortedContacts);
    }

    /// <summary>L2S's body loads: guides, compliant membranes, gravity and drag.</summary>
    private void ApplyBodyLoads(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, float dt)
    {
        ApplyGuides(world, layout, dt);
        ApplyCompliantMembranes(world, layout, dt);
        foreach (var body in _dynamicBodies)
        {
            body.Vx += body.Gx * dt; body.Vy += body.Gy * dt; body.Vz += body.Gz * dt;
            var decay = MathF.Exp(-body.Drag * dt);
            body.Vx *= decay; body.Vy *= decay; body.Vz *= decay;
        }
    }

    /// <summary>The captured substep's L3 contact points (in L3's order) and source tables, for a test that feeds them to L4 itself.</summary>
    internal RowSources CapturedSources => _rowSources;

    /// <summary>The captured substep's L3 counters (the solver diagnostics read's R2 pair): candidate pairs from the broadphase, and
    /// contacts produced, the collider pairs holding a touching point (gap ≤ 0).</summary>
    internal int CapturedCandidatePairs { get; private set; }
    internal int CapturedContactsProduced { get; private set; }

    private static int TouchingPairs(IReadOnlyList<ContactPoint> sorted)
    {
        var pairs = 0;
        for (var i = 0; i < sorted.Count;)
        {
            var pair = ContactRowAssembly.PairOf(sorted[i]);
            var touching = false;
            for (; i < sorted.Count && ContactRowAssembly.PairOf(sorted[i]) == pair; i++) touching |= sorted[i].Gap <= 0f;
            if (touching) pairs++;
        }
        return pairs;
    }
}
