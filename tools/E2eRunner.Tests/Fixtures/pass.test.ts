// Browserless runner fixture: two passing tests.
import assert from 'node:assert/strict';
import { test } from 'node:test';

test('first passes', () => assert.equal(1, 1));
test('second passes', () => assert.equal(2, 2));
