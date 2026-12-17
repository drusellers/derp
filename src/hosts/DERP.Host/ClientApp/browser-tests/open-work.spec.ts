import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const colorScheme of ['light', 'dark'] as const) {
  for (const width of [320, 390, 768, 1440]) {
    test(`role workspace at ${width}px in ${colorScheme}`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await page.emulateMedia({ colorScheme });
      await page.goto('/');
      const select = page.getByLabel('Work as', { exact: true });
      await expect(select).toHaveValue('sales');
      const roles = ['purchasing', 'planning', 'warehouse', 'receivables', 'payables', 'accounting', 'setup', 'sales'];
      for (const role of roles) {
        await page.goto('/');
        await Promise.all([
          page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
          select.selectOption(role)
        ]);
        await expect(select).toHaveValue(role);
        await expect(page).toHaveURL(/\/$/);
        await page.goto('/open-work?role=' + role);
        await expect(page.getByRole('heading', { name: 'Open Work', exact: true })).toBeVisible();
        await expect(page.locator('.open-work-section')).not.toHaveCount(0);
        await expect(page.getByText('Work unavailable.', { exact: false })).toHaveCount(0);
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      }
      await Promise.all([
        page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
        select.selectOption('warehouse')
      ]);
      await expect(page).toHaveURL(/role=warehouse$/);
      await page.reload();
      await expect(select).toHaveValue('warehouse');
      await page.goto('/');
      await expect(select).toHaveValue('warehouse');
      await expect(page.getByRole('heading', { name: 'From document to ledger.' })).toBeVisible();
      const nav = page.locator(width <= 960 ? '.mobile-navigation' : '.desktop-navigation');
      if (width <= 960) await nav.locator(':scope > summary').click();
      await expect(nav.locator('a[href="/"]')).toHaveAttribute('aria-current', 'page');
      await expect(nav.locator('.sidebar-header').getByRole('link', { name: 'Open Work', exact: true })).toHaveAttribute('href', '/open-work');
      await expect(nav.locator('.sidebar-bottom').getByRole('link', { name: 'All pages', exact: true })).toHaveAttribute('href', '/pages');
    });
  }
}

test('keyboard role selection navigates without submitting a document form', async ({ page }) => {
  await page.goto('/order-to-cash/orders/new');
  await page.locator('input[type="date"]').first().fill('2026-10-15');
  const posts: string[] = [];
  page.on('request', request => { if (request.method() === 'POST') posts.push(new URL(request.url()).pathname); });
  await page.getByLabel('Work as', { exact: true }).focus();
  const reload = page.waitForEvent('framenavigated', frame => frame === page.mainFrame());
  await page.keyboard.press('p');
  await page.keyboard.press('Tab');
  await reload;
  await expect(page).toHaveURL(/order-to-cash\/orders\/new$/);
  await expect(page.getByLabel('Work as', { exact: true })).toHaveValue('purchasing');
  expect(posts).toEqual(['/open-work']);
});

test('native role form works without JavaScript and explicit links work without saved preferences', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, viewport: { width: 320, height: 900 } });
  const page = await context.newPage();
  await page.goto(baseURL + '/');
  await page.getByLabel('Work as', { exact: true }).selectOption('payables');
  await expect(page).toHaveURL(baseURL + '/');
  await Promise.all([
    page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
    page.getByRole('button', { name: 'Apply role', exact: true }).click()
  ]);
  await expect(page).toHaveURL(baseURL + '/');
  await expect(page.getByLabel('Work as', { exact: true })).toHaveValue('payables');
  await page.goto(baseURL + '/open-work?role=payables');
  await expect(page.locator('.open-work-section')).not.toHaveCount(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await context.clearCookies();
  await page.goto(baseURL + '/open-work?role=planning');
  await expect(page.getByLabel('Work as', { exact: true })).toHaveValue('planning');
  await page.goto(baseURL + '/');
  await expect(page.getByLabel('Work as', { exact: true })).toHaveValue('sales');
  await context.close();
});
