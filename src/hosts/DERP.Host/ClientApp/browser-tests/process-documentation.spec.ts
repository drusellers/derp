import { test, expect } from '@playwright/test';

test('swimlane borders contain role labels and stay aligned with nodes and arrows', async ({ page }) => {
  await page.goto('/documentation/processes/procure-to-pay');
  await page.addStyleTag({ content: '.process-map__lane .erp-role-badge > i { display: inline-block; inline-size: 1.25em; flex: none; }' });
  await page.locator('.process-map .erp-role-badge > span').first().evaluate(label => {
    label.textContent = 'Purchasing and supplier coordination';
  });
  for (const width of [1440, 375]) {
    await page.setViewportSize({ width, height: 900 });
    for (const fontSize of ['14px', '22px']) {
      await page.locator('.process-map__lane > span').evaluateAll((labels, size) => {
        for (const label of labels) (label as HTMLElement).style.fontSize = size;
      }, fontSize);
      const geometry = await page.locator('.process-map').evaluateAll(maps => maps.map(map => {
        map.scrollLeft = 0;
        const stages = map.querySelector('.process-map__stages')!.getBoundingClientRect();
        const edges = map.querySelector('.process-map__edges')!.getBoundingClientRect();
        const first = map.querySelector('.process-map__stage')!.getBoundingClientRect();
        return {
          labelsFit: [...map.querySelectorAll('.process-map__lane > span')].every(label => {
            const bounds = label.getBoundingClientRect();
            const badge = label.querySelector('.erp-role-badge')?.getBoundingClientRect() ?? bounds;
            const padding = parseFloat(getComputedStyle(label).paddingInlineEnd);
            return (label.querySelector('.erp-role-badge') === null || badge.right + padding <= bounds.right + 1) && Math.abs(bounds.right - stages.left) < 1;
          }),
          edgesAlign: Math.abs(edges.left - stages.left) < 1 && Math.abs(edges.right - stages.right) < 1,
          nodeAligns: Math.abs(first.left - edges.left - 20) < 1,
        };
      }));
      expect(geometry.every(map => map.labelsFit && map.edgesAlign && map.nodeAligns)).toBe(true);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    }
  }
});

test('documentation links to OTC and PTP maps with start and continue entry points', async ({ page }) => {
  await page.goto('/documentation');
  await page.getByRole('link', { name: 'Order to Cash (OTC)', exact: true }).click();
  await expect(page).toHaveURL(/\/documentation\/processes\/order-to-cash$/);
  await expect(page.getByRole('heading', { name: 'Order to Cash', exact: true })).toBeVisible();
  const otc = page.getByRole('navigation', { name: 'Order to Cash entry points', exact: true });
  await expect(otc.getByRole('link', { name: 'Create sales order' })).toHaveAttribute('href', '/order-to-cash/orders/new');
  await expect(otc.getByRole('link', { name: 'Open existing sales orders' })).toHaveAttribute('href', '/order-to-cash/orders');
  await page.reload();
  await expect(otc).toBeVisible();
  await page.getByRole('link', { name: 'Business process library', exact: true }).click();
  await page.getByRole('navigation', { name: 'Business process topics' }).getByRole('link', { name: 'Procure to Pay', exact: true }).click();
  await expect(page).toHaveURL(/\/documentation\/processes\/procure-to-pay$/);
  const ptp = page.getByRole('navigation', { name: 'Procure to Pay entry points', exact: true });
  await expect(ptp.getByRole('link', { name: 'Create purchase order' })).toHaveAttribute('href', '/procure-to-pay/orders/new');
  await expect(ptp.getByRole('link', { name: 'Open existing purchase orders' })).toHaveAttribute('href', '/procure-to-pay/orders');
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});
