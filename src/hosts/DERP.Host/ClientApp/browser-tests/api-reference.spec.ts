import { browserAuthenticationState } from '../browser-authentication';
import { expect, test } from '@playwright/test';

test('API reference follows subsystem ownership, supports search and preserves endpoint details', async ({ page }) => {
  await page.goto('/documentation/api');
  const sections = page.locator('details.api-section');
  expect((await sections.evaluateAll(elements => elements.map(element => element.id))).slice(0, 6)).toEqual([
    'api-section-fms', 'api-section-ims', 'api-section-mdm',
    'api-section-oms', 'api-section-pms', 'api-section-wms',
  ]);
  await expect(page.getByRole('heading', { name: 'Subsystems', exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Supporting APIs', exact: true })).toBeVisible();
  const wms = page.locator('#api-section-wms');
  await wms.locator(':scope > summary').click();
  await expect(wms.getByRole('heading', { name: 'DERP.WarehouseManagement', exact: true })).toBeVisible();
  const endpoint = wms.locator('.api-endpoint').filter({ hasText: '/api/wms/warehouse/outbound' }).first();
  await endpoint.locator(':scope > summary').click();
  await expect(endpoint.getByRole('heading', { name: 'Request', exact: true })).toBeVisible();
  await expect(endpoint.getByRole('heading', { name: 'Declared responses', exact: true })).toBeVisible();
  await page.getByRole('searchbox', { name: 'Find an endpoint' }).fill('WMS');
  await page.getByRole('button', { name: 'Search', exact: true }).click();
  await expect(sections).toHaveCount(1);
  await expect(wms).toHaveJSProperty('open', true);
  await expect(wms.getByRole('heading', { name: 'DERP.Stock', exact: true })).toBeVisible();
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test('discovery publishes canonical subsystem URLs and legacy bill options are not an alias', async ({ request }) => {
  const rootResponse = await request.get('/api');
  expect(rootResponse.ok()).toBe(true);
  const root = await rootResponse.json();
  expect(root.links.vendorBillOptions.href).toBe('/api/fms/payables/bill-options');
  expect(root.links.inventoryPlanning.href).toBe('/api/ims/planning/inventory');
  expect(root.links.supplierItems.href).toBe('/api/pms/purchasing/supplier-items');
  expect(root.links.customerAddresses.href).toBe('/api/mdm/customers/{customerId}/addresses');
  expect(root.links.antiforgery.href).toBe('/api/antiforgery');
  const choices = await request.get('/api/fms/payables/bill-options');
  expect(choices.status()).toBe(200);
  const legacy = await request.get('/api/payables/bill-options');
  expect(legacy.status()).toBe(404);
});

test('API subsystem reference and search work without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  try {
    const page = await context.newPage();
    await page.goto('/documentation/api');
    await page.getByRole('searchbox', { name: 'Find an endpoint' }).fill('DERP.Purchasing');
    await page.getByRole('button', { name: 'Search', exact: true }).click();
    await expect(page.locator('details.api-section')).toHaveCount(1);
    await expect(page.locator('#api-section-pms')).toHaveJSProperty('open', true);
    await expect(page.getByRole('heading', { name: 'DERP.Purchasing', exact: true })).toBeVisible();
  } finally {
    await context.close();
  }
});
