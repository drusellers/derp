import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { applyTaxStarter } from './starter.mjs';

const dataset = JSON.parse(readFileSync(new URL('rates.json', import.meta.url), 'utf8'));

test('covers exactly 50 states, DC, five territories and three military codes at 3%', () => {
    const expected = 'AL AK AZ AR CA CO CT DE FL GA HI ID IL IN IA KS KY LA ME MD MA MI MN MS MO MT NE NV NH NJ NM NY NC ND OH OK OR PA RI SC SD TN TX UT VT VA WA WV WI WY DC AS GU MP PR VI AA AE AP'.split(' ');
    assert.equal(dataset.rates.length, 59);
    assert.deepEqual(dataset.rates.map(r => r.region).sort(), expected.sort());
    assert.equal(new Set(dataset.rates.map(r => r.jurisdiction)).size, 59);
    for (const rate of dataset.rates) {
        assert.equal(rate.rate, 0.03);
        assert.equal(rate.countryCode, 'US');
        assert.equal(rate.taxType, 'sales');
        assert.equal(rate.jurisdiction, `US-${rate.region}`);
    }
});

test('reads a fresh fingerprint and saves only rates/shipping in the requested scope', () => {
    const calls = [];
    const run = (command, input) => {
        calls.push({ command, input });
        return { status: 0, stdout: JSON.stringify({ ratesVersion: 'fresh', exemptionsVersion: 'do-not-use' }) };
    };
    assert.equal(applyTaxStarter(dataset, run, 'Development'), 0);
    assert.deepEqual(calls[0].command.slice(0, 3), ['sales', 'tax-settings', 'show']);
    assert.deepEqual(calls[1].command.slice(0, 3), ['sales', 'tax-settings', 'save-rates']);
    assert.ok(calls.every(c => c.command.includes('Development')));
    assert.deepEqual(JSON.parse(calls[1].input), { expectedVersion: 'fresh', rates: dataset.rates, shippingTaxable: true });
});

test('stops on failed reads/writes and ambiguous outcomes; no blind retries', () => {
    let calls = 0;
    assert.equal(applyTaxStarter(dataset, () => { calls++; return { status: 2 }; }), 2);
    assert.equal(calls, 1);
    assert.equal(applyTaxStarter(dataset, command => command[2] === 'show'
        ? { status: 0, stdout: '{"ratesVersion":"fresh"}' } : { status: 2 }), 2);
    assert.equal(applyTaxStarter(dataset, () => ({ status: null })), 1);
    assert.throws(() => applyTaxStarter(dataset, () => ({ error: new Error('failed') })), /failed/);
});
