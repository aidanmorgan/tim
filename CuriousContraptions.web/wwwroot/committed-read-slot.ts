// ENGINE-ONE-WAY-INSTALL D5: the one-way latest-read slot. The Simulation worker (the only writer) stores its newest committed read; the
// Animation worker (the only reader) copies it in its Service turn. No read is posted per publication and nothing flows back, so a
// throttled reader holds one read, never a queue. Interim hand layout until ENGINE-WIRE-ABI moves the Animation worker onto the shared
// feed; no C# code reads it.
//
// Layout, in 32-bit words: sequence (odd while the writer is storing), payload length in bytes, publication low, publication high, then
// the payload packed little-endian, four bytes a word. Every access is one atomic whole-word load or store: the writer makes the sequence
// odd, stores the length, publication and payload words, then makes it even; the reader keeps a copy only when the sequence was even and
// unchanged across its loads. A torn copy is dropped and the next turn reads again.
//
// The slot grows geometrically when a read outgrows it. Growth allocates a new buffer and posts it to the reader as
// `{ committedReadSlot }`; the reader replaces its reference. The buffer leaves this module only inside that message.
const SEQUENCE_WORD = 0;
const LENGTH_WORD = 1;
const PUBLICATION_LOW_WORD = 2;
const PUBLICATION_HIGH_WORD = 3;
const HEADER_WORDS = 4;
const INITIAL_PAYLOAD_BYTES = 1024;
const READ_IDENTITY_BYTES = 24;           // session (16 bytes), then the publication
const READ_IDENTITY_PUBLICATION_OFFSET = 16;

export interface CommittedRead { bytes: Uint8Array<ArrayBuffer>; publication: bigint; }
export interface CommittedReadSlotRecipient { postMessage(message: { committedReadSlot: SharedArrayBuffer }): void; }

/** The publication a physical read's 24-byte receipt identity carries (unsigned little-endian at byte 16). */
export function readIdentityPublication(identity: Uint8Array): bigint {
    if (identity.length !== READ_IDENTITY_BYTES) throw new Error('A physical read requires its 24-byte receipt identity.');
    return new DataView(identity.buffer, identity.byteOffset, identity.byteLength).getBigUint64(READ_IDENTITY_PUBLICATION_OFFSET, true);
}

function allocate(payloadBytes: number) {
    return new Int32Array(new SharedArrayBuffer((HEADER_WORDS + Math.ceil(payloadBytes / 4)) * 4));
}

function payloadCapacity(words: Int32Array<SharedArrayBuffer>) { return (words.length - HEADER_WORDS) * 4; }

function storedPublication(words: Int32Array<SharedArrayBuffer>) {
    return BigInt(Atomics.load(words, PUBLICATION_LOW_WORD) >>> 0) | BigInt(Atomics.load(words, PUBLICATION_HIGH_WORD) >>> 0) << 32n;
}

export class CommittedReadSlotWriter {
    #words = allocate(INITIAL_PAYLOAD_BYTES);
    #recipient: CommittedReadSlotRecipient | undefined;

    /** The bytes the slot retains: one buffer, whatever the number of reads written. */
    get retainedBytes() { return this.#words.buffer.byteLength; }

    /** Posts the slot to its one reader; a grown slot is posted to the same reader. */
    attach(recipient: CommittedReadSlotRecipient) {
        if (this.#recipient) throw new Error('The committed read slot already has its reader.');
        this.#recipient = recipient;
        recipient.postMessage({ committedReadSlot: this.#words.buffer });
    }

    detach() { this.#recipient = undefined; }

    /** Replaces the slot's read with `bytes`. Publications are the managed host's to order: the reader offers only a publication
     * after the last one it offered, and the Animation host supersedes any that does not follow its adopted read. */
    write(bytes: Uint8Array, publication: bigint) {
        let grown = false;
        if (bytes.length > payloadCapacity(this.#words)) {
            let capacity = payloadCapacity(this.#words);
            while (capacity < bytes.length) capacity *= 2;
            this.#words = allocate(capacity);
            grown = true;
        }
        const words = this.#words;
        const sequence = Atomics.load(words, SEQUENCE_WORD);
        Atomics.store(words, SEQUENCE_WORD, sequence + 1);
        Atomics.store(words, LENGTH_WORD, bytes.length);
        Atomics.store(words, PUBLICATION_LOW_WORD, Number(publication & 0xffffffffn) | 0);
        Atomics.store(words, PUBLICATION_HIGH_WORD, Number(publication >> 32n) | 0);
        for (let offset = 0; offset < bytes.length; offset += 4)
            Atomics.store(words, HEADER_WORDS + offset / 4, (bytes[offset] ?? 0) | (bytes[offset + 1] ?? 0) << 8 |
                (bytes[offset + 2] ?? 0) << 16 | (bytes[offset + 3] ?? 0) << 24);
        Atomics.store(words, SEQUENCE_WORD, sequence + 2);
        if (grown) this.#recipient?.postMessage({ committedReadSlot: words.buffer });
    }
}

export class CommittedReadSlotReader {
    #words: Int32Array<SharedArrayBuffer> | undefined;

    /** Adopts the slot the writer posted, replacing any earlier one. */
    attach(buffer: SharedArrayBuffer) {
        if (!(buffer instanceof SharedArrayBuffer) || buffer.byteLength <= HEADER_WORDS * 4 || buffer.byteLength % 4 !== 0)
            throw new Error('A committed read slot must be shared.');
        this.#words = new Int32Array(buffer);
    }

    /** A copy of the slot's read when its publication is after `after`; otherwise, or when the copy was torn, nothing, and the next
     * turn reads again. */
    newest(after: bigint): CommittedRead | undefined {
        const words = this.#words;
        if (!words) return undefined;
        const sequence = Atomics.load(words, SEQUENCE_WORD);
        if ((sequence & 1) !== 0) return undefined;
        const length = Atomics.load(words, LENGTH_WORD);
        const publication = storedPublication(words);
        if (publication <= after || length <= 0 || length > payloadCapacity(words)) return undefined;
        const bytes = new Uint8Array(length);
        for (let offset = 0; offset < length; offset += 4) {
            const word = Atomics.load(words, HEADER_WORDS + offset / 4);
            for (let index = 0; index < 4 && offset + index < length; index++) bytes[offset + index] = word >>> (8 * index) & 0xff;
        }
        return Atomics.load(words, SEQUENCE_WORD) === sequence ? { bytes, publication } : undefined;
    }
}
