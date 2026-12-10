import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

test('Database reference categorizes live schemas and fits both themes and small screens', async ({ page }) => {
  await page.goto('/documentation');
  await page.locator('main').getByRole('link', { name: 'Database reference', exact: true }).click();
  await expect(page).toHaveURL('/documentation/database');
  await expect(page.getByRole('heading', { name: 'DERP Company Database' })).toBeVisible();
  await expect(page.locator('.database-catalog-note')).toContainText('Live PostgreSQL catalog');
  expect(await page.locator('.database-schema').count()).toBeGreaterThan(10);
  await expect(page.locator('#schema-group-platform')).toBeVisible();
  await expect(page.locator('#schema-group-business')).toBeVisible();
  await expect(page.locator('.database-schema h4').filter({ hasText: /^IAM$/ })).toHaveCount(1);
  await expect(page.locator('.database-schema h4').filter({ hasText: /^jobs$/ })).toHaveCount(0);
  for (const theme of ['light', 'dark']) {
    await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
    for (const width of [320, 768, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
      expect(await page.locator('.database-schema').evaluateAll(cards =>
        cards.every(card => card.getBoundingClientRect().right <= window.innerWidth))).toBe(true);
    }
  }
  await page.getByRole('link', { name: 'Explore stock tables' }).click();
  await expect(page).toHaveURL('/documentation/database/erd/tables?q=stock.');
  await expect(page.getByRole('table')).toContainText('stock.movements');
  await page.locator('main').getByRole('link', { name: 'Database reference', exact: true }).click();
  await page.getByRole('navigation', { name: 'Database reference', exact: true })
    .getByRole('link', { name: 'Entity relationship diagram' }).click();
  await expect(page).toHaveURL('/documentation/database/erd');
});

test('Database overview and nested references work without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto('/documentation/database');
  await expect(page.locator('.database-schema-grid')).not.toHaveCount(0);
  await page.getByRole('navigation', { name: 'Database reference', exact: true })
    .getByRole('link', { name: 'Table reference', exact: true }).click();
  await expect(page).toHaveURL('/documentation/database/erd/tables');
  await context.close();
});
