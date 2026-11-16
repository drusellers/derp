import { expect, test } from '@playwright/test';

test('module graph renders, zooms and includes hosts only on request', async ({ page }) => {
  await page.goto('/documentation/modules');
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await expect(page.locator('#modules-status')).toContainText('Arrows mean');
  await expect(page.locator('article[id="DERP.IAM"]')).toBeVisible();
  await expect(page.locator('article[id="DERP.Web"]')).toHaveCount(0);
  const diagram = page.locator('#modules-diagram svg');
  const before = await diagram.evaluate(node => node.getBoundingClientRect().width);
  await page.getByRole('button', { name: 'Zoom in', exact: true }).click();
  expect(await diagram.evaluate(node => node.getBoundingClientRect().width)).toBeGreaterThan(before);
  await page.getByLabel('Include Web, CLI and Migrations hosts').check();
  await page.getByRole('button', { name: 'Update diagram' }).click();
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await expect(page.locator('article[id="DERP.Web"]')).toBeVisible();
});
