import { expect, test } from '@playwright/test';

test('module graph renders, zooms and includes hosts only on request', async ({ page }) => {
  await page.goto('/documentation/modules');
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await expect(page.locator('#modules-status')).toContainText('Arrows mean');
  await expect(page.getByRole('tab', { name: 'Graph', exact: true })).toHaveAttribute('aria-selected', 'true');
  await expect(page.locator('article[id="DERP.IAM"]')).toBeHidden();
  await expect(page.locator('article[id="DERP.Web"]')).toHaveCount(0);
  const diagram = page.locator('#modules-diagram svg');
  const before = await diagram.evaluate(node => node.getBoundingClientRect().width);
  await page.getByRole('button', { name: 'Zoom in', exact: true }).click();
  expect(await diagram.evaluate(node => node.getBoundingClientRect().width)).toBeGreaterThan(before);
  const panelLayout = await page.locator('#modules-viewport').evaluate(panel => {
    const style = getComputedStyle(panel);
    return {
      overflowX: style.overflowX,
      overflowY: style.overflowY,
      maxHeight: style.maxHeight,
      panelHeight: panel.getBoundingClientRect().height,
      diagramHeight: panel.querySelector('svg')!.getBoundingClientRect().height,
    };
  });
  expect(panelLayout.overflowX).toBe('visible');
  expect(panelLayout.overflowY).toBe('visible');
  expect(panelLayout.maxHeight).toBe('none');
  expect(panelLayout.panelHeight).toBeGreaterThanOrEqual(panelLayout.diagramHeight);
  // The same rendered SVG must follow system preference and explicit theme changes.
  for (const preference of ['system', 'explicit'] as const) {
    for (const theme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: theme });
      await page.evaluate(({ preference, theme }) => {
        if (preference === 'system') delete document.documentElement.dataset.theme;
        else document.documentElement.dataset.theme = theme;
      }, { preference, theme });
      const colors = await diagram.evaluate(svg => {
        const probe = document.createElement('span');
        svg.parentElement!.append(probe);
        const token = (name: string) => {
          probe.style.color = `var(${name})`;
          return getComputedStyle(probe).color;
        };
        const matches = (selector: string, property: 'fill' | 'stroke', name: string) => {
          const expected = token(name);
          const elements = [...svg.querySelectorAll(selector)];
          return elements.length > 0 && elements.every(el => getComputedStyle(el)[property] === expected);
        };
        const result = {
          nodes: matches('.node rect', 'fill', '--surface-1'),
          nodeBorders: matches('.node rect', 'stroke', '--border-strong'),
          clusters: matches('.cluster rect', 'fill', '--surface-2'),
          clusterBorders: matches('.cluster rect', 'stroke', '--border-strong'),
          labels: matches('text, text *', 'fill', '--text-on-surface-1'),
          edges: matches('.flowchart-link', 'stroke', '--text-secondary'),
          arrowFills: matches('marker path', 'fill', '--text-secondary'),
          arrowStrokes: matches('marker path', 'stroke', '--text-secondary'),
        };
        probe.remove();
        return result;
      });
      expect(colors, `${preference} ${theme} SVG colors`).toEqual({
        nodes: true, nodeBorders: true, clusters: true, clusterBorders: true,
        labels: true, edges: true, arrowFills: true, arrowStrokes: true,
      });
      expect(await diagram.evaluate(node => node.getBoundingClientRect().width)).toBeGreaterThan(before);
    }
  }
  await page.getByLabel('Include Web, CLI and Migrations hosts').check();
  await page.getByRole('button', { name: 'Update catalog' }).click();
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await page.getByRole('tab', { name: 'Modules', exact: true }).click();
  await expect(page.locator('article[id="DERP.Web"]')).toHaveCount(1);
  await page.locator("#module-category-hosts > summary").click();
  await expect(page.locator('article[id="DERP.Web"]')).toBeVisible();
  await expect(page.locator('#modules-graph')).toBeHidden();
  await page.getByRole('tab', { name: 'Modules', exact: true }).press('ArrowLeft');
  await expect(page.getByRole('tab', { name: 'Graph', exact: true })).toBeFocused();
  await expect(page.locator('#modules-graph')).toBeVisible();
  await expect(page.locator('#modules-list')).toBeHidden();
  await page.getByRole('tab', { name: 'Modules', exact: true }).click();
  await page.reload();
  await expect(page.getByRole('tab', { name: 'Modules', exact: true })).toHaveAttribute('aria-selected', 'true');
  await page.goto('/documentation/modules#DERP.IAM');
  await expect(page.getByRole('tab', { name: 'Modules', exact: true })).toHaveAttribute('aria-selected', 'true');
  await expect(page.locator('article[id="DERP.IAM"]')).toBeVisible();
  await expect(page.locator('#module-category-wms article[id="DERP.Warehouse"]')).toHaveCount(1);
  await expect(page.locator('#module-category-ims article[id="DERP.Warehouse"]')).toHaveCount(0);
  const categoryLink = page.getByRole('navigation', { name: 'Module categories' }).getByRole('link').first();
  await categoryLink.click();
  await expect(page.locator('.module-category').first()).toBeInViewport();
  await expect(page.getByRole('tab', { name: 'Modules', exact: true })).toHaveAttribute('aria-selected', 'true');
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test('directory starts collapsed with subsystems first and reveals linked groups', async ({ page }) => {
  await page.goto('/documentation/modules#modules-list');
  await expect(page.getByRole('tab', { name: 'Modules', exact: true })).toHaveAttribute('aria-selected', 'true');
  const groups = page.locator('details.module-category');
  const count = await groups.count();
  expect((await groups.evaluateAll(elements => elements.map(element => element.id))).slice(0, 6)).toEqual([
    'module-category-fms', 'module-category-ims', 'module-category-mdm',
    'module-category-oms', 'module-category-pms', 'module-category-wms',
  ]);
  await expect(page.locator('details.module-category[open]')).toHaveCount(0);
  await expect(page.getByRole('heading', { name: 'Subsystems', exact: true })).toBeVisible();
  const wms = page.locator('#module-category-wms');
  await wms.locator(':scope > summary').focus();
  await page.keyboard.press('Enter');
  await expect(wms).toHaveAttribute('open', '');
  await expect(wms.locator('article[id="DERP.Warehouse"]')).toBeVisible();
  const dependency = wms.locator('article[id="DERP.WarehouseManagement"] a[href="#DERP.OrderToCash"]');
  await dependency.click();
  await expect(page.locator('#module-category-processes')).toHaveAttribute('open', '');
  await expect(page.locator('article[id="DERP.OrderToCash"]')).toBeInViewport();
  await page.getByRole('button', { name: 'Collapse all groups', exact: true }).click();
  await expect(page.locator('details.module-category[open]')).toHaveCount(0);
  // The fragment is already current; reopening a linked group must not rely solely on hashchange.
  await wms.locator(':scope > summary').click();
  await dependency.click();
  await expect(page.locator('article[id="DERP.OrderToCash"]')).toBeVisible();
  await page.getByRole('button', { name: 'Expand all groups', exact: true }).click();
  await expect(page.locator('details.module-category[open]')).toHaveCount(count);
  await page.getByRole('button', { name: 'Collapse all groups', exact: true }).click();
  await expect(page.locator('details.module-category[open]')).toHaveCount(0);
  await page.goto('/documentation/modules#DERP.WarehouseManagement');
  await expect(page.locator('article[id="DERP.WarehouseManagement"]')).toBeVisible();
  await expect(page.locator('details.module-category[open]')).toHaveCount(1);
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test('module directory remains available without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto('/documentation/modules');
  await page.getByRole('navigation', { name: 'Module views' }).getByRole('link', { name: 'Modules', exact: true }).click();
  await expect(page.locator("#modules-directory-controls")).toBeHidden();
  await expect(page.locator('article[id="DERP.IAM"]')).toBeHidden();
  await page.locator("#module-category-platform > summary").click();
  await expect(page.locator('article[id="DERP.IAM"]')).toBeVisible();
  await context.close();
});
