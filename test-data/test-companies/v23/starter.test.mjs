import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { starterCommands, runStarter, ensureCustomerAddresses } from './starter.mjs';

const { items } = JSON.parse(readFileSync(new URL('data/items.json', import.meta.url), 'utf8'));
const value = (command, flag) => command[command.indexOf(flag) + 1];
const addresses = JSON.parse(readFileSync(new URL('customer-addresses.json', import.meta.url), 'utf8'));

test('one warehouse contains active receiving, picking, packing and overflow bins', () => {
    const { items: warehouses } = JSON.parse(readFileSync(new URL('data/warehouses.json', import.meta.url), 'utf8'));
    assert.equal(warehouses.length, 1);
    const [warehouse] = warehouses;
    assert.equal(warehouse.code, 'MAIN');
    assert.equal(warehouse.isActive, true);
    assert.equal(warehouse.defaultBin, 'DEFAULT');
    assert.deepEqual(warehouse.bins.map(bin => bin.code), ['DEFAULT', 'RECEIVING', 'A-01', 'PACKING', 'OVERFLOW']);
    assert.ok(warehouse.bins.every(bin => bin.isActive));
    assert.equal(new Set(warehouse.bins.map(bin => bin.code)).size, warehouse.bins.length);
    assert.ok(warehouse.bins.some(bin => bin.code === warehouse.defaultBin));
});

test('Rebecca has NET30 and $500 credit; other customers retain PREPAY and zero credit', () => {
    const { items: customers } = JSON.parse(readFileSync(new URL('data/customers.json', import.meta.url), 'utf8'));
    assert.deepEqual(customers.map(c => c.name), ['Jeff Vanlandingham', 'Rebecca Jackson', 'Charlie Copa']);
    assert.deepEqual(customers.map(c => c.number), ['0001', '0002', '0003']);
    assert.equal(customers.length, 3);
    assert.equal(addresses.length, 3);
    for (const customer of customers) {
        assert.equal(customer.contactName, customer.name);
        assert.equal(customer.paymentTermCode, customer.number === '0002' ? 'NET30' : 'PREPAY');
        assert.equal(customer.creditLimit, customer.number === '0002' ? 500 : 0);
        const matches = addresses.filter(a => a.customerNumber === customer.number);
        assert.equal(matches.length, 1);
        assert.equal(matches[0].address.name, customer.name);
        for (const field of ['line1', 'city', 'region', 'postalCode', 'countryCode']) assert.ok(matches[0].address[field]);
    }
});

test('creates separate ship-to/bill-to identities and preserves existing roles on rerun', () => {
    const saved = new Map();
    const requests = [];
    const run = (command, input) => {
        const customer = value(command, '--customer');
        const existing = saved.get(customer) ?? { shipTos: [], billTos: [] };
        saved.set(customer, existing);
        if (command[2] === 'list') return { status: 0, stdout: JSON.stringify(existing) };
        const request = JSON.parse(input);
        requests.push(request);
        assert.equal(value(command, '--file'), '-');
        assert.equal(request.code, 'MAIN');
        assert.equal(request.isActive, true);
        existing[command[2] === 'set-ship-to' ? 'shipTos' : 'billTos'].push(request);
        return { status: 0 };
    };
    assert.equal(ensureCustomerAddresses(addresses, run), 0);
    assert.equal(requests.length, 6);
    assert.equal(new Set(requests.map(r => r.id)).size, 6);
    saved.get(addresses[0].customerNumber).shipTos[0].isActive = false;
    assert.equal(ensureCustomerAddresses(addresses, run), 0);
    assert.equal(requests.length, 6);
    // Recover a partial setup by creating only the missing role, with the same ID.
    const missing = saved.get(addresses[0].customerNumber).billTos.pop();
    assert.equal(ensureCustomerAddresses(addresses, run), 0);
    assert.equal(requests.length, 7);
    assert.deepEqual(requests[6], missing);
});

test('address failures stop setup without continuing to another customer', () => {
    assert.equal(ensureCustomerAddresses(addresses, () => ({ status: 3 })), 3);
    let calls = 0;
    assert.equal(ensureCustomerAddresses(addresses, () => ++calls === 1
        ? { status: 0, stdout: '{"shipTos":[],"billTos":[]}' } : { status: 2 }), 2);
    assert.equal(calls, 2);
    assert.throws(() => ensureCustomerAddresses(addresses, () => ({ error: new Error('failed') })), /failed/);
});

test('loads setup before 50 of every design/color/size at MAIN', () => {
    const [setup, ...receipts] = starterCommands(items);
    assert.deepEqual(setup.slice(0, 2), ['data-load', 'run']);
    assert.equal(receipts.length, 12);
    const expected = ['LOGO', 'ORBIT'].flatMap(design => ['BLK', 'WHT'].flatMap(color =>
        ['S', 'M', 'L'].map(size => `V23-${design}-${color}-${size}`)));
    assert.deepEqual(receipts.map(c => value(c, '--item')).sort(), expected.sort());
    for (const command of receipts) {
        assert.deepEqual(command.slice(0, 2), ['stock', 'receive']);
        assert.equal(value(command, '--quantity'), '50');
        assert.equal(value(command, '--warehouse'), 'MAIN');
        assert.ok(!command.includes('--location'));
        assert.equal(value(command, '--actor'), 'v23-starter');
        assert.equal(value(command, '--date'), '2026-01-01');
        assert.match(value(command, '--id'), /^[0-9a-f]{8}-[0-9a-f]{4}-8[0-9a-f]{3}-a[0-9a-f]{3}-[0-9a-f]{12}$/);
    }
    assert.equal(new Set(receipts.map(c => value(c, '--id'))).size, 12);
});

test('retains identical requests across reruns and catalog reordering', () => {
    const commands = starterCommands(items).slice(1);
    assert.deepEqual(starterCommands(items).slice(1), commands);
    assert.deepEqual(starterCommands([...items].reverse()).slice(1).reverse(), commands);
});

test('stops immediately on setup or receipt failure, and propagates errors', () => {
    for (const failureAt of [0, 4]) {
        let calls = 0;
        assert.equal(runStarter(starterCommands(items), () => ({ status: calls++ === failureAt ? 2 : 0 })), 2);
        assert.equal(calls, failureAt + 1);
    }
    assert.equal(runStarter(starterCommands(items), () => ({ status: 0 })), 0);
    assert.equal(runStarter([[]], () => ({ status: null })), 1);
    assert.throws(() => runStarter([[]], () => ({ error: new Error('spawn failed') })), /spawn failed/);
});
