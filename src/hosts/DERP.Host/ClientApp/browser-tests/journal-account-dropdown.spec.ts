import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const javaScriptEnabled of [true, false]) {
  test(`journal account suggestions and append work with JavaScript ${javaScriptEnabled}`, async ({ browser }) => {
    const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled });
    const page = await context.newPage();
    const suffix = `${Date.now()}-${javaScriptEnabled}`;
    const active = `J-A-${suffix}`;
    const inactive = `J-I-${suffix}`;
    const liability = `J-L-${suffix}`;
    for (const [number, enabled, type, name] of [
      [active, true, '0', 'Dropdown cash <test>'],
      [inactive, false, '0', 'Inactive cash'],
      [liability, true, '1', 'Supplier bills'],
    ] as const) {
      await page.goto('/finance/accounts/new');
      await page.locator('#Input_Number').fill(number);
      await page.locator('#Input_Type').selectOption(type);
      await page.locator('#Input_Name').fill(name);
      await page.locator('#Input_IsActive').setChecked(enabled);
      await page.getByRole('button', { name: 'Save account', exact: true }).click();
      await expect(page).toHaveURL(/\/finance\/accounts\/[a-f0-9-]{36}$/);
    }
    await page.goto('/finance/journals/new');
    await page.locator('#Input_Description').fill(`Dropdown journal ${suffix}`);
    await page.locator('#Input_Date').fill('2026-01-15');
    await page.getByRole('button', { name: 'Create draft', exact: true }).click();
    await expect(page).toHaveURL(/\/finance\/journals\/[a-f0-9-]{36}$/);
    const input = page.getByRole('combobox', { name: /Account number/ });
    if (javaScriptEnabled) {
      await expect(input).toHaveAttribute('aria-controls', 'posting-account-listbox');
      await expect(input).not.toHaveAttribute('list');
    } else {
      await expect(input).toHaveAttribute('list', 'posting-account-options');
    }
    await expect(page.locator(`#posting-account-options option[value="${active}"]`)).toHaveAttribute('label', 'Dropdown cash <test> · Asset');
    await expect(page.locator(`#posting-account-options option[value="${inactive}"]`)).toHaveCount(0);
    for (const theme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: theme });
      for (const width of [320, 390, 768, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        if (javaScriptEnabled) {
          await input.click();
          const bounds = (await page.locator('[data-account-popup]').boundingBox())!;
          expect(bounds.x).toBeGreaterThanOrEqual(0);
          expect(bounds.x + bounds.width).toBeLessThanOrEqual(width);
          await expect(page.getByRole('group', { name: 'Asset', exact: true })).toBeVisible();
          await expect(page.getByRole('group', { name: 'Liability', exact: true })).toBeVisible();
          await input.press('Escape');
        }
        if (width === 1440) {
          const tops = await page.locator('[aria-labelledby="append-action-title"] input:not([type="hidden"])')
            .evaluateAll(inputs => inputs.map(input => input.getBoundingClientRect().top));
          expect(tops).toHaveLength(3);
          expect(Math.max(...tops) - Math.min(...tops)).toBeLessThan(1);
        }
      }
    }
    if (javaScriptEnabled) {
      await input.fill('Dropdown cash');
      const group = page.getByRole('group', { name: 'Asset', exact: true });
      await expect(group).toBeVisible();
      await expect(page.getByRole('group', { name: 'Liability', exact: true })).toBeHidden();
      await expect(group.getByRole('option', { name: new RegExp(active) })).toBeVisible();
      const popup = page.locator('[data-account-popup]');
      expect((await popup.boundingBox())!.width).toBeGreaterThan((await input.boundingBox())!.width);
      await input.press('ArrowDown');
      await input.press('Enter');
      await expect(input).toHaveValue(active);
      await expect(popup).toBeHidden();
      await input.fill('no-account-matches-this');
      await expect(page.getByText('No matching active accounts.', { exact: true })).toBeVisible();
      await input.press('Escape');
      await expect(popup).toBeHidden();
      await input.fill(active);
      await page.getByRole('option', { name: new RegExp(active) }).click();
    } else await input.fill(active);
    const form = page.locator('form').filter({ has: input });
    await form.locator('[name="debit"]').fill('10');
    await form.locator('[name="credit"]').fill('0');
    await page.getByRole('button', { name: /Append line/ }).click();
    await expect(page.getByRole('link', { name: `${active} · Dropdown cash <test>` })).toBeVisible();
    await context.close();
  });
}
