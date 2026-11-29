import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { applyShipViaStarter } from './starter.mjs';

const dataset = JSON.parse(readFileSync(new URL('ship-via.json', import.meta.url), 'utf8'));
test('v23 has Standard, Two Day and Next Day with explicit allowed offerings', () => {
    assert.deepEqual(dataset.policies.map(p => [p.id, p.maximumCalendarDays]), [['standard', 3], ['two-day', 2], ['next-day', 1]]);
    assert.equal(dataset.defaultShipViaId, 'standard');
    assert.ok(dataset.policies.every(p => p.isActive && p.allowedServiceIds.length > 0));
});
test('persists reviewed scope with fresh version and preserves other setup', () => {
    const calls = [];
    const run = (command, input) => {
        calls.push({ command, input });
        return { status: 0, stdout: JSON.stringify({ version: 'fresh-' + calls.length }) };
    };
    assert.equal(applyShipViaStarter(dataset, run, 'Development'), 0);
    assert.equal(applyShipViaStarter(dataset, run, 'Development'), 0);
    for (const i of [0, 2]) {
        assert.equal(calls[i].command[2], 'show');
        assert.equal(calls[i + 1].command[2], 'save-ship-via');
        assert.deepEqual(JSON.parse(calls[i + 1].input), {
            expectedVersion: 'fresh-' + (i + 1), policies: dataset.policies, defaultShipViaId: 'standard'
        });
        assert.ok(calls[i + 1].command.includes('Development'));
    }
});
test('fails fast on missing snapshots and save errors', () => {
    let calls = 0;
    assert.equal(applyShipViaStarter(dataset, () => { calls++; return { status: 2 }; }), 2);
    assert.equal(calls, 1);
    assert.equal(applyShipViaStarter(dataset, command => command[2] === 'show'
        ? { status: 0, stdout: '{"version":"fresh"}' } : { status: 3 }), 3);
});
