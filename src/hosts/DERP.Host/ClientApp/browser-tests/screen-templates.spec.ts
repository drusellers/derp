import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const theme of ['light', 'dark']) {
  for (const width of [320, 1440]) {
    test(`Flat list filter bars ${theme} ${width}`, async ({ browser, baseURL }) => {
      const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 }, javaScriptEnabled: false });
      const page = await context.newPage();
      try {
        for (const path of ['/sales/orders', '/master-data/customers', '/purchasing/orders', '/master-data/vendors', '/master-data/items']) {
          await page.goto(baseURL + path);
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          const bar = page.getByRole('search', { name: 'Search and filters' });
          const search = bar.getByRole('searchbox');
          expect(await bar.evaluate(form => form.closest('.entity-section'))).toBeNull();
          expect(await bar.evaluate(form => form.scrollWidth <= form.clientWidth)).toBe(true);
          const searchBox = (await search.boundingBox())!;
          expect(searchBox.x).toBe((await bar.boundingBox())!.x);
          if (path.startsWith('/master-data/')) {
            const table = page.locator('[data-section-key="results"] table');
            expect(searchBox.x).toBe((await table.boundingBox())!.x);
            await expect(search).toHaveAccessibleName('Search ' + path.split('/').at(-1));
            expect(await bar.innerText()).toBe('Search');
          }
          if (path.endsWith('/orders')) {
            await expect(bar.getByLabel('Lifecycle')).toBeVisible();
            await bar.getByLabel('From', { exact: true }).fill('2026-01-01');
            await bar.getByLabel('Through', { exact: true }).fill('2026-01-31');
          }
          const term = 'NoResultsProbe9d742cf1';
          await search.fill(term);
          await bar.getByRole('button', { name: 'Search', exact: true }).click();
          await expect(page).toHaveURL(url => url.pathname === path && url.searchParams.get('Search') === term);
          await expect(search).toHaveValue(term);
          if (path.startsWith('/master-data/')) {
            await expect(page.getByRole('cell', { name: 'No results', exact: true })).toHaveAttribute('colspan', '3');
            await expect(page.locator('.results-pagination__pages')).toHaveCount(0);
          }
          if (path.endsWith('/orders')) {
            await expect(bar.getByLabel('From', { exact: true })).toHaveValue('2026-01-01');
            await expect(bar.getByLabel('Through', { exact: true })).toHaveValue('2026-01-31');
          }
        }
      } finally { await context.close(); }
    });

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
            const filters = path.startsWith('/master-data/')
              ? screen.getByRole('search', { name: 'Search and filters' })
              : screen.locator('[data-section-key="filters"]');
            await expect(filters).toBeVisible();
            const title = path.split('/').at(-1)!;
            const results = screen.locator('div[data-section-key="results"]:not(.entity-section)');
            await expect(results.getByRole('table', { name: title, exact: false })).toBeVisible();
            await expect(results.getByRole('heading', { name: 'Results', exact: true })).toHaveCount(0);
            await expect(results.locator('caption')).toHaveCount(0);
            expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
            await page.goto(baseURL + path + '?PageNumber=0');
            await expect(page.getByText('Results were not loaded.', { exact: false })).toBeVisible();
            await expect(page.locator('.entity-screen :is(.pagination, .results-pagination)')).toHaveCount(0);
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
          await expect(listRow.getByRole('img', { name: 'Configurable · Role layout' })).toBeVisible();
          await expect(listRow.getByRole('cell', { name: 'List', exact: true })).toBeVisible();
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await listRow.getByRole('link', { name: 'Customers', exact: true }).click();
          await expect(page).toHaveURL(/\/ui\/screens\/customers.list$/);
          await expect(page.getByRole('link', { name: 'Edit collection role layout', exact: true })).toHaveAttribute('href', '/ui/screens/customers.list/layout');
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
