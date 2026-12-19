using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

public sealed class WorkshopContactBlockTests
{
    public enum SupportShape { Cap, Face, NarrowFace, Line, Point }

    public static TheoryData<SupportShape, float, float, float, SimulationCadence> Supports()
    {
        var data = new TheoryData<SupportShape, float, float, float, SimulationCadence>();
        foreach (var shape in Enum.GetValues<SupportShape>())
            foreach (var radius in new[] { .1f, .4f })
                foreach (var mass in new[] { .25f, 8f })
                    foreach (var drop in new[] { 0f, .002f })
                        foreach (var cadence in new[] { SimulationCadence.Hz60, SimulationCadence.Hz120, SimulationCadence.Hz240 })
                            data.Add(shape, radius, mass, drop, cadence);
        return data;
    }

    /// <summary>All contact dimensions, including a nearly dependent narrow face, carry their declared weight: during impact the body
    /// stays above its support, and after four seconds' settling, on every tick of the next six seconds, it rests within Physics Core
    /// §7 Resting Penetration (1/512 m) of its rest height, drifts horizontally no more than §7 Creep's 2 mm from its 4 s pose, and
    /// turns no point at its scale by more than those 2 mm.</summary>
    [Theory]
    [MemberData(nameof(Supports))]
    public void FlatSupportedBodiesCarryTheirWeightAcrossScales(SupportShape shape, float radius, float mass, float drop, SimulationCadence cadence)
    {
        var scene = new LawScene();
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        // The narrow face is a nearly dependent footprint, a hundredth as deep as it is wide; at radius 0.1 m that hundredth (1 mm) is
        // below the thinnest admitted solid, so its half-depth takes the half-extent floor, 1/512 m, still about 51 times narrower than
        // the face is wide (Physics Core §3.1, Thinnest Admitted Solid: the 1/512 m half-extent floor).
        var half = new Vector3(radius, .1f,
            shape == SupportShape.NarrowFace ? MathF.Max(radius / 100f, 1f / 512) : radius);
        var restHeight = shape is SupportShape.Line or SupportShape.Point ? radius : .1f;
        var position = new Vector3(0, LawScene.BenchY + restHeight + drop, 0);
        var rotation = shape == SupportShape.Line
            ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2) : Quaternion.Identity;
        var id = shape switch
        {
            SupportShape.Cap or SupportShape.Line => scene.Cylinder(position, radius, .1f, mass, material, rotation),
            SupportShape.Face or SupportShape.NarrowFace => scene.Box(position, half, mass, material),
            SupportShape.Point => scene.Sphere(position, radius, mass, material, default, default, 0f, LawScene.Gravity),
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        var world = scene.Admit(cadence);
        var reference = world.Initial(id);
        var axes = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
        var ticks = 0;
        world.Step(10 * world.TicksPerSecond, (tick, state) =>
        {
            ticks++;
            var body = state[id];
            Assert.True(float.IsFinite(body.Position.Y) && double.IsFinite(body.Speed) && double.IsFinite(body.Spin));
            // During impact, penetration is measured along the support normal, not the unrelated narrow lateral footprint. failure:
            // the body falls through its support → a drop of its whole rest height (at least 0.1 m) or more; correct: above the support,
            // sunk under §7 Temporary Penetration's 5 mm; 5 % of its 2 × rest-height thickness (a tenth of its rest height) sits inside
            // the half-gap.
            var transientClearance = .05f * (2f * restHeight);
            Assert.True(body.Position.Y >= LawScene.BenchY + restHeight - transientClearance,
                $"tick {tick}: support height {body.Position.Y}, expected at least {LawScene.BenchY + restHeight - transientClearance}");
            if (tick == 4 * world.TicksPerSecond) reference = body;
            if (tick < 4 * world.TicksPerSecond) return;
            // Resting depth and lift within §7 Resting Penetration, δ_rest = 1/512 m. failure: support lost → a drop of 0.1 m or more;
            // correct 0.
            Assert.InRange(body.Position.Y, LawScene.BenchY + restHeight - 1f / 512, LawScene.BenchY + restHeight + 1f / 512);
            // Horizontal drift from the 4 s pose over the 6 s window. Failure: a resting body walking out of a capture or sensor window,
            // which takes a drift of the smallest admitted capture margin, 1/64 m = 15.6 mm (Physics Core §7, Creep's derivation);
            // correct 0. §7 Creep's 2 mm per 60 s sits inside half that gap, 7.8 mm.
            var drift = new Vector2(body.Position.X - reference.Position.X, body.Position.Z - reference.Position.Z).Length();
            Assert.True(drift <= 2e-3f, $"tick {tick}: horizontal drift {drift} m from the 4 s pose");
            foreach (var axis in axes)
            {
                var turned = Vector3.Distance(Vector3.Transform(axis, body.Rotation),
                    Vector3.Transform(axis, reference.Rotation));
                // Turn from the 4 s pose, as the chord a point max(radius, 0.1 m) from the centre moves. Failure: the narrow face
                // toppling turns its vertical axis 90°, a chord of √2, moving that point at least 141 mm; a body rocking or spinning in
                // place moves it out of a capture window at 1/64 m = 15.6 mm; correct 0. The 2 mm Creep bound sits inside half the
                // smaller gap, 7.8 mm.
                Assert.True(turned * MathF.Max(radius, .1f) <= 2e-3f,
                    $"tick {tick}: axis {axis}, introduced angular displacement {turned}");
            }
        });
        Assert.Equal(10 * world.TicksPerSecond, ticks);
    }
}
