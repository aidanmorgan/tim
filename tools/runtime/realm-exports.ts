import assert from 'node:assert/strict';

function holds<Api extends object>(value: object, names: readonly (keyof Api)[]): value is Api {
    return names.every(name => Reflect.has(value, name));
}

/** What a test uses of a module or an object that comes out of a realm of its own, where no type comes with it. */
export function realmExports<Api extends object>(value: unknown, names: readonly (keyof Api)[]): Api {
    assert.ok(typeof value === 'object' && value !== null && holds<Api>(value, names), `The realm must have ${names.join(', ')}.`);
    return value;
}
