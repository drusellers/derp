import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

// Run only against a migrated disposable database loaded with v23 setup.
for (const javaScriptEnabled of [true, false]) {
  test(`expense bill draft → posting → payment → application, JavaScript ${javaScriptEnabled}`, async ({ browser }) => {
    const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled });
    const page = await context.newPage();
    await page.goto('/procure-to-pay/invoices');
    await page.getByRole('link', { name: 'Enter vendor bill', exact: true }).click();
    await expect(page.locator('h1')).toHaveText('Enter vendor bill');
    const billId = await page.locator('[name="Input.Id"]').inputValue();
    const external = `INTERNET-${Date.now()}-${javaScriptEnabled}`;
    await page.locator('[name="Input.VendorNumber"]').fill('VEND-THREAD');
    await page.locator('[name="Input.VendorInvoiceNumber"]').fill(external);
    await page.locator('[name="Input.Date"]').fill('2026-01-15');
    await page.locator('[name="Input.Lines[0].AccountNumber"]').fill('6000');
    await page.locator('[name="Input.Lines[0].Description"]').fill('Internet <service>');
    await page.locator('[name="Input.Lines[0].Amount"]').fill('100');
    await page.getByRole('button', { name: 'Add expense line', exact: true }).click();
    await expect(page.locator('[name="Input.Id"]')).toHaveValue(billId);
    await expect(page.locator('[name="Input.Lines[0].Description"]')).toHaveValue('Internet <service>');
    await page.locator('[name="Input.Lines[1].AccountNumber"]').fill('6000');
    await page.locator('[name="Input.Lines[1].Description"]').fill('Support');
    await page.locator('[name="Input.Lines[1].Amount"]').fill('25');
    for (const theme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: theme });
      for (const width of [320, 390, 768, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
      }
    }
    await page.getByRole('button', { name: 'Save draft bill', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/procure-to-pay/invoices/${billId}$`));
    await expect(page.getByText('Standalone expense bill · no purchase order or goods receipt.', { exact: true })).toBeVisible();
    await expect(page.getByText('Internet <service>', { exact: true })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Source order', exact: true })).toHaveCount(0);
    await expect(page.getByRole('link', { name: 'Posted GL journal', exact: true })).toHaveCount(0);
    const billUrl = page.url();
    await page.locator('[name="Input.Date"]').fill('2026-01-15');
    await page.getByRole('button', { name: /^Post invoice/ }).click();
    await expect(page.getByRole('link', { name: 'Posted GL journal', exact: true })).toBeVisible();
    await page.getByRole('link', { name: 'Record vendor payment', exact: true }).click();
    await page.locator('[name="Input.PartnerNumber"]').fill('VEND-THREAD');
    await page.locator('[name="Input.Date"]').fill('2026-01-15');
    await page.locator('[name="Input.Amount"]').fill('125');
    await page.locator('[name="Input.Reference"]').fill('Already paid by bank transfer');
    await page.getByRole('button', { name: 'Record draft', exact: true }).click();
    const paymentNumber = (await page.locator('h1').innerText()).replace('Vendor payment ', '');
    await page.locator('[name="Date"]').fill('2026-01-15');
    await page.getByRole('button', { name: /^Post payment/ }).click();
    await expect(page.getByRole('link', { name: 'Posted GL journal', exact: true })).toBeVisible();
    await page.goto(billUrl + '?operation=Apply');
    await page.locator('[name="Input.PaymentNumber"]').fill(paymentNumber);
    await page.locator('[name="Input.Date"]').fill('2026-01-15');
    await page.locator('[name="Input.Amount"]').fill('125');
    await page.getByRole('button', { name: /^Apply payment/ }).click();
    await expect(page.getByText('This bill is settled', { exact: true })).toBeVisible();
    await context.close();
  });
}
