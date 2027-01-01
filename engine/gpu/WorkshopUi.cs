using System;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

/// <summary>The declared UI curves; the hint reveals from transparent, the goal label rests transparent until solved.</summary>
public sealed class WorkshopUiCurves : IWorkshopUiCurves
{
    public UiCurveDeclaration CurveFor(WorkshopUiTarget target) => target switch
    {
        WorkshopUiTarget.Hint => Hint,
        WorkshopUiTarget.Goal => Goal,
        WorkshopUiTarget.None or _ => throw new ArgumentException($"Undeclared UI target {target}.")
    };
    public UiCurveDeclaration Hint => new(WorkshopUiTarget.Hint, WorkshopUiFeedback.Control, AnimationCurve.SmoothStep, .16f, 1);
    public UiCurveDeclaration Goal => new(WorkshopUiTarget.Goal, WorkshopUiFeedback.Goal, AnimationCurve.Linear, 1, 0);
}
