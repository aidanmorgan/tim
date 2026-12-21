using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

/// <summary>
/// The Simulation worker's own reliable-read accounting (Story 9A.3). Every published read advances the published counter, and
/// each browser receipt is matched here, never in script. Receipts are cumulative: the worker coalesces an unposted ordinary read
/// into a newer one, and posts reads in publication order, so a receipt for publication P retires every read up to P. The ledger
/// is never cleared, so a receipt in flight across a Reset still retires its read. Two counters bound its state
/// (retired &lt; P ≤ published), so withheld receipts never grow memory, and nothing here stops a run (ENGINE-ONE-WAY-INSTALL D3);
/// the worker byte-matches each receipt against its posted flight before it reaches the ledger.
/// </summary>
public sealed class WorkshopReliableReadLedger : IReliableReadLedger
{
    private readonly RuntimeSessionId _session;
    private PublicationSequence _published, _retired;

    public WorkshopReliableReadLedger(RuntimeSessionId session)
    {
        session.Validate();
        _session = session;
    }

    /// <summary>Every published read has been receipted.</summary>
    public bool Idle => _retired == _published;

    public void Publish(PublicationSequence publication)
    {
        if (publication.Value <= _published.Value)
            throw new ArgumentException($"Publication {publication.Value} does not follow publication {_published.Value}.");
        _published = publication;
    }

    /// <summary>Matches one browser receipt and retires every read up to its publication; a mismatch is a typed rejection that
    /// retires nothing.</summary>
    public PublicationSequence Receipt(ReadOnlySpan<byte> receipt)
    {
        if (receipt.Length != WorkshopClockWire.ReceiptBytes)
            throw new ReadReceiptRejectedException(ReadReceiptRejection.Malformed,
                $"A read receipt is {WorkshopClockWire.ReceiptBytes} bytes, not {receipt.Length}.");
        var session = new RuntimeSessionId(BinaryPrimitives.ReadUInt64LittleEndian(receipt),
            BinaryPrimitives.ReadUInt64LittleEndian(receipt[8..]));
        if (session != _session)
            throw new ReadReceiptRejectedException(ReadReceiptRejection.WrongSession, "A read receipt names another runtime session.");
        var publication = new PublicationSequence(BinaryPrimitives.ReadUInt64LittleEndian(receipt[RuntimeSessionId.ByteLength..]));
        if (publication.Value > _published.Value)
            throw new ReadReceiptRejectedException(ReadReceiptRejection.Unpublished,
                $"Publication {publication.Value} is receipted, but the last published is {_published.Value}.");
        if (publication.Value <= _retired.Value)
            throw new ReadReceiptRejectedException(ReadReceiptRejection.Retired,
                $"Publication {publication.Value} is receipted, but publication {_retired.Value} is already retired.");
        _retired = publication;
        return publication;
    }
}
