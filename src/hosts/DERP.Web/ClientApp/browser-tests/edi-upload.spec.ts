import { test, expect } from '@playwright/test';

const sample = 'ISA*00*          *00*          *ZZ*ACME           *ZZ*DERP           *261020*1200*^*00501*000000001*0*T*:~'
  + 'GS*PO*ACME*DERP*20261020*1200*1*X*005010~ST*850*0001~BEG*00*SA*PO123**20261020~'
  + 'PO1*1*2*EA*10.00**VP*PART1~CTT*1~SE*5*0001~GE*1*1~IEA*1*000000001~';

test('X12 drop auto-submits, shows envelope hierarchy and clears for another upload', async ({ page }) => {
  await page.goto('/edi/upload');
  const input = page.locator('input[type="file"]');
  await input.focus();
  await expect(input).toBeFocused();
  await input.setInputFiles({ name: 'large.x12', mimeType: 'text/plain', buffer: Buffer.alloc(256_001) });
  await expect(page.locator('[data-file-error]')).toContainText('up to 256 KB');
  await input.setInputFiles({ name: 'empty.x12', mimeType: 'text/plain', buffer: Buffer.alloc(0) });
  await expect(page.locator('[data-file-error]')).toBeVisible();

  const transfer = await page.evaluateHandle(text => {
    const data = new DataTransfer();
    data.items.add(new File([text], 'order.x12', { type: 'text/plain' }));
    return data;
  }, sample);
  const zone = page.locator('[data-drop-zone]');
  await zone.dispatchEvent('dragenter', { dataTransfer: transfer });
  await expect(zone).toHaveClass(/is-dragging/);
  await zone.dispatchEvent('drop', { dataTransfer: transfer });
  await expect(page.locator('[data-edi-upload]')).toHaveCount(0);
  await expect(page.locator('[data-envelope="ISA"] > .edi-envelope__children > [data-envelope="GS"]')).toHaveCount(1);
  await expect(page.locator('[data-envelope="GS"] > .edi-envelope__children > [data-envelope="ST"]')).toHaveCount(1);

  const text = page.locator('[data-document-text]');
  await expect(text).toHaveText(sample);
  const separator = page.locator('[data-newline-separator]');
  for (const value of ['~', '*', ':', '^', '', '~']) {
    await separator.selectOption(value);
    expect(await text.textContent()).toBe(value ? sample.split(value).join('\n') : sample);
  }
  await page.getByRole('link', { name: 'Clear and upload another' }).click();
  await expect(input).toBeVisible();
  await expect(page.locator('[data-document-text]')).toHaveCount(0);
  expect(await input.evaluate((el: HTMLInputElement) => el.files?.length)).toBe(0);
});

test('invalid dropped documents keep the upload available for retry', async ({ page }) => {
  await page.goto('/edi/upload');
  const transfer = await page.evaluateHandle(() => {
    const data = new DataTransfer();
    data.items.add(new File(['not X12'], 'invalid.txt', { type: 'text/plain' }));
    return data;
  });
  await page.locator('[data-drop-zone]').dispatchEvent('drop', { dataTransfer: transfer });
  await expect(page.locator('.validation-summary-errors')).toBeVisible();
  await expect(page.locator('[data-edi-upload]')).toBeVisible();
});
