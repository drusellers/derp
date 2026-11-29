import { test, expect, type Page } from '@playwright/test';

// Run only against an explicitly selected, disposable migrated database.
const hidden = (html: string, name: string) => {
  const input = html.match(new RegExp('<input(?=[^>]*name="' + name.replaceAll('.', '\\.') + '")[^>]*>'))?.[0] ?? '';
  return input.match(/value="([^"]*)"/)?.[1] ?? '';
};
async function post(page: Page, path: string, values: Record<string, string>) {
  const html = await (await page.request.get(path.split('?')[0])).text();
  const response = await page.request.post(path, { maxRedirects: 0, form: {
    'Input.Id': hidden(html, 'Input.Id'), 'Input.NewId': hidden(html, 'Input.NewId'), 'Input.CommandId': crypto.randomUUID(),
    '__RequestVerificationToken': hidden(html, '__RequestVerificationToken'), ...values,
  } });
  expect(response.status(), await response.text()).toBe(302);
  return response.headers().location;
}
async function exercise(page: Page, purchase: boolean) {
  const number = 'DOC-' + crypto.randomUUID().slice(0, 8);
  const area = purchase ? 'purchasing' : 'sales';
  const flow = purchase ? 'procure-to-pay' : 'order-to-cash';
  await post(page, `/master-data/${purchase ? 'vendors' : 'customers'}/new`, {
    'Input.Number': number, 'Input.Name': 'Order document party', 'Input.IsActive': 'true',
  });
  await post(page, '/master-data/items/new', {
    'Input.Number': number, 'Input.Name': 'Order document item', 'Input.StandardPrice': '7', 'Input.StockingUnit': 'EA',
  });
  if (purchase) await post(page, '/procure-to-pay/supplier-items', {
    'Input.ItemNumber': number, 'Input.VendorNumber': number, 'Input.UnitPrice': '7',
    'Input.VendorItemNumber': number, 'Input.LeadTimeDays': '0',
  });
  const document = await post(page, `/${area}/orders/new`, { 'Input.PartnerNumber': number, 'Input.Date': '2026-01-15' });
  await page.goto(document + '/edit');
  await page.getByRole('button', { name: 'Add a line row', exact: true }).click();
  await page.locator('[name="Input.Lines[0].ItemNumber"]').fill(number);
  await page.locator('[name="Input.Lines[0].Quantity"]').fill('2');
  await page.locator('[name="Input.Lines[0].Price"]').fill('7');
  await page.getByRole('button', { name: 'Save draft', exact: true }).click();
  await expect(page).toHaveURL(document);
  await expect(page.getByRole('table', { name: 'Agreed order lines' })).toContainText('Order document item');
  await page.getByRole('button', { name: 'Submit for approval', exact: true }).click();
  await expect(page.locator('#order-approval')).toBeVisible();
  await page.locator('[name="Input.Reason"]').first().fill('Correct agreed quantity');
  await page.getByRole('button', { name: 'Return for changes', exact: true }).click();
  await expect(page.getByRole('table', { name: 'Order operation history' })).toContainText('Correct agreed quantity');
  await page.getByRole('button', { name: 'Revise to draft', exact: true }).click();
  await page.getByRole('link', { name: 'Edit draft header and lines' }).click();
  await page.locator('[name="Input.Lines[0].Quantity"]').fill('3');
  await page.getByRole('button', { name: 'Save draft', exact: true }).click();
  await page.getByRole('button', { name: 'Submit for approval', exact: true }).click();
  const id = document.split('/').pop();
  await page.goto(`/${flow}/orders/${id}`);
  await expect(page.locator('#order-approval')).toBeVisible();
  await page.getByRole('button', { name: 'Approve order', exact: true }).click();
  await expect(page).toHaveURL(`/${flow}/orders/${id}`);
  await expect(page.locator('#order-approval')).toHaveCount(0);
  await page.goto(document);
  await expect(page.getByRole('table', { name: 'Order operation history' })).toContainText('accepted');
  expect(await page.locator('form form').count()).toBe(0);
  expect(await page.evaluate(() => window.document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await page.screenshot({ path: test.info().outputPath('order-document.png'), fullPage: true });
}
for (const purchase of [false, true]) {
  for (const width of [390, 1440]) {
    for (const colorScheme of ['light', 'dark'] as const) {
      test(`${purchase ? 'purchase' : 'sales'} document ${width}px ${colorScheme}`, async ({ page }) => {
        await page.setViewportSize({ width, height: 900 });
        await page.emulateMedia({ colorScheme });
        await exercise(page, purchase);
      });
    }
  }
  test(`${purchase ? 'purchase' : 'sales'} document without JavaScript`, async ({ browser, baseURL }) => {
    const context = await browser.newContext({ javaScriptEnabled: false, baseURL, viewport: { width: 390, height: 900 } });
    await exercise(await context.newPage(), purchase);
    await context.close();
  });
}
