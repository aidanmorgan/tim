using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A tube part's mouth as a test reads it, in Godot's scene types: its snap socket's id, pose and bore.</summary>
internal readonly record struct TubeMouth(LocalSnapSocketId Id, Godot.Vector3 Position, Godot.Quaternion Rotation, float BoreRadius);

/// <summary>The tube family's two declared snap sockets, <c>start</c> and <c>end</c>, as the tests name them.</summary>
internal static class TubeMouths
{
    public static readonly LocalSnapSocketId Start = new("start");
    public static readonly LocalSnapSocketId End = new("end");

    /// <summary>The part's one socket <paramref name="id"/> at <paramref name="parameters"/>.</summary>
    public static TubeMouth Of(PartDefinition definition, LocalSnapSocketId id, InstanceParameterCollection? parameters = null)
    {
        var socket = Assert.Single(definition.Sockets(parameters), socket => socket.Id == id);
        return new(socket.Id, new(socket.Position.X, socket.Position.Y, socket.Position.Z),
            new(socket.Rotation.X, socket.Rotation.Y, socket.Rotation.Z, socket.Rotation.W), socket.BoreRadius);
    }

    /// <summary>The bores the entry's scene states at its sockets, in locator order.</summary>
    public static IEnumerable<float> Bores(BundleEntry entry) => entry.SnapSockets?.SocketLocators.Select(locator => locator.BoreRadius) ?? [];
}
