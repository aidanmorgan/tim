// ENGINE-ONE-TICK: the ring of committed ticks. The Simulation worker is the only writer and stores every tick once, whole; the page and
// the Animation worker copy the ticks they need. Nothing is posted per tick and nothing flows back, so a slow reader costs nothing.
//
// Layout, in 32-bit words. Ring header: depth, payload words of a slot, the newest record's number, the writer's sign of work. Slot
// header: sequence (odd while the writer is storing), record number, the epoch of the world that the tick belongs to, the tick's number in
// that world, the number of the last message the writer had sent to the page before the tick, payload length in bytes. Then the payload,
// four bytes a word, little-endian. Record n lies in slot n mod depth. The writer numbers the records from 1 without a gap; 32 bits last
// for more than 200 days at 240 records a second.
//
// Every access is one atomic whole-word load or store: other accesses are not ordered against the sequence on every processor. A reader
// keeps a copy only when the sequence was even and unchanged and the slot still held the record it asked for.
const DEPTH_WORD = 0, PAYLOAD_WORDS_WORD = 1, NEWEST_WORD = 2, BEAT_WORD = 3, HEADER_WORDS = 4;
const SEQUENCE = 0, RECORD = 1, WORLD = 2, TICK = 3, MESSAGE = 4, LENGTH = 5, SLOT_HEADER_WORDS = 6;
const INITIAL_PAYLOAD_WORDS = 256;

/** What a slot's header says of its tick: the epoch of its world, its number there, and the last message sent to the page before it. */
export interface TickRecordHeader { world: number; tick: number; message: number; }
/** The header of a tick to be stored, and the depth of the ring that its tick rate needs. */
export interface TickRecordContext extends TickRecordHeader { depth: number; }
export interface TickRingRecipient { postMessage(message: { tickRing: SharedArrayBuffer }): void; }

type Words = Uint32Array<SharedArrayBuffer>;

function allocate(depth: number, payloadWords: number): Words {
    const words = new Uint32Array(new SharedArrayBuffer((HEADER_WORDS + depth * (SLOT_HEADER_WORDS + payloadWords)) * 4));
    words[DEPTH_WORD] = depth;
    words[PAYLOAD_WORDS_WORD] = payloadWords;
    return words;
}
function slotOf(words: Words, record: number) {
    return HEADER_WORDS + record % words[DEPTH_WORD] * (SLOT_HEADER_WORDS + words[PAYLOAD_WORDS_WORD]);
}

export class TickRingWriter {
    #words: Words;
    readonly #recipients: TickRingRecipient[] = [];

    constructor(depth: number) {
        if (!Number.isSafeInteger(depth) || depth < 2) throw new Error('A tick ring needs at least two slots.');
        this.#words = allocate(depth, INITIAL_PAYLOAD_WORDS);
    }

