import { browserAuthenticationState } from '../browser-authentication';
import { expect, test } from '@playwright/test';

test('module graph renders, zooms and includes hosts only on request', async ({ page }) => {
  await page.goto('/documentation/modules/graph');
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await expect(page.locator('#modules-status')).toContainText('Arrows mean');
  await expect(page.getByRole('navigation', { name: 'Module views' }).getByRole('link', { name: 'Graph', exact: true })).toHaveAttribute('aria-current', 'page');
  await expect(page.locator('article[id="DERP.IAM"]')).toBeHidden();
  await expect(page.locator('article[id="DERP.Host"]')).toHaveCount(0);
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
  await page.getByRole('button', { name: 'Apply view' }).click();
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  const views = page.getByRole('navigation', { name: 'Module views' });
  await expect(views.getByRole('link', { name: 'Directory', exact: true })).toHaveAttribute('href', '/documentation/modules?includeHosts=true');
  await views.getByRole('link', { name: 'Directory', exact: true }).click();
  await expect(page).toHaveURL(/\/documentation\/modules\?includeHosts=true$/);
  await expect(page.locator('article[id="DERP.Host"]')).toHaveCount(1);
  await page.locator("#module-category-hosts > summary").click();
  await expect(page.locator('article[id="DERP.Host"]')).toBeVisible();
  await expect(page.locator('#modules-graph')).toHaveCount(0);
  await views.getByRole('link', { name: 'Graph', exact: true }).click();
  await expect(page).toHaveURL(/\/documentation\/modules\/graph\?includeHosts=true$/);
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await expect(page.locator('#modules-list')).toHaveCount(0);
  await views.getByRole('link', { name: 'Directory', exact: true }).click();
  await page.reload();
  await expect(views.getByRole('link', { name: 'Directory', exact: true })).toHaveAttribute('aria-current', 'page');
  await page.goto('/documentation/modules#DERP.IAM');
  await expect(page.getByRole('navigation', { name: 'Module views' }).getByRole('link', { name: 'Directory', exact: true })).toHaveAttribute('aria-current', 'page');
  await expect(page.locator('article[id="DERP.IAM"]')).toBeVisible();
  await expect(page.locator('#module-category-wms article[id="DERP.Warehouse"]')).toHaveCount(1);
  await expect(page.locator('#module-category-ims article[id="DERP.Warehouse"]')).toHaveCount(0);
  const categoryLink = page.getByRole('navigation', { name: 'Module categories' }).getByRole('link').first();
  await categoryLink.click();
  await expect(page.locator('.module-category').first()).toBeInViewport();
  await expect(page.getByRole('navigation', { name: 'Module views' }).getByRole('link', { name: 'Directory', exact: true })).toHaveAttribute('aria-current', 'page');
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test('directory starts collapsed with subsystems first and reveals linked groups', async ({ page }) => {
  await page.goto('/documentation/modules');
  await expect(page.getByRole('navigation', { name: 'Module views' }).getByRole('link', { name: 'Directory', exact: true })).toHaveAttribute('aria-current', 'page');
  await expect(page.locator('#modules-diagram')).toHaveCount(0);
  await expect(page.getByRole('navigation', { name: 'Module views' }).getByRole('link', { name: 'Graph', exact: true })).toHaveAttribute('href', '/documentation/modules/graph');
  const labelBox = await page.locator('.modules-filter label').boundingBox();
  const buttonBox = await page.getByRole('button', { name: 'Apply view', exact: true }).boundingBox();
  expect(buttonBox!.x).toBeGreaterThan(labelBox!.x + labelBox!.width);
  expect(Math.abs((labelBox!.y + labelBox!.height / 2) - (buttonBox!.y + buttonBox!.height / 2))).toBeLessThan(2);
  const groups = page.locator('details.module-category');
  const count = await groups.count();
  expect((await groups.evaluateAll(elements => elements.map(element => element.id))).slice(0, 6)).toEqual([
    'module-category-fms', 'module-category-ims', 'module-category-mdm',
    'module-category-oms', 'module-category-pms', 'module-category-wms',
  ]);
  await expect(page.locator('details.module-category[open]')).toHaveCount(0);
  await expect(page.getByRole('heading', { name: 'Subsystems', exact: true })).toBeVisible();
  const badges = page.locator('.module-category-key');
  await expect(badges).toHaveCount(6);
  expect(await badges.evaluateAll(elements => elements.every(element => {
    const style = getComputedStyle(element);
    return style.borderTopStyle === 'solid' && parseFloat(style.borderTopWidth) > 0 && parseFloat(style.borderTopLeftRadius) > 0;
  }))).toBe(true);
  const wms = page.locator('#module-category-wms');
  await wms.locator(':scope > summary').focus();
  await page.keyboard.press('Enter');
  await expect(wms).toHaveAttribute('open', '');
  await expect(wms.locator('article[id="DERP.Warehouse"]')).toBeVisible();
  const dependency = wms.locator('article[id="DERP.WarehouseManagement"] a[href="/documentation/modules/sales-operations"]');
  await dependency.click();
  await expect(page).toHaveURL(/\/documentation\/modules\/sales-operations$/);
  await expect(page.getByRole('heading', { level: 1 })).toContainText('Sales');
  await page.goBack();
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

test('subsystem landing has its own breadcrumb and keyboard and pointer hints for module shortcuts', async ({ page }) => {
  await page.goto('/documentation/subsystems/fms?includeHosts=true');
  const breadcrumb = page.locator('.entity-breadcrumb');
  await expect(breadcrumb.getByRole('link', { name: 'Subsystems', exact: true }))
    .toHaveAttribute('href', '/documentation/subsystems?includeHosts=true');
  await expect(breadcrumb.getByText('Financial Management System', { exact: true })).toHaveAttribute('aria-current', 'page');
  await expect(page.getByRole('heading', { name: 'Modules in this subsystem' })).toBeVisible();
  const coverage = page.getByRole('link', { name: 'Interface coverage for GL' });
  const hint = coverage.locator('.subsystem-shortcut-hint');
  await expect(hint).toBeHidden();
  await coverage.hover();
  await expect(hint).toBeVisible();
  await page.mouse.move(0, 0);
  await coverage.focus();
  await expect(hint).toBeVisible();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/documentation\/modules\/general-ledger\/interfaces\?includeHosts=true$/);
  await breadcrumb.getByRole('link', { name: 'Subsystems', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Subsystems', level: 1 })).toBeVisible();
  await page.getByRole('link', { name: 'Financial Management System', exact: true }).click();
  await page.setViewportSize({ width: 375, height: 900 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test('documentation book sits beside Settings and opens the reference hub on desktop and mobile', async ({ page }) => {
  await page.goto('/documentation/modules');
  const footer = page.locator('.desktop-navigation .sidebar-footer');
  const settings = footer.getByRole('link', { name: 'Settings', exact: true });
  const documentation = footer.getByRole('link', { name: 'Documentation', exact: true });
  await expect(documentation).toHaveAttribute('href', '/documentation');
  await expect(documentation.locator('svg')).toBeVisible();
  const settingsBox = await settings.boundingBox();
  const bookBox = await documentation.boundingBox();
  expect(bookBox!.x).toBeGreaterThan(settingsBox!.x);
  expect(bookBox!.y).toBeLessThan(settingsBox!.y + settingsBox!.height);
  await documentation.focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: 'Documentation', exact: true })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Module reference', exact: true })).toHaveAttribute('href', '/documentation/modules');
  await expect(documentation).toHaveAttribute('aria-current', 'page');
  await page.setViewportSize({ width: 375, height: 900 });
  await page.locator('.mobile-navigation > summary').click();
  await expect(page.locator('.mobile-navigation .sidebar-footer').getByRole('link', { name: 'Documentation', exact: true })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

test('module directory remains available without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto('/documentation/modules');
  await page.getByRole('navigation', { name: 'Module views' }).getByRole('link', { name: 'Directory', exact: true }).click();
  await expect(page.locator("#modules-directory-controls")).toBeHidden();
  const subsystem = page.locator('#module-category-ims');
  await expect(subsystem).not.toHaveAttribute('open', '');
  const subsystemDetails = subsystem.getByRole('link', { name: 'View Inventory Management System details', exact: true });
  await expect(subsystemDetails).toBeVisible();
  await subsystemDetails.focus();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/documentation\/subsystems\/ims$/);
  await page.goBack();
  await expect(page.locator('article[id="DERP.IAM"]')).toBeHidden();
  await page.locator("#module-category-platform > summary").click();
  await expect(page.locator('article[id="DERP.IAM"]')).toBeVisible();
  await page.getByLabel("Include Web, CLI and Migrations hosts").check();
  await page.getByRole("button", { name: "Apply view" }).click();
  await page.getByRole("navigation", { name: "Module views" }).getByRole("link", { name: "Graph", exact: true }).click();
  expect(new URL(page.url()).pathname).toBe('/documentation/modules/graph');
  expect(new URL(page.url()).searchParams.get('includeHosts')).toBe('true');
  await expect(page.getByRole("heading", { name: "Dependency graph", exact: true })).toBeVisible();
  await page.getByText("Mermaid source", { exact: true }).click();
  await expect(page.locator("#modules-source")).toContainText("DERP.Host");
  await context.close();
});
