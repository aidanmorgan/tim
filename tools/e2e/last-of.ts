/** The last of the recorded rows. A recording that holds none is a failure of its own, not a property read on undefined. */
export function lastOf<T extends object | number>(rows: readonly T[]): T {
    const row = rows.at(-1);
    if (row === undefined) throw new Error('Nothing was recorded, so there is no last row.');
    return row;
}