    /** The bytes the ring retains, whatever the number of records written. */
    get retainedBytes() { return this.#words.buffer.byteLength; }

    /** Posts the ring to a reader; a ring that replaces it is posted to the same readers. */
    attach(recipient: TickRingRecipient) {
        this.#recipients.push(recipient);
        recipient.postMessage({ tickRing: this.#words.buffer });
    }

    detach() { this.#recipients.length = 0; }

    /** Counts one sign of work. */
    beat() { Atomics.add(this.#words, BEAT_WORD, 1); }

    /** Makes room for records of `payloadBytes` at `depth`, or says that the memory for it is not there; the ring then stays as it was. */
    reserve(payloadBytes: number, depth: number) {
        try { this.#fit(Math.ceil(payloadBytes / 4), depth); return true; }
        catch (error) {
            if (error instanceof RangeError) return false;
            throw error;
        }
    }

    /** Stores the next record. */
    write(bytes: Uint8Array, { world, tick, message, depth }: TickRecordContext) {
        this.#fit(Math.ceil(bytes.length / 4), depth);
        const words = this.#words, record = words[NEWEST_WORD] + 1, slot = slotOf(words, record), payload = slot + SLOT_HEADER_WORDS;
        const sequence = Atomics.load(words, slot + SEQUENCE);
        Atomics.store(words, slot + SEQUENCE, sequence + 1);
        Atomics.store(words, slot + RECORD, record);
        Atomics.store(words, slot + WORLD, world);
        Atomics.store(words, slot + TICK, tick);
        Atomics.store(words, slot + MESSAGE, message);
        Atomics.store(words, slot + LENGTH, bytes.length);
        for (let offset = 0; offset < bytes.length; offset += 4)
            Atomics.store(words, payload + offset / 4, (bytes[offset] ?? 0) | (bytes[offset + 1] ?? 0) << 8 |
                (bytes[offset + 2] ?? 0) << 16 | (bytes[offset + 3] ?? 0) << 24);
        Atomics.store(words, slot + SEQUENCE, sequence + 2);
        Atomics.store(words, NEWEST_WORD, record);
    }

    /** Replaces the ring when a payload or the depth outgrows it, keeps every record that it still held, and posts it to the readers. */
    #fit(payloadWords: number, depth: number) {
        const old = this.#words, oldDepth = old[DEPTH_WORD], newest = old[NEWEST_WORD];
        if (payloadWords <= old[PAYLOAD_WORDS_WORD] && depth <= oldDepth) return;
        let capacity = old[PAYLOAD_WORDS_WORD];
        while (capacity < payloadWords) capacity *= 2;
        const words = allocate(Math.max(depth, oldDepth), capacity);
        // Nobody else holds the new ring yet, so plain copies are safe.
        for (let record = Math.max(1, newest - oldDepth + 1); record <= newest; record++) {
            const from = slotOf(old, record);
            words.set(old.subarray(from, from + SLOT_HEADER_WORDS + Math.ceil(old[from + LENGTH] / 4)), slotOf(words, record));
        }
        words[NEWEST_WORD] = newest;
        words[BEAT_WORD] = old[BEAT_WORD];
        this.#words = words;
        for (const recipient of this.#recipients) recipient.postMessage({ tickRing: words.buffer });
    }
}

export class TickRingReader {
    #words: Words | undefined;

    /** Adopts the ring the writer posted, replacing any earlier one. */
    attach(buffer: SharedArrayBuffer) {
        if (!(buffer instanceof SharedArrayBuffer) || buffer.byteLength % 4 !== 0 || buffer.byteLength <= HEADER_WORDS * 4)
            throw new Error('A tick ring must be shared.');
        const words = new Uint32Array(buffer), depth = words[DEPTH_WORD], payloadWords = words[PAYLOAD_WORDS_WORD];
        if (depth < 2 || payloadWords < 1 || words.length !== HEADER_WORDS + depth * (SLOT_HEADER_WORDS + payloadWords))
            throw new Error('A tick ring does not have the size that it states.');
        this.#words = words;
    }

    detach() { this.#words = undefined; }

    /** The newest record's number, or 0 when there is none. */
    get newest() { return this.#words ? Atomics.load(this.#words, NEWEST_WORD) : 0; }

    /** The writer's count of its signs of work. */
    get beats() { return this.#words ? Atomics.load(this.#words, BEAT_WORD) : 0; }

    /** What `record` is, or nothing when it is overwritten, being written or not yet there. */
    header(record: number): TickRecordHeader | undefined {
        return this.#load(record, (words, slot) => ({ world: Atomics.load(words, slot + WORLD), tick: Atomics.load(words, slot + TICK),
            message: Atomics.load(words, slot + MESSAGE) }));
    }

    /** The newest tick of `world`, or nothing when the ring holds none. */
    newestTick(world: number) {
        for (let record = this.newest, header; (header = this.header(record)) !== undefined; record--)
            if (header.world === world) return header.tick;
        return undefined;
    }

    /** A copy of the bytes of `tick` in `world`, or nothing when the ring does not hold it. */
    readTick(world: number, tick: number) {
        for (let record = this.newest, header; (header = this.header(record)) !== undefined; record--)
            if (header.world === world && header.tick <= tick) return header.tick === tick ? this.read(record) : undefined;
        return undefined;
    }

    /** A copy of `record`'s bytes, or nothing when it is overwritten, being written or not yet there. */
    read(record: number): Uint8Array<ArrayBuffer> | undefined {
        return this.#load(record, (words, slot) => {
            const length = Atomics.load(words, slot + LENGTH);
            // A header read while it changes can state any length; the sequence refuses the copy afterwards.
            if (length > words[PAYLOAD_WORDS_WORD] * 4) return undefined;
            const copy = new Uint32Array(Math.ceil(length / 4)), payload = slot + SLOT_HEADER_WORDS;
            for (let word = 0; word < copy.length; word++) copy[word] = Atomics.load(words, payload + word);
            return new Uint8Array(copy.buffer, 0, length);
        });
    }

    #load<T>(record: number, take: (words: Words, slot: number) => T) {
        const words = this.#words;
        if (!words || record < 1) return undefined;
        const slot = slotOf(words, record), sequence = Atomics.load(words, slot + SEQUENCE);
        if ((sequence & 1) !== 0 || Atomics.load(words, slot + RECORD) !== record) return undefined;
        const taken = take(words, slot);
        return Atomics.load(words, slot + SEQUENCE) === sequence ? taken : undefined;
    }
}

/** The page's reading of the ring in the order in which the Simulation worker sent its messages and wrote its records. The two travel apart,
 * so each record names the last message sent before it: a record waits for that message, and a message waits for the records before it.
 * A record that the page came too late for is skipped, like every record that a newer one replaces. */
export class OrderedTickReader {
    readonly ring = new TickRingReader();
    /** The epoch of the world that is installed on the page. Ticks of any other world are never delivered. */
    world = 0;
    readonly #deliver: (bytes: Uint8Array<ArrayBuffer>) => void;
    #delivered = 0;
    #messages = 0;

    constructor(deliver: (bytes: Uint8Array<ArrayBuffer>) => void) { this.#deliver = deliver; }

    /** Delivers the newest record of the installed world whose messages have all arrived, once. A record from before a message that was
     * handled already is of no use any more: the message said more than it. */
    takeNewest() {
        for (let record = this.ring.newest; record > this.#delivered; record--) {
            const header = this.ring.header(record);
            if (header === undefined || header.message < this.#messages) return;
            if (header.message > this.#messages) continue;
            const bytes = header.world === this.world ? this.ring.read(record) : undefined;
            if (!bytes) return;
            this.#delivered = record;
            this.#deliver(bytes);
            return;
        }
    }

    /** Called for each ordered message before it is handled. */
    beforeMessage() {
        this.takeNewest();
        this.#messages++;
    }
}
