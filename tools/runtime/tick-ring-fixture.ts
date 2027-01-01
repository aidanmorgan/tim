/** Bytes that all follow from the record's number, so that any mixture of two records shows itself. */
export function payload(record: number, length: number): Uint8Array<ArrayBuffer> {
    const bytes = new Uint8Array(length);
    for (let index = 0; index < length; index++) bytes[index] = record * 7 + index & 0xFF;
    return bytes;
}
/** Whether the record is there, and every byte of it is its own. */
export function whole(bytes: Uint8Array | undefined, record: number): boolean {
    return bytes !== undefined && bytes.length > 0 && bytes.every((value, index) => value === (record * 7 + index & 0xFF));
}
