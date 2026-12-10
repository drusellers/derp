import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

// Read-only against an explicitly selected existing draft; never submit or seed live records.
const draft = process.env.DERP_SALES_DRAFT_URL;
for (const javaScriptEnabled of [true, false]) {
  for (const colorScheme of ['light', 'dark'] as const) {
    for (const width of [320, 390, 768, 1440]) {
      test(`HTML item picker ${width} ${colorScheme} JS=${javaScriptEnabled}`, async ({ browser }) => {
        test.skip(!draft, 'Set DERP_SALES_DRAFT_URL to an existing draft sales-order route.');
        const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled, colorScheme, viewport: { width, height: 1000 } });
        const page = await context.newPage();
        const posts: string[] = [];
        page.on('request', request => { if (request.method() === 'POST') posts.push(request.url()); });
        try {
          await page.goto(draft!);
          const picker = page.locator('#add-line-item');
          await expect(picker).toBeVisible();
          expect(await picker.evaluate(el => getComputedStyle(el).appearance)).toBe('base-select');
          const option = picker.locator('option').nth(1);
          await expect(option.locator('.item-picker__quantities')).toContainText('On hand:');
          await expect(option.locator('.item-picker__quantities')).toContainText('ATP now:');
          await expect(option.locator('.item-picker__quantities')).toContainText('On order:');
          const value = await option.getAttribute('value');

          // Native keyboard selection, not selectOption(), exercises the HTML picker itself.
          await picker.focus();
          await page.keyboard.press('Space');
          await expect(picker).toHaveAttribute('class', 'item-picker');
          expect(await picker.evaluate(el => el.matches(':open'))).toBe(true);
          const bounds = await option.boundingBox();
          expect(bounds).not.toBeNull();
          expect(bounds!.x).toBeGreaterThanOrEqual(0);
          expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(width);
          await page.keyboard.press('ArrowDown');
          await page.keyboard.press('Enter');
          await expect(picker).toHaveValue(value!);
          await expect(picker.locator('selectedcontent .item-picker__identity')).toBeVisible();
          await expect(picker.locator('selectedcontent .item-picker__details')).toBeHidden();
          if (javaScriptEnabled) {
            await expect(page.locator('#add-line-price')).toHaveValue((await option.getAttribute('data-unit-price'))!);
            await page.locator('#add-line-price').fill('7.25');
            await page.locator('#add-line-quantity').fill('99999');
            await expect(page.locator('#add-line-availability')).toContainText('on hand');
            await expect(page.locator('#add-line-price')).toHaveValue('7.25');
          }

          // Pointer selection remains native too, including without application JavaScript.
          await picker.click();
          await option.click();
          await expect(picker).toHaveValue(value!);
          expect(await picker.evaluate(el => el.matches(':open'))).toBe(false);
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
          expect(posts).toEqual([]);
        } finally { await context.close(); }
      });
    }
  }
}
