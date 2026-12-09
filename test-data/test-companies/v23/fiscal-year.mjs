import { createHash } from 'node:crypto';

const actor = 'v23-starter';
const reason = 'V23 opening fiscal year: elapsed months start empty and closed';

function commandId(key) {
    const hash = createHash('sha256').update(`v23-fiscal-year-v1:${key}`).digest('hex');
    return `${hash.slice(0, 8)}-${hash.slice(8, 12)}-8${hash.slice(13, 16)}-a${hash.slice(17, 20)}-${hash.slice(20, 32)}`;
}

class CommandFailure extends Error {
    constructor(status) {
        super('Fiscal-year starter command failed.');
        this.status = status ?? 1;
    }
}

// Initialize a demo opening year, not an ongoing monthly-close job. The creation
// receipt anchors the original opening month so later reruns do not advance it.
export function ensureOpeningFiscalYear(today, run) {
    if (!(today instanceof Date) || !Number.isFinite(today.getTime())) throw new Error('Supply a valid opening date.');
    const year = today.getUTCFullYear();
    if (year < 1 || year > 9999) throw new Error('Opening year must be between 1 and 9999.');
    const yearText = String(year).padStart(4, '0');
    const createId = commandId(`${year}:create`);
    const invoke = command => {
        const result = run([...command, '--actor', actor, '--json']);
        if (result.error) throw result.error;
        if (result.status !== 0) throw new CommandFailure(result.status);
        return JSON.parse(result.stdout);
    };
    const list = () => {
        const periods = invoke(['gl', 'period', 'list', '--year', String(year)]);
        if (!Array.isArray(periods)) throw new Error('Expected an accounting-period array.');
        if (periods.length !== 0 && (periods.length !== 12 || new Set(periods.map(p => p.month)).size !== 12
            || periods.some(p => p.year !== year || !Number.isInteger(p.month) || p.month < 1 || p.month > 12
                || !p.id || !p.version || !['Future', 'Open', 'Restricted', 'Closed', 'PermanentlyClosed'].includes(p.status))))
            throw new Error(`Year ${year} has incomplete or incompatible periods; review Finance → Accounting periods.`);
        return periods;
    };
    const requireEmpty = month => {
        if (month === 1) return;
        const end = new Date(`${yearText}-${String(month).padStart(2, '0')}-01T00:00:00Z`);
        end.setUTCDate(0);
        const journals = invoke(['gl', 'journal', 'list', '--from', `${yearText}-01-01`, '--to', end.toISOString().slice(0, 10), '--limit', '1']);
        if (!Array.isArray(journals)) throw new Error('Expected a journal array.');
        if (journals.length !== 0)
            throw new Error(`Year ${year} already has journals in elapsed opening months. Review periods manually; the starter will not close a nonempty opening ledger.`);
    };
    try {
        let periods = list();
        let creation;
        let history = [];
        if (periods.length === 0) {
            requireEmpty(today.getUTCMonth() + 1);
            creation = invoke(['gl', 'period', 'create-year', '--year', String(year), '--command-id', createId]);
            periods = list();
            if (periods.length !== 12) throw new Error('Opening-year creation did not produce twelve periods.');
        } else {
            history = invoke(['gl', 'period', 'history', '--year', String(year), '--limit', '200']);
            if (!Array.isArray(history)) throw new Error('Expected accounting-period history.');
            creation = history.find(operation => operation.id === createId);
            // Existing operator-created years (or established history beyond this
            // bounded window) are not the starter's configuration to reconcile.
            if (!creation) return 0;
        }
        const openedAt = new Date(creation.occurredAt);
        if (creation.id !== createId || creation.operation !== 'CreateYear' || creation.actor !== actor
            || creation.year !== year || !Number.isFinite(openedAt.getTime()) || openedAt.getUTCFullYear() !== year)
            throw new Error('Opening-year creation receipt conflicts with the starter. Review accounting-period history.');
        const openingMonth = openedAt.getUTCMonth() + 1;
        const operatorTouched = period => history.some(operation => operation.periodId === period.id
            && !['open', 'close'].some(action => operation.id === commandId(`${year}:${period.month}:${action}`)));
        const pendingOpen = periods.filter(p => p.status === 'Future' && !operatorTouched(p));
        const pendingClose = () => periods.filter(p => p.month < openingMonth && p.status === 'Open'
            && !operatorTouched(p)).sort((a, b) => a.month - b.month);
        if (pendingOpen.length === 0 && pendingClose().length === 0) return 0;
        requireEmpty(openingMonth);
        for (const period of pendingOpen) {
            const opened = invoke(['gl', 'period', 'open', period.id, '--version', period.version,
                '--command-id', commandId(`${year}:${period.month}:open`), '--reason', 'Explicit V23 opening-year month setup']);
            period.status = 'Open'; period.version = opened.resultingVersion;
            history.push(opened);
        }
        for (const period of pendingClose())
            invoke(['gl', 'period', 'close', period.id, '--version', period.version,
                '--command-id', commandId(`${year}:${period.month}:close`), '--reason', reason]);
        return 0;
    } catch (error) {
        if (error instanceof CommandFailure) return error.status;
        throw error;
    }
}
