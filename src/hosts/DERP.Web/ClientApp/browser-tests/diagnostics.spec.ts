import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

// Deterministic presentation fixture: no business database, writes, or diagnostic-access bypass.
// Backend ownership/access and completed request collection are covered by CustomerDetailWebTests.
const web = fileURLToPath(new URL('../../', import.meta.url));
const read = (path: string) => readFileSync(web + path, 'utf8');
const traceId = '8f2a91c4aabbccdd1122334455667788';
const start = Date.parse('2026-12-02T12:00:00Z');
const span = (spanId: string, parentSpanId: string | null, name: string, offset: number, durationMs: number) => ({
  traceId, spanId, parentSpanId, name, durationMs, startTimeUtc: new Date(start + offset).toISOString(),
  status: 'Unset', events: [], tags: { 'screen.key': 'sales.customers.detail' }
});
const trace = {
  traceId, rootSpanId: 'request', screenKey: 'sales.customers.detail', completed: true, truncated: false,
  spans: [
    span('request', null, 'HTTP request', 0, 625.4),
    span('execute', 'request', 'screen.execute', 167, 454.5),
    span('resolve', 'execute', 'screen.resolve', 167, 0),
    span('context', 'execute', 'context.resolve', 212, 313),
    span('customer', 'context', 'db.customer.get', 212, 312.6),
    span('render', 'execute', 'screen.render', 526, 94.7)
  ]
};

for (const theme of ['light', 'dark']) {
  for (const width of [320, 768, 1440]) {
    test(`Trace waterfall ${theme} ${width}`, async ({ browser }) => {
      const context = await browser.newContext({ viewport: { width, height: 1000 } });
      const page = await context.newPage();
      const errors: string[] = [];
      page.on('pageerror', error => errors.push(error.message));
      const partial = read('Pages/Shared/_DeveloperToolbar.cshtml')
        .replace(/^@model[^\n]*\n/, '')
        .replaceAll('@Model.TraceId', traceId)
        .replace('@Url.Content("~/api/_diagnostics/traces/")', '/api/_diagnostics/traces/');
      await page.route('https://inspector.test/**', route => route.request().url().includes('/api/')
        ? route.fulfill({ json: trace })
        : route.fulfill({ contentType: 'text/html', body: `<!doctype html><html lang="en" data-theme="${theme}"><head>
            <meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <style>${read('wwwroot/css/tokens.css')}\n${read('wwwroot/css/site.css')}\n${read('wwwroot/css/diagnostics.css')}</style>
          </head><body>${partial}<script>${read('wwwroot/js/diagnostics.js')}</script></body></html>` }));
      try {
        await page.goto('https://inspector.test/');
        await expect(page.locator('[data-diagnostic-total]')).toHaveText('625.4 ms');
        const summary = page.locator('#derp-diagnostics > summary');
        await summary.focus();
        await page.keyboard.press('Enter');
        await expect(page.locator('[data-diagnostic-status]')).toHaveText('Completed trace');
        await expect(page.locator('.diagnostics-tick')).toHaveText(['0', '200', '400', '600']);
        await expect(page.locator('.diagnostics-row')).toHaveCount(6);
        // The ruler, all bars and continuous grid use exactly the same x-origin and scale.
        const axis = await page.locator('.diagnostics-axis').boundingBox();
        const request = await page.locator('[data-kind="request"] .diagnostics-bar').boundingBox();
        const customer = await page.locator('.diagnostics-row[data-kind="data"] .diagnostics-bar').boundingBox();
        expect(Math.abs(request!.x - axis!.x)).toBeLessThan(1);
        expect(Math.abs(request!.width - axis!.width)).toBeLessThan(1);
        expect(Math.abs(customer!.x - axis!.x - axis!.width * 212 / 625.4)).toBeLessThan(1);
        const zero = await page.getByRole('button', { name: /^Screen resolve,/ }).locator('.diagnostics-bar').boundingBox();
        expect(zero!.width).toBeGreaterThanOrEqual(3);
        const rows = page.getByRole('button', { name: /^Customer.Get,/ });
        await rows.focus();
        await page.keyboard.press('Enter');
        await expect(rows).toHaveAttribute('aria-expanded', 'true');
        await expect(page.locator('[data-diagnostic-detail-name]')).toHaveText('db.customer.get');
        await expect(page.locator('[data-diagnostic-detail-values]')).toContainText('312.6 ms');
        await page.keyboard.press('Enter');
        await expect(page.locator('[data-diagnostic-detail]')).toBeHidden();
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        const scroll = page.locator('.diagnostics-scroll');
        if (width === 320) expect(await scroll.evaluate(node => node.scrollWidth > node.clientWidth)).toBe(true);
        expect(errors).toEqual([]);
        if (width === 1440) {
          await page.locator(':focus').evaluate(node => (node as HTMLElement).blur());
          await page.screenshot({ path: `/tmp/derp-waterfall-${theme}.png`, fullPage: true });
        }
      } finally { await context.close(); }
    });
  }
}
