import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

const screens = [
  { kind: 'vendors', name: 'Vendor', key: 'purchasing.vendors.detail', widget: 'purchasing.vendor-details', root: '/master-data/vendors' },
  { kind: 'items', name: 'Item', key: 'inventory.items.detail', widget: 'inventory.item-details', root: '/master-data/items' },
  { kind: 'warehouses', name: 'Warehouse', key: 'warehouse.warehouses.detail', widget: 'warehouse.warehouse-details', root: '/warehouse/warehouses' }
];
for (const screen of screens) for (const width of [390, 1440]) for (const javaScriptEnabled of [false, true]) {
  test(`${screen.name} record/editor/catalog ${width} JS=${javaScriptEnabled}`, async ({ browser, baseURL }) => {
    const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 }, javaScriptEnabled });
    const page = await context.newPage();
    const errors: string[] = [];
    page.on('pageerror', e => errors.push(e.message));
    try {
      const name = screen.name + ' rollout ' + crypto.randomUUID();
      await page.goto(baseURL + screen.root + '/new');
      await page.getByLabel('Name', { exact: true }).fill(name);
      await page.getByRole('button', { name: 'Save ' + screen.name.toLowerCase(), exact: true }).click();
      if (screen.kind !== 'items') await page.getByRole('link', { name: 'View ' + screen.name.toLowerCase() + ' details', exact: true }).click();
      const record = page.url();
      const theme = width === 390 ? 'dark' : 'light';
      await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
      await expect(page.getByRole('heading', { level: 1 })).toHaveText(name);
      await expect(page.locator('[data-screen-template="master"]')).toBeVisible();
      await expect(page.locator('[data-widget-key="' + screen.widget + '"]')).toHaveCount(1);
      await expect(page.getByRole('link', { name: 'Edit role layout', exact: true }).locator('svg')).toBeVisible();
      await page.getByRole('link', { name: 'Edit ' + screen.name.toLowerCase(), exact: true }).click();
      await expect(page).toHaveURL(record + '/edit');
      await expect(page.getByLabel('Name', { exact: true })).toHaveValue(name);
      await page.goto(record);
      if (screen.kind === 'items') {
        await page.getByRole('link', { name: 'Inventory, vendors and open demand', exact: true }).click();
        await expect(page).toHaveURL(record + '/inventory');
        await expect(page.getByRole('heading', { name: 'Inventory levels', exact: true })).toBeVisible();
        await page.getByRole('link', { name: 'View item details', exact: true }).click();
      }
      await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
      if (await page.locator('input[name="Input.Source"]').inputValue() === 'role') {
        await page.locator('.layout-editor-reset > summary').click();
        await page.getByRole('button', { name: 'Use global default for Sales', exact: true }).click();
        await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
      }
      await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
      await expect(page.getByRole('heading', { name: 'Edit ' + screen.name.toLowerCase() + ' layout', exact: true })).toBeVisible();
      await expect(page.getByRole('img', { name: 'Entity screen regions', exact: true })).toBeVisible();
      const card = page.locator('[data-editor-widget="' + screen.widget + '"]');
      if (javaScriptEnabled) {
        await card.getByRole('slider').focus();
        for (let i = 0; i < 6; i++) await page.keyboard.press('ArrowLeft');
        await expect(card.getByRole('slider')).toHaveAttribute('aria-valuenow', '6');
      } else await card.getByLabel('Width (1–12 columns)', { exact: true }).fill('6');
      await page.getByRole('combobox', { name: 'Region', exact: true }).selectOption('aside');
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      await page.getByRole('button', { name: 'Save Sales layout', exact: true }).click();
      await expect(page).toHaveURL(record);
      await expect(page.locator('[data-region-key="aside"] [data-widget-key="' + screen.widget + '"]')).toHaveAttribute('style', /span 6/);
      await page.goto(baseURL + '/ui/screens/' + screen.key);
      await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
      await expect(page.getByRole('heading', { level: 1 })).toHaveText('Screen Management');
      await expect(page.getByRole('table', { name: 'Registered composable screens', exact: true }).getByRole('row')).toHaveCount(5);
      await expect(page.getByRole('table', { name: 'Shared role layout selection', exact: true })).toContainText('Sales');
      const layoutLink = page.getByRole('table', { name: 'Saved presentation layouts', exact: true }).getByRole('link').first();
      await layoutLink.click();
      await expect(page.getByRole('table', { name: 'Saved widget placements', exact: true })).toContainText(screen.widget);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      if (screen.kind === 'items' && javaScriptEnabled && width === 1440) await page.screenshot({ path: test.info().outputPath('screen-management.png'), fullPage: true });
      await page.goto(record);
      await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
      await page.locator('.layout-editor-reset > summary').click();
      await page.getByRole('button', { name: 'Use global default for Sales', exact: true }).click();
      await expect(page).toHaveURL(record);
      expect(errors).toEqual([]);
    } finally { await context.close().catch(() => {}); }
  });
}
