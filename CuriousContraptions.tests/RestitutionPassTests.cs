using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The restitution pass (Physics Core §5.6 item 4; epics.md, story ENGINE-ROW-KERNEL, restitution cases): on built state, the
/// L7 energy cap's closed-form scale and restitution group closure; and the Run cases on the real production step (LawWorld): the
/// driven paddle (:4631), the belt bounce (:4632), the kick grip (:4633), the bounce shared through a non-bouncing contact (:4652) and
/// the struck group (:4640) below, and the tile drop, wall support and edge-landing box in <see cref="RestitutionRunTests"/>. A case
/// with two or more dynamic bodies in one island also runs in reverse declaration order. Each Run case writes its measured values to
/// the test output.</summary>
public sealed class RestitutionPassTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;

    // The cap's scale is the largest s in [0, 1] with K(s) ≤ cap + W(s) (a defined-interface invariant of the closed form; failure: a
    // cap removing more of a bounce than it must, or admitting energy no work paid). Each row's expected s solves the quadratic by hand.
    [Theory]
    [InlineData(1f, 2f, 0f, 10f, 0f, 0f, 1f)]    // the whole pass meets the cap
    [InlineData(1f, 2f, 0f, 2f, 0f, 0f, .5f)]    // linear growth: 1 + 2s = 2
    [InlineData(0f, 0f, 4f, 1f, 0f, 0f, .5f)]    // quadratic growth: 4s² = 1
    [InlineData(1f, 0f, 1f, 1f, .5f, 0f, .5f)]   // work admitted: 1 + s² = 1 + 0.5s
    [InlineData(2f, 0f, 1f, 1f, 0f, 0f, 0f)]     // the start already above the cap: the pass is removed
    public void TheEnergyCapScaleIsTheLargestFeasibleFactor(float k0, float k1, float k2, float cap, float w1, float w2, float expected) =>
        Assert.Equal(expected, EnergyCap.Scale(k0, k1, k2, cap, w1, w2), 1e-6f);

    // Restitution groups hold no body fixed (failure: a struck part driven into a neighbour solved outside its group). Bodies 1–7: A (1)
    // strikes B (2), the seed; B is jointed to C (3); D (4) is a speculative contact beside B; B carries a Declared row to G (7), which
    // joins no group; E (5) and F (6) touch each other elsewhere. The one group is {A, B, C, D}; its rows are every row inside it,
    // never the Declared row or E–F's.
    [Fact]
    public void ARestitutionGroupClosesOverExactRowsButNotDeclaredRows()
    {
        var bodies = new RowBodyTable();
        for (uint handle = 1; handle <= 7; handle++)
            bodies.Add(handle, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var table = new RowTable();
        int Row(RowFamily family, RowSoftness softness, uint a, uint b)
        {
            var r = table.Add(new(family, RowSourceTable.ContactPairs, ((ulong)a << 32) | b, 0, 0, 0), new(RowSourceTable.ContactPairs,
                ((ulong)a << 32) | b, 0, 0, 0), softness, RowBoundKind.Fixed, RowPasses.Relax | RowPasses.PostBounce);
            table.AddEntry(a, Vector3.UnitX, Vector3.Zero);
            table.AddEntry(b, -Vector3.UnitX, Vector3.Zero);
            return r;
        }
        var strike = Row(RowFamily.ContactNormal, RowSoftness.Soft, 1, 2);
        Row(RowFamily.JointLock, RowSoftness.Soft, 2, 3);
        Row(RowFamily.ContactNormal, RowSoftness.Speculative, 2, 4);
        var declared = Row(RowFamily.DeclaredRow, RowSoftness.Declared, 2, 7);
        var elsewhere = Row(RowFamily.ContactNormal, RowSoftness.Soft, 5, 6);
        table.Sort();
        var groups = new RestitutionGroups();
        groups.Form(table, bodies, [strike]);
        Assert.Equal(1, groups.GroupCount);
        var members = groups.Bodies.AsSpan(groups.BodyStart[0], groups.BodyCount[0]).ToArray().Select(i => bodies.Handle[i]).ToArray();
        Assert.Equal(new uint[] { 1, 2, 3, 4 }, members);
        var rows = groups.Rows.AsSpan(groups.RowStart[0], groups.RowCount[0]).ToArray();
        Assert.Equal(3, rows.Length);
        Assert.DoesNotContain(declared, rows);
        Assert.DoesNotContain(elsewhere, rows);
    }

    // ---------- Run cases on the real production step (LawWorld) ----------

    // :4631, the driven paddle. Zero gravity: a 2 kg paddle (a box 0.4 × 0.1 × 0.4 m) on a Prismatic from a static anchor, its axis the
    // joint frame's local y, no axial spring, stops at −0.1 and 2 m, admitted at rest and moved by a PrismaticDrive (target travel 2 m,
    // maximum speed 2 m/s, stopping acceleration 100 m/s², which also slews its command, so it reaches V = 2 m/s within 0.02 s and 20 mm,
    // and its stopping profile, √(2 × 100 m/s² × 1.94 m) = 20 m/s at the strike, leaves it cruising at 2 m/s; force cap 300 N, power
    // limit 600 W) fed through PowerIn by a 600 W source, strikes through its centre a 0.1 kg sphere of radius 0.1 m at rest 60 mm ahead
    // of its face (pair e = 0.5, the paddle's 1 times the sphere's 0.5; bounce threshold 0.5 m/s; μ = 0). Read 0.1 s into the Run, the
    // sphere leaves at (1 + e)·V = 3.0 m/s within 0.024 m/s. Failures: a cap without W_Relax, max(E_relaxed, E_loaded) + W_PostBounce,
    // holds the sphere at V = 2 m/s; and the nearest, a PostBounce pass whose drive row adds nothing (its bound lost), so the paddle
    // meets the bounce as a free 2 kg body: Relax carries the sphere at V, and PostBounce's separation e·V = 1 m/s is shared by the
    // sphere and the paddle, J = 1 m/s ÷ (1/0.1 kg + 1/2 kg) = 0.0952 N·s, so the sphere leaves at 2 + 0.952 = 2.952 m/s (a driven
    // striker bouncing a part visibly short of its drive's speed). 0.024 m/s is half that 0.048 m/s gap.
    // Guards: the paddle moves at 2 m/s on the last tick before the sphere moves and keeps it after the
    // strike, each within 0.07 m/s (a free 2 kg paddle would bounce the sphere to 2.86 m/s and slow to 1.86 m/s; 0.07 m/s is half that
    // 0.14 m/s gap), so the 3.0 m/s is the driven paddle's at V. The case isolates the driven paddle's bounce: the paddle starts at rest
    // and its 100 m/s² stopping acceleration never binds at the strike (the precedent of ruling A at :4613, a stopping acceleration at
    // which the servo's slew does not bind), since a paddle admitted at 2 m/s is braked by its command slewing up from 0 and would test
    // the servo's start, not the bounce.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADrivenPaddleBouncesTheSphereItStrikesAtOnePlusETimesItsSpeed(bool reversed)
    {
        var scene = new LawScene(bench: false);
        GpuBodyId anchor = default, paddle = default, sphere = default, battery = default;
        LawScene.InOrder(reversed,
            () => anchor = scene.StaticSphere(Vector3.Zero, .05f, Quaternion.Identity, new LawMaterial(1f, .5f, 0f, 0f)),
            () => paddle = scene.Box(Vector3.Zero, new(.2f, .05f, .2f), 2f, new LawMaterial(1f, .5f, 0f, 0f), gravity: 0f),
            () => sphere = scene.Sphere(new(0f, .05f + .1f + .06f, 0f), .1f, .1f, new LawMaterial(.5f, .5f, 0f, 0f), Vector3.Zero,
                Vector3.Zero, 0f, 0f),
            () => battery = scene.StaticBox(new(3f, 0f, 0f), new(.1f)));
        var joint = scene.Prismatic(anchor, paddle, ConstraintFrame.Identity, ConstraintFrame.Identity, -.1f, 2f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 2f, 2f, 100f, 300f, 600f);
        scene.Consumer(anchor, scene.Source(battery, power: 600f), SupplyConsumer.Prismatic(joint));
        var world = scene.Admit();
        var approach = float.NaN;
        var end = world.Step(world.TicksPerSecond / 10, (_, state) =>
        {
            if (state[sphere].Velocity.Y == 0f) approach = state[paddle].Velocity.Y;
        }, supplied: true);
        var leaving = end[sphere].Velocity.Y;
        var kept = end[paddle].Velocity.Y;
        output.WriteLine($"driven paddle (reversed {reversed}): the paddle approaches at {approach:F4} m/s; the sphere leaves at " +
            $"{leaving:F4} m/s, the paddle moves at {kept:F4} m/s");
        Assert.True(MathF.Abs(approach - 2f) <= .07f, $"guard: the paddle approached at {approach:F4} m/s, not its driven 2 m/s");
        Assert.True(MathF.Abs(kept - 2f) <= .07f, $"guard: the paddle moves at {kept:F4} m/s after the strike, not its driven 2 m/s");
        Assert.True(MathF.Abs(leaving - 3f) <= .024f,
            $"the sphere left at {leaving:F4} m/s, not (1 + e)·V = 3.0 m/s (a PostBounce drive adding nothing gives 2.952 m/s)");
    }

    // :4632, the belt bounce. Zero gravity: a static carrier (a box 0.2 × 2 × 2 m turned so its belt face, local +x, faces up, at
    // y = 0.1 m) whose DrivenSurface reads a drum of travel 0.1 m (a 1 kg sphere of radius 0.1 m, declared moment 0.1 kg·m², on a
    // Continuous Revolute from the carrier 3 m below it, admitted at 40 rad/s) held at 40 rad/s by a RevoluteDrive (torque cap 20 N·m,
    // maximum speed 40 rad/s) fed through PowerIn by a 600 W source, so the belt runs at 4 m/s. A 0.1 kg solid sphere of radius 0.05 m,
    // no spin, admitted 20 mm above the belt moving at 1 m/s along its normal, strikes it; pair e = 0.5 (the sphere's 0.5 times the
    // carrier's 1), μ = 1 (both sides, the largest admitted friction, restated from the story's undeclarable 1.2), bounce threshold
    // 0.5 m/s. The contact closes from an open gap: the closing substep starts 20 mm − 9 × 1 m/s × 1/480 s = 1.25 mm off the belt, so
    // Relax's speculative row (J·v ≥ −s/h, s/h = 0.6 m/s) stops 0.04 N·s of the approach, and its friction, bounded by μ × 0.04 N·s,
    // takes 0.04 N·s while the contact point slides; PostBounce's own normal increment, 0.11 N·s (−0.6 to +0.5 m/s), bounds its friction
    // at 0.11 N·s (Physics Core §5.6 item 1), and it takes the 0.072 N·s more that brings the contact point to the belt's 4 m/s. The
    // speculative point lies mid-gap (WorkshopCollisionKernels.AdvanceSpeculativeSphereContact), a = r + s/2 = 50.625 mm from the
    // centre, so the sticking impulse is 4 m/s ÷ (1/m + a²/I) = 0.1123 N·s (I = 2/5·m·r² = 10⁻⁴ kg·m²): the sphere carries 0.225 J of
    // belt motion (1.123 m/s and 56.8 rad/s), and the drum's drive does 0.04 N·s × 4 m/s = 0.16 J over Relax and 0.072 N·s × 4 m/s =
    // 0.289 J over PostBounce. Read 0.1 s into the Run, the sphere leaves at 0.5 m/s along the normal (within 1 %, 0.005 m/s): the
    // group's kinetic energy after PostBounce, 0.237 J above the drum's, is within the cap max(E_relaxed, E_loaded + W_Relax) +
    // W_PostBounce = max(0.047, 0.050 + 0.160) + 0.289 = 0.499 J above it (failure: a ball's bounce off a running conveyor visibly weak;
    // a cap leaving out the drive's PostBounce work, max(0.047, 0.210) + 0 = 0.210 J, would scale it to 0.41 m/s, and one leaving out
    // both drive works would stop it bouncing). Along the belt, in its direction −x, it leaves at the speed its contact point stuck to
    // the belt gives, 4 m/s ÷ (1 + m·r²/I) = 2/7 × 4 m/s = 1.143 m/s at the physical radius, within 10 % (0.114 m/s), a band set by the
    // quantity: it excludes friction held to Relax's bound (0.40 m/s) and a still belt (0 m/s) and does not depend on where in the gap
    // the speculative point sits (mid-gap here, 1.123 m/s; a touching start's point 49.5 mm out gives 1.159 m/s).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABallStillBouncesOnARunningBelt(bool reversed)
    {
        var scene = new LawScene(bench: false);
        var upward = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var drumAt = new Vector3(0f, -3f, 0f);
        GpuBodyId carrier = default, drum = default, sphere = default, battery = default;
        LawScene.InOrder(reversed,
            () => carrier = scene.StaticBox(Vector3.Zero, new(.1f, 1f, 1f), upward, new LawMaterial(1f, .5f, 1f, 0f)),
            () => drum = scene.Sphere(drumAt, .1f, 1f, new LawMaterial(1f, .5f, 1f, 0f), Vector3.Zero, new(0f, 0f, 40f), 0f, 0f),
            () => sphere = scene.Sphere(new(0f, .1f + .05f + .02f, 0f), .05f, .1f, new LawMaterial(.5f, .5f, 1f, 0f), new(0f, -1f, 0f),
                Vector3.Zero, 0f, 0f),
            () => battery = scene.StaticBox(new(3f, 0f, 0f), new(.1f)));
        scene.DeclareMassFrame(drum, new(.1f));
        var shaft = scene.Revolute(carrier, drum, new(Vector3.Transform(drumAt, Quaternion.Conjugate(upward)), Quaternion.Conjugate(upward)),
            ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.DrivenSurface(carrier, shaft, Vector3.UnitY, .1f);
        scene.RevoluteDrive(shaft, 40f, 20f, 40f);
        scene.Consumer(carrier, scene.Source(battery, power: 600f), SupplyConsumer.Revolute(shaft));
        var world = scene.Admit();
        var end = world.Step(world.TicksPerSecond / 10, supplied: true);
        var leaving = end[sphere].Velocity;
        output.WriteLine($"belt bounce (reversed {reversed}): the sphere leaves at {leaving.Y:F4} m/s along the normal and " +
            $"{leaving.X:F4} m/s along the belt; the drum turns at {end[drum].Angular.Z:F4} rad/s");
        const float along = -4f / (1f + .1f * .05f * .05f / 1e-4f);
        Assert.True(MathF.Abs(leaving.Y - .5f) <= .005f, $"the sphere left the belt at {leaving.Y:F4} m/s along the normal, not 0.5 m/s");
        Assert.True(MathF.Abs(leaving.X - along) <= .1f * -along,
            $"the sphere left at {leaving.X:F4} m/s along the belt, not the {along:F4} m/s its contact point sticking at the belt's speed gives");
    }

    // :4633, the kick grip. Zero gravity: a 1 kg solid sphere of radius 0.1 m (rolling resistance 0) moving at 2 m/s along −y and 4 m/s
    // along x, no spin, admitted touching the top face of a static release owner (a box 2 × 0.2 × 0.4 m, top at y = 0), 0.5 mm into it,
    // deeper than s_slop (0.2 mm), so its contact is a touching one whose Relax stops the whole 2 m/s approach with 2 N·s, as the story
    // states; the owner's ContactWork names it (target 4 m/s, a full 50 J store, admission speed 0.5 m/s, the minimum cooldown); pair
    // e = 0 (the sphere's 0 times the owner's 1), μ = 0.15 (both sides), bounce threshold 0.5 m/s. Why touching: from an open gap the
    // closing substep's speculative row (J·v ≥ −s/h) admits the release with part of the approach unstopped, and at e = 0 the Kick row
    // reverses that approach too, so its charge λ·J·v_after includes that impact's dissipation (Multi-Domain §1, release unit; this sphere
    // admitted 20 mm above the face is charged 22.78 J, leaving at the same 4 m/s and 3.1 m/s); the case starts touching so that it tests
    // the grip and the 16 J the story derives (coordinator ruling of 13 December 2026, run log E46). Read 0.1 s into the Run: the release
    // fired and was paid; the sphere leaves at 4 m/s along the normal (within 1 %, 0.04 m/s; failure: no kick, 0 m/s) and 3.1 m/s along
    // the face (within 1 %, 0.031 m/s; failure: a kick with no grip, 3.7 m/s, or gripping by Relax's 2 N·s, 3.4 m/s), its store charged
    // m·v_t·(v_t − v_bounce) = 1 kg × 4 m/s × 4 m/s = 16 J (within 2 %, 0.32 J; failure: a store paying for friction's share or for no
    // kick). Control, μ = 0 (the sphere's friction 0, one cause): it keeps its 4 m/s along the face, with the same kick and charge
    // (failure the control catches: a kick slowing a frictionless slide, which the positive row cannot tell from its grip). Open-gap
    // variant, the same μ = 0.15 rig admitted 20 mm above the face: the release is still paid and the sphere leaves at the same 4 m/s
    // and 3.1 m/s (within 1 % each), charged at least the touching rig's 16 J less its 2 % tolerance, 15.68 J, since the charge then
    // includes the impact's dissipation and never falls short of the launch's work (Multi-Domain §1, release unit; failure: an open-gap
    // landing launching weaker or slower, or charged less than the work it delivers). Its exact charge depends on where in a substep the
    // landing closes and is not pinned, but it is bounded above: with zero gravity, an approach of 2 m/s and e = 0, the Kick row's
    // impulse reverses at most the whole approach and adds the target, λ ≤ m·(v_t + 2 m/s) = 6 N·s, so its charge λ·v_t is at most
    // 24 J, asserted within the story's 2 % (failure excluded: a charge beyond any work the kick could do, a store drained by more
    // than the launch and the impact together). One declaration order: the sphere is the only dynamic body and its only pair is with
    // the owner, so the order cannot reach the outcome.
    [Theory]
    [InlineData(.15f, 3.1f, false)]
    [InlineData(0f, 4f, false)]
    [InlineData(.15f, 3.1f, true)]
    public void AKickGripsByItsOwnImpulse(float friction, float along, bool openGap)
    {
        var scene = new LawScene(bench: false);
        var owner = scene.StaticBox(new(0f, -.1f, 0f), new(1f, .1f, .2f), material: new LawMaterial(1f, .5f, .15f, 0f));
        var sphere = scene.Sphere(new(0f, openGap ? .1f + .02f : .1f - .0005f, 0f), .1f, 1f, new LawMaterial(0f, .5f, friction, 0f),
            new(4f, -2f, 0f), Vector3.Zero, 0f, 0f);
        var work = scene.ContactWork(owner, new(BodyTargetKind.NamedBody, sphere), 4f, 50f, .5f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var world = scene.Admit();
        ContactWorkOccurrence? hit = null;
        var end = world.Step(world.TicksPerSecond / 10, (_, state) =>
        {
            foreach (var (_, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence != 0) hit ??= occurrence;
        });
        var leaving = end[sphere].Velocity;
        var charge = 50f - Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), store => store.Id == scene.StoreOf(work)).Energy.Value;
        output.WriteLine($"kick grip (μ {friction}, open gap {openGap}): {hit?.Effect}; leaves at {leaving.Y:F4} m/s " +
            $"along the normal and {leaving.X:F4} m/s along the face, charged {charge:F4} J");
        Assert.True(hit is { Effect: ContactWorkEffect.Paid }, $"the release did not fire and get paid: {hit?.Effect}");
        Assert.True(MathF.Abs(leaving.Y - 4f) <= .04f, $"the sphere left at {leaving.Y:F4} m/s along the normal, not 4 m/s");
        Assert.True(MathF.Abs(leaving.X - along) <= .01f * along, $"the sphere left at {leaving.X:F4} m/s along the face, not {along} m/s");
        if (openGap)
        {
            Assert.True(charge >= 16f * .98f, $"the open-gap release was charged {charge:F4} J, less than the launch's 16 J");
            Assert.True(charge <= 24f * 1.02f, $"the open-gap release was charged {charge:F4} J, more than the 24 J any kick could do");
        }
        else Assert.True(MathF.Abs(charge - 16f) <= .32f, $"the store was charged {charge:F4} J, not 16 J");
    }

    // :4652, a bounce shared through a non-bouncing contact keeps its group's starting energy and no more (Physics Core §5.6 item 4: the
    // group's kinetic energy after PostBounce is capped at max(E_relaxed, E_start + W_Relax) + W_PostBounce, the group closing over the
    // exact rows between its bodies). Zero gravity, μ = 0: a 1 kg sphere L of radius 0.1 m admitted 0.5 mm into a static floor (top
    // y = 0), deeper than s_slop, moving at 1 m/s into it, so Relax stops it (E_relaxed = 0); a 3 kg sphere H of radius 0.1 m at rest on
    // top of L, touching it (gap 0). Pair restitutions (product, Physics Core §6): L–floor 1 × 1 = 1, bounce threshold 0.5 m/s; L–H
    // 1 × 0 = 0, a non-bouncing contact. No drive or release, so W_Relax = W_PostBounce = 0 and the cap is E_start, L's 0.5 J. Predicted:
    // PostBounce sends L up at its 1 m/s target, and the L–H row, J·v ≥ −s_slop/h = −0.096 m/s, carries H up with it at about 0.904 m/s
    // (1.73 J); the cap scales the pass by about 0.538, L to 0.538 and H to 0.487 m/s (0.50 J); L, the faster, then closes on H without
    // bouncing, so both move on at about 0.50 m/s (momentum 2.0 kg·m/s over 4 kg), 0.50 J. Read 0.1 s into the Run: both spheres move
    // away from the floor, and the two spheres' kinetic energy is 0.5 J within 0.1 J. Failures excluded: a cap without E_start
    // (max(E_relaxed, W_Relax) + W_PostBounce = 0), which stops the bounce, both at rest and 0 J; a bounce left uncapped through the
    // non-bouncing contact, both at about 0.93 m/s after they meet, 1.72 J; 0.1 J is inside half the smaller 0.5 J gap. The two
    // spheres share one island, so the case runs in both declaration orders.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABounceSharedThroughANonBouncingContactKeepsItsGroupsStartingEnergyAndNoMore(bool reversed)
    {
        const float radius = .1f, depth = .0005f, light = 1f, heavy = 3f;
        var scene = new LawScene(bench: false);
        GpuBodyId l = default, h = default;
        LawScene.InOrder(reversed,
            () => scene.StaticBox(new(0f, -.5f, 0f), new(1f, .5f, 1f), material: new LawMaterial(1f, .5f, 0f, 0f)),
            () => l = scene.Sphere(new(0f, radius - depth, 0f), radius, light, new LawMaterial(1f, .5f, 0f, 0f), new(0f, -1f, 0f),
                Vector3.Zero, 0f, 0f),
            () => h = scene.Sphere(new(0f, 3f * radius - depth, 0f), radius, heavy, new LawMaterial(0f, .5f, 0f, 0f), Vector3.Zero,
                Vector3.Zero, 0f, 0f));
        var world = scene.Admit();
        var end = world.Step(world.TicksPerSecond / 10);
        var (vl, vh) = (end[l].Velocity, end[h].Velocity);
        var energy = .5f * light * vl.LengthSquared() + .5f * heavy * vh.LengthSquared();
        output.WriteLine($"shared bounce (reversed {reversed}): L leaves at {vl.Y:F4} m/s, H at {vh.Y:F4} m/s; kinetic energy {energy:F4} J");
        Assert.True(vl.Y > 0f && vh.Y > 0f, $"the spheres did not bounce: L at {vl.Y:F4} m/s, H at {vh.Y:F4} m/s");
        Assert.True(MathF.Abs(energy - .5f) <= .1f, $"the bounce left {energy:F4} J, not the group's starting 0.5 J");
    }

    // :4640, the struck group. Gravity on: 1 kg spheres of radius 0.1 m resting on a static floor (top y = 0; μ = 0, rolling 0, e = 0):
    // B at the origin, C 0.3 m from B across the strike line (along z), joined to B by a Continuous Revolute whose axis is vertical
    // (each frame's local z turned onto world y) at the midpoint of their centres, and A 50 mm behind B on the strike line (x) moving at
    // 2 m/s toward it; every sphere's restitution is √0.9, so every sphere pair's is 0.9 (product restitution, Physics Core §6), bounce
    // threshold 0.5 m/s, μ 0, rolling 0. With D, a fourth sphere on the strike line beyond B, its centre 0.202 m from B's (a 2 mm gap).
    // On every tick from the tick before the strike (the tick of the Run's first PostBounce pass) to 0.1 s (12 ticks) after it, the
    // spheres' summed horizontal momentum is (2, 0) kg·m/s within 1 % (0.02 kg·m/s; failure: a struck group moving off faster or slower
    // than the strike gives, or with D a neighbour held fixed, so the strike's momentum is lost). With D, on the strike substep the B–D
    // speculative contact row ends with J·v ≥ −s/h − ε_v, s its gap at the substep's start (from the captured centres) + s_slop (0.2 mm,
    // Physics Core §5.5), ε_v = 10⁻⁴ m/s (Solver Annex), so B closes no more than that gap in the substep (failure: D solved outside
    // B's group, B driving into it at about its 1.9 m/s strike speed against a law of about −1.06 m/s). Read through the solver kernel
    // test interface, since a row's J·v is no committed read: the row's Jacobian from the strike substep's captured view
    // (engine.RowAssembled, RowCapture.From) and that substep's committed velocities, the next substep's captured view less its gravity
    // (the group's kinetic energy there, written to the output, is below its 2 J start, so the energy cap left PostBounce's velocities
    // as committed).
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AStruckGroupKeepsItsMomentumAndHoldsNoNeighbourFixed(bool withD, bool reversed)
    {
        const float radius = .1f, slop = 2e-4f, residual = 1e-4f;
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(MathF.Sqrt(.9f), .5f, 0f, 0f);
        GpuBodyId Ball(Vector3 at, Vector3 velocity) => scene.Sphere(at, radius, 1f, material, velocity, Vector3.Zero, 0f, LawScene.Gravity);
        GpuBodyId a = default, b = default, c = default, d = default;
        var declarations = new List<Action>
        {
            () => scene.StaticBox(new(0f, -.5f, 0f), new(3f, .5f, 3f), material: new LawMaterial(0f, .5f, 0f, 0f)),
            () => a = Ball(new(-.25f, radius, 0f), new(2f, 0f, 0f)),
            () => b = Ball(new(0f, radius, 0f), Vector3.Zero),
            () => c = Ball(new(0f, radius, .3f), Vector3.Zero),
        };
        if (withD) declarations.Add(() => d = Ball(new(.202f, radius, 0f), Vector3.Zero));
        LawScene.InOrder(reversed, [.. declarations]);
        var vertical = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
        scene.Revolute(b, c, new(new(0f, 0f, .15f), vertical), new(new(0f, 0f, -.15f), vertical), -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        var world = scene.Admit();
        GpuBodyId[] spheres = withD ? [a, b, c, d] : [a, b, c];
        var slotB = world.Scene.Layout.GetBodySlot(b);
        var slotD = withD ? world.Scene.Layout.GetBodySlot(d) : -1;
        WorkshopPhysicsEngine engine = null!;
        var captures = new List<(int Tick, int Substep, RowCapture View, float Gap)>();
        var ticks = 0;
        Action<int, RowTable, RowBodyTable> assembled = (substep, table, bodies) =>
        {
            if (!withD) return;
            var dynamic = engine.CapturedSources.DynamicBodies;
            var gap = Vector3.Distance(dynamic.Single(body => body.BodySlot == slotB).CentreOfMass,
                dynamic.Single(body => body.BodySlot == slotD).CentreOfMass) - 2f * radius;
            captures.Add((ticks + 1, substep, RowCapture.From(engine, table, bodies), gap));
        };
        var momenta = new List<Vector2>();
        (int Tick, int Substep)? strike = null;
        var run = 3 * world.TicksPerSecond / 10;
        world.Step(run, (tick, state) =>
        {
            ticks = tick;
            momenta.Add(spheres.Aggregate(Vector2.Zero, (sum, s) => sum + 1f * new Vector2(state[s].Velocity.X, state[s].Velocity.Z)));
            foreach (var solve in engine.RowDiagnostics.Solves)
                if (strike is null && solve.Pass == SolverPass.PostBounce) strike = (tick, solve.Substep);
        }, prepare: e => { engine = e; e.RowAssembled = assembled; });
        Assert.True(strike is { } s0 && s0.Tick >= 2 && s0.Tick + world.TicksPerSecond / 10 <= run,
            $"guard: the strike's PostBounce pass came at {strike}, outside the observed window");
        var (strikeTick, strikeSubstep) = strike!.Value;
        var window = momenta.Skip(strikeTick - 2).Take(world.TicksPerSecond / 10 + 2).ToArray();
        var worst = window.Max(p => Vector2.Distance(p, new(2f, 0f)));
        output.WriteLine($"struck group (D {withD}, reversed {reversed}): strike at tick {strikeTick} substep {strikeSubstep}; summed " +
            $"horizontal momentum {string.Join(", ", window.Select(p => $"({p.X:F4}, {p.Y:F4})"))} kg·m/s, worst {worst:F5} from (2, 0)");
        Assert.True(worst <= .02f, $"the summed horizontal momentum strayed {worst:F5} kg·m/s from (2, 0) kg·m/s");
        if (!withD) return;
        var at = captures.FindIndex(x => x.Tick == strikeTick && x.Substep == strikeSubstep);
        var (_, _, view, gap) = captures[at];
        var next = captures[at + 1].View.Bodies;
        Vector3 Velocity(uint handle) => next.Velocity[next.IndexOf(handle)] - new Vector3(0f, LawScene.Gravity * Step, 0f);
        Vector3 Spin(uint handle) => next.Spin[next.IndexOf(handle)];
        var table = view.Table;
        var pair = new HashSet<uint> { (uint)slotB, (uint)slotD };
        var rows = Enumerable.Range(0, table.Count).Where(r => table.Key[r].Family == RowFamily.ContactNormal &&
            pair.SetEquals(Enumerable.Range(table.EntryStart[r], table.EntryCount[r]).Select(e => table.EntryBody[e]))).ToArray();
        Assert.True(rows.Length > 0, "guard: the strike substep holds no B–D contact row");
        var energy = spheres.Select(sphere => (uint)world.Scene.Layout.GetBodySlot(sphere)).Sum(h => .5f * 1f * Velocity(h).LengthSquared());
        var bound = -(gap + slop) / Step - residual;
        foreach (var r in rows)
        {
            var jv = 0f;
            for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
                jv += Vector3.Dot(table.EntryTranslation[e], Velocity(table.EntryBody[e])) +
                    Vector3.Dot(table.EntryAngular[e], Spin(table.EntryBody[e]));
            output.WriteLine($"  B–D row: gap {gap * 1000:F4} mm, J·v {jv:F5} m/s against −s/h − ε_v = {bound:F5} m/s; translational " +
                $"kinetic energy after the strike {energy:F4} J");
            Assert.True(jv >= bound, $"the B–D row ends the strike substep at J·v = {jv:F5} m/s, below −s/h − ε_v = {bound:F5} m/s");
        }
    }
}
