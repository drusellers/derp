import { test, expect } from '@playwright/test';

const ediPages = [
  ['/edi', 'Overview', 'EDI Management'],
  ['/edi/inbox', 'Inbox', 'Inbox'],
  ['/edi/outbox', 'Outbox', 'Outbox'],
  ['/edi/attention', 'Attention queue', 'Attention queue'],
  ['/edi/receive', 'Receive document', 'Receive document'],
  ['/edi/partners', 'Trading partners', 'Trading partners'],
] as const;

test('EDI pages share breadcrumbs and canonical navigation tabs', async ({ page }) => {
  const tabs = page.getByRole('navigation', { name: 'EDI pages', exact: true });
  const breadcrumb = page.getByRole('navigation', { name: 'Breadcrumb', exact: true });

  for (const [path, label, currentCrumb] of ediPages) {
    const response = await page.goto(path);
    expect(response?.status()).toBe(200);
    await expect(page).toHaveURL(new RegExp(`${path}$`));
    await expect(tabs.getByRole('link')).toHaveText(ediPages.map(([, name]) => name));
    for (const [href, name] of ediPages) {
      await expect(tabs.getByRole('link', { name, exact: true })).toHaveAttribute('href', href);
    }
    await expect(tabs.locator('[aria-current="page"]')).toHaveText(label);

    const current = breadcrumb.locator('[aria-current="page"]');
    await expect(current).toHaveText(currentCrumb);
    await expect(current.getByRole('link')).toHaveCount(0);
    await expect(breadcrumb.getByRole('link', { name: 'Workspace', exact: true })).toHaveAttribute('href', '/');
    if (path !== '/edi') {
      await expect(breadcrumb.getByRole('link', { name: 'EDI Management', exact: true })).toHaveAttribute('href', '/edi');
    }
  }

  await tabs.getByRole('link', { name: 'Inbox', exact: true }).click();
  await expect(page).toHaveURL(/\/edi\/inbox$/);
  await expect(tabs.locator('[aria-current="page"]')).toHaveText('Inbox');
});

test('trading partner actions stay grouped and visible on a narrow viewport', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 900 });
  await page.goto('/edi/partners');

  const actions = page.getByRole('navigation', { name: 'Trading partner actions' });
  await expect(actions.getByRole('link')).toHaveText(['Enroll trading partner', 'Import local profiles']);
  const enroll = actions.getByRole('link', { name: 'Enroll trading partner' });
  const importProfiles = actions.getByRole('link', { name: 'Import local profiles' });
  await expect(enroll).toBeVisible();
  await expect(importProfiles).toBeVisible();
  await expect(enroll).toHaveAttribute('href', '/edi/partners/edit');
  await expect(importProfiles).toHaveAttribute('href', '/edi/partners/import');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
});

test('X12 inspection is a tool and document support is a documentation page', async ({ page }) => {
  await page.goto('/edi');
  const tools = page.getByRole('region', { name: 'EDI tools' });
  await tools.getByRole('link', { name: 'Inspect X12', exact: true }).click();
  await expect(page).toHaveURL(/\/edi\/upload$/);
  await expect(page.getByRole('heading', { name: 'Upload and inspect X12', level: 1 })).toBeVisible();
  await expect(page.getByRole('navigation', { name: 'EDI pages' })).toHaveCount(0);

  await page.getByRole('navigation', { name: 'Breadcrumb' }).getByRole('link', { name: 'EDI Management' }).click();
  await page.getByRole('region', { name: 'Documentation', exact: true }).getByRole('link', { name: 'X12 document support' }).click();
  await expect(page).toHaveURL(/\/documentation\/edi\/x12-document-support$/);
  await expect(page.getByRole('navigation', { name: 'EDI pages' })).toHaveCount(0);
  await expect(page.getByRole('navigation', { name: 'Breadcrumb' }).getByRole('link', { name: 'Documentation' })).toHaveAttribute('href', '/documentation');
  await page.goto('/edi/documents');
  await expect(page).toHaveURL(/\/documentation\/edi\/x12-document-support$/);
});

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
    const learn = guide.getByRole('link', { name: 'Learn about trading partners', includeHidden: true });
    await expect(learn).toBeHidden();
    await guide.locator('summary').press('Enter');
    await expect(learn).toBeVisible();
  });
}
