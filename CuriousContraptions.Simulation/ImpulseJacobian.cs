using System;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>The linear and angular parts of one row on the one or two bodies it acts on.</summary>
internal readonly ref struct ImpulseJacobian
{
    private readonly SimBody _a;
    private readonly SimBody? _b;
    private readonly Vector3 _la, _aa, _lb, _ab;
    public int Count { get; }
    public ImpulseJacobian(SimBody a, Vector3 linear, Vector3 angular)
    { _a = a; _la = linear; _aa = angular; Count = 1; }
    public ImpulseJacobian(SimBody a, Vector3 la, Vector3 aa, SimBody b, Vector3 lb, Vector3 ab)
    { _a = a; _la = la; _aa = aa; _b = b; _lb = lb; _ab = ab; Count = 2; }

    public void Get(int index, out SimBody body, out Vector3 linear, out Vector3 angular)
    {
        body = index == 0 ? _a : _b!;
        linear = index == 0 ? _la : _lb;
        angular = index == 0 ? _aa : _ab;
    }

    public static float Coupling(in ImpulseJacobian a, in ImpulseJacobian b)
    {
        var result = 0f;
        for (var i = 0; i < a.Count; i++)
        {
            a.Get(i, out var body, out var linear, out var angular);
            if (body.Motion != RigidMotionKind.Dynamic) continue;
            for (var j = 0; j < b.Count; j++)
            {
                b.Get(j, out var other, out var otherLinear, out var otherAngular);
                if (other != body) continue;
                result += body.InvMass * Vector3.Dot(linear, otherLinear)
                    + WorkshopCollisionKernels.InverseInertiaCoupling(body, angular, otherAngular);
            }
        }
        return result;
    }

    public void Apply(float impulse)
    {
        for (var i = 0; i < Count; i++)
        {
            Get(i, out var body, out var linear, out var angular);
            ConstraintBodyImpulse.ApplyBodyImpulse(body, linear, angular, impulse);
        }
    }

    /// <summary>Applies a contact impulse and adds it to each dynamic body's open accepted-work window (linear impulse and angular
    /// impulse about the centre of mass). Work is credited once, when the window closes, against the window's start and end rates.</summary>
    public void ApplyContact(float impulse)
    {
        if (impulse == 0f) return;
        Apply(impulse);
        for (var i = 0; i < Count; i++)
        {
            Get(i, out var body, out var linear, out var angular);
            if (body.Motion != RigidMotionKind.Dynamic) continue;
            body.WindowContactTranslationalImpulse += linear * impulse;
            body.WindowContactAngularImpulse += angular * impulse;
        }
    }
}
