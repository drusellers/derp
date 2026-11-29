import { readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';

const root = fileURLToPath(new URL('../../', import.meta.url));

// Terms are immutable shared configuration rows, not scoped key/value settings.
// Verify all existing codes before creating anything. Never redefine a retained code.
export function applyPaymentTermsStarter(dataset, run) {
    const flags = ['--actor', 'payment-terms-starter', '--json'];
    const listed = run(['terms', 'list', ...flags]);
    if (listed.error) throw listed.error;
    if (listed.status !== 0) return listed.status ?? 1;
    const existing = JSON.parse(listed.stdout);
    if (!Array.isArray(existing)) throw new Error('Expected a payment-term catalog array.');
    for (const term of dataset.terms) {
        const matches = existing.filter(saved => saved.code === term.code);
        if (matches.length > 1) throw new Error(`Duplicate payment-term code: ${term.code}.`);
        const saved = matches[0];
        if (saved && (saved.kind !== term.kind || saved.days !== term.days || saved.description !== term.description))
            throw new Error(`Payment term ${term.code} conflicts with the starter. Definitions are immutable; review the existing catalog instead of overwriting it.`);
    }
    for (const term of dataset.terms) {
        if (existing.some(saved => saved.code === term.code)) continue;
        const saved = run(['terms', 'create', '--id', term.id, '--code', term.code,
            '--description', term.description, '--kind', term.kind, '--days', String(term.days), ...flags]);
        if (saved.error) throw saved.error;
        if (saved.status !== 0) return saved.status ?? 1;
    }
    return 0;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    if (process.argv.length !== 2) {
        console.error('Usage: mise run starter:payment-terms (select a local database with DERP_DB)');
        process.exitCode = 1;
    } else {
        const dataset = JSON.parse(readFileSync(new URL('payment-terms.json', import.meta.url), 'utf8'));
        console.log(dataset.description);
        process.exitCode = applyPaymentTermsStarter(dataset, command => {
            const result = spawnSync('bash', ['scripts/local-db.sh', 'cli', ...command], {
                cwd: root, encoding: 'utf8', stdio: ['pipe', 'pipe', 'inherit'],
            });
            if (result.stdout) process.stdout.write(result.stdout);
            return result;
        });
    }
}
