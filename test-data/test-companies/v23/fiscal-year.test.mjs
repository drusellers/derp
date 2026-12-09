import assert from 'node:assert/strict';
import test from 'node:test';
import { ensureOpeningFiscalYear } from './fiscal-year.mjs';

const value = (command, flag) => command[command.indexOf(flag) + 1];
const november = new Date('2026-11-15T12:00:00Z');

function fixture(today = november) {
    const state = { periods: [], history: [], journals: [], commands: [], failMonth: null };
    state.run = command => {
        state.commands.push(command);
        assert.equal(value(command, '--actor'), 'v23-starter');
        assert.ok(command.includes('--json'));
        const json = data => ({ status: 0, stdout: JSON.stringify(data) });
        if (command[1] === 'journal') {
            assert.deepEqual(command.slice(0, 3), ['gl', 'journal', 'list']);
            return json(state.journals.filter(j => j.accountingDate >= value(command, '--from') && j.accountingDate <= value(command, '--to')).slice(0, 1));
        }
        switch (command[2]) {
            case 'list': return json(state.periods);
            case 'history': return json([...state.history].reverse());
            case 'create-year': {
                assert.equal(state.periods.length, 0);
                const year = Number(value(command, '--year'));
                state.periods = Array.from({ length: 12 }, (_, i) => ({
                    id: `period-${year}-${i + 1}`, year, month: i + 1, status: 'Future', version: `initial-${i + 1}`,
                }));
                const operation = { id: value(command, '--command-id'), actor: 'v23-starter', operation: 'CreateYear', year,
                    periodId: null, occurredAt: today.toISOString() };
                state.history.push(operation);
                return json(operation);
            }
            case 'open': {
                const period = state.periods.find(p => p.id === command[3]);
                assert.equal(period.status, 'Future');
                assert.equal(value(command, '--version'), period.version);
                period.status = 'Open'; period.version = `opened-${period.month}`;
                const operation = { id: value(command, '--command-id'), periodId: period.id, operation: 'OpenPeriod', resultingVersion: period.version };
                state.history.push(operation); return json(operation);
            }
            case 'close': {
                const period = state.periods.find(p => p.id === command[3]);
                if (state.failMonth === period.month) return { status: 4 };
                assert.equal(value(command, '--version'), period.version);
                assert.equal(period.status, 'Open');
                assert.match(value(command, '--reason'), /empty and closed/);
                assert.match(value(command, '--command-id'), /^[0-9a-f-]{36}$/);
                period.status = 'Closed'; period.version = `closed-${period.month}`;
                const operation = { id: value(command, '--command-id'), periodId: period.id, operation: 'ClosePeriod' };
                assert.ok(!state.history.some(saved => saved.id === operation.id));
                state.history.push(operation);
                return json(operation);
            }
            default: throw new Error(`Unexpected command: ${command.join(' ')}`);
        }
    };
    return state;
}

const writes = state => state.commands.filter(c => ['create-year', 'open', 'close', 'reopen'].includes(c[2]));

test('November opening creates 2026 with January–October empty/closed and November–December open', () => {
    const state = fixture();
    assert.equal(ensureOpeningFiscalYear(november, state.run), 0);
    assert.equal(state.periods.length, 12);
    assert.ok(state.periods.every(p => p.year === 2026));
    assert.deepEqual(state.periods.map(p => p.status), [...Array(10).fill('Closed'), 'Open', 'Open']);
    assert.equal(state.journals.length, 0);
    assert.equal(state.history.length, 23);
    assert.equal(writes(state)[0][2], 'create-year');
    assert.equal(new Set(writes(state).map(c => value(c, '--command-id'))).size, 23);
});

for (const [date, year, closed] of [
    ['2027-01-01T00:00:00Z', 2027, 0],
    ['2028-12-31T23:59:59Z', 2028, 11],
    ['2027-01-01T00:30:00+02:00', 2026, 11],
    ['0099-03-01T00:00:00Z', 99, 2],
]) test(`UTC calendar boundary ${date}`, () => {
    const today = new Date(date); const state = fixture(today);
    assert.equal(ensureOpeningFiscalYear(today, state.run), 0);
    assert.ok(state.periods.every(p => p.year === year));
    assert.equal(state.periods.filter(p => p.status === 'Closed').length, closed);
});

