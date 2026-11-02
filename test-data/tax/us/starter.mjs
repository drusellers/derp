import { readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';

const root = fileURLToPath(new URL('../../../', import.meta.url));

// Read a fresh section fingerprint; save only rates/shipping, never exemptions.
export function applyTaxStarter(dataset, run, environment = '') {
    const flags = ['--environment', environment, '--actor', 'tax-starter', '--json'];
    const current = run(['sales', 'tax-settings', 'show', ...flags]);
    if (current.error) throw current.error;
    if (current.status !== 0) return current.status ?? 1;
    const snapshot = JSON.parse(current.stdout);
    const request = {
        expectedVersion: snapshot.ratesVersion,
        rates: dataset.rates,
        shippingTaxable: dataset.shippingTaxable,
    };
    const saved = run(['sales', 'tax-settings', 'save-rates', '--file', '-', ...flags], JSON.stringify(request));
    if (saved.error) throw saved.error;
    return saved.status ?? 1;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    if (process.argv.length !== 2) {
        console.error('Usage: mise run starter:tax (optional DERP_STARTER_ENVIRONMENT for explicit configuration scope)');
        process.exitCode = 1;
    } else {
        const dataset = JSON.parse(readFileSync(new URL('rates.json', import.meta.url), 'utf8'));
        console.log(dataset.description);
        process.exitCode = applyTaxStarter(dataset, (command, input) => {
            const result = spawnSync('bash', ['scripts/local-db.sh', 'cli', ...command], {
                cwd: root, input, encoding: 'utf8', stdio: ['pipe', 'pipe', 'inherit'],
            });
            if (result.stdout) process.stdout.write(result.stdout);
            return result;
        }, process.env.DERP_STARTER_ENVIRONMENT ?? '');
    }
}
