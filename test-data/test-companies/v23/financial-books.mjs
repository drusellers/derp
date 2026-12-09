import { createHash } from 'node:crypto';

function identity(company, role) {
    const hash = createHash('sha256').update(`v23-financial-books-v1:${company}:${role}`).digest('hex');
    return `${hash.slice(0, 8)}-${hash.slice(8, 12)}-8${hash.slice(13, 16)}-a${hash.slice(17, 20)}-${hash.slice(20, 32)}`;
}

// Explicit demo initialization through the owner CLI. Existing books are never rebound.
export function ensureFinancialBooks(run) {
    const shown = run(['gl', 'ledger', 'show', '--json']);
    if (shown.error) throw shown.error;
    if (shown.status !== 0) return shown.status ?? 1;
    if (JSON.parse(shown.stdout) !== null) return 0;
    const bound = run(['gl', 'ledger', 'database-company', '--json']);
    if (bound.error) throw bound.error;
    if (bound.status !== 0) return bound.status ?? 1;
    const company = JSON.parse(bound.stdout) ?? 'e6000000-0000-8000-a000-000000000001';
    const request = {
        commandId: identity(company, 'initialize'), legalEntityId: company, legalEntityName: 'V23 Distribution',
        ledgerId: identity(company, 'ledger'), ledgerName: 'US primary ledger',
        chartOfAccountsId: identity(company, 'chart'), chartName: 'V23 US chart',
        fiscalCalendarId: identity(company, 'calendar'), calendarName: 'Calendar year',
        currency: 'USD', accountingBasis: 'Accrual', accountingPolicy: 'US GAAP',
    };
    const saved = run(['gl', 'ledger', 'initialize', '--file', '-', '--actor', 'v23-starter', '--json'], JSON.stringify(request));
    if (saved.error) throw saved.error;
    return saved.status ?? 1;
}
