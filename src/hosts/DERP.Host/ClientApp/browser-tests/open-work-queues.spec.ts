import { test, expect } from '@playwright/test';

// These tests navigate only; browser runs should point at a migrated disposable database.
test('empty queues are not missing data or denied reads', async ({ page }) => {
  await page.goto('/open-work?role=sales');
  await expect(page.locator('.open-work-section')).toHaveCount(1);
  await expect(page.locator('#draft-orders')).not.toContainText('matching documents');
  await expect(page.locator('#draft-orders')).not.toContainText('page 1');
  await expect(page.locator('#draft-orders nav')).toHaveCount(0);
  await expect(page.locator('#draft-orders')).toContainText('No matching work in this queue.');
  await expect(page.getByRole('link', { name: 'Create sales order', exact: true })).toHaveAttribute('href', '/order-to-cash/orders/new');
  await expect(page.getByText('Work unavailable.', { exact: false })).toHaveCount(0);
});

test('bad explicit role or page is rejected', async ({ page }) => {
  expect((await page.goto('/open-work?role=unknown'))?.status()).toBe(400);
  expect((await page.goto('/open-work?role=sales&draft-ordersPage=0'))?.status()).toBe(400);
});
