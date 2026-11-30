using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Abstractions.Signal;

/// <summary>Typed committed fields and occurrences supported by each reusable signal operation.</summary>
public static class SignalObservationRules
{
    public static bool Supports(SignalNodeKind kind, TimerElapsedSignal elapsed, PresentationDriver driver, SimulationEventKind occurrence)
    {
        var route = PresentationDriverRules.Route(driver);
        if (route is null) return false;
        if (route.IsEvent) return Emits(kind, elapsed, occurrence);
        return (route.RequiredReferences(occurrence) & PresentationReference.Signal) != 0 &&
            (route.SignalKind is not { } required || kind == required);
    }

    public static bool Emits(SignalNodeKind kind, TimerElapsedSignal elapsed, SimulationEventKind occurrence) =>
        SimulationEvents.SignalSource(occurrence) && SignalDescriptorRoute.TryGet(kind, out var route) &&
        route.EventWhen(elapsed) == occurrence;
}
