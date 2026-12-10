import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

test('onboarding discovery, promotion and verification work with native forms and responsive themes', async ({ browser }) => {
  test.setTimeout(120_000);
  const setup = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await setup.newPage();
  await page.goto('/onboarding');
  await page.getByRole('button', { name: 'Start onboarding', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Module progress' })).toBeVisible();
  await expect(page.getByRole('progressbar', { name: 'GL required items verified' })).toHaveAttribute('value', '0');
  await expect(page.getByRole('progressbar', { name: 'GL required items verified' })).toHaveAttribute('max', '1');
  const root = page.url();
  const unsavedNote = 'Lot tracking required. ' + 'X'.repeat(180);
  await page.locator('#Note_Text').fill(unsavedNote);
  let writesFromHelp = 0;
  const observeHelp = (request: { method(): string }) => { if (request.method() === 'POST') writesFromHelp++; };
  page.on('request', observeHelp);
  const helpOpened = page.waitForEvent('popup');
  await page.getByRole('link', { name: 'Learn why: discoveries and setup work (opens in a new tab)', exact: true }).click();
  const help = await helpOpened;
  await expect(help.getByRole('heading', { name: 'Discover, configure and verify company setup', exact: true })).toBeVisible();
  await help.locator('nav[aria-label="Onboarding guide"] a[href="#verification"]').click();
  await expect(help).toHaveURL(/#verification$/);
  expect(writesFromHelp).toBe(0);
  await expect(page.locator('#Note_Text')).toHaveValue(unsavedNote);
  await help.close();
  page.off('request', observeHelp);
  await page.getByRole('button', { name: 'Record discovery', exact: true }).click();
  await page.locator('#Promotion_Title').fill('Verify lot-tracking requirements');
  await page.locator('#Promotion_Reason').fill('Customer discovery review');
  await page.getByRole('button', { name: 'Promote discovery', exact: true }).click();
  const promotedUrl = await page.getByRole('link', { name: 'Verify lot-tracking requirements', exact: true }).getAttribute('href');
  const chartUrl = await page.getByRole('link', { name: 'Review the chart of accounts', exact: true }).getAttribute('href');

  await page.goto('/finance/accounts/new');
  await page.locator('#Input_Number').fill('1000');
  await page.locator('#Input_Name').fill('Browser Cash');
  await page.getByRole('button', { name: 'Save account', exact: true }).click();
  const accountId = page.url().split('/').at(-1)!;
  await page.goto(chartUrl!);
  await page.locator('#Reference_Id').fill(accountId);
  await page.locator('#Reference_Reason').fill('Existing account is representative evidence for reviewed chart');
  await page.getByRole('button', { name: 'Link configuration evidence', exact: true }).click();
  await page.locator('#Verification_Reason').fill('Reviewed chart-wide setup; this account alone is not proof');
  await page.getByRole('button', { name: 'Verify and complete item', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Change progress or assignment' })).toBeVisible();

  for (const javaScriptEnabled of [false, true]) {
    for (const colorScheme of ['light', 'dark'] as const) {
      for (const width of [320, 390, 768, 1440]) {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled, colorScheme, viewport: { width, height: 1000 } });
        const view = await context.newPage();
        for (const url of ['/onboarding', '/onboarding/learn', root, promotedUrl!]) {
          await view.goto(url);
          await expect(view.locator('h1')).toBeVisible();
          if (url === root) {
            await expect(view.getByRole('progressbar', { name: 'GL required items verified' })).toHaveAttribute('value', '1');
          }
          for (const link of await view.locator('a[target="_blank"]').all()) {
            await expect(link.locator('svg.external-link-icon')).toHaveCount(1);
          }
          expect(await view.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), `${url} at ${width}/${colorScheme}/${javaScriptEnabled}`).toBe(true);
          const ids = await view.locator('[id]').evaluateAll(nodes => nodes.map(n => n.id));
          expect(new Set(ids).size, 'unique DOM identifiers').toBe(ids.length);
          await view.keyboard.press('Tab');
          await expect(view.locator(':focus')).toHaveCount(1);
        }
        await expect(view.locator('#Entry_Text')).toBeVisible();
        await context.close();
      }
    }
  }
  await page.goto(root);
  await page.locator('#Completion_Reason').fill('Required chart setup verified');
  await page.getByRole('button', { name: 'Complete onboarding', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Record discovery', exact: true })).toHaveCount(0);
  await expect(page.getByText('Completed', { exact: true })).toBeVisible();
  await setup.close();
});
