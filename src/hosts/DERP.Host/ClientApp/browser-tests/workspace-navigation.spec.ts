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
        await expect(shell.locator('.sidebar-workspace-name')).toHaveText('Sales & Receivables');
        await expect(shell.locator('.sidebar-header').getByRole('link', { name: 'Open Work' })).toBeVisible();
        await expect(shell.locator('.sidebar-bottom').getByRole('link', { name: 'All pages' })).toBeVisible();
        const role = page.getByLabel('Work as', { exact: true });
        await expect(role).toHaveValue('sales');
        if (javaScriptEnabled) {
          await Promise.all([
            page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
            role.selectOption('accounting'),
          ]);
        } else {
          await role.selectOption('accounting');
          await expect(shell.locator('.sidebar-workspace-name')).toHaveText('Sales & Receivables');
          await Promise.all([
            page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
            page.getByRole('button', { name: 'Apply role', exact: true }).click(),
          ]);
        }
        if (width <= 960) await shell.locator(':scope > summary').click();
        await expect(role).toHaveValue('accounting');
        await expect(shell.locator('.sidebar-workspace-name')).toHaveText('Finance');
        await expect(shell.getByRole('link', { name: 'Journals', exact: true })).toBeVisible();
        await expect(shell.locator('.sidebar-footer').getByRole('link', { name: 'Settings', exact: true })).toBeVisible();
        if (width > 960) {
          const footer = await shell.locator('.sidebar-footer').boundingBox();
          expect(footer!.y + footer!.height).toBeLessThanOrEqual(900);
        }
        expect((await context.cookies()).find(c => c.name === 'derp.workspace-role')?.value).toBe('accounting');
        expect((await context.cookies()).find(c => c.name === 'derp.navigation-workspace')).toBeUndefined();
        await expect(page).toHaveURL(javaScriptEnabled ? /\/pages\?Search=ledger#main$/ : /\/pages\?Search=ledger/);
        await page.goto('/settings/workspaces');
        await expect(page.locator('main table')).toBeVisible();
        await expect(page.getByRole('columnheader', { name: 'Order', exact: true })).toHaveCount(javaScriptEnabled ? 1 : 0);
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

test('workspace list saves on drop and after a keyboard move', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState() });
  const page = await context.newPage();
  await page.goto('/settings/workspaces');
  const rows = page.locator('main tbody tr');
  const links = rows.getByRole('link');
  const original = await links.allTextContents();
  const saved = page.getByRole('status').filter({ hasText: 'Workspace order saved.' });
  await expect(page.getByRole('button', { name: 'Save workspace order' })).toHaveCount(0);
  await expect(rows.first().getByRole('cell').first()).toHaveText('⋮⋮');

  await rows.nth(0).getByRole('button').dragTo(rows.nth(1).getByRole('link'));
  await expect(saved).toBeVisible();
  await expect(links).toHaveText([original[1], original[0], ...original.slice(2)]);
  await page.reload();
  await expect(links).toHaveText([original[1], original[0], ...original.slice(2)]);

  const source = rows.nth(1).getByRole('button');
  await source.press('Space');
  await expect(source).toHaveAttribute('aria-pressed', 'true');
  await rows.nth(0).getByRole('button').press('Enter');
  await expect(saved).toBeVisible();
  await page.reload();
  await expect(links).toHaveText(original);
  await context.close();
});

test('workspace details place Active next to the name and role bindings below', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width: 1440, height: 900 } });
  const page = await context.newPage();
  await page.goto('/settings/workspaces/11111111-1111-4111-8111-111111111111');
  const name = page.getByLabel('Workspace name', { exact: true });
  const active = page.getByRole('checkbox', { name: 'Active', exact: true });
  const roles = page.getByRole('group', { name: 'Bind Work as roles' });
  await expect(page.getByLabel('Position in workspace list')).toHaveCount(0);
  const desktopName = (await name.boundingBox())!;
  const desktopActive = (await active.boundingBox())!;
  expect(desktopActive.x).toBeGreaterThan(desktopName.x + desktopName.width);
  expect(desktopActive.y).toBeGreaterThanOrEqual(desktopName.y);
  expect(desktopActive.y + desktopActive.height).toBeLessThanOrEqual(desktopName.y + desktopName.height);

  for (const width of [1440, 320]) {
    await page.setViewportSize({ width, height: 900 });
    const identity = (await page.locator('.workspace-editor-identity').boundingBox())!;
    const bindings = (await roles.boundingBox())!;
    expect(bindings.y).toBeGreaterThan(identity.y + identity.height);
  }
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await context.close();
});

