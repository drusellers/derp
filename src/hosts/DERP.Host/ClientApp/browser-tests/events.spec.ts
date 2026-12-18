import { browserAuthenticationState } from '../browser-authentication';
import { expect, test } from '@playwright/test';

test.skip(process.env.DERP_EVENT_BROWSER_ISOLATED !== '1', 'Run event workflows only against an explicitly isolated migrated browser-test database.');

test('event workspace uses real authorized counts, route navigation and registered schemas', async ({ page }) => {
  await page.goto('/administration/events');
  await expect(page.getByRole('heading', { name: 'Events', exact: true })).toBeVisible();
  await expect(page.getByText('Published 0', { exact: false })).toBeVisible();
  const navigation = page.getByRole('navigation', { name: 'Event views' });
  await navigation.getByRole('link', { name: 'Catalog', exact: true }).click();
  await expect(page).toHaveURL(/\/administration\/events\/catalog$/);
  await expect(page.getByRole('textbox', { name: 'Search', exact: true })).toBeVisible();
  await expect(page.getByRole('textbox', { name: 'From (UTC ISO 8601)', exact: true })).toHaveCount(0);
  await expect(page.getByRole('combobox', { name: 'Delivery status', exact: true })).toHaveCount(0);
  await page.getByRole('textbox', { name: 'Search', exact: true }).fill('no-such-event');
  await page.getByRole('button', { name: 'Apply filters', exact: true }).click();
  await expect(page.getByText('0 registered matches', { exact: false })).toBeVisible();
  await navigation.getByRole('link', { name: 'Catalog', exact: true }).click();
  await expect(page).toHaveURL(/\/administration\/events\/catalog$/);
  await page.getByRole('link', { name: 'derp.wms.stock.received.v1', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Registered JSON Schema' })).toBeVisible();
  await navigation.getByRole('link', { name: 'Explorer', exact: true }).click();
  await expect(page.getByText('No authorized events in this window.', { exact: false })).toBeVisible();
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test('pause and resume require native reason and confirmation and show actual retained state', async ({ page }) => {
  await page.goto('/administration/events/subscriptions');
  const subscription = page.getByRole('heading', { name: 'ims.planning.stock-received.v1', exact: true }).locator('..');
  const reason = subscription.getByRole('textbox', { name: 'Audit reason' });
  await reason.fill('Isolated browser pause verification');
  await subscription.getByRole('checkbox', { name: 'I confirm this disable operation' }).check();
  await subscription.getByRole('button', { name: 'disable', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('Subscription paused');
  await expect(subscription).toContainText('Paused');
  await subscription.getByRole('textbox', { name: 'Audit reason' }).fill('Isolated browser resume verification');
  await subscription.getByRole('checkbox', { name: 'I confirm this enable operation' }).check();
  await subscription.getByRole('button', { name: 'enable', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('Subscription enabled');
  await expect(subscription).toContainText('Enabled');
});

test('catalog and topology work without JavaScript and never imply runtime activity', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, baseURL });
  try {
    const page = await context.newPage();
    await page.goto('/administration/events/topology');
    await expect(page.getByText('Registration relationships only.', { exact: false })).toBeVisible();
    await page.getByRole('navigation', { name: 'Event views' }).getByRole('link', { name: 'Catalog', exact: true }).click();
    await expect(page.getByRole('link', { name: 'derp.wms.stock.received.v1', exact: true })).toBeVisible();
    expect(await page.locator('form[action*="/administration/events/control"]').count()).toBe(0);
  } finally { await context.close(); }
});
