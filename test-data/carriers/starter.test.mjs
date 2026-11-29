import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { applyCarrierStarter } from './starter.mjs';

const dataset = JSON.parse(readFileSync(new URL('carriers.json', import.meta.url), 'utf8'));

test('contains both demo carriers and their fixed-price service levels', () => {
    assert.deepEqual(dataset.carriers.map(c => [c.id, c.name]), [
        ['demo-express', 'Demo Express'], ['demo-postal', 'Demo Postal'],
    ]);
    assert.deepEqual(dataset.carriers.flatMap(c => c.levels.map(l => [l.id, l.name, l.amount, l.calendarDays])), [
        ['one-day', 'Next Day', 30, 1], ['two-day', 'Two Day', 20, 2],
        ['three-day', 'Three Day', 10, 3], ['first-class', 'First Class', 5, null],
    ]);
    assert.ok(dataset.carriers.every(c => c.isActive && c.levels.every(l => l.isActive)));
    assert.equal(dataset.defaultServiceId, 'three-day');
});

test('reads a fresh version on each run and saves only catalog/default service in the requested scope', () => {
    const calls = [];
    const run = (command, input) => {
        calls.push({ command, input });
        return { status: 0, stdout: JSON.stringify({ version: `fresh-${calls.length}`, origin: { value: 'preserve' } }) };
    };
    assert.equal(applyCarrierStarter(dataset, run, 'Development'), 0);
    assert.equal(applyCarrierStarter(dataset, run, 'Development'), 0);
    for (const index of [0, 2]) {
        assert.deepEqual(calls[index].command, ['sales', 'freight-settings', 'show', '--environment', 'Development', '--actor', 'carriers-starter', '--json']);
        assert.deepEqual(calls[index + 1].command, ['sales', 'freight-settings', 'save-catalog', '--file', '-', '--environment', 'Development', '--actor', 'carriers-starter', '--json']);
        assert.deepEqual(JSON.parse(calls[index + 1].input), {
            expectedVersion: `fresh-${index + 1}`, carriers: dataset.carriers, defaultServiceId: 'three-day',
        });
    }
});

test('stops on read/write failures and ambiguous outcomes without blind retries', () => {
    let calls = 0;
    assert.equal(applyCarrierStarter(dataset, () => { calls++; return { status: 2 }; }), 2);
    assert.equal(calls, 1);
    assert.equal(applyCarrierStarter(dataset, command => command[2] === 'show'
        ? { status: 0, stdout: '{"version":"fresh"}' } : { status: 3 }), 3);
    assert.equal(applyCarrierStarter(dataset, () => ({ status: null })), 1);
    assert.throws(() => applyCarrierStarter(dataset, () => ({ error: new Error('failed') })), /failed/);
    assert.throws(() => applyCarrierStarter(dataset, command => command[2] === 'show'
        ? { status: 0, stdout: '{"version":"fresh"}' } : { error: new Error('save failed') }), /save failed/);
});

test('v23 composes company, carriers and tax in fail-fast sequence', () => {
    const mise = readFileSync(new URL('../../mise.toml', import.meta.url), 'utf8');
    assert.match(mise, /run = \["mise run starter:payment-terms", "node test-data\/test-companies\/v23\/starter.mjs", "mise run starter:carriers", "mise run starter:ship-via", "mise run starter:tax"\]/);
});
