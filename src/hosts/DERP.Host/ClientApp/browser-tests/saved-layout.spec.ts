import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const web = fileURLToPath(new URL('../../', import.meta.url));
const css = ['tokens.css', 'site.css', 'composition-grid.css']
  .map(path => readFileSync(web + 'wwwroot/css/' + path, 'utf8')).join('\n');

// Presentation only; PostgreSQL/API tests cover selection, validation and independent authorization.
for (const theme of ['light', 'dark']) {
  for (const width of [320, 768, 1440]) {
    test(`Saved layout ${theme} ${width} respects geometry without overlapping region labels`, async ({ browser }) => {
      const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 }, javaScriptEnabled: false });
      const page = await context.newPage();
      try {
        await page.setContent(`<!doctype html><html lang="en" data-theme="${theme}"><head>
          <meta name="viewport" content="width=device-width, initial-scale=1"><style>${css}</style></head><body>
          <main><div data-screen-grid="sales.customers.detail" class="composition-grid-screen">
            <h1>Customer</h1><section data-region-key="main">
              <span class="composition-grid-label" id="region-label">Region · main</span>
              <p id="static-content">Native screen content</p>
              <div class="screen-region-widgets">
                <section data-widget-key="receivables.customer-terms" style="grid-column: 1 / span 6; grid-row: 1 / span 1">
                  <span class="composition-grid-label">Widget · receivables.customer-terms</span>
                  <h2>AR terms and credit</h2><a href="#terms">Open terms and credit</a>
                </section>
                <section data-widget-key="sales.customer-details" style="grid-column: 7 / span 6; grid-row: 1 / span 1">
                  <span class="composition-grid-label">Widget · sales.customer-details</span>
                  <h2>Customer details</h2><p>Active customer</p>
                </section>
              </div>
            </section>
          </div></main></body></html>`);
        const first = await page.locator('[data-widget-key="receivables.customer-terms"]').boundingBox();
        const second = await page.locator('[data-widget-key="sales.customer-details"]').boundingBox();
        const label = await page.locator('#region-label').boundingBox();
        const content = await page.locator('#static-content').boundingBox();
        expect(first!.y).toBeGreaterThanOrEqual(label!.y + label!.height);
        expect(first!.y).toBeGreaterThanOrEqual(content!.y + content!.height);
        if (width > 640) {
          expect(Math.abs(first!.y - second!.y)).toBeLessThan(1);
          expect(second!.x).toBeGreaterThan(first!.x + first!.width);
        } else {
          expect(second!.y).toBeGreaterThanOrEqual(first!.y + first!.height);
          expect(Math.abs(first!.x - second!.x)).toBeLessThan(1);
        }
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        await expect(page.getByRole('link', { name: 'Open terms and credit' })).toBeVisible();
      } finally { await context.close(); }
    });
  }
}
