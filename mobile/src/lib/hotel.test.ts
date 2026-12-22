import { test } from 'node:test';
import assert from 'node:assert/strict';
import { addDays, COUNTRIES, countryName, findCountries } from './hotel.ts';

test('every country has one two-letter code and a name', () => {
  assert.ok(COUNTRIES.every(([code, name]) => /^[A-Z]{2}$/.test(code) && name.length > 2));
  assert.equal(new Set(COUNTRIES.map(c => c[0])).size, COUNTRIES.length);
  assert.equal(countryName('NP'), 'Nepal');
  assert.deepEqual(findCountries('korea'), [['KR', 'South Korea']]);
  assert.equal(findCountries('')[0][0], 'NP');
});

test('adding days crosses months and years', () => {
  assert.equal(addDays('2026-12-31', 1), '2027-01-01');
  assert.equal(addDays('2028-02-28', 1), '2028-02-29');
  assert.equal(addDays('2027-03-01', -1), '2027-02-28');
});
