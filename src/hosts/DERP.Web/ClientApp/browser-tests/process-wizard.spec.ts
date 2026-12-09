import { test, expect } from '@playwright/test';

// These optional presentation routes intentionally return 404 in the default disabled host.
test.skip(process.env.Processes__Enabled?.toLowerCase() !== 'true', 'Run with Processes__Enabled=true to exercise guided walkthroughs.');

for (const [key, title] of [['order-to-cash', 'Order to Cash'], ['procure-to-pay', 'Procure to Pay']]) {
  test(`${title} walkthrough opens from the library and navigates lessons without fabricating progress`, async ({ page }) => {
    await page.goto('/documentation/processes');
    await page.locator(`#${key}`).getByRole('link').click();
    await page.getByRole('link', { name: 'Start or resume guided walkthrough' }).click();
    await expect(page.getByRole('heading', { name: `${title} walkthrough`, exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Attach existing document' })).toBeVisible();
    await expect(page.locator('main form[method="post"]')).toHaveCount(0);
    const activities = page.getByRole('navigation', { name: 'Walkthrough activities', exact: true });
    const apply = activities.locator('[data-step-key="apply"] a');
    await apply.click();
    await expect(page).toHaveURL(new RegExp(`/processes/${key}/steps/apply$`));
    await expect(apply).toHaveAttribute('aria-current', 'step');
    await expect(activities.locator('[data-step-key="apply"]')).toContainText('Attach an order to evaluate');
    await expect(page.getByRole('link', { name: 'Open standard ERP screen for this activity' })).toHaveCount(0);
    await expect(page.getByRole('heading', { name: 'Expected business effects', exact: true })).toBeVisible();
    await page.getByRole('navigation', { name: 'Lesson navigation', exact: true }).getByRole('link', { name: 'Next lesson' }).click();
    await expect(page).toHaveURL(/\/steps\/close$/);
    await page.setViewportSize({ width: 375, height: 900 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  });
}

test('RTR lessons expose unsupported capabilities without return or refund command links', async ({ page }) => {
  await page.goto('/documentation/processes');
  await page.locator('#return-to-refund').getByRole('link').click();
  await page.getByRole('link', { name: 'Explore RTR lessons (operations unavailable)' }).click();
  await expect(page.getByRole('heading', { name: 'Return to Refund walkthrough', exact: true })).toBeVisible();
  const activities = page.getByRole('navigation', { name: 'Walkthrough activities', exact: true });
  await expect(activities.locator('[data-readiness="Unavailable"]')).toHaveCount(7);
  await expect(page.getByRole('button', { name: 'Attach existing document' })).toHaveCount(0);
  await activities.locator('[data-step-key="credit"] a').click();
  await expect(page).toHaveURL(/\/steps\/credit$/);
  await expect(page.locator('main')).toContainText('Operation unavailable');
  await expect(page.getByRole('link', { name: 'Open standard ERP screen for this activity' })).toHaveCount(0);
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});
