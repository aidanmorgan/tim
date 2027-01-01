import assert from 'node:assert/strict';

/** A value that the scene of a test must have: without it the test fails here, and not later for another reason. */
export function present<T>(value: T | null | undefined): T {
    assert.ok(value !== null && value !== undefined, 'The scene of this test lacks a value that it needs.');
    return value;
}
