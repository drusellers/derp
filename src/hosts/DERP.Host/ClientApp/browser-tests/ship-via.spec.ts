import { expect, test } from '@playwright/test';

test('Ship Via setup exposes delivery intent separately from carrier offerings', async ({ page }) => {
  await page.goto('/settings/ship-via');
  await expect(page.getByRole('heading', { name: 'Ship Via', exact: true })).toBeVisible();
  await expect(page.getByRole('textbox', { name: 'Ship Via name row 1', exact: true })).toHaveValue('Standard');
  await expect(page.getByRole('textbox', { name: 'Ship Via name row 2', exact: true })).toHaveValue('Two Day');
  await expect(page.getByRole('textbox', { name: 'Ship Via name row 3', exact: true })).toHaveValue('Next Day');
  await expect(page.getByRole('button', { name: 'Save Ship Via', exact: true })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Manage carriers, service levels and delivery origin' })).toHaveAttribute('href', '/settings/freight');
});
