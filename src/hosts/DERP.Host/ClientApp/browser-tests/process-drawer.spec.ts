import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const root of ['/order-to-cash', '/procure-to-pay']) {
  for (const colorScheme of ['light', 'dark'] as const) {
    for (const width of [320, 390, 768, 1440]) {
      test(`${root} drawer at ${width}px in ${colorScheme}`, async ({ page }) => {
        await page.setViewportSize({ width, height: 900 });
        await page.emulateMedia({ colorScheme });
        await page.goto(root + '/invoices');
        const drawer = page.locator('.process-drawer');
        const summary = drawer.locator('summary');
        await expect(drawer).not.toHaveAttribute('open');
        const workspaceBar = await page.locator('.workspace-bar').boundingBox();
        const drawerBounds = await drawer.boundingBox();
        expect(Math.abs(drawerBounds!.x - workspaceBar!.x)).toBeLessThan(1);
        expect(Math.abs(drawerBounds!.width - workspaceBar!.width)).toBeLessThan(1);
        expect(Math.abs(drawerBounds!.y - workspaceBar!.y - workspaceBar!.height)).toBeLessThan(1);
        expect(await drawer.evaluate(node => getComputedStyle(node).boxShadow)).toContain('inset');
        await summary.focus();
        await page.keyboard.press('Enter');
        await expect(drawer).toHaveAttribute('open');
        await expect(drawer.locator('.process-map__lane')).toHaveCount(3);
        const current = drawer.locator('[aria-current="step"]');
        await expect(current).toHaveCount(1);
        await expect(current).toContainText('invoice', { ignoreCase: true });
        await expect(summary).toBeFocused();
        await expect.poll(() => current.evaluate((node) => {
          const region = node.closest('.process-map')!.getBoundingClientRect();
          const bounds = node.getBoundingClientRect();
          return bounds.left >= region.left + 111 && bounds.right <= region.right + 1;
        })).toBe(true);
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        expect(await drawer.locator('.process-map__stage').evaluateAll(nodes => nodes.every(node => node.scrollHeight <= node.clientHeight))).toBe(true);
        const label = drawer.locator('.process-map__lane > span').first();
        const region = drawer.locator('.process-map');
        expect(Math.abs((await label.boundingBox())!.x - (await region.boundingBox())!.x)).toBeLessThan(2);
        await page.keyboard.press('Space');
        await expect(drawer).not.toHaveAttribute('open');
        await summary.click();
        await page.reload();
        await expect(drawer).not.toHaveAttribute('open');
      });
    }
  }
}

test('drawer retains unsaved form values and resets on navigation', async ({ page }) => {
  await page.goto('/order-to-cash/orders/new');
  const date = page.locator('input[type="date"]').first();
  await date.fill('2026-10-15');
  const summary = page.locator('.process-drawer summary');
  await summary.click();
  await summary.click();
  await expect(date).toHaveValue('2026-10-15');
  await page.goto('/procure-to-pay/orders/new');
  await expect(page.locator('.process-drawer')).not.toHaveAttribute('open');
});

test('no-JavaScript disclosure and keyboard scrolling work', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, viewport: { width: 320, height: 900 } });
  const page = await context.newPage();
  await page.goto(baseURL + '/procure-to-pay/invoices');
  const drawer = page.locator('.process-drawer');
  await expect(drawer).not.toHaveAttribute('open');
  await drawer.locator('summary').focus();
  await page.keyboard.press('Enter');
  await expect(drawer).toHaveAttribute('open');
  const region = drawer.locator('.process-map');
  await region.focus();
  await page.keyboard.press('ArrowRight');
  await expect.poll(() => region.evaluate(node => node.scrollLeft)).toBeGreaterThan(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await context.close();
});
