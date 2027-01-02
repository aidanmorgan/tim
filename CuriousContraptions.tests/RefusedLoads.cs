using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Everything that can refuse a machine of the list. A save that cannot be read is not in it. Linked into tools/CodeGate.Tests.</summary>
internal static class RefusedLoads
{
    public static IEnumerable<Exception> All(string message) => Enum.GetValues<WorkshopEditRejection>()
        .Where(reason => reason != WorkshopEditRejection.None).Select(reason => new WorkshopEditRejectedException(reason, message));
}
