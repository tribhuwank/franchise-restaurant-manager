import { test } from 'node:test';
import assert from 'node:assert/strict';
import { codeIn } from './code-in.ts';

test('finds the code in our text, not in the hash below it', () => {
  assert.equal(codeIn("Nepali Grains: your code is 048213. It works for 10 minutes. Don't share it with anyone.\n\nab+123456/Z"), '048213');
});
test('a text without a code gives nothing', () => {
  assert.equal(codeIn('Your table is booked for 25 Dec. Call +9779841500001.'), null);
});
