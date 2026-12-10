import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

// Read-only: edits remain in the browser. Never submit changes to the selected customer.
const customer = process.env.DERP_CUSTOMER_URL;
for (const javaScriptEnabled of [true, false]) {
  for (const colorScheme of ['light', 'dark'] as const) {
    for (const width of [320, 390, 768, 1440]) {
      test(`Customer tabs ${width} ${colorScheme} JS=${javaScriptEnabled}`, async ({ browser }) => {
        test.skip(!customer, 'Set DERP_CUSTOMER_URL to an existing customer route and select its database.');
        const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled, colorScheme, viewport: { width, height: 1000 } });
        const page = await context.newPage();
        const posts: string[] = [];
        const navigations: string[] = [];
        page.on('request', request => {
          if (request.method() === 'POST') posts.push(request.url());
          if (request.isNavigationRequest()) navigations.push(request.url());
        });
        try {
          await page.goto(customer!);
          const details = page.locator('#customer-details');
          const bill = page.locator('#customer-bill-to');
          const ship = page.locator('#customer-ship-to');
          const terms = page.locator('#customer-terms');
          if (javaScriptEnabled) {
            await expect(page.getByRole('tab', { name: 'Customer details', exact: true })).toHaveAttribute('aria-selected', 'true');
            await expect(bill).toBeHidden();
            await expect(terms).toBeHidden();
            await page.locator('[name="Input.Name"]').fill('Unsaved customer name');
            const before = navigations.length;
            await page.getByRole('tab', { name: 'Bill-to', exact: true }).click();
            await expect(bill).toBeVisible();
            const billEditor = bill.locator('details').first();
            if (await billEditor.getAttribute('open') === null) await billEditor.locator('summary').click();
            await billEditor.locator('[name="Address.Code"]').fill('UNSAVED-BILL');
            await page.getByRole('tab', { name: 'Ship-to', exact: true }).click();
            const shipEditor = ship.locator('details').first();
            if (await shipEditor.getAttribute('open') === null) await shipEditor.locator('summary').click();
            await shipEditor.locator('[name="Address.Code"]').fill('UNSAVED-SHIP');
            await page.getByRole('tab', { name: 'Terms and credit', exact: true }).click();
            await terms.locator('[name="TermsInput.CreditLimit"]').fill('987.65');
            const termCode = await terms.locator('option').first().getAttribute('value');
            await terms.locator('select').selectOption(termCode!);
            await page.getByRole('tab', { name: 'Bill-to', exact: true }).click();
            await expect(billEditor.locator('[name="Address.Code"]')).toHaveValue('UNSAVED-BILL');
            await page.getByRole('tab', { name: 'Customer details', exact: true }).click();
            await expect(page.locator('[name="Input.Name"]')).toHaveValue('Unsaved customer name');
            await page.getByRole('tab', { name: 'Customer details', exact: true }).focus();
            await page.keyboard.press('ArrowRight');
            await expect(page.getByRole('tab', { name: 'Bill-to', exact: true })).toBeFocused();
            await page.keyboard.press('End');
            await expect(page.getByRole('tab', { name: 'Terms and credit', exact: true })).toHaveAttribute('aria-selected', 'true');
            await expect(terms.locator('[name="TermsInput.CreditLimit"]')).toHaveValue('987.65');
            await expect(terms.locator('select')).toHaveValue(termCode!);
            await page.keyboard.press('ArrowLeft');
            await expect(page.getByRole('tab', { name: 'Ship-to', exact: true })).toHaveAttribute('aria-selected', 'true');
            await expect(shipEditor.locator('[name="Address.Code"]')).toHaveValue('UNSAVED-SHIP');
            await page.keyboard.press('Home');
            await expect(details).toBeVisible();
            expect(navigations.length).toBe(before);
            await page.getByRole('tab', { name: 'Terms and credit', exact: true }).click();
            await page.reload();
            await expect(page.getByRole('tab', { name: 'Terms and credit', exact: true })).toHaveAttribute('aria-selected', 'true');
          } else {
            await expect(details).toBeVisible();
            await expect(bill).toBeVisible();
            await expect(ship).toBeVisible();
            await expect(terms).toBeVisible();
            await expect(terms.getByRole('button', { name: 'Save terms and credit' })).toBeVisible();
            await page.locator('[data-tab="bill-to"]').click();
            await expect(page).toHaveURL(/#customer-bill-to$/);
            await expect(bill.locator('form')).not.toHaveCount(0);
          }
          const ids = await page.locator('[id]').evaluateAll(nodes => nodes.map(node => node.id));
          expect(new Set(ids).size).toBe(ids.length);
          await expect(page.locator('form form')).toHaveCount(0);
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
          expect(posts).toEqual([]);
        } finally { await context.close(); }
      });
    }
  }
}
