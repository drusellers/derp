import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

test('ERD renders assembly subgraphs, theme colors, filters and zoom without page overflow', async ({ page }) => {
  await page.goto('/documentation/database/erd');
  await expect(page.locator('#erd-diagram svg')).toBeVisible({ timeout: 30000 });
  await expect(page.locator('#erd-status')).not.toContainText('could not');
  expect(await page.locator('#erd-diagram .cluster').count()).toBeGreaterThan(10);
  expect(await page.locator('#erd-diagram .node').count()).toBeGreaterThan(30);
  await expect(page.locator('#erd-diagram .attribute-name')).toHaveCount(0);
  expect(await page.locator('#erd-diagram a .node').count()).toBe(await page.locator('#erd-diagram .node').count());
  await expect(page.locator('#erd-diagram').getByRole('link', { name: 'Table definition: customers.customers', exact: true })).toHaveText('customers');
  const before = await page.locator('#erd-diagram svg').evaluate(el => el.getBoundingClientRect().width);
  await page.getByRole('button', { name: 'Zoom in', exact: true }).click();
  expect(await page.locator('#erd-diagram svg').evaluate(el => el.getBoundingClientRect().width)).toBeGreaterThan(before);
  const panelLayout = await page.locator('#erd-viewport').evaluate(panel => {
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
  for (const theme of ['light', 'dark']) {
    await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
    const labelsUseThemeColor = await page.locator('#erd-diagram').evaluate(diagram => {
      const probe = document.createElement('span');
      probe.style.color = 'var(--text-on-surface-1)';
      diagram.append(probe);
      const expected = getComputedStyle(probe).color;
      probe.remove();
      const labels = [...diagram.querySelectorAll('text, text *, .nodeLabel, .nodeLabel p')];
      return labels.length > 0 && labels.every(label =>
        (label.namespaceURI === 'http://www.w3.org/2000/svg' ? getComputedStyle(label).fill : getComputedStyle(label).color) === expected);
    });
    expect(labelsUseThemeColor, `SVG labels should use the ${theme} theme foreground`).toBe(true);
    for (const width of [320, 768, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      await page.getByRole('button', { name: 'Fit diagram' }).click();
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    }
  }
  await expect(page.getByRole('navigation', { name: 'ERD assemblies' })).not.toBeVisible();
  const assemblyLink = page.locator('#erd-diagram').getByRole('link', { name: 'Assembly diagram: DERP.Customers', exact: true });
  await expect(assemblyLink).toHaveAttribute('href', '/documentation/database/erd/DERP.Customers');
  await assemblyLink.focus();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL('/documentation/database/erd/DERP.Customers');
  await expect(page.locator('#erd-diagram .cluster')).toHaveCount(1);
  await expect(page.locator('#erd-diagram .node')).toHaveCount(3);
  expect(await page.locator('#erd-viewport').evaluate(panel =>
    panel.getBoundingClientRect().height >= panel.querySelector('svg')!.getBoundingClientRect().height)).toBe(true);
  const columnOrder = await page.locator('#erd-diagram .node').evaluateAll(nodes =>
    nodes.every(node => {
      const names = [...node.querySelectorAll<SVGGElement>('.attribute-name')];
      const types = [...node.querySelectorAll<SVGGElement>('.attribute-type')];
      return names.length > 0 && names.every((name, i) => {
        const nameBounds = name.getBoundingClientRect();
        const typeBounds = types[i].getBoundingClientRect();
        return nameBounds.left < typeBounds.left && nameBounds.right <= typeBounds.left;
      });
    }));
  expect(columnOrder, 'Column names must precede types without overlapping').toBe(true);
  const tableLink = page.locator('#erd-diagram').getByRole('link', { name: 'Table definition: customers.customers', exact: true });
  await expect(tableLink).toHaveAttribute('href', '/documentation/database/erd/tables/customers.customers');
  await expect(tableLink.locator('.name')).toHaveText('customers');
  await tableLink.click();
  await expect(page).toHaveURL('/documentation/database/erd/tables/customers.customers');
  await expect(page.getByRole('heading', { name: 'customers.customers', exact: true })).toBeVisible();
  await expect(page.getByRole('table')).toContainText('customer_number');
  await page.getByRole('link', { name: 'Assembly diagram', exact: true }).click();
  await expect(page).toHaveURL('/documentation/database/erd/DERP.Customers');
  await page.getByRole('link', { name: 'All assemblies', exact: true }).click();
  await expect(page).toHaveURL('/documentation/database/erd');
  await expect(page.locator('#erd-diagram .node')).toHaveCount(await page.locator('[data-erd-node]').count());
  await expect(page.locator('#erd-diagram .attribute-name')).toHaveCount(0);
});

test('ERD retains table definitions and source without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto('/documentation/database/erd');
  await page.getByText('Assembly links', { exact: true }).click();
  await page.getByRole('navigation', { name: 'ERD assemblies' }).getByRole('link', { name: 'DERP.Customers', exact: true }).click();
  await expect(page).toHaveURL('/documentation/database/erd/DERP.Customers');
  await page.getByText('Table definitions (all columns)', { exact: true }).click();
  await expect(page.getByRole('heading', { name: 'customers.customers', exact: true })).toBeVisible();
  await page.getByText('Mermaid source and foreign-key relationships', { exact: true }).click();
  await expect(page.locator('#erd-source')).toContainText('subgraph');
  await page.locator('.erd-table h2 a').filter({ hasText: /^customers.customers$/ }).click();
  await expect(page.getByRole('heading', { name: 'customers.customers', exact: true })).toBeVisible();
  await page.getByRole('link', { name: 'All tables', exact: true }).click();
  await page.getByRole('searchbox', { name: 'Search tables or assemblies' }).fill('SHIP_TOS');
  await page.getByRole('button', { name: 'Search', exact: true }).click();
  await expect(page.getByRole('table').getByRole('link')).toHaveCount(1);
  await page.getByRole('link', { name: 'customers.ship_tos', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'customers.ship_tos', exact: true })).toBeVisible();
  await context.close();
});
