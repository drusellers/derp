import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const theme of ['light', 'dark']) {
  for (const width of [320, 768, 961, 1440]) {
    for (const javaScriptEnabled of [false, true]) {
      test(`Sidebar icons ${theme} ${width} JS=${javaScriptEnabled}`, async ({ browser, baseURL }) => {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 900 }, javaScriptEnabled });
        const page = await context.newPage();
        try {
          await page.goto(baseURL + '/');
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          if (width <= 960) await page.locator('.mobile-navigation > summary').click();
          const nav = page.locator(width <= 960 ? '.mobile-navigation' : '.desktop-navigation');
          const footer = nav.locator('.sidebar-footer');
          const controls = footer.locator(':scope > a');
          await expect(controls).toHaveCount(4);
          expect(await controls.evaluateAll(nodes => nodes.map(n => n.getAttribute('aria-label'))))
            .toEqual(['All pages', 'Settings', 'Learning', 'Documentation']);
          await expect(footer.getByRole('link', { name: 'All pages', exact: true })).toHaveAttribute('href', '/pages');
          const account = nav.locator('.sidebar-account');
          const signOut = account.getByRole('button', { name: 'Sign out', exact: true });
          await expect(signOut).toBeVisible();
          const signOutBox = (await signOut.boundingBox())!;
          const documentationBox = (await footer.getByRole('link', { name: 'Documentation', exact: true }).boundingBox())!;
          expect(signOutBox.x).toBeCloseTo(documentationBox.x);
          expect(signOutBox.width).toBeCloseTo(documentationBox.width);
          const accountBox = (await account.boundingBox())!;
          const footerBox = (await footer.boundingBox())!;
          expect(accountBox.y + accountBox.height).toBeLessThan(footerBox.y);
          for (const control of await controls.all()) {
            await expect(control.locator('svg')).toBeVisible();
            const box = (await control.boundingBox())!;
            expect(box.y).toBeCloseTo(footerBox.y);
            expect(box.width).toBeGreaterThanOrEqual(32);
            expect(box.width).toBeLessThanOrEqual(40);
            expect(box.height).toBeGreaterThanOrEqual(36);
            expect(box.height).toBeLessThan(44);
          }
          await expect(footer.getByRole('link', { name: 'Settings', exact: true })).toHaveAttribute('href', '/settings');
          await expect(footer.getByRole('link', { name: 'Documentation', exact: true })).toHaveAttribute('href', '/documentation');
          await expect(footer.locator('details')).toHaveCount(0);
          const learning = footer.getByRole('link', { name: 'Learning', exact: true });
          await expect(learning).toHaveAttribute('href', '/learning');
          await learning.focus();
          await page.keyboard.press('Enter');
          await expect(page).toHaveURL(/\/learning$/);
          await expect(page.getByRole('heading', { level: 1 })).toHaveText('Learning');
          const main = page.locator('main');
          for (const label of ['Business guides', 'Glossary', 'Decision graphs'])
            await expect(main.getByRole('link', { name: label, exact: true })).toBeVisible();
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          if (width <= 960) await page.locator('.mobile-navigation > summary').click();
          await expect(nav.getByRole('link', { name: 'Learning', exact: true })).toHaveAttribute('aria-current', 'page');
          await main.getByRole('link', { name: 'Glossary', exact: true }).click();
          await expect(page).toHaveURL(/\/learn\/glossary$/);
          if (width <= 960) await page.locator('.mobile-navigation > summary').click();
          await expect(nav.getByRole('link', { name: 'Learning', exact: true })).toHaveAttribute('aria-current', 'location');
        } finally { await context.close(); }
      });
    }
  }
}
