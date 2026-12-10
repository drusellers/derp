import { browserAuthenticationState } from '../browser-authentication';
import { test, expect, type Locator } from '@playwright/test';

for (const theme of ['light', 'dark']) {
  for (const width of [390, 1440]) {
    test(`Visual layout canvas ${theme} ${width}: drag, resize, repeat and save`, async ({ browser, baseURL }) => {
      const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1100 }, hasTouch: true });
      const page = await context.newPage();
      const errors: string[] = [];
      page.on('pageerror', error => errors.push(error.message));
      try {
        await page.goto(baseURL + '/master-data/customers/new');
        await page.getByLabel('Customer name', { exact: true }).fill('Visual layout ' + crypto.randomUUID());
        await page.getByLabel('Contact name', { exact: true }).fill('Preview contact');
        await page.getByRole('button', { name: 'Save customer', exact: true }).click();
        await page.getByRole('link', { name: 'View customer details', exact: true }).click();
        const detail = page.url();
        await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
        if (await page.locator('input[name="Input.Source"]').inputValue() === 'role') {
          await page.locator('.layout-editor-reset > summary').click();
          await page.getByRole('button', { name: 'Use global default for Sales', exact: true }).click();
          await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
        }
        // A repeated widget must retain independent options and checkbox false inputs after reindexing.
        await page.getByLabel('Widget', { exact: true }).selectOption('sales.customer-details');
        await page.getByRole('button', { name: 'Add widget', exact: true }).click();
        await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
        const inspector = page.locator('[data-layout-inspector]');
        const settings = async (card: Locator) => {
          await card.locator('[data-layout-select]').click();
          return inspector.locator('[data-layout-settings]:not([hidden])');
        };
        const primaryId = await page.locator('[data-editor-widget="sales.customer-details"]').first().getAttribute('data-layout-placement');
        const copyId = await page.locator('[data-editor-widget="sales.customer-details"]').last().getAttribute('data-layout-placement');
        const primary = page.locator(`[data-layout-placement="${primaryId}"]`);
        const copy = page.locator(`[data-layout-placement="${copyId}"]`);
        const terms = page.locator('[data-editor-widget="receivables.customer-terms"]');
        const copySettings = await settings(copy);
        await copySettings.getByLabel('Show contact details', { exact: true }).uncheck();
        await copySettings.getByLabel('Show this widget', { exact: true }).uncheck();
        await expect(copy.locator('[data-layout-visibility]')).toBeVisible();
        const canvas = page.locator('[data-layout-canvas]');
        const zone = (key: string) => page.locator(`[data-layout-zone="${key}"]`);
        const align = async () => canvas.evaluate(el => el.scrollIntoView({ block: 'start' }));
        const resize = async (card: Locator, columns: number, cancel = false) => {
          await align();
          const handle = await card.locator('[data-layout-resize]').boundingBox();
          const metrics = await card.evaluate(el => {
            const region = el.parentElement!; const style = getComputedStyle(region);
            return (region.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) + parseFloat(style.columnGap)) / 12;
          });
          const current = Number(await card.locator('[data-layout-resize]').getAttribute('aria-valuenow'));
          const x = handle!.x + handle!.width / 2, y = handle!.y + handle!.height / 2;
          await page.mouse.move(x, y); await page.mouse.down();
          await page.mouse.move(x + (columns - current) * metrics, y, { steps: 8 });
          if (cancel) await page.keyboard.press('Escape');
          await page.mouse.up();
        };
        const drag = async (card: Locator, destination: Locator, before = false) => {
          await align();
          const grip = await card.locator('[data-layout-move]').boundingBox();
          const target = await destination.boundingBox();
          await page.mouse.move(grip!.x + grip!.width / 2, grip!.y + grip!.height / 2);
          await page.mouse.down();
          await page.mouse.move(target!.x + target!.width / 2, target!.y + (before ? 10 : target!.height / 2), { steps: 12 });
          await page.mouse.up();
        };
        let posts = 0;
        page.on('request', request => { if (request.method() === 'POST') posts++; });
        await resize(primary, 6);
        await expect(primary.locator('[data-layout-width]')).toHaveText('6 / 12');
        await primary.getByRole('slider').focus();
        await page.keyboard.press('ArrowLeft');
        await expect(primary.getByRole('slider')).toHaveAttribute('aria-valuenow', '5');
        await page.keyboard.press('ArrowRight');
        await resize(primary, 9, true);
        await expect(primary.getByRole('slider')).toHaveAttribute('aria-valuenow', '6');
        // Mouse reorder and keyboard reorder both act on the draft without a round trip.
        await drag(terms, primary, true);
        await expect(zone('main').locator('[data-editor-widget]').first()).toHaveAttribute('data-editor-widget', 'receivables.customer-terms');
        await terms.locator('[data-layout-move]').focus();
        await page.keyboard.press('ArrowDown');
        await expect(zone('main').locator('[data-editor-widget]').first()).toHaveAttribute('data-layout-placement', primaryId!);
        await drag(primary, zone('summary')); // Unsupported for this widget: do not silently change region.
        await expect(zone('main').locator(`[data-layout-placement="${primaryId}"]`)).toHaveCount(1);
        const primarySettings = await settings(primary);
        await primarySettings.getByText('Explicit grid position (optional)', { exact: true }).click();
        await primarySettings.getByLabel('Column start', { exact: true }).fill('2');
        await primarySettings.getByLabel('Row start', { exact: true }).fill('0');
        await settings(copy);
        await page.getByRole('button', { name: 'Save Sales layout', exact: true }).click();
        await expect(primarySettings.getByLabel('Row start', { exact: true })).toBeVisible();
        await expect(primarySettings.getByLabel('Row start', { exact: true })).toHaveValue('0');
        await primarySettings.getByLabel('Row start', { exact: true }).fill('5');
        await drag(primary, zone('aside'));
        await expect(zone('aside').locator(`[data-layout-placement="${primaryId}"]`)).toHaveCount(1);
        await expect((await settings(primary)).getByLabel('Column start', { exact: true })).toHaveValue('');
        await expect((await settings(primary)).getByLabel('Row start', { exact: true })).toHaveValue('');
        await drag(terms, zone('summary'));
        await expect(zone('summary').locator('[data-editor-widget]')).toHaveCount(1);
        expect(posts).toBe(0);
        // Actual touch pointer capture and resize, not synthetic pointer events.
        await align();
        const touchHandle = await primary.getByRole('slider').boundingBox();
        const unit = await zone('aside').evaluate(el => {
          const style = getComputedStyle(el);
          return (el.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) + parseFloat(style.columnGap)) / 12;
        });
        const cdp = await context.newCDPSession(page);
        const touchX = touchHandle!.x + touchHandle!.width / 2, touchY = touchHandle!.y + touchHandle!.height / 2;
        await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: touchX, y: touchY }] });
        await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: touchX + unit * 2, y: touchY }] });
        await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
        await expect(primary.getByRole('slider')).toHaveAttribute('aria-valuenow', '8');
        const touchDrag = async (destination: Locator) => {
          await align();
          const source = await primary.locator('[data-layout-move]').boundingBox();
          const target = await destination.boundingBox();
          const x = source!.x + source!.width / 2, y = source!.y + source!.height / 2;
          const targetX = target!.x + target!.width / 2, targetY = target!.y + target!.height / 2;
          await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] });
          for (let i = 1; i <= 8; i++) await cdp.send('Input.dispatchTouchEvent', {
            type: 'touchMove', touchPoints: [{ x: x + (targetX - x) * i / 8, y: y + (targetY - y) * i / 8 }]
          });
          await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
        };
        await touchDrag(zone('main'));
        await expect(zone('main').locator(`[data-layout-placement="${primaryId}"]`)).toHaveCount(1);
        await touchDrag(zone('aside'));
        await expect(zone('aside').locator(`[data-layout-placement="${primaryId}"]`)).toHaveCount(1);
        expect(posts).toBe(0);
        // Another native draft POST must preserve moved rows, independent options and geometry.
        await page.getByLabel('Widget', { exact: true }).selectOption('sales.customer-open-orders');
        await page.getByRole('button', { name: 'Add widget', exact: true }).click();
        await expect(zone('aside').locator('[data-editor-widget="sales.customer-details"] [data-layout-width]')).toHaveText('8 / 12');
        const openOrders = page.locator('[data-editor-widget="sales.customer-open-orders"]');
        await (await settings(openOrders)).getByRole('button', { name: 'Remove Open sales orders', exact: true }).click();
        await expect(page.locator('[data-editor-widget]')).toHaveCount(3);
        const fieldIds = await page.locator('form.layout-editor [id]').evaluateAll(nodes => nodes.map(n => n.id));
        expect(new Set(fieldIds).size).toBe(fieldIds.length);
        await page.getByRole('button', { name: 'Save Sales layout', exact: true }).click();
        await expect(page).toHaveURL(detail);
        const binding = await (await page.request.get(baseURL + '/api/ui/screens/sales.customers.detail/roles/sales/layout')).json();
        const saved = await (await page.request.get(baseURL + '/api/ui/layouts/' + binding.data.layoutId)).json();
        const placements = saved.data.placements;
        expect(placements).toHaveLength(3);
        const savedPrimary = placements.find((p: any) => p.regionKey === 'aside');
        expect(savedPrimary.columnSpan).toBe(8);
        expect(savedPrimary.columnStart ?? null).toBeNull();
        expect(savedPrimary.rowStart ?? null).toBeNull();
        expect(savedPrimary.isVisible).toBe(true);
        expect(savedPrimary.configuration.showContactDetails).toBe(true);
        const savedCopy = placements.find((p: any) => p.regionKey === 'main');
        expect(savedCopy.isVisible).toBe(false);
        expect(savedCopy.configuration.showContactDetails).toBe(false);
        await expect(page.locator('[data-region-key="aside"] [data-widget-key="sales.customer-details"]')).toHaveAttribute('style', /span 8/);
        await page.getByRole('link', { name: 'Edit role layout', exact: true }).click();
        await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
        await expect(zone('aside').locator('[data-layout-width]')).toHaveText('8 / 12');
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        await canvas.screenshot({ path: test.info().outputPath(`layout-canvas-${theme}-${width}.png`) });
        await page.locator('.layout-editor-reset > summary').click();
        await page.getByRole('button', { name: 'Use global default for Sales', exact: true }).click();
        expect(errors).toEqual([]);
      } finally { await context.close(); }
    });
  }
}
