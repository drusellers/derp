import { browserAuthenticationState } from '../browser-authentication';
import { test, expect, type Page } from '@playwright/test';

// Run only with an explicitly selected, disposable migrated database.
async function exerciseDelivery(page: Page) {
  const number = 'DEL-' + crypto.randomUUID().slice(0, 8);
  const customer = await post(page, '/master-data/customers/new', {
    'Input.Number': number, 'Input.Name': 'Delivery customer', 'Input.IsActive': 'true',
  });
  await post(page, '/master-data/items/new', {
    'Input.Number': number, 'Input.Name': 'Delivery item', 'Input.StandardPrice': '5', 'Input.StockingUnit': 'EA',
  });
  const customerId = customer.match(/[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}/i)![0];
  const addressPage = `/master-data/customers/${customerId}/addresses`;
  const addressHtml = await (await page.request.get(addressPage)).text();
  const shipId = hidden(addressHtml, 'Input.Id');
  await post(page, addressPage, {
    'Input.Id': shipId, 'Input.ShipTo': 'true', 'Input.IsActive': 'true', 'Input.Code': 'MAIN',
    'Input.Name': 'Receiver', 'Input.Line1': '1 Main St', 'Input.City': 'Topeka', 'Input.Region': 'KS',
    'Input.PostalCode': '66601', 'Input.CountryCode': 'US',
  });
  const order = await post(page, '/order-to-cash/orders/new', { 'Input.PartnerNumber': number, 'Input.Date': '2026-01-15' });
  await page.goto(order);
  await expect(page.getByRole('button', { name: 'Add draft line' })).toBeVisible();
  await expect(page.locator('#order-delivery')).toHaveCount(0);
  await expect(page.getByRole('heading', { name: 'Logistics', exact: true })).toHaveCount(0);
  await post(page, order, { 'Input.Action': 'AddLine', 'Input.ItemNumber': number, 'Input.Quantity': '1', 'Input.Price': '5' });
  await page.goto(order);
  const panel = page.locator('#order-delivery');
  await expect(panel).toHaveCount(1);
  await expect(panel.getByRole('button', { name: 'Calculate tax' })).toBeHidden();
  await panel.locator('[name="Delivery.ShipToId"]').selectOption(shipId);
  await panel.locator('[name="Delivery.ShippingAmount"]').fill('0');
  await panel.getByRole('button', { name: 'Save delivery and freight' }).click();
  await expect(page).toHaveURL(/#order-delivery$/);
  await expect(panel.getByRole('status')).toContainText('Delivery and freight saved');
  await expect(panel.getByRole('button', { name: 'Save delivery and freight' })).toBeHidden();
  await panel.getByRole('button', { name: 'Calculate tax' }).click();
  await expect(panel.getByRole('status')).toContainText('Tax calculated');
  await expect(panel.getByRole('button', { name: 'Calculate tax' })).toBeHidden();
  await page.reload();
  await expect(panel.getByRole('button', { name: 'Save delivery and freight' })).toBeHidden();
  await panel.locator('summary', { hasText: 'View tax breakdown' }).click();
  await expect(panel.getByRole('table')).toContainText('Jurisdiction');
  await expect(panel.getByRole('table')).toContainText('Freight');
  const edit = panel.locator('summary', { hasText: 'Change delivery and freight' });
  await edit.focus();
  await page.keyboard.press('Enter');
  await expect(panel.getByRole('button', { name: 'Save delivery and freight' })).toBeVisible();
  await panel.locator('[name="Delivery.ShippingAmount"]').fill('10');
  await panel.getByRole('button', { name: 'Save delivery and freight' }).click();
  await expect(panel.getByRole('button', { name: 'Save delivery and freight' })).toBeHidden();
  await expect(panel.getByRole('button', { name: 'Calculate tax' })).toBeVisible();
  await panel.getByRole('button', { name: 'Calculate tax' }).click();
  await panel.locator('summary', { hasText: 'Recalculate tax' }).click();
  await expect(panel.getByRole('button', { name: 'Calculate tax' })).toBeVisible();
  await panel.getByRole('button', { name: 'Calculate tax' }).click();
  await expect(panel.getByRole('button', { name: 'Calculate tax' })).toBeHidden();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  expect(await page.locator('form form').count()).toBe(0);
  await page.screenshot({ path: test.info().outputPath('delivery-completed.png'), fullPage: true });
}
for (const colorScheme of ['light', 'dark'] as const) {
  for (const width of [390, 1440]) {
    test(`delivery action state ${width}px ${colorScheme}`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await page.emulateMedia({ colorScheme });
      await exerciseDelivery(page);
    });
  }
}
test('delivery action state without JavaScript', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, baseURL, viewport: { width: 390, height: 900 } });
  await exerciseDelivery(await context.newPage());
  await context.close();
});
const hidden = (html: string, name: string) => {
  const input = html.match(new RegExp(`<input(?=[^>]*name="${name.replaceAll('.', '\\.')}")[^>]*>`))?.[0] ?? '';
  return input.match(/value="([^"]*)"/)?.[1] ?? '';
};
async function post(page: Page, path: string, values: Record<string, string>) {
  const html = await (await page.request.get(path.split('?')[0])).text();
  const response = await page.request.post(path, { maxRedirects: 0, form: {
    'Input.Id': hidden(html, 'Input.Id'), 'Input.NewId': hidden(html, 'Input.NewId'), 'Input.CommandId': crypto.randomUUID(),
    '__RequestVerificationToken': hidden(html, '__RequestVerificationToken'), ...values,
  } });
  const body = await response.text();
  expect(response.status(), path + '\n' + (body.match(/<div[^>]*class="validation-summary-errors"[\s\S]*?<\/div>/)?.[0] ?? body.slice(-1500))).toBe(302);
  return response.headers().location;
}
for (const javaScriptEnabled of [true, false]) {
  test(`PO adding lines stays at the line form (JavaScript ${javaScriptEnabled})`, async ({ browser, baseURL }) => {
    const context = await browser.newContext({ storageState: browserAuthenticationState(), baseURL, javaScriptEnabled, viewport: { width: 390, height: 900 } });
    const page = await context.newPage();
    try {
      const number = 'LINE-' + crypto.randomUUID().slice(0, 8);
      for (const kind of ['vendors', 'items']) {
        await post(page, `/master-data/${kind}/new`, {
          'Input.Number': number, 'Input.Name': 'Line workflow ' + kind,
          'Input.IsActive': 'true', 'Input.StandardPrice': '5', 'Input.StockingUnit': 'EA',
        });
      }
      await post(page, '/procure-to-pay/supplier-items', {
        'Input.VendorNumber': number, 'Input.ItemNumber': number, 'Input.UnitPrice': '5',
        'Input.VendorItemNumber': number, 'Input.LeadTimeDays': '0',
      });
      const order = await post(page, '/procure-to-pay/orders/new', {
        'Input.PartnerNumber': number, 'Input.Date': '2026-01-15',
      });
      await page.goto(order);
      const form = page.locator('section[aria-labelledby="add-line-title"]');
      for (const quantity of ['1', '2']) {
        await form.locator('#add-line-item').selectOption(number);
        await form.locator('#add-line-quantity').fill(quantity);
        await form.getByRole('button', { name: 'Add draft line' }).click();
        await expect(page).toHaveURL(/#add-line-title$/);
        await expect(form.getByRole('status')).toHaveText('Draft line added.');
        await expect(form.getByRole('status')).toBeInViewport();
        await expect(form.getByRole('button', { name: 'Add draft line' })).toBeInViewport();
        await expect(page.locator('#order-workspace [role="status"]')).toHaveCount(0);
      }
      await expect(page.getByRole('table', { name: 'Agreed order lines' }).locator('tbody tr')).toHaveCount(2);
    } finally {
      await context.close();
    }
  });
}
async function seed(page: Page, purchasing: boolean) {
  const number = 'WS-' + crypto.randomUUID().slice(0, 8);
  const root = purchasing ? '/procure-to-pay' : '/order-to-cash';
  for (const kind of [purchasing ? 'vendors' : 'customers', 'items', ...(purchasing ? ['warehouses'] : [])]) {
    await post(page, `/master-data/${kind}/new`, {
      'Input.Number': number, 'Input.Name': 'Workspace ' + kind, 'Input.IsActive': 'true',
      'Input.StandardPrice': '5', 'Input.StockingUnit': 'EA',
    });
  }
  if (purchasing) await post(page, '/procure-to-pay/supplier-items', {
    'Input.VendorNumber': number, 'Input.ItemNumber': number, 'Input.UnitPrice': '5',
    'Input.VendorItemNumber': number, 'Input.LeadTimeDays': '0',
  });
  const order = await post(page, root + '/orders/new', { 'Input.PartnerNumber': number, 'Input.Date': '2026-01-15' });
  await post(page, order, { 'Input.Action': 'AddLine', 'Input.ItemNumber': number, 'Input.Quantity': '2', 'Input.Price': '5' });
  await post(page, order, { 'Input.Action': 'Submit' });
  return { order, number };
}
async function exercise(page: Page, purchasing: boolean) {
  const { order, number } = await seed(page, purchasing);
  const operation = purchasing ? 'Receive' : 'Ship';
  await page.goto(order + '?operation=' + operation);
  let panel = page.locator('.order-finance');
  await expect(panel).toContainText(purchasing ? 'Accounts payable' : 'Accounts receivable');
  await expect(panel).toHaveAttribute('data-action-kind', purchasing ? 'RecordVendorPayment' : 'RecordCustomerReceipt');
  await expect(panel).toHaveAttribute('data-role', purchasing ? 'payables' : 'receivables');
  expect(await panel.evaluate(node => getComputedStyle(node).getPropertyValue('--role-color').trim())).toBe(purchasing ? '#be185d' : '#047857');
  await expect(panel.getByRole('heading', { level: 2 })).toHaveText(purchasing ? 'Record a vendor payment' : 'Record a customer receipt');
  await expect(panel).toContainText('10.00 still needed');
  if (purchasing) {
    await expect(page.locator('section[aria-labelledby="order-operation-title"] form[method="post"] > button[type="submit"]')).toBeDisabled();
  } else {
    await expect(page.locator('form[aria-labelledby="order-operation-title"]')).toHaveCount(0);
    await expect(page.locator('#logistics-title')).toHaveCount(0);
  }
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await page.screenshot({ path: test.info().outputPath('funding.png'), fullPage: true });
  const background = await panel.evaluate(node => getComputedStyle(node).backgroundColor);
  expect(background).not.toBe(await page.locator('main').evaluate(node => getComputedStyle(node).backgroundColor));
  expect(background).not.toBe(await page.locator('section[aria-labelledby="order-operation-title"]').evaluate(node => getComputedStyle(node).backgroundColor));
  await panel.locator('[name="Finance.Date"]').fill('2026-01-15');
  await panel.locator('[name="Finance.Reference"]').fill('Settled bank transfer');
  if (!purchasing) {
    const payments = page.locator('section[aria-labelledby="payment-terms-title"]');
    await expect(payments.locator('.order-finance')).toHaveCount(1);
    await expect(payments.locator('.payment-state')).toContainText('Prepayment required');
    await expect(payments.getByText('Credit limit', { exact: true })).toBeHidden();
    const popupPromise = page.waitForEvent('popup');
    await panel.getByRole('link', { name: 'Learn why these are separate steps' }).click();
    const guide = await popupPromise;
    await expect(guide).toHaveURL(/\/order-to-cash\/learn\/customer-payments#payment-steps$/);
    await expect(guide.locator('#payment-steps')).toContainText('Apply to invoice');
    await guide.close();
    await expect(panel.locator('[name="Finance.Reference"]')).toHaveValue('Settled bank transfer');
  }
  await panel.getByRole('button', { name: 'Record draft', exact: false }).click();
  await expect(page).toHaveURL(/finance=PostCash/);
  await page.goto(order + '?operation=' + operation); // Find the durable draft again, without continuation IDs.
  await expect(panel.getByRole('heading', { level: 2 })).toHaveText(purchasing ? 'Review and post the vendor payment' : 'Review and post the customer receipt');
  await panel.locator('[name="Finance.Date"]').fill('2026-01-15');
  await panel.getByRole('button', { name: purchasing ? 'Post vendor payment' : 'Post customer receipt' }).click();
  await expect(panel.getByRole('heading', { level: 2 })).toHaveText(purchasing ? 'Assign a posted vendor payment to this order' : 'Assign a posted customer receipt to this order');
  await panel.locator('[name="Finance.Method"]').fill('Bank transfer');
  await panel.getByRole('button', { name: 'Assign to this order' }).click();
  await expect(panel).toHaveCount(0);
  await expect(page.locator('.order-cash-records')).toContainText('Assigned to this order');
  if (!purchasing) {
    const payments = page.locator('section[aria-labelledby="payment-terms-title"]');
    await expect(payments).toContainText('Fully funded');
    const handoff = page.getByRole('region', { name: 'Now put on your Warehouse hat' });
    await expect(payments.locator('#fulfillment-handoff')).toHaveCount(0);
    await expect(page.locator('#fulfillment-handoff + section[aria-labelledby="order-operation-title"]')).toHaveCount(1);
    await expect(handoff).toHaveClass(/decision-action department-action role-handoff/);
    await expect(handoff.locator('.role-action-header')).toContainText('Role handoff');
    await expect(handoff).not.toContainText('Decision-graph action');
    await expect(handoff).toContainText('the goods still need to ship.');
    await expect(handoff.getByRole('link', { name: 'Review what to ship' })).toHaveAttribute('href', '#order-operation-title');
    await expect(handoff.getByRole('link', { name: /Learn why/ })).toHaveAttribute('href', '/order-to-cash/learn/customer-payments#fulfillment-handoff');
    await expect(payments).toContainText('No additional payment needed for funding.');
    await expect(payments.locator(':scope > p')).toHaveCount(0);
    await expect(payments.locator('.order-cash-records')).toHaveCount(1);
    await expect(payments.getByRole('columnheader', { name: 'Unapplied', exact: true })).toBeVisible();
    await expect(payments.getByText('Assigned money can still be unapplied.', { exact: false })).toBeHidden();
    await payments.locator('summary', { hasText: 'Terms, credit and payment definitions' }).click();
    await expect(payments.getByText('Assigned money can still be unapplied.', { exact: false })).toBeVisible();
    await payments.locator('summary', { hasText: 'Terms, credit and payment definitions' }).click();
    const extra = payments.getByRole('link', { name: 'Record another customer receipt', exact: true });
    await expect(extra).toBeHidden();
    await payments.locator('summary', { hasText: 'Other payment actions' }).click();
    await expect(extra).toBeVisible();
    await payments.locator('summary', { hasText: 'Other payment actions' }).click();
    await page.screenshot({ path: test.info().outputPath('payment-fully-funded.png'), fullPage: true });
  }
  await expect(page.locator('[name="Input.Action"]').last()).toHaveValue(operation);
  if (purchasing) await post(page, order, {
    'Input.Action': 'Receive', 'Input.Date': '2026-01-15', 'Input.LineNumber': '1',
    'Input.WarehouseCode': number, 'Input.Quantity': '2',
  });
  const termCode = 'NET12-' + crypto.randomUUID().slice(0, 8).toUpperCase();
  await page.goto('/settings/payment-terms');
  await page.getByLabel('Code', { exact: true }).fill(termCode);
  await page.getByLabel('Description', { exact: true }).fill('Net twelve days');
  await page.getByLabel('Rule', { exact: true }).selectOption('NetDays');
  await page.getByLabel('Calendar days', { exact: true }).fill('12');
  await page.getByRole('button', { name: 'Create payment term' }).click();
  await expect(page.getByRole('status')).toContainText(termCode);
  await expect(page.getByRole('row', { name: new RegExp(termCode) })).toContainText('Due 12 calendar days');
  await page.goto(order + '?operation=PrepareInvoice');
  const invoiceForm = page.locator('form[aria-labelledby="order-operation-title"]');
  const termSelect = invoiceForm.getByLabel('Payment term override (optional)', { exact: true });
  await expect(termSelect).toHaveValue('');
  await expect(termSelect.locator('option').first()).toHaveText('Use order terms (PREPAY)');
  const columns = await invoiceForm.locator('.decision-action__fields--invoice').evaluate(node =>
    getComputedStyle(node).gridTemplateColumns.split(' ').length);
  if (columns > 1) {
    const firstRow = purchasing ? ['Input.Date', 'Input.VendorInvoiceNumber', 'Input.DueDate']
      : ['Input.Date', 'Input.DueDate', 'Input.PaymentTermCode'];
    const tops = await Promise.all(firstRow.slice(0, columns).map(async name =>
      (await invoiceForm.locator(`[name="${name}"]`).boundingBox())!.y));
    expect(Math.max(...tops) - Math.min(...tops)).toBeLessThanOrEqual(1);
  }
  await invoiceForm.screenshot({ path: test.info().outputPath('invoice-form.png') });
  await termSelect.selectOption(termCode);
  await invoiceForm.locator('[name="Input.Date"]').fill('2026-01-15');
  if (purchasing) await invoiceForm.getByLabel('Vendor’s invoice number').fill(number);
  const managementPopup = page.waitForEvent('popup');
  await invoiceForm.getByRole('link', { name: 'Manage payment terms' }).click();
  const management = await managementPopup;
  await expect(management).toHaveURL(/\/settings\/payment-terms$/);
  await management.close();
  await expect(termSelect).toHaveValue(termCode);
  if (purchasing) await expect(invoiceForm.getByLabel('Vendor’s invoice number')).toHaveValue(number);
  await invoiceForm.getByRole('button', { name: 'Prepare remaining invoice' }).click();
  await expect(page).toHaveURL(/finance=PostInvoice/);
  panel = page.locator('.order-finance');
  await expect(panel.locator('dl[aria-label="Invoice review"]')).toContainText('2026-01-27');
  await expect(panel).toHaveAttribute('data-action-kind', purchasing ? 'PostVendorInvoice' : 'PostCustomerInvoice');
  await expect(panel.locator('dl[aria-label="Invoice review"]')).toHaveCount(1);
  await expect(panel.locator('form')).toHaveCount(1);
  await expect(panel.locator('.action-panel__footer button[type="submit"]')).toHaveCount(1);
  await expect(page.locator('form form')).toHaveCount(0);
  await expect(panel.getByRole('link', { name: /^Record a new/ })).toBeHidden();
  const secondary = panel.locator('.action-panel__secondary');
  await expect(secondary).not.toHaveAttribute('open');
  await expect(secondary.locator('a[href*="finance=PostInvoice"]')).toHaveCount(0);
  await secondary.locator('summary').focus();
  await page.keyboard.press('Enter');
  await expect(secondary.getByRole('table', { name: purchasing ? 'Other vendor payments' : 'Other customer receipts' })).toBeVisible();
  await page.keyboard.press('Enter');
  await expect(secondary).not.toHaveAttribute('open');
  await expect(panel.getByRole('heading', { level: 2 })).toHaveText(purchasing ? 'Review and post the vendor invoice' : 'Review and post the customer invoice');
  await expect(panel.getByRole('table')).toContainText('Workspace items');
  await page.screenshot({ path: test.info().outputPath('invoice-review.png'), fullPage: true });
  await panel.screenshot({ path: test.info().outputPath('invoice-review-panel.png') });
  await panel.getByRole('link', { name: 'Cancel this draft instead' }).click();
  await expect(panel).toHaveAttribute('data-action-kind', purchasing ? 'CancelVendorInvoice' : 'CancelCustomerInvoice');
  await expect(panel.locator('[name="Finance.Reason"]')).toBeVisible();
  await expect(panel.locator('[name="Finance.Date"]')).toHaveCount(0);
  await panel.getByRole('link', { name: 'Review and post instead' }).click();
  await panel.locator('[name="Finance.Date"]').fill('2026-01-15');
  await panel.getByRole('button', { name: 'Post invoice' }).click();
  await expect(panel).toContainText('reduce the invoice’s outstanding balance');
  await expect(panel).toHaveAttribute('data-action-kind', purchasing ? 'ApplyVendorPayment' : 'ApplyCustomerReceipt');
  await expect(panel.getByRole('heading', { level: 2 })).toHaveText(purchasing ? 'Apply a vendor payment to the invoice' : 'Apply a customer receipt to the invoice');
  await panel.locator('[name="Finance.CashId"]').selectOption({ index: 1 });
  await panel.locator('[name="Finance.Date"]').fill('2026-01-15');
  await panel.getByRole('button', { name: 'Apply posted cash' }).click();
  await expect(panel).toHaveCount(0);
  if (purchasing) await expect(page.locator('.order-cash-records')).toContainText('unapplied 0.00');
  else await expect(page.locator('.order-cash-records tbody tr').first().locator('td').nth(2)).toHaveText('0.00');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
}
for (const purchasing of [true, false]) {
  for (const colorScheme of ['light', 'dark'] as const) {
    for (const width of [320, 390, 768, 1440]) {
      test(`${purchasing ? 'PO' : 'SO'} inline workspace ${width}px ${colorScheme}`, async ({ page }) => {
        await page.setViewportSize({ width, height: 900 });
        await page.emulateMedia({ colorScheme });
        await exercise(page, purchasing);
      });
    }
  }
}
test('inline workspace works without JavaScript and keeps native alternative actions', async ({ browser, baseURL }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false, baseURL, viewport: { width: 390, height: 900 } });
  const page = await context.newPage();
  await exercise(page, false);
  const alternatives = page.locator('.other-order-actions');
  await alternatives.locator(':scope > summary').focus();
  await page.keyboard.press('Enter');
  await expect(alternatives).toHaveAttribute('open');
  await alternatives.locator('select[name="operation"]').selectOption('Schedule');
  await alternatives.getByRole('button', { name: 'Show form' }).click();
  await expect(page.locator('[name="Input.Action"]').last()).toHaveValue('Schedule');
  await context.close();
});
