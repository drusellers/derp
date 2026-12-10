import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

// Select an explicitly disposable migrated database through ConnectionStrings__Derp.
for (const javaScriptEnabled of [true, false]) {
  test(`warehouse bins and default selection (JavaScript ${javaScriptEnabled})`, async ({ browser, baseURL }) => {
    const context = await browser.newContext({ storageState: browserAuthenticationState(), baseURL, javaScriptEnabled });
    try {
      const page = await context.newPage();
      const code = 'BROWSER-' + crypto.randomUUID().slice(0, 8).toUpperCase();
      await page.goto('/warehouse/warehouses/new');
      await page.getByLabel('Code', { exact: true }).fill(code);
      await page.getByLabel('Name', { exact: true }).fill('Disposable browser warehouse');
      await page.getByRole('button', { name: 'Save warehouse', exact: true }).click();
      await expect(page).toHaveURL(/\/warehouse\/warehouses\/[0-9a-f-]+$/);
      await page.getByRole('link', { name: 'Bins and default bin', exact: true }).click();
      const original = page.getByRole('row').filter({ has: page.getByRole('link', { name: 'DEFAULT', exact: true }) });
      await expect(original).toContainText('Default bin');
      await page.getByLabel('Code', { exact: true }).fill('A-01');
      await page.getByLabel('Name', { exact: true }).fill('Storage A');
      await page.getByRole('button', { name: 'Add bin', exact: true }).click();
      const added = page.getByRole('row').filter({ has: page.getByRole('link', { name: 'A-01', exact: true }) });
      await added.getByRole('button', { name: 'Make default', exact: true }).click();
      await page.reload();
      await expect(added).toContainText('Default bin');
      await expect(original.getByRole('button', { name: 'Make default', exact: true })).toBeVisible();
      await expect(page.getByRole('alert')).not.toContainText('changed');
    } finally {
      await context.close();
    }
  });
}
