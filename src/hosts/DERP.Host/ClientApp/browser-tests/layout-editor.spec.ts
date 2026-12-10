import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const theme of ['light', 'dark']) {
  for (const width of [320, 1440]) {
    for (const javaScriptEnabled of [false, true]) {
      test(`Native role layout editor ${theme} ${width} JS=${javaScriptEnabled}`, async ({ browser, baseURL }) => {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 }, javaScriptEnabled });
        const page = await context.newPage();
        try {
          await page.goto(baseURL + '/master-data/customers/new');
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          await page.getByLabel('Customer name', { exact: true }).fill('Layout browser ' + crypto.randomUUID());
          await page.getByLabel('Contact name', { exact: true }).fill('Layout contact');
          await page.getByRole('button', { name: 'Save customer', exact: true }).click();
          await page.getByRole('link', { name: 'View customer details', exact: true }).click();
          const detail = page.url();
          await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          await expect(page.getByRole('heading', { name: 'Edit customer layout', exact: true })).toBeVisible();
          await expect(page.locator('[data-editor-widget]')).toHaveCount(2);
          const regionMap = page.getByRole('img', { name: 'Entity screen regions', exact: true });
          await expect(regionMap).toBeVisible();
          await expect(regionMap.locator('text')).toHaveText(['Breadcrumb', 'Identity', 'Actions', 'Navigation', 'Summary', 'Main', 'Primary content', 'Aside', 'Supporting']);
          await expect(page.locator('.entity-region-map figcaption')).toContainText('Aside stacks below Main');
          await page.getByLabel('Widget', { exact: true }).selectOption('sales.customer-open-orders');
          await page.getByRole('button', { name: 'Add widget', exact: true }).click();
          const settingsFor = async (card: import('@playwright/test').Locator) => {
            if (!javaScriptEnabled) return card;
            await card.locator('[data-layout-select]').click();
            return page.locator('[data-layout-inspector] [data-layout-settings]:not([hidden])');
          };
          const sales = page.locator('[data-editor-widget="sales.customer-open-orders"]');
          await expect(sales).toBeVisible();
          await (await settingsFor(sales)).getByRole('button', { name: 'Move Open sales orders up', exact: true }).click();
          await expect(page.locator('[data-editor-widget]').nth(1)).toHaveAttribute('data-editor-widget', 'sales.customer-open-orders');
          const details = page.locator('[data-editor-widget="sales.customer-details"]');
          const detailsSettings = await settingsFor(details);
          await detailsSettings.getByLabel('Width (1–12 columns)', { exact: true }).fill('6');
          await detailsSettings.getByLabel('Show contact details', { exact: true }).uncheck();
          await (await settingsFor(sales)).getByLabel('Width (1–12 columns)', { exact: true }).fill('6');
          await (await settingsFor(page.locator('[data-editor-widget="receivables.customer-terms"]'))).getByLabel('Show this widget', { exact: true }).uncheck();
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await page.getByRole('button', { name: 'Save Sales layout', exact: true }).click();
          await expect(page).toHaveURL(detail);
          await expect(page.getByRole('heading', { name: 'Open orders', exact: true })).toBeVisible();
          await expect(page.getByRole('heading', { name: 'AR terms and credit', exact: true })).toHaveCount(0);
          await expect(page.getByText('Layout contact', { exact: true })).toHaveCount(0);
          await expect(page.locator('[data-widget-key="sales.customer-details"]')).toHaveAttribute('style', /span 6/);
          await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
          await page.locator('.layout-editor-reset > summary').click();
          await page.getByRole('button', { name: 'Use global default for Sales', exact: true }).click();
          await expect(page).toHaveURL(detail);
          await expect(page.getByRole('heading', { name: 'AR terms and credit', exact: true })).toBeVisible();
          await expect(page.getByRole('heading', { name: 'Open orders', exact: true })).toHaveCount(0);
          await expect(page.getByText('Layout contact', { exact: true })).toBeVisible();
          // Switching roles after a draft POST must GET the editor, not replay ?handler=Change.
          await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
          await page.getByLabel('Widget', { exact: true }).selectOption('sales.customer-open-orders');
          await page.getByRole('button', { name: 'Add widget', exact: true }).click();
          const role = page.getByLabel('Work as', { exact: true });
          if (javaScriptEnabled) {
            await Promise.all([
              page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
              role.selectOption('accounting')
            ]);
          } else {
            await role.selectOption('accounting');
            await page.getByRole('button', { name: 'Apply role', exact: true }).click();
          }
          await expect(page).toHaveURL(detail + '/layout');
          await expect(page.getByRole('heading', { name: 'Edit customer layout', exact: true })).toBeVisible();
          await expect(page.locator('.entity-identity__meta')).toContainText('Work as Accounting');
          await expect(page.locator('[data-editor-widget]')).toHaveCount(2);
        } finally { await context.close(); }
      });
    }
  }
}
