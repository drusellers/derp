import { browserAuthenticationState } from '../browser-authentication';
import { test } from '@playwright/test';
import { exerciseOrderDocument } from './support/order-document';

for (const width of [390, 1440]) {
  for (const colorScheme of ['light', 'dark'] as const) {
    test(`purchase document ${width}px ${colorScheme}`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await page.emulateMedia({ colorScheme });
      await exerciseOrderDocument(page, true);
    });
  }
}
test('purchase document without JavaScript', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, baseURL, viewport: { width: 390, height: 900 } });
  try {
    await exerciseOrderDocument(await context.newPage(), true);
  } finally {
    await context.close();
  }
});
