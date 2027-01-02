namespace CuriousContraptions.Simulation.Rows;

/// <summary>The four passes of one substep's solve (Physics Core §4, §5.5): Push moves positions only, Relax solves every row's
/// total impulse from the substep-start velocity, PostBounce solves one restitution group and Kick one restitution group holding a
/// kick row. <c>Solve(view, pass)</c> takes exactly one of them.</summary>
internal enum SolverPass : byte
{
    Push,
    Relax,
    PostBounce,
    Kick,
}

/// <summary>A row's pass mask: the passes whose view admits it.</summary>
[Flags]
internal enum RowPasses : byte
{
    None = 0,
    Push = 1 << SolverPass.Push,
    Relax = 1 << SolverPass.Relax,
    PostBounce = 1 << SolverPass.PostBounce,
    Kick = 1 << SolverPass.Kick,
}

/// <summary>A row's own softness class (Physics Core §5.5).</summary>
internal enum RowSoftness : byte
{
    /// <summary>No bias and no compliance: the row meets its target within its bound.</summary>
    Rigid,
    /// <summary>Rigid with target −s/h: the row closes at most its open gap s in one substep.</summary>
    Speculative,
    /// <summary><c>Soft(f, ζ)</c>: L4 writes its capped Push bias as the Push target; in Relax the row is rigid with target 0.</summary>
    Soft,
    /// <summary><c>Declared(k, c, vTarget)</c>: an implicit spring-damper, solved in the sweep with its compliance term.</summary>
    Declared,
}

/// <summary>What a row's position error C measures (Solver Annex, redundant rows): a distance in metres or an angle in radians, so
/// the solver diagnostics read reports a redundant set's residual over its linear and its angular rows apart.</summary>
internal enum RowMeasure : byte
{
    Linear,
    Angular,
}

/// <summary>A row's bound kind (Physics Core §5.5). A later kind joins this enum and the annex's one method.</summary>
internal enum RowBoundKind : byte
{
    /// <summary>{lo, hi}, fixed for the whole solve: equality {−∞, +∞}, unilateral {0, +∞} or a finite box.</summary>
    Fixed,
    /// <summary>± coefficient × Σλ over the row's named normal rows (friction patches, rolling rows).</summary>
    Coulomb,
    /// <summary>A budget L4 resolves to numeric {lo, hi} each substep under the drive ledger.</summary>
    BudgetResolved,
}

/// <summary>Which sides of a <c>BudgetResolved</c> row L4's cap λ_cap bounds (Physics Core §5.5 table; Multi-Domain §1 drive ledger,
/// §4 rotary capture).</summary>
internal enum BudgetSide : byte
{
    /// <summary>|λ| ≤ λ_cap: a drive or servo.</summary>
    TwoSided,
    /// <summary>sign(v_t)·λ ≤ λ_cap, the resisting side open: a rotary capture at or above cut-in.</summary>
    TargetSide,
    /// <summary>0 ≤ λ ≤ λ_cap: a <c>ContactWork</c> or <c>FiniteWorkActuator</c> release.</summary>
    Release,
}

/// <summary>A box row's bound side (Solver Annex, box rows): free inside its box, or held at its lower or upper bound. Each value is the
/// side's sign, so a cleared array reads <see cref="Free"/>. A row-source record's <c>BudgetResolved</c> bound names the side its effort
/// limit bounds the same way.</summary>
internal enum BoxSide : sbyte
{
    Lower = -1,
    Free = 0,
    Upper = 1,
}

/// <summary>An exact row's kind in the exact solve (Solver Annex): an equality {−∞, +∞}, a unilateral row {0, +∞} or a box row with a
/// finite side.</summary>
internal enum ExactRowKind : byte
{
    Equality,
    Unilateral,
    Box,
}

/// <summary>Row families in the canonical row order's family rank (Physics Core §8, canonical row order).</summary>
internal enum RowFamily : byte
{
    ContactNormal,
    FrictionPatch,
    RollingRow,
    JointLock,
    JointStop,
    Retention,
    OneWayHolding,
    RevoluteFriction,
    DriveRow,
    ContactWorkRelease,
    FiniteWorkActuatorRelease,
    ShaftPaidRow,
    BladeCutting,
    RatioRow,
    TensileSpan,
    StrandFriction,
    DeclaredRow,
}

/// <summary>The source tables of the canonical row order, in its declared table order.</summary>
internal enum RowSourceTable : byte
{
    Joints,
    Couplings,
    Spans,
    Drives,
    Actuators,
    ContactWorks,
    AirflowSources,
    ElectricalSources,
    Blades,
    Surfaces,
    ContactPairs,
    RowSources,
}

/// <summary>Each row's state after a pass (kernel contract <c>rowStatus</c>).</summary>
internal enum RowStatus : byte
{
    Inactive,
    Active,
    AtLowerBound,
    AtUpperBound,
    Discarded,
}

/// <summary>How one exact solve ended (Solver Annex, termination and stop rule).</summary>
internal enum ExactSolveEnd : byte
{
    /// <summary>A certified face minimiser and its final face.</summary>
    Converged,
    /// <summary>The work cap was reached; the stop rule's sweeps finished the rows and returned their multipliers and velocities.</summary>
    WorkCapStop,
    /// <summary>A repeated face ended the solve; the stop rule's sweeps finished the rows and returned their multipliers and velocities.</summary>
    Stall,
    /// <summary>The returned face minimiser broke the energy certificate; the stop rule's sweeps finished the rows and returned their
    /// multipliers and velocities.</summary>
    CertificateStop,
    /// <summary>A non-finite factor or solution: the pass is discarded.</summary>
    NonFinite,
}
