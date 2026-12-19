import { browserAuthenticationState } from '../browser-authentication';
import { test, expect, type Page } from '@playwright/test';

async function postItemFixture(page: Page, path: string, fields: Record<string, string>) {
  const get = await page.request.get(path);
  expect(get.ok()).toBeTruthy();
  const html = await get.text();
  const hidden = (name: string) => html.match(new RegExp(`<input(?=[^>]*name="${name.replaceAll('.', '\\.')}")[^>]*>`))?.[0]
    ?.match(/value="([^"]+)"/)?.[1] ?? '';
  const response = await page.request.post(path, { maxRedirects: 0, form: {
    '__RequestVerificationToken': hidden('__RequestVerificationToken'), 'Input.NewId': hidden('Input.NewId'),
    'Input.Id': hidden('Input.Id'), 'Input.CommandId': crypto.randomUUID(), ...fields,
  } });
  expect(response.status(), `${path}: ${(await response.text()).match(/<li>[^<]+<\/li>/g)?.slice(-8).join(' ') ?? ''}`).toBe(302);
  return response.headers().location;
}

test('Sales item widgets separate available stock and expected purchases', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ baseURL, storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await context.newPage();
  const item = process.env.DERP_BROWSER_ITEM_WIDGET_ID ?? crypto.randomUUID();
  const path = `/master-data/items/${item}`;
  const number = `AS-${crypto.randomUUID().slice(0, 8).toUpperCase()}`;
  const today = new Date().toISOString().slice(0, 10);
  const due = new Date(Date.now() + 7 * 86400000).toISOString().slice(0, 10);
  const pickRole = async (role: string) => {
    await page.getByLabel('Work as', { exact: true }).selectOption(role);
    await page.getByRole('button', { name: 'Apply role', exact: true }).click();
  };
  try {
    const empty = await postItemFixture(page, '/master-data/items/new', { 'Input.Name': 'Item without purchases', 'Input.StockingUnit': 'EA' });
    expect(await postItemFixture(page, '/master-data/items/new', {
      'Input.NewId': item, 'Input.Number': number, 'Input.Name': 'Item sales fixture', 'Input.StockingUnit': 'EA',
    })).toBe(path);
    const warehousePath = await postItemFixture(page, '/warehouse/warehouses/new', {
      'Input.Number': number, 'Input.Name': 'Sales fixture warehouse',
    });
    const warehouse = warehousePath.match(/[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}/i)![0];
    const bins = await page.request.get(`/api/wms/warehouse/warehouses/${warehouse}/bins`);
    expect(bins.ok()).toBeTruthy();
    const [{ id: bin }] = (await bins.json()).data;
    const token = (await (await page.request.get('/api/antiforgery')).json()).data.requestToken;
    const stock = await page.request.post('/api/wms/stock/post', { headers: { 'X-CSRF-TOKEN': token }, data: {
      commandId: crypto.randomUUID(), kind: 0, itemId: item, destinationBinId: bin, quantity: 12,
      movementDate: today, reason: 'Browser fixture opening stock',
    } });
    expect(stock.ok(), await stock.text()).toBeTruthy();
    await postItemFixture(page, '/master-data/vendors/new', { 'Input.Number': number, 'Input.Name': 'Sales fixture vendor', 'Input.IsActive': 'true' });
    await postItemFixture(page, '/procure-to-pay/supplier-items', {
      'Input.VendorNumber': number, 'Input.ItemNumber': number, 'Input.UnitPrice': '19.8765', 'Input.VendorItemNumber': number, 'Input.LeadTimeDays': '0',
    });
    const po = await postItemFixture(page, '/procure-to-pay/orders/new', { 'Input.PartnerNumber': number, 'Input.Date': today });
    await postItemFixture(page, po, { 'Input.Action': 'AddLine', 'Input.ItemNumber': number, 'Input.Quantity': '7', 'Input.Price': '19.8765' });
    await postItemFixture(page, po, { 'Input.Action': 'Submit' });
    await page.goto(po);
    await page.getByRole('button', { name: 'Approve order', exact: true }).click();
    await postItemFixture(page, po, { 'Input.Action': 'Schedule', 'Input.LineNumber': '1', 'Input.WarehouseCode': number, 'Input.Date': due });

    await page.goto(path);
    await pickRole('sales');
    await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
    let added = false;
    for (const key of ['planning.item-availability', 'purchasing.item-open-purchase-orders']) {
      if (await page.locator(`[data-editor-widget="${key}"]`).count()) continue;
      await page.getByLabel('Widget', { exact: true }).selectOption(key);
      await page.getByRole('button', { name: 'Add widget', exact: true }).click();
      added = true;
    }
    if (added) await page.getByRole('button', { name: 'Save Sales layout', exact: true }).click();
    expect((await page.goto(path))?.status()).toBe(200);
    await expect(page.getByRole('heading', { name: 'Item details', exact: true })).toBeVisible();
    const atp = page.locator('[data-widget-key="planning.item-availability"]');
    await expect(atp.getByRole('row').filter({ has: page.getByRole('rowheader', { name: `${number} · Sales fixture warehouse`, exact: true }) })
      .getByRole('cell')).toHaveText(['12', '0', '12']);
    const incoming = page.locator('[data-widget-key="purchasing.item-open-purchase-orders"]');
    await expect(incoming.getByRole('row', { name: /Sales fixture warehouse/ })).toContainText(due);
    await expect(incoming.getByRole('cell', { name: '7', exact: true })).toBeVisible();
    await expect(incoming).not.toContainText('19.8765');
    await page.getByRole('link', { name: 'Event history', exact: true }).click();
    await expect(page.locator('[data-widget-key="events.entity-history"]')).toBeVisible();
    await expect(atp).toHaveCount(0);
    await page.goto(empty);
    await expect(incoming).toContainText('No open purchase orders for this item.');
    await page.goto(path);
    await pickRole('accounting');
    await expect(page).toHaveURL(path);
    await expect(page.getByRole('heading', { name: 'Item details', exact: true })).toBeVisible();
    await expect(atp).toHaveCount(0);
    await expect(incoming).toHaveCount(0);
    expect((await page.goto(`/master-data/items/${crypto.randomUUID()}`))?.status()).toBe(404);
  } finally {
    await context.close();
  }
});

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
