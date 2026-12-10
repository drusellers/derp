import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

// Use an explicitly disposable migrated database through ConnectionStrings__Derp.
for (const width of [390, 1440]) for (const javaScriptEnabled of [false, true]) {
  test(`packaged item measurements ${width} JS=${javaScriptEnabled}`, async ({ browser, baseURL }) => {
    const context = await browser.newContext({ storageState: browserAuthenticationState(), baseURL, viewport: { width, height: 1000 }, javaScriptEnabled });
    try {
      const page = await context.newPage();
      const errors: string[] = [];
      page.on('pageerror', error => errors.push(error.message));
      await page.goto('/master-data/items/new');
      await page.getByLabel('Name', { exact: true }).fill('Measured package ' + crypto.randomUUID());
      await page.getByRole('button', { name: 'Save item', exact: true }).click();
      await page.getByRole('link', { name: 'Inspect and maintain packaged measurements', exact: true }).click();
      const path = page.url();
      await page.evaluate(theme => document.documentElement.dataset.theme = theme, width === 390 ? 'dark' : 'light');
      await expect(page.getByText('No packaged measurements recorded.', { exact: true })).toBeVisible();
      await expect(page.getByLabel('Length unit for all three dimensions')).toHaveValue('');
      await expect(page.getByLabel('Mass unit', { exact: true })).toHaveValue('');
      await page.getByLabel('Represented quantity (EA)', { exact: true }).fill('12');
      await page.getByLabel('Outer height', { exact: true }).fill('120');
      await page.getByLabel('Outer width', { exact: true }).fill('80');
      await page.getByLabel('Outer length', { exact: true }).fill('200');
      await page.getByLabel('Length unit for all three dimensions').selectOption({ label: 'Millimeter' });
      await page.getByLabel('Gross weight including packaging', { exact: true }).fill('450');
      await page.getByLabel('Mass unit', { exact: true }).selectOption({ label: 'Gram' });
      // Bypass native range/step checks to exercise the server's precision rejection and redisplay.
      await page.getByLabel('Outer height', { exact: true }).fill('120.00001');
      await page.locator('form.editor').evaluate(form => (form as HTMLFormElement).noValidate = true);
      await page.getByRole('button', { name: 'Save packaged measurements', exact: true }).click();
      await expect(page.locator('.validation-summary-errors')).toContainText('without rounding');
      await expect(page.getByLabel('Outer height', { exact: true })).toHaveValue('120.00001');
      await expect(page.getByLabel('Outer length', { exact: true })).toHaveValue('200');
      await expect(page.getByLabel('Mass unit', { exact: true })).toHaveValue('0');
      await page.getByLabel('Outer height', { exact: true }).fill('120');
      await page.getByRole('button', { name: 'Save packaged measurements', exact: true }).click();
      await expect(page).toHaveURL(path);
      await expect(page.getByRole('table')).toContainText('CubicMillimeter');
      await expect(page.getByRole('table')).toContainText('450 Gram');
      await page.evaluate(theme => document.documentElement.dataset.theme = theme, width === 390 ? 'dark' : 'light');
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      await page.getByRole('link', { name: 'Edit package for 12 EA', exact: true }).click();
      await expect(page.getByLabel('Represented quantity (EA)', { exact: true })).toHaveAttribute('readonly', 'readonly');
      await page.getByLabel('Gross weight including packaging', { exact: true }).fill('500');
      await page.getByRole('button', { name: 'Save packaged measurements', exact: true }).click();
      await expect(page.getByRole('table')).toContainText('500 Gram');
      await page.getByRole('link', { name: 'Edit package for 12 EA', exact: true }).click();
      await page.getByRole('button', { name: 'Remove package for 12 EA', exact: true }).click();
      await expect(page.getByText('No packaged measurements recorded.', { exact: true })).toBeVisible();
      expect(errors).toEqual([]);
    } finally { await context.close(); }
  });
}