test('navigation groups can be dragged in a draft without publishing it', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width: 1440, height: 1800 } });
  const page = await context.newPage();
  const path = '/settings/workspaces/11111111-1111-4111-8111-111111111111';
  await page.goto(path);

  const groups = page.locator('.workspace-editor-panel[data-order-item]');
  const headers = groups.locator('.workspace-editor-panel-header');
  const names = groups.getByLabel('Group name', { exact: true });
  const first = await names.nth(0).inputValue();
  const second = await names.nth(1).inputValue();
  await names.nth(0).fill('Unsaved group name');
  await expect(page.getByRole('button', { name: /Move group (up|down)/ })).toHaveCount(0);
  await expect(headers.nth(0).getByRole('heading', { level: 3 })).toHaveText(first);
  await headers.nth(0).getByRole('button', { name: /^Move group/ }).dragTo(headers.nth(1).getByRole('button', { name: /^Move group/ }));
  await expect(names.nth(0)).toHaveValue(second);
  await expect(names.nth(1)).toHaveValue('Unsaved group name');
  await expect(headers.nth(1).getByRole('heading', { level: 3 })).toHaveText('Unsaved group name');

  const moved = groups.nth(1).getByRole('button', { name: /^Move group/ });
  await expect(moved).toBeFocused();
  await moved.press('Space');
  await groups.nth(0).getByRole('button', { name: /^Move group/ }).press('Enter');
  await expect(names.nth(0)).toHaveValue('Unsaved group name');
  await expect(names.nth(1)).toHaveValue(second);

  const count = await groups.count();
  const remove = headers.nth(0).getByRole('button', { name: 'Remove group from draft: Unsaved group name', exact: true });
  await expect(remove.locator('svg')).toBeVisible();
  await remove.click();
  await expect(groups).toHaveCount(count - 1);
  await expect(names.nth(0)).toHaveValue(second);

  await page.goto(path);
  await expect(names.nth(0)).toHaveValue(first);
  await expect(names.nth(1)).toHaveValue(second);
  await context.close();
});

test('navigation links can be reordered only inside their own group', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width: 1440, height: 1800 } });
  const page = await context.newPage();
  const path = '/settings/workspaces/11111111-1111-4111-8111-111111111111';
  await page.goto(path);

  const firstGroup = page.locator('ol[data-order-group="0"]');
  const secondGroup = page.locator('ol[data-order-group="1"]');
  const firstLinks = firstGroup.getByRole('button', { name: /^Move link / });
  await expect(firstGroup).toHaveCSS('list-style-type', 'none');
  const positions = () => firstLinks.evaluateAll(handles => handles.map(handle => handle.getAttribute('aria-label')));
  const original = await positions();
  await expect(page.getByRole('button', { name: /Move link (up|down)/ })).toHaveCount(0);

  await firstLinks.first().dragTo(secondGroup.locator('li').first());
  await expect(page).toHaveURL(new RegExp(path + '$'));
  expect(await positions()).toEqual(original);

  await firstLinks.first().dragTo(firstLinks.last());
  await expect(page.getByRole('status').filter({ hasText: 'Link moved to position' })).toBeVisible();
  expect(await positions()).toEqual([...original.slice(1), original[0]]);
  await expect(firstLinks.last()).toBeFocused();
  await firstLinks.last().press('Space');
  await firstLinks.first().press('Enter');
  await expect(page.getByRole('status').filter({ hasText: 'Link moved to position 1' })).toBeVisible();
  expect(await positions()).toEqual(original);

  const remove = firstGroup.getByRole('button', { name: original[0]!.replace(/^Move link /, 'Remove link: '), exact: true });
  await expect(remove.locator('svg')).toBeVisible();
  await remove.click();
  await expect(remove).toHaveCount(0);
  await expect(firstLinks).toHaveCount(original.length - 1);
  await context.close();
});

