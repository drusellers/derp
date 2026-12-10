import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

test('learning preference survives reloads and navigation without submitting business forms', async ({ page, context }) => {
  const writes: string[] = [];
  page.on('request', request => { if (request.method() !== 'GET') writes.push(request.url()); });
  await page.goto('/finance/accounts');
  const disclosure = page.locator('[data-learning-panel]');
  await expect(disclosure).toHaveAttribute('open');
  await page.locator('#Search').fill('unsaved learning check');
  await disclosure.locator('summary').focus();
  await page.keyboard.press('Enter');
  await expect(disclosure).not.toHaveAttribute('open');
  await expect(page.locator('#Search')).toHaveValue('unsaved learning check');
  await expect.poll(async () => (await context.cookies()).find(c => c.name === 'derp.learning')?.value).toBe('hidden');
  await page.reload();
  await expect(disclosure).not.toHaveAttribute('open');
  await page.goto('/finance/journals');
  await expect(disclosure).not.toHaveAttribute('open');
  await disclosure.locator('summary').click();
  await expect(page.getByRole('heading', { name: 'Anatomy of a journal entry' })).toBeVisible();
  await expect.poll(async () => (await context.cookies()).find(c => c.name === 'derp.learning')?.value).toBe('visible');
  await page.goto('/finance/accounts');
  await expect(disclosure).toHaveAttribute('open');
  expect(writes).toEqual([]);
});

test('learning panels reflow in both themes, open and closed', async ({ page }) => {
  for (const route of ['/finance/accounts', '/finance/journals']) {
    await page.goto(route);
    for (const theme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: theme });
      for (const width of [320, 390, 768, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        for (let i = 0; i < 2; i++) {
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await page.locator('[data-learning-panel] > summary').click();
        }
      }
    }
  }
});

test('cookie is rendered server-side and disclosures work without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  await context.addCookies([{ name: 'derp.learning', value: 'hidden', url: 'http://127.0.0.1:5278' }]);
  const page = await context.newPage();
  await page.goto('/finance/journals');
  const disclosure = page.locator('[data-learning-panel]');
  await expect(disclosure).not.toHaveAttribute('open');
  await disclosure.locator('summary').click();
  await expect(page.getByRole('heading', { name: 'Anatomy of a journal entry' })).toBeVisible();
  await page.reload();
  await expect(disclosure).not.toHaveAttribute('open');
  await context.close();
});
