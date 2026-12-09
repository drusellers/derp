import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';
import { ensureOpeningFiscalYear } from './fiscal-year.mjs';
import { ensureFinancialBooks } from './financial-books.mjs';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const data = fileURLToPath(new URL('data/', import.meta.url));

// Keep the date, actor, reason and IDs stable: Stock replay compares the full request.
export function starterCommands(items) {
    const commands = [['data-load', 'run', data, '--actor', 'v23-starter']];
    for (const item of items) {
        const hash = createHash('sha256').update(`v23-starter-v1:${item.number}`).digest('hex');
        const id = `${hash.slice(0, 8)}-${hash.slice(8, 12)}-8${hash.slice(13, 16)}-a${hash.slice(17, 20)}-${hash.slice(20, 32)}`;
        commands.push([
            'stock', 'receive', '--id', id, '--item', item.number,
            '--warehouse', 'MAIN', '--quantity', '50', '--date', '2026-01-01',
            '--reason', 'V23 starter pack opening stock (quantity only)', '--actor', 'v23-starter',
        ]);
    }
    return commands;
}

// Addresses are mutable setup, not idempotent posting commands. Preserve existing
// MAIN addresses (including edits/inactivation) instead of overwriting without a version.
export function ensureCustomerAddresses(customers, run) {
    for (const customer of customers) {
        const prefix = ['sales', 'address'];
        const flags = ['--customer', customer.customerNumber, '--actor', 'v23-starter', '--json'];
        const listed = run([...prefix, 'list', ...flags]);
        if (listed.error) throw listed.error;
        if (listed.status !== 0) return listed.status ?? 1;
        const existing = JSON.parse(listed.stdout);
        for (const [role, collection] of [['ship-to', 'shipTos'], ['bill-to', 'billTos']]) {
            if (existing[collection].some(address => address.code === 'MAIN')) continue;
            const hash = createHash('sha256').update(`v23-address-v1:${customer.customerNumber}:${role}`).digest('hex');
            const id = `${hash.slice(0, 8)}-${hash.slice(8, 12)}-8${hash.slice(13, 16)}-a${hash.slice(17, 20)}-${hash.slice(20, 32)}`;
            const request = { id, code: 'MAIN', address: customer.address, isActive: true };
            const saved = run([...prefix, `set-${role}`, ...flags, '--file', '-'], JSON.stringify(request));
            if (saved.error) throw saved.error;
            if (saved.status !== 0) return saved.status ?? 1;
        }
    }
    return 0;
}

export function runStarter(commands, run) {
    for (const command of commands) {
        const result = run(command);
        if (result.error) throw result.error;
        if (result.status !== 0) return result.status ?? 1;
    }
    return 0;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    if (process.argv.length !== 2) {
        console.error('Usage: mise run starter:v23 (select a local database with DERP_DB)');
        process.exitCode = 1;
    } else {
        const today = new Date(); // One UTC calendar date for this starter invocation.
        const runJson = (command, input, echo = true) => {
            const result = spawnSync('bash', ['scripts/local-db.sh', 'cli', ...command], {
                cwd: root, input, encoding: 'utf8', stdio: ['pipe', 'pipe', 'inherit'],
            });
            if (result.stdout && (echo || result.status !== 0)) process.stdout.write(result.stdout);
            return result;
        };
        process.exitCode = ensureFinancialBooks((command, input) => runJson(command, input, false));
        if (process.exitCode === 0)
            process.exitCode = ensureOpeningFiscalYear(today, command => runJson(command, undefined, false));
        if (process.exitCode === 0) {
            console.log(`V23 opening fiscal year ${today.getUTCFullYear()}: setup checked; existing period decisions preserved.`);
            const { items } = JSON.parse(readFileSync(new URL('data/items.json', import.meta.url), 'utf8'));
            process.exitCode = runStarter(starterCommands(items), command =>
                spawnSync('bash', ['scripts/local-db.sh', 'cli', ...command], { cwd: root, stdio: 'inherit' }));
        }
        if (process.exitCode === 0) {
            const customers = JSON.parse(readFileSync(new URL('customer-addresses.json', import.meta.url), 'utf8'));
            process.exitCode = ensureCustomerAddresses(customers, runJson);
        }
    }
}
