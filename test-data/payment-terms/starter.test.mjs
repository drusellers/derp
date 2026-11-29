import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { applyPaymentTermsStarter } from './starter.mjs';

const dataset = JSON.parse(readFileSync(new URL('payment-terms.json', import.meta.url), 'utf8'));
const value = (command, flag) => command[command.indexOf(flag) + 1];

test('defines PREPAY and NET30 independently of customer credit defaults', () => {
    assert.deepEqual(dataset.terms.map(t => [t.code, t.kind, t.days]), [['PREPAY', 'Prepay', 0], ['NET30', 'NetDays', 30]]);
    assert.equal(dataset.terms[0].id, '766d9017-5d47-4fa5-86df-52acf62b2c00');
    assert.equal(new Set(dataset.terms.map(t => t.id)).size, 2);
});

test('preserves PREPAY and creates NET30 once with a stable retry identity', () => {
    const saved = [{ ...dataset.terms[0] }];
    const calls = [];
    const run = command => {
        calls.push(command);
        if (command[1] === 'list') return { status: 0, stdout: JSON.stringify(saved) };
        const term = dataset.terms.find(t => t.code === value(command, '--code'));
        assert.equal(value(command, '--id'), term.id);
        assert.equal(value(command, '--days'), String(term.days));
        assert.equal(value(command, '--actor'), 'payment-terms-starter');
        saved.push({ ...term });
        return { status: 0 };
    };
    assert.equal(applyPaymentTermsStarter(dataset, run), 0);
    assert.equal(applyPaymentTermsStarter(dataset, run), 0);
    assert.equal(calls.filter(c => c[1] === 'create').length, 1);
    assert.deepEqual(saved.map(t => t.code), ['PREPAY', 'NET30']);
});

test('matching existing terms retain their UUIDs and extra definitions are untouched', () => {
    let calls = 0;
    const terms = dataset.terms.map(t => ({ ...t, id: 'existing-' + t.code }));
    terms.push({ code: 'NET45', kind: 'NetDays', days: 45 });
    assert.equal(applyPaymentTermsStarter(dataset, () => { calls++; return { status: 0, stdout: JSON.stringify(terms) }; }), 0);
    assert.equal(calls, 1);
});

test('conflicting immutable definitions fail before any creation', () => {
    for (const mismatch of [{ days: 10 }, { kind: 'Prepay' }, { description: 'Different rule' }]) {
        let calls = 0;
        assert.throws(() => applyPaymentTermsStarter(dataset, () => {
            calls++;
            return { status: 0, stdout: JSON.stringify([{ ...dataset.terms[1], ...mismatch }]) };
        }), /NET30 conflicts/);
        assert.equal(calls, 1);
    }
});

test('read/create failures stop immediately; partial completion can resume', () => {
    assert.equal(applyPaymentTermsStarter(dataset, () => ({ status: 2 })), 2);
    assert.equal(applyPaymentTermsStarter(dataset, command => command[1] === 'list'
        ? { status: 0, stdout: '[]' } : { status: 3 }), 3);
    assert.equal(applyPaymentTermsStarter(dataset, () => ({ status: null })), 1);
    assert.throws(() => applyPaymentTermsStarter(dataset, () => ({ error: new Error('spawn failed') })), /spawn failed/);
    assert.throws(() => applyPaymentTermsStarter(dataset, () => ({ status: 0, stdout: '{}' })), /catalog array/);
});

test('v23 creates shared terms before loading customer financial settings', () => {
    const mise = readFileSync(new URL('../../mise.toml', import.meta.url), 'utf8');
    assert.match(mise, /run = \["mise run starter:payment-terms", "node test-data\/test-companies\/v23\/starter.mjs"/);
});