test('destination typeahead shows page details and adds a selection to the draft', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width: 390, height: 900 } });
  const page = await context.newPage();
  const path = '/settings/workspaces/11111111-1111-4111-8111-111111111111';
  await page.goto(path);
  const panels = page.locator('.workspace-editor-panel');
  const first = panels.first();
  const search = first.getByRole('combobox', { name: 'Add a destination' });
  const add = first.getByRole('button', { name: 'Add link to draft' });
  await expect(add).toBeDisabled();
  await search.fill('no such destination');
  await expect(search).toHaveAttribute('aria-expanded', 'true');
  await expect(first.locator('[data-destination-empty]')).toHaveText('No matching destinations.');
  await expect(first.locator('[data-destination-empty]')).toBeVisible();
  await search.press('Escape');
  await expect(search).toHaveAttribute('aria-expanded', 'false');

  await search.fill('/procure-to-pay/invoices');
  const vendor = first.getByRole('option', { name: /Vendor invoices/ });
  await expect(vendor).toContainText('Purchasing & Payables');
  await expect(vendor).toContainText('/procure-to-pay/invoices');
  await search.press('ArrowDown');
  await expect(vendor).toHaveAttribute('aria-selected', 'true');
  await search.press('Enter');
  await expect(search).toHaveValue('Vendor invoices');
  await expect(add).toBeEnabled();
  await expect(panels.nth(1).getByRole('button', { name: 'Add link to draft' })).toBeDisabled();
  await add.click();
  await expect(first.getByRole('button', { name: 'Remove link: Vendor invoices' })).toBeVisible();
  await expect(search).toHaveValue('');

  await search.fill('General Ledger');
  await first.getByRole('option', { name: /^Journals/ }).click();
  await expect(search).toHaveValue('Journals');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await page.goto(path);
  await expect(first.getByRole('button', { name: 'Remove link: Vendor invoices' })).toHaveCount(0);
  await context.close();
});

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
  const destination = form.getByRole('combobox', { name: 'Add a destination', exact: true });
  await destination.selectOption('customers');
  await form.getByRole('button', { name: 'Add link to draft', exact: true }).click();
  await destination.selectOption('journals');
  await form.getByRole('button', { name: 'Add link to draft', exact: true }).click();
  await expect(form.locator('ol li').first()).toContainText('Customers');
  const otherContext = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const other = await otherContext.newPage();
  await other.goto('/settings/workspaces');
  await expect(other.locator('main tbody tr')).toHaveCount(originalCount);
  await form.getByRole('button', { name: 'Save workspace', exact: true }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Workspace and role bindings saved' })).toBeVisible();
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
  await expect(page.locator('.mobile-navigation .sidebar-workspace-name')).toHaveText(name);
  await expect(form.getByLabel('Accounting', { exact: true })).toBeChecked();
  await expect(form.getByLabel('Purchasing', { exact: true })).toBeChecked();
  await form.getByLabel('Active', { exact: true }).uncheck();
  await form.getByRole('button', { name: 'Save workspace', exact: true }).click();
  await page.locator('.mobile-navigation > summary').click();
  await expect(page.locator('.mobile-navigation .sidebar-workspace-name')).toHaveText('Finance');
  await other.locator('form.workspace-editor').getByLabel('Workspace name', { exact: true }).fill('Retain stale draft');
  await other.getByRole('button', { name: 'Save workspace', exact: true }).click();
  await expect(other.locator('main')).toContainText('This record changed');
  await expect(other.locator('form.workspace-editor').getByLabel('Workspace name', { exact: true })).toHaveValue('Retain stale draft');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await context.close();
  await otherContext.close();
});
