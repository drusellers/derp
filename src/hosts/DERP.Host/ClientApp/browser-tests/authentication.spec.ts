import { test, expect } from '@playwright/test';
import { disposablePassword } from '../browser-authentication';

test.use({ storageState: { cookies: [], origins: [] } });
test('real login, protected navigation, logout and fresh login', async ({ page }) => {
  await page.goto('/finance');
  await expect(page).toHaveURL(/\/authentication\/login/);
  await page.getByLabel('Username').fill('sa');
  await page.getByLabel('Password', { exact: true }).fill(disposablePassword);
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(page).toHaveURL(/\/finance$/);
  await expect(page.getByRole('heading', { name: 'General Accounting', exact: true })).toBeVisible();
  const mobile = page.locator('.mobile-navigation > summary');
  const sidebar = page.locator('.app-sidebar');
  if (await mobile.isVisible()) await mobile.click();
  const account = sidebar.locator('.sidebar-account:visible');
  await expect(account).toContainText('sa');
  await account.getByRole('button', { name: 'Sign out', exact: true }).click();
  await expect(page).toHaveURL(/\/authentication\/login$/);
  await page.goto('/finance');
  await expect(page).toHaveURL(/\/authentication\/login/);
  await page.getByLabel('Username').fill('sa');
  await page.getByLabel('Password', { exact: true }).fill(disposablePassword);
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(page).toHaveURL(/\/finance$/);
});
