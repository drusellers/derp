import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

test('account creation flows show type, ranges, number and name and preserve values while switching', async ({ page }) => {
  for (const route of ['/settings/sales-posting', '/settings/purchase-invoices', '/finance/accounts/new']) {
    await page.goto(route);
    await expect(page.locator('h1')).toBeVisible();
    if (route.endsWith('/new')) {
      await page.locator('[data-account-type]').selectOption('4');
      await expect(page.locator('[data-account-range-type="4"]')).toContainText('6000–6999');
      await expect(page.locator('[data-account-range-type="0"]')).toBeHidden();
      await page.locator('#Input_Number').fill('CUSTOM');
      await page.locator('#Input_Name').fill('Unsaved account');
      await page.locator('[data-account-type]').selectOption('1');
      await expect(page.locator('[data-account-range-type="1"]')).toContainText('2000–2999');
      await expect(page.locator('#Input_Number')).toHaveValue('CUSTOM');
    } else {
      const picker = page.locator('[data-account-picker]').first();
      await expect(picker.locator('[data-account-create]')).toBeHidden();
      await picker.locator('[data-account-mode]').selectOption('create');
      await expect(picker.locator('[data-account-existing]')).toBeHidden();
      await picker.getByLabel('Number', { exact: true }).fill('CUSTOM');
      await picker.getByLabel('Name', { exact: true }).fill('Unsaved account');
      await picker.locator('[data-account-mode]').selectOption('select');
      await picker.locator('[data-account-mode]').selectOption('create');
      await expect(picker.getByLabel('Number', { exact: true })).toHaveValue('CUSTOM');
      await expect(picker.getByLabel('Name', { exact: true })).toHaveValue('Unsaved account');
    }
    const ids = await page.locator('[id]').evaluateAll(elements => elements.map(element => element.id));
    expect(new Set(ids).size).toBe(ids.length);
    for (const theme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: theme });
      for (const width of [320, 390, 768, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      }
    }
  }
});

test('sales roles create accounts and select them after saving', async ({ page }) => {
  await page.goto('/settings/sales-posting');
  const suffix = Date.now().toString();
  for (const role of ['Receivables', 'Revenue', 'Cash']) {
    const picker = page.locator('[data-account-picker]').filter({ has: page.locator(`#account-${role}-mode`) });
    await picker.locator('[data-account-mode]').selectOption('create');
    await picker.getByLabel('Number', { exact: true }).fill(`BROWSER-${role}-${suffix}`);
    await picker.getByLabel('Name', { exact: true }).fill(`Browser ${role}`);
  }
  await page.getByRole('button', { name: 'Save posting accounts', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('Sales posting accounts saved');
  for (const role of ['Receivables', 'Revenue', 'Cash']) {
    await expect(page.locator(`#account-${role}`)).toHaveValue(`BROWSER-${role}-${suffix}`);
    await expect(page.locator(`#account-${role}-mode`)).toHaveValue('select');
  }
});

test('purchase account creation and mapping also works without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto('/settings/purchase-invoices');
  const suffix = Date.now().toString();
  for (const role of ['FreightExpense', 'PurchaseTaxExpense']) {
    await page.locator(`#account-${role}-mode`).selectOption('create');
    await page.locator(`#account-${role}-number`).fill(`BROWSER-${role}-${suffix}`);
    await page.locator(`#account-${role}-name`).fill(`Browser ${role}`);
  }
  await page.getByRole('button', { name: 'Save purchase invoice settings', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('Purchase invoice settings saved');
  for (const role of ['FreightExpense', 'PurchaseTaxExpense']) {
    await expect(page.locator(`#account-${role}`)).toHaveValue(`BROWSER-${role}-${suffix}`);
  }
  await context.close();
});
