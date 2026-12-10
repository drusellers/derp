import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';

for (const colorScheme of ['light', 'dark'] as const) {
  for (const width of [320, 390, 768, 1440]) {
    test(`rich role picker ${width} ${colorScheme}`, async ({ browser }) => {
      const context = await browser.newContext({ storageState: browserAuthenticationState(), colorScheme, viewport: { width, height: 900 } });
      const page = await context.newPage();
      const posts: string[] = [];
      page.on('request', request => { if (request.method() === 'POST') posts.push(new URL(request.url()).pathname); });
      await page.goto('/pages?Search=ledger#main');
      const picker = page.getByLabel('Work as', { exact: true });
      expect(await picker.evaluate(el => getComputedStyle(el).appearance)).toBe('base-select');
      await expect(page.locator('[data-role-apply]')).toBeHidden();
      await expect(picker.locator('selectedcontent')).toHaveText('Sales', { useInnerText: true });
      await expect(picker.locator('selectedcontent .role-picker__description')).toBeHidden();
      await picker.focus();
      await picker.press('Space');
      expect(await picker.evaluate(el => el.matches(':open'))).toBe(true);
      const sales = picker.locator('option[value="sales"]');
      await expect(sales.locator('.role-picker__name')).toHaveText('Sales');
      await expect(sales.locator('.role-picker__description')).toBeVisible();
      await expect(sales.locator('.role-picker__description')).toContainText('Own customer commitments');
      const bounds = await sales.boundingBox();
      expect(bounds!.x).toBeGreaterThanOrEqual(0);
      expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(width);
      await picker.press('Escape');
      expect(posts).toEqual([]);
      await expect(picker).toHaveValue('sales');
      await picker.click();
      await Promise.all([
        page.waitForEvent('framenavigated', frame => frame === page.mainFrame()),
        picker.locator('option[value="accounting"]').click(),
      ]);
      await expect(picker).toHaveValue('accounting');
      await expect(picker.locator('selectedcontent')).toHaveText('Accounting', { useInnerText: true });
      await expect(picker.locator('selectedcontent .role-picker__description')).toBeHidden();
      await expect(page.locator('[data-role-apply]')).toBeHidden();
      await expect(page).toHaveURL(/\/pages\?Search=ledger#main$/);
      expect(posts).toEqual(['/open-work']);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      await context.close();
    });
  }
}

test('native fallback uses role-name labels and keeps Apply when JavaScript is unavailable', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, viewport: { width: 390, height: 900 } });
  const page = await context.newPage();
  // Model unsupported customizable-select CSS before initial rendering, rather than toggling
  // an already-open native widget between rendering modes.
  await page.route('**/css/site.css*', async route => {
    const response = await route.fetch();
    await route.fulfill({ response, body: (await response.text()).replaceAll('.role-picker', '.unsupported-role-picker') });
  });
  await page.goto('/');
  const picker = page.getByLabel('Work as', { exact: true });
  expect(await picker.evaluate(el => getComputedStyle(el).appearance)).not.toBe('base-select');
  await expect(page.getByRole('button', { name: 'Apply role', exact: true })).toBeVisible();
  await picker.selectOption('accounting');
  expect(await picker.evaluate(el => (el as HTMLSelectElement).selectedOptions[0].label)).toBe('Accounting');
  await page.getByRole('button', { name: 'Apply role', exact: true }).click();
  await expect(picker).toHaveValue('accounting');
  await context.close();
});

test('shared item-picker styling still opens rich options and collapses to identity only', async ({ page }) => {
  const css = ['tokens.css', 'site.css'].map(name => readFileSync(new URL(`../../wwwroot/css/${name}`, import.meta.url), 'utf8')).join('\n');
  await page.setViewportSize({ width: 390, height: 900 });
  await page.setContent(`<style>${css}</style><label for="item">Item</label><select id="item" class="item-picker">
    <button type="button"><selectedcontent></selectedcontent></button>
    <option value="one"><span class="item-picker__option"><span class="item-picker__identity">ITEM · Test item</span><span class="item-picker__details">On hand: 10</span></span></option>
  </select>`);
  const picker = page.getByLabel('Item', { exact: true });
  expect(await picker.evaluate(el => getComputedStyle(el).appearance)).toBe('base-select');
  await expect(picker.locator('selectedcontent .item-picker__identity')).toBeVisible();
  await expect(picker.locator('selectedcontent .item-picker__details')).toBeHidden();
  await picker.click();
  await expect(picker.locator('option .item-picker__details')).toBeVisible();
  const bounds = await picker.locator('option').boundingBox();
  expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(390);
});
