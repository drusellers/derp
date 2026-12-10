import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

test('configuration filters work without JavaScript and reflow in both themes', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto('/configuration?Search=no-matching-configuration-browser-check');
  await expect(page.getByRole('heading', { name: 'Configuration', exact: true })).toBeVisible();
  await expect(page.getByText('No configuration rows match these filters.')).toBeVisible();
  await expect(page.locator('#ShowValues')).not.toBeChecked();
  for (const theme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme: theme });
    for (const width of [320, 768, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    }
  }
  await page.locator('#GlobalOnly').check();
  await page.locator('#Status').selectOption('all');
  await page.getByRole('button', { name: 'Filter', exact: true }).click();
  await expect(page.locator('#GlobalOnly')).toBeChecked();
  await expect(page.locator('#Status')).toHaveValue('all');
  await expect(page.getByText('No configuration rows match these filters.')).toBeVisible();
  await page.getByRole('link', { name: 'Reset filters', exact: true }).click();
  await expect(page.locator('#Search')).toHaveValue('');
  await expect(page.locator('#Status')).toHaveValue('active');
  await expect(page.locator('#GlobalOnly')).not.toBeChecked();
  await context.close();
});
