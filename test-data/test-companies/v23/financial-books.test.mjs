import assert from 'node:assert/strict';
import test from 'node:test';
import { ensureFinancialBooks } from './financial-books.mjs';

const json = value => ({ status: 0, stdout: JSON.stringify(value) });

test('existing books are preserved without an initialization request', () => {
    const commands = [];
    assert.equal(ensureFinancialBooks(command => { commands.push(command); return json({ ledger: { name: 'Operator books' } }); }), 0);
    assert.equal(commands.length, 1);
    assert.deepEqual(commands[0].slice(0, 3), ['gl', 'ledger', 'show']);
});

test('explicit initialization adopts the retained company and stable request identities', () => {
    const company = 'e6000000-0000-8000-a000-000000000002';
    const requests = [];
    const run = (command, input) => {
        switch (command[2]) {
            case 'show': return json(null);
            case 'database-company': return json(company);
            case 'initialize': requests.push(JSON.parse(input)); return json({});
            default: throw new Error('Unexpected command');
        }
    };
    assert.equal(ensureFinancialBooks(run), 0);
    assert.equal(ensureFinancialBooks(run), 0);
    assert.deepEqual(requests[0], requests[1]);
    assert.equal(requests[0].legalEntityId, company);
    assert.equal(requests[0].currency, 'USD');
    assert.equal(requests[0].accountingBasis, 'Accrual');
    assert.ok(!('periods' in requests[0]));
    assert.equal(new Set(['commandId', 'ledgerId', 'chartOfAccountsId', 'fiscalCalendarId'].map(k => requests[0][k])).size, 4);
});

test('setup errors stop the starter rather than continuing into data loading', () => {
    assert.equal(ensureFinancialBooks(() => ({ status: 2, stdout: '' })), 2);
});
