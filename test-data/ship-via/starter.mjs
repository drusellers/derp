import { readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';

const root = fileURLToPath(new URL('../../', import.meta.url));

// Save Ship Via with a fresh fingerprint; preserve carriers, origin and other settings.
export function applyShipViaStarter(dataset, run, environment = '') {
    const flags = ['--environment', environment, '--actor', 'ship-via-starter', '--json'];
    const current = run(['sales', 'freight-settings', 'show', ...flags]);
    if (current.error) throw current.error;
    if (current.status !== 0) return current.status ?? 1;
    const snapshot = JSON.parse(current.stdout);
    const request = {
        expectedVersion: snapshot.version,
        policies: dataset.policies,
        defaultShipViaId: dataset.defaultShipViaId,
    };
    const saved = run(['sales', 'freight-settings', 'save-ship-via', '--file', '-', ...flags], JSON.stringify(request));
    if (saved.error) throw saved.error;
    return saved.status ?? 1;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    if (process.argv.length !== 2) {
        console.error('Usage: mise run starter:ship-via (optional DERP_STARTER_ENVIRONMENT for explicit configuration scope)');
        process.exitCode = 1;
    } else {
        const dataset = JSON.parse(readFileSync(new URL('ship-via.json', import.meta.url), 'utf8'));
        console.log(dataset.description);
        process.exitCode = applyShipViaStarter(dataset, (command, input) => {
            const result = spawnSync('bash', ['scripts/local-db.sh', 'cli', ...command], {
                cwd: root, input, encoding: 'utf8', stdio: ['pipe', 'pipe', 'inherit'],
            });
            if (result.stdout) process.stdout.write(result.stdout);
            return result;
        }, process.env.DERP_STARTER_ENVIRONMENT ?? '');
    }
}
