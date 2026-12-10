import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

// Presentation-only fixture. Actual query activation/access and rendered labels have Web test coverage.
const web = fileURLToPath(new URL('../../', import.meta.url));
const css = (path: string) => readFileSync(web + 'wwwroot/css/' + path, 'utf8');

for (const theme of ['light', 'dark']) {
  for (const width of [320, 768, 1440]) {
    test(`Composition grid ${theme} ${width} keeps labels readable and controls usable`, async ({ browser }) => {
      const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 } });
      const page = await context.newPage();
      try {
        await page.setContent(`<!doctype html><html lang="en" data-theme="${theme}"><head><meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <style>${css('tokens.css')}\n${css('site.css')}\n${css('composition-grid.css')}</style></head><body>
          <main id="main"><div data-screen-grid="sales.customers.detail" class="composition-grid-screen">
            <span class="composition-grid-label">Screen · sales.customers.detail</span>
            <h1>Customer</h1>
            <section data-region-key="main" aria-label="Customer information">
              <span class="composition-grid-label">Region · main</span>
              <section data-widget-key="sales.customer-details">
                <span class="composition-grid-label">Widget · sales.customer-details</span>
                <h2>Customer details</h2><label>Name <input value="Customer"></label>
              </section>
              <section data-widget-key="receivables.customer-terms">
                <span class="composition-grid-label">Widget · receivables.customer-terms</span>
                <h2>AR terms and credit</h2><p>PREPAY · Payment before fulfillment</p>
                <a href="#terms">Open terms and credit</a>
              </section>
            </section>
            <section data-region-key="empty"><span class="composition-grid-label">Region · empty</span></section>
            <section data-region-key="long"><span class="composition-grid-label">Region · long</span>
              <section data-widget-key="long-widget"><span class="composition-grid-label">Widget · receivables.${'a'.repeat(100)}</span></section>
            </section>
          </div></main><section data-region-key="outside" id="outside">Not a composed screen</section></body></html>`);
        await expect(page.locator('[data-screen-grid] > .composition-grid-label')).toHaveText('Screen · sales.customers.detail');
        await expect(page.locator('[data-region-key="empty"] > .composition-grid-label')).toBeVisible();
        await page.getByLabel('Name', { exact: true }).fill('Unsaved browser-only edit');
        await expect(page.getByLabel('Name', { exact: true })).toHaveValue('Unsaved browser-only edit');
        const link = page.getByRole('link', { name: 'Open terms and credit' });
        await link.click();
        await expect(link).toBeFocused();
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        const geometry = await page.locator('.composition-grid-label').evaluateAll(nodes => nodes.map(node => {
          const label = node.getBoundingClientRect();
          const owner = node.parentElement!.getBoundingClientRect();
          return label.width > 0 && label.left >= owner.left && label.right <= owner.right;
        }));
        expect(geometry.every(Boolean)).toBe(true);
        expect(await page.locator('#outside').evaluate(node => getComputedStyle(node).borderTopStyle)).toBe('none');
        const widgetLabel = await page.locator('[data-widget-key="sales.customer-details"] > .composition-grid-label').boundingBox();
        const widgetHeading = await page.getByRole('heading', { name: 'Customer details' }).boundingBox();
        expect(widgetLabel!.y + widgetLabel!.height).toBeLessThanOrEqual(widgetHeading!.y);
        if (width === 1440) await page.screenshot({ path: test.info().outputPath(`grid-${theme}.png`), fullPage: true });
      } finally { await context.close(); }
    });
  }
}
