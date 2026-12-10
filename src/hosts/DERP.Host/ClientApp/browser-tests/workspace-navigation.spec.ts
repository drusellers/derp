import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

// Requires ConnectionStrings__Derp targeting a migrated DISPOSABLE database.
for (const javaScriptEnabled of [true, false]) {
  for (const colorScheme of ['light', 'dark'] as const) {
    for (const width of [320, 390, 768, 1440]) {
      test(`role-driven workspace ${width} ${colorScheme} js=${javaScriptEnabled}`, async ({ browser }) => {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled, colorScheme, viewport: { width, height: 900 } });
        const page = await context.newPage();
        const errors: string[] = [];
        page.on('pageerror', error => errors.push(error.message));
        expect((await page.goto('/pages?Search=ledger#main'))?.status()).toBe(200);
        const shell = page.locator(width <= 960 ? '.mobile-navigation' : '.desktop-navigation');
        if (width <= 960) await shell.locator(':scope > summary').click();
        await expect(shell.locator('select')).toHaveCount(0);
        await expect(shell.locator('.sidebar-header > .nav-heading')).toHaveText('Sales & Receivables');
        const role = page.getByLabel('Work as', { exact: true });
        await expect(role).toHaveValue('sales');
        if (javaScriptEnabled) {
          await Promise.all([
            page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
            role.selectOption('accounting'),
          ]);
        } else {
          await role.selectOption('accounting');
          await expect(shell.locator('.sidebar-header > .nav-heading')).toHaveText('Sales & Receivables');
          await Promise.all([
            page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
            page.getByRole('button', { name: 'Apply role', exact: true }).click(),
          ]);
        }
        if (width <= 960) await shell.locator(':scope > summary').click();
        await expect(role).toHaveValue('accounting');
        await expect(shell.locator('.sidebar-header > .nav-heading')).toHaveText('Finance');
        await expect(shell.getByRole('link', { name: 'Journals', exact: true })).toBeVisible();
        await expect(shell.locator('.sidebar-footer a')).toHaveCount(1);
        await expect(shell.locator('.sidebar-footer a')).toHaveText('Settings');
        if (width > 960) {
          const footer = await shell.locator('.sidebar-footer').boundingBox();
          expect(footer!.y + footer!.height).toBeLessThanOrEqual(900);
        }
        expect((await context.cookies()).find(c => c.name === 'derp.workspace-role')?.value).toBe('accounting');
        expect((await context.cookies()).find(c => c.name === 'derp.navigation-workspace')).toBeUndefined();
        await expect(page).toHaveURL(javaScriptEnabled ? /\/pages\?Search=ledger#main$/ : /\/pages\?Search=ledger/);
        await page.goto('/settings/workspaces');
        await expect(page.locator('main table')).toBeVisible();
        await expect(page.locator('main form.workspace-editor')).toHaveCount(0);
        await expect(page.getByRole('link', { name: 'New workspace', exact: true })).toBeVisible();
        await expect(page.locator('main a[href="/settings/workspaces/44444444-4444-4444-8444-444444444444"]')).toHaveText('Finance');
        await page.goto('/pages?Search=vendor');
        await expect(page.locator('main a[href="/procure-to-pay/invoices"]')).toBeVisible();
        await page.getByLabel('Find a page').fill('<script>');
        await page.getByRole('button', { name: 'Find pages', exact: true }).click();
        await expect(page.getByText('No pages match.', { exact: false })).toBeVisible();
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        const ids = await page.locator('[id]').evaluateAll(elements => elements.map(e => e.id));
        expect(new Set(ids).size).toBe(ids.length);
        expect(errors).toEqual([]);
        await context.close();
      });
    }
  }
}

test('detail editor binds multiple roles, moves bindings atomically, and retains stale drafts without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, viewport: { width: 390, height: 900 } });
  const page = await context.newPage();
  await page.goto('/settings/workspaces');
  const originalCount = await page.locator('main tbody tr').count();
  await page.getByRole('link', { name: 'New workspace', exact: true }).click();
  await expect(page).toHaveURL(/\/settings\/workspaces\/new$/);
  const form = page.locator('form.workspace-editor');
  const name = `Browser workspace ${Date.now()}`;
  await form.getByLabel('Workspace name', { exact: true }).fill(name);
  await form.getByLabel('Accounting', { exact: true }).check();
  await form.getByLabel('Purchasing', { exact: true }).check();
  await form.getByRole('button', { name: 'Add group to draft', exact: true }).click();
  await form.getByLabel('Group name', { exact: true }).fill('Frequently used');
  await form.getByLabel('Add a destination', { exact: true }).selectOption('journals');
  await form.getByRole('button', { name: 'Add link to draft', exact: true }).click();
  await form.getByLabel('Add a destination', { exact: true }).selectOption('customers');
  await form.getByRole('button', { name: 'Add link to draft', exact: true }).click();
  await form.locator('ol li').last().getByRole('button', { name: 'Move link up', exact: true }).click();
  await expect(form.locator('ol li').first()).toContainText('Customers');
  const otherContext = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const other = await otherContext.newPage();
  await other.goto('/settings/workspaces');
  await expect(other.locator('main tbody tr')).toHaveCount(originalCount);
  await form.getByRole('button', { name: 'Save workspace', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('Workspace and role bindings saved');
  await expect(page).not.toHaveURL(/\/new/);
  const detailUrl = page.url();
  await other.reload();
  const row = other.locator('main tbody tr').filter({ hasText: name });
  await expect(row).toContainText('Accounting');
  await expect(row).toContainText('Purchasing');
  await expect(other.locator('main tbody tr').filter({ has: other.getByRole('link', { name: 'Finance', exact: true }) })).not.toContainText('Accounting');
  await other.goto(detailUrl);
  await page.getByLabel('Work as', { exact: true }).selectOption('accounting');
  await page.getByRole('button', { name: 'Apply role', exact: true }).click();
  await page.locator('.mobile-navigation > summary').click();
  await expect(page.locator('.mobile-navigation .sidebar-header > .nav-heading')).toHaveText(name);
  await expect(form.getByLabel('Accounting', { exact: true })).toBeChecked();
  await expect(form.getByLabel('Purchasing', { exact: true })).toBeChecked();
  await form.getByLabel('Active', { exact: true }).uncheck();
  await form.getByRole('button', { name: 'Save workspace', exact: true }).click();
  await page.locator('.mobile-navigation > summary').click();
  await expect(page.locator('.mobile-navigation .sidebar-header > .nav-heading')).toHaveText('Finance');
  await other.locator('form.workspace-editor').getByLabel('Workspace name', { exact: true }).fill('Retain stale draft');
  await other.getByRole('button', { name: 'Save workspace', exact: true }).click();
  await expect(other.locator('main')).toContainText('This record changed');
  await expect(other.locator('form.workspace-editor').getByLabel('Workspace name', { exact: true })).toHaveValue('Retain stale draft');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await context.close();
  await otherContext.close();
});