test('reruns preserve IDs, versions, manual reopen/close and the original opening month', () => {
    const state = fixture();
    assert.equal(ensureOpeningFiscalYear(november, state.run), 0);
    const first = structuredClone(state.periods);
    state.commands = [];
    assert.equal(ensureOpeningFiscalYear(new Date('2026-12-15T12:00:00Z'), state.run), 0);
    assert.deepEqual(state.periods, first);
    assert.equal(writes(state).length, 0);
    state.periods[0].status = 'Open'; state.periods[0].version = 'manual-reopen';
    state.history.push({ id: 'manual', periodId: state.periods[0].id, operation: 'ReopenPeriod' });
    state.periods[11].status = 'Closed'; state.periods[11].version = 'manual-close';
    state.history.push({ id: 'manual-future', periodId: state.periods[11].id, operation: 'ClosePeriod' });
    state.commands = [];
    assert.equal(ensureOpeningFiscalYear(november, state.run), 0);
    assert.equal(writes(state).length, 0);
    assert.equal(state.periods[0].status, 'Open');
    assert.equal(state.periods[10].status, 'Open');
    assert.equal(state.periods[11].status, 'Closed');
});

test('partial failure resumes missing closes with stable command identities, not a new opening date', () => {
    const state = fixture(); state.failMonth = 4;
    assert.equal(ensureOpeningFiscalYear(november, state.run), 4);
    const failed = state.commands.find(c => c[2] === 'close' && c[3].endsWith('-4'));
    state.failMonth = null; state.commands = [];
    assert.equal(ensureOpeningFiscalYear(new Date('2026-12-01T00:00:00Z'), state.run), 0);
    const resumed = state.commands.find(c => c[2] === 'close' && c[3].endsWith('-4'));
    assert.deepEqual(resumed, failed);
    assert.equal(state.history.length, 23);
    assert.equal(state.periods[10].status, 'Open');
    const other = fixture(); ensureOpeningFiscalYear(november, other.run);
    assert.equal(value(other.commands.find(c => c[2] === 'create-year'), '--command-id'), state.history[0].id);
});

test('operator-created years are preserved, including existing journal history', () => {
    const state = fixture(); ensureOpeningFiscalYear(november, state.run);
    state.history[0].id = 'operator-create'; state.history[0].actor = 'operator';
    state.periods[0].status = 'Open';
    state.journals.push({ accountingDate: '2026-01-10' });
    const before = structuredClone(state.periods); state.commands = [];
    assert.equal(ensureOpeningFiscalYear(november, state.run), 0);
    assert.deepEqual(state.periods, before);
    assert.equal(writes(state).length, 0);
});

test('refuses to bootstrap nonempty elapsed months before making any changes', () => {
    const state = fixture(); state.journals.push({ accountingDate: '2026-10-15', status: 'Draft' });
    assert.throws(() => ensureOpeningFiscalYear(november, state.run), /already has journals/);
    assert.equal(writes(state).length, 0);
    const current = fixture(); current.journals.push({ accountingDate: '2026-11-01', status: 'Draft' });
    assert.equal(ensureOpeningFiscalYear(november, current.run), 0);
    assert.equal(current.journals.length, 1);
});

test('rejects incompatible periods/receipts and propagates CLI failures without further work', () => {
    assert.throws(() => ensureOpeningFiscalYear(new Date('invalid'), () => assert.fail('must not run')), /valid opening date/);
    assert.equal(ensureOpeningFiscalYear(november, () => ({ status: null })), 1);
    assert.equal(ensureOpeningFiscalYear(november, () => ({ status: 3 })), 3);
    assert.throws(() => ensureOpeningFiscalYear(november, () => ({ error: new Error('spawn failed') })), /spawn failed/);
    assert.throws(() => ensureOpeningFiscalYear(november, () => ({ status: 0, stdout: '{}' })), /period array/);
    const state = fixture(); ensureOpeningFiscalYear(november, state.run);
    state.history[0].actor = 'other';
    assert.throws(() => ensureOpeningFiscalYear(november, state.run), /receipt conflicts/);
    state.periods.pop();
    assert.throws(() => ensureOpeningFiscalYear(november, state.run), /incomplete or incompatible/);
});
