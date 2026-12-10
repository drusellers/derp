import { browserAuthenticationState } from '../browser-authentication';
import { test, expect, type Page } from '@playwright/test';

// Run only against an explicitly selected migrated disposable database with v23 setup.
function hidden(html: string, name: string): string {
  const escaped = name.replace(/[.*+?^$()|[\]\\]/g, '\\$&');
  const match = html.match(new RegExp('<input(?=[^>]*name="' + escaped + '")(?=[^>]*value="([^"]*)")[^>]*>'));
  return match?.[1].replace(/&amp;/g, '&') ?? '';
}
async function post(page: Page, path: string, values: Record<string, string>): Promise<string> {
  const html = await (await page.request.get(path)).text();
  for (const key of ['Input.NewId', 'Input.Id', 'Input.CommandId']) {
    if (!values[key] && hidden(html, key)) values[key] = hidden(html, key);
  }
  values.__RequestVerificationToken = hidden(html, '__RequestVerificationToken');
  const result = await page.request.post(path, { form: values, maxRedirects: 0 });
  expect(result.status(), await result.text()).toBe(302);
  return result.headers().location;
}

for (const javaScriptEnabled of [true, false]) {
  test(`vendor enrollment → PO 850 test preview, JavaScript ${javaScriptEnabled}`, async ({ browser, baseURL }) => {
    const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled, baseURL });
    const page = await context.newPage();
    const number = 'EDI-' + crypto.randomUUID().slice(0, 8);
    await post(page, '/master-data/vendors/new', {
      'Input.Number': number, 'Input.Name': 'EDI browser vendor', 'Input.IsActive': 'true',
    });
    await post(page, '/master-data/items/new', {
      'Input.Number': number, 'Input.Name': 'EDI item', 'Input.StockingUnit': 'EA', 'Input.StandardPrice': '99',
    });
    await post(page, '/procure-to-pay/supplier-items', {
      'Input.ItemNumber': number, 'Input.VendorNumber': number, 'Input.UnitPrice': '12.3456',
      'Input.VendorItemNumber': 'PART-123', 'Input.LeadTimeDays': '0',
    });
    const order = await post(page, '/procure-to-pay/orders/new', {
      'Input.PartnerNumber': number, 'Input.Date': '2026-01-15',
    });
    await post(page, order, {
      'Input.Action': 'AddLine', 'Input.ItemNumber': number, 'Input.Quantity': '2.5', 'Input.Price': '12.3456',
    });
    await page.goto(order);
    await expect(page.getByRole('link', { name: 'View X12 doc', exact: true })).toHaveCount(0);
    await page.getByRole('link', { name: 'Set up this vendor as an EDI trading partner', exact: true }).click();
    await expect(page.locator('[name="Input.Name"]')).toHaveValue('EDI browser vendor');
    for (const [field, value] of Object.entries({
      LocalInterchangeId: 'DERP', LocalApplicationId: 'DERP',
      RemoteInterchangeId: 'VENDOR', RemoteApplicationId: 'VENDOR',
    })) await page.locator(`[name="Input.${field}"]`).fill(value);
    await page.locator('[name="Input.UsageIndicator"]').selectOption('P');
    await page.getByRole('button', { name: 'Save partner profile', exact: true }).click();
    await expect(page).toHaveURL(/#order-workspace$/);
    await page.getByRole('link', { name: 'View X12 doc', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('X12 850 preview');
    await expect(page.getByText('Preview only — do not send.', { exact: true })).toBeVisible();
    await expect(page.locator('pre')).toContainText('PO1*1*2.5*EA*12.3456**VP*PART-123~');
    await expect(page.getByText('T — Test', { exact: true })).toBeVisible();
    const response = await page.request.get(await page.getByRole('link', { name: 'Download test preview (.preview.x12)', exact: true }).getAttribute('href') as string);
    expect(response.status()).toBe(200);
    expect(await response.text()).toContain('*0*T*:~');
    for (const scheme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: scheme });
      for (const width of [390, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      }
    }
    await page.screenshot({ path: test.info().outputPath('po-x12-preview.png'), fullPage: true });
    await context.close();
  });
}
