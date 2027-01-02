// Reads the JSON that the build and the content ship. Each reader checks what it returns, so a changed format is named where it is
// read, and not later as an undefined value.
import { readFileSync } from 'node:fs';

/** The content of a JSON file, by its whole address or by its path from this folder. */
export function readJson(file: string | URL): unknown {
    return JSON.parse(readFileSync(new URL(file, import.meta.url), 'utf8'));
}

export function hasField(value: unknown, name: string): value is object {
    return typeof value === 'object' && value !== null && name in value;
}

export function fieldIn(value: unknown, name: string): unknown {
    if (!hasField(value, name)) throw new Error(`The file has no field '${name}' where one belongs.`);
    return Reflect.get(value, name);
}

/** The names of all fields, where a file uses them as a list of ids. */
export function fieldNamesIn(value: unknown, what: string): string[] {
    if (typeof value !== 'object' || value === null) throw new TypeError(`'${what}' has no fields.`);
    return Object.keys(value);
}

export function listIn(value: unknown, name: string): unknown[] {
    return listOf(fieldIn(value, name), name);
}

export function listOf(value: unknown, what: string): unknown[] {
    if (!Array.isArray(value)) throw new TypeError(`'${what}' is not a list.`);
    return value;
}

export function textIn(value: unknown, name: string): string {
    const text = fieldIn(value, name);
    if (typeof text !== 'string') throw new TypeError(`'${name}' is not a text.`);
    return text;
}

export function numberIn(value: unknown, name: string): number {
    return numberOf(fieldIn(value, name), name);
}

export function numbersOf(value: unknown, what: string): number[] {
    return listOf(value, what).map(number => numberOf(number, what));
}

function numberOf(value: unknown, what: string): number {
    if (typeof value !== 'number') throw new TypeError(`'${what}' has another value where a number belongs.`);
    return value;
}
