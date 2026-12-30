using System;
using System.Collections.Immutable;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Which tools for connections there are here, which one the player has taken, and the strand in hand.</summary>
internal sealed class ConnectionTools
{
    public ImmutableArray<WorkshopConnectionDomain> Shown { get; private set; } = [];
    public WorkshopConnectionDomain? Taken { get; private set; }
    /// <summary>The point where the strand in hand begins.</summary>
    public ConnectionEnd? Held { get; private set; }
    /// <summary>The part whose points show their names, because the player has to choose between them.</summary>
    public GpuBodyId? Named { get; private set; }

    /// <summary>Another machine brings its own tools, and none is taken.</summary>
    public void Offer(ImmutableArray<WorkshopConnectionDomain> shown)
    {
        PutAway();
        Shown = shown;
    }

    public void Take(WorkshopConnectionDomain domain)
    {
        if (!Shown.Contains(domain)) throw new ArgumentOutOfRangeException(nameof(domain));
        LetGo();
        Taken = domain;
    }

    /// <summary>Takes a strand in hand that begins at this point.</summary>
    public void Hold(ConnectionEnd start)
    {
        if (Taken is null) throw new InvalidOperationException("A strand needs its tool.");
        (Held, Named) = (start, null);
    }

    public void Name(GpuBodyId part) => Named = part;

    /// <summary>Puts the strand away. The tool stays.</summary>
    public void LetGo() => (Held, Named) = (null, null);

    public void PutAway()
    {
        LetGo();
        Taken = null;
    }
}
