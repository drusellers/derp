import { expect, test } from '@playwright/test';

test('module graph renders, zooms and includes hosts only on request', async ({ page }) => {
  await page.goto('/documentation/modules');
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await expect(page.locator('#modules-status')).toContainText('Arrows mean');
  await expect(page.locator('article[id="DERP.IAM"]')).toBeVisible();
  await expect(page.locator('article[id="DERP.Web"]')).toHaveCount(0);
  const diagram = page.locator('#modules-diagram svg');
  const before = await diagram.evaluate(node => node.getBoundingClientRect().width);
  await page.getByRole('button', { name: 'Zoom in', exact: true }).click();
  expect(await diagram.evaluate(node => node.getBoundingClientRect().width)).toBeGreaterThan(before);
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
  await page.getByRole('button', { name: 'Update diagram' }).click();
  await expect(page.locator('#modules-diagram svg')).toBeVisible();
  await expect(page.locator('article[id="DERP.Web"]')).toBeVisible();
});
