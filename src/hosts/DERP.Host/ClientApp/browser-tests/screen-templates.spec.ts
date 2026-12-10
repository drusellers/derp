import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const theme of ['light', 'dark']) {
  for (const width of [320, 1440]) {
    for (const javaScriptEnabled of [false, true]) {
      test(`Screen templates ${theme} ${width} JS=${javaScriptEnabled}`, async ({ browser, baseURL }) => {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 }, javaScriptEnabled });
        const page = await context.newPage();
        try {
          for (const path of ['/master-data/customers', '/master-data/vendors', '/master-data/items', '/warehouse/warehouses']) {
            await page.goto(baseURL + path);
            await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
            const screen = page.locator('[data-screen-template="list"]');
            await expect(screen).toBeVisible();
            await expect(screen.getByRole('heading', { level: 1 })).toHaveCount(1);
            await expect(screen.locator('[data-section-key="filters"]')).toBeVisible();
            await expect(screen.locator('[data-section-key="results"]')).toBeVisible();
            await expect(screen.locator('table')).toBeVisible();
            expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
            await page.goto(baseURL + path + '?PageNumber=0');
            await expect(page.getByText('Results were not loaded.', { exact: false })).toBeVisible();
            await expect(page.locator('.entity-screen .pagination')).toHaveCount(0);
          }
          await page.goto(baseURL + '/ui/templates');
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          const gallery = page.locator('.template-gallery');
          for (const family of ['List', 'Master', 'Editor', 'Transaction']) {
            await expect(gallery.getByRole('heading', { name: family, exact: true })).toBeVisible();
            await expect(gallery.getByRole('list', { name: family + ' anatomy preview', exact: true })).toBeVisible();
          }
          await expect(gallery.locator('form')).toHaveCount(0);
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await gallery.getByRole('link', { name: 'Customers', exact: true }).focus();
          await page.keyboard.press('Enter');
          await expect(page).toHaveURL(/\/master-data\/customers$/);
          await page.goto(baseURL + '/ui/screens');
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          await page.getByLabel('Find a screen', { exact: true }).fill('page:/Pages/MasterData/Customers/Index.cshtml');
          await page.getByRole('button', { name: 'Find screens', exact: true }).click();
          const listRow = page.locator('tr[data-registry-id="page:/Pages/MasterData/Customers/Index.cshtml"]');
          await expect(listRow).toContainText('Static');
          await expect(listRow).toContainText('List');
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await listRow.getByRole('link').click();
          await expect(page).toHaveURL(/\/ui\/screens\/pages.masterdata.customers.index$/);
          await expect(page.getByText('This screen has no configurable widget layout.', { exact: false })).toBeVisible();
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await page.getByRole('link', { name: 'Screen Management', exact: true }).click();
          await page.getByLabel('Find a screen', { exact: true }).fill('sales.customers.detail');
          await page.getByRole('button', { name: 'Find screens', exact: true }).click();
          const customerRow = page.locator('tr[data-registry-id="mvc:Customers.Detail"]');
          await customerRow.getByRole('link', { name: 'Customer', exact: true }).click();
          await expect(page).toHaveURL(/\/ui\/screens\/sales.customers.detail$/);
          await expect(page.getByRole('heading', { name: 'Saved layouts', exact: true })).toBeVisible();
          await expect(page.getByRole('heading', { name: 'Role assignments', exact: true })).toBeVisible();
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        } finally { await context.close(); }
      });
    }
  }
}
