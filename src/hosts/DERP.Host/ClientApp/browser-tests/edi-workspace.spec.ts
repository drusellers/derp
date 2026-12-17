import { test, expect } from '@playwright/test';

for (const { width, colorScheme } of [
  { width: 320, colorScheme: 'dark' },
  { width: 1440, colorScheme: 'light' },
] as const) {
  test(`EDI summary and activity fit at ${width}px in ${colorScheme} mode`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });
    await page.emulateMedia({ colorScheme });
    await page.goto('/edi');

    await expect(page.getByRole('heading', { name: 'EDI Management', level: 1 })).toBeVisible();
    const summary = page.getByRole('region', { name: 'Processing summary' });
    await expect(summary.getByText('Needs attention', { exact: true })).toBeVisible();
    await expect(summary.getByText('Documents received today (UTC)', { exact: true })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Reference exceptions' }).getByText('Unresolved locations')).toBeVisible();
    await expect(page.getByRole('link', { name: 'Attention queue', exact: true })).toHaveAttribute('href', '/edi/attention');
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);

    const activity = await page.getByRole('heading', { name: 'Recent processing activity' }).boundingBox();
    const volume = await page.getByRole('heading', { name: 'Transaction volume by type' }).boundingBox();
    expect(activity).not.toBeNull();
    expect(volume).not.toBeNull();
    if (width === 320) {
      expect(volume!.y).toBeGreaterThan(activity!.y);
      expect(volume!.x).toBe(activity!.x);
    } else {
      expect(volume!.y).toBe(activity!.y);
      expect(volume!.x).toBeGreaterThan(activity!.x);
    }

    const guide = page.locator('details.edi-workspace__guide');
    const inspect = guide.getByRole('link', { name: 'Inspect X12 without retention', includeHidden: true });
    await expect(inspect).toBeHidden();
    await guide.locator('summary').press('Enter');
    await expect(inspect).toBeVisible();
  });
}
