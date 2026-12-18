import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const theme of ['light', 'dark']) {
  for (const width of [320, 1440]) {
    for (const javaScriptEnabled of [false, true]) {
      test(`Entity anatomy ${theme} ${width} JS=${javaScriptEnabled}`, async ({ browser, baseURL }) => {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 }, javaScriptEnabled });
        const page = await context.newPage();
        try {
          const name = 'Entity anatomy ' + crypto.randomUUID();
          await page.goto(baseURL + '/master-data/customers/new');
          await page.getByLabel('Customer name', { exact: true }).fill(name);
          await page.getByRole('button', { name: 'Save customer', exact: true }).click();
          await page.getByRole('link', { name: 'View customer details', exact: true }).click();
          const number = await page.locator('.entity-identity__identifier').innerText();
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          const detail = page.url();
          await expect(page.locator('[data-screen-template="master"]')).toBeVisible();
          await expect(page.getByRole('heading', { level: 1 })).toHaveText(name);
          const breadcrumbs = page.getByRole('navigation', { name: 'Breadcrumb', exact: true });
          await expect(breadcrumbs).toContainText(number);
          const settings = page.getByRole('link', { name: 'Edit role layout', exact: true });
          await expect(settings.locator('svg')).toBeVisible();
          await expect(settings).toHaveAttribute('title', 'Edit role layout');
          const viewTools = page.locator('.app-footer .view-tools');
          await expect(viewTools.locator('[data-view-kind="configurable"]')).toContainText('Configurable view · Role layout');
          await expect(viewTools.getByRole('link', { name: 'Edit role layout', exact: true })).toBeVisible();
          await expect(page.locator('.workspace-bar [data-layout-settings]')).toHaveCount(0);
          await settings.focus();
          await expect(settings).toBeFocused();
          const gearBox = await settings.boundingBox();
          expect(gearBox!.width).toBeGreaterThanOrEqual(44);
          expect(gearBox!.height).toBeGreaterThanOrEqual(44);
          await expect(page.locator('.entity-actions [data-layout-settings]')).toHaveCount(0);
          const views = page.getByRole('navigation', { name: 'Record views', exact: true });
          await expect(views.getByRole('link', { name: 'Overview', exact: true })).toHaveAttribute('aria-current', 'page');
          await views.getByRole('link', { name: 'Orders', exact: true }).focus();
          await page.keyboard.press('Enter');
          await expect(page).toHaveURL(/tab=orders/);
          await expect(settings).toHaveCount(0);
          await expect(page.locator('[data-widget-key]')).toHaveCount(1);
          await expect(page.locator('[data-widget-key="sales.customer-open-orders"]')).toBeVisible();
          await expect(views.getByRole('link', { name: 'Orders', exact: true })).toHaveAttribute('aria-current', 'page');
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await views.getByRole('link', { name: 'Overview', exact: true }).click();
          const main = await page.locator('.entity-view > [data-region-key="main"]').boundingBox();
          const aside = await page.locator('.entity-view > [data-region-key="aside"]').boundingBox();
          if (width === 1440) expect(aside!.x).toBeGreaterThan(main!.x + main!.width);
          else expect(aside!.y).toBeGreaterThanOrEqual(main!.y + main!.height);
          const ids = await page.locator('.entity-section [id]').evaluateAll(nodes => nodes.map(n => n.id));
          expect(new Set(ids).size).toBe(ids.length);
          await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          await expect(page.locator('[data-screen-template="editor"]')).toBeVisible();
          await expect(page.getByRole('heading', { level: 1 })).toHaveText('Edit customer layout');
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await page.getByRole('link', { name: 'Cancel and return to customer', exact: true }).click();
          await expect(page).toHaveURL(detail);
          // Prove the transaction template against a real empty draft, without simulated business content.
          await page.goto(baseURL + '/order-to-cash/orders/new');
          await page.locator('select[name="Input.PartnerNumber"]').selectOption(number);
          await page.getByRole('button', { name: 'Create draft order', exact: true }).click();
          await page.getByRole('link', { name: 'Order document and maintenance', exact: true }).click();
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          await expect(page.locator('[data-screen-template="transaction"]')).toBeVisible();
          await expect(page.getByRole('heading', { level: 1 })).toHaveCount(1);
          await expect(page.getByRole('button', { name: 'Submit for approval', exact: true })).toBeVisible();
          await expect(page.getByRole('table', { name: 'Agreed order lines', exact: true })).toBeVisible();
          const record = await page.locator('.entity-screen--transaction').boundingBox();
          const body = await page.locator('.entity-screen--transaction [data-region-key="main"]').boundingBox();
          expect(Math.abs(record!.width - body!.width)).toBeLessThan(2);
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          if (width === 1440 && javaScriptEnabled) await page.screenshot({ path: test.info().outputPath('entity-transaction-' + theme + '.png'), fullPage: true });
        } finally { await context.close(); }
      });
    }
  }
}
