import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

const path = '/setup/decision-graphs';

test('renders real branches, fits, zooms, pans, and cannot edit definitions', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', (error) => errors.push(error.message));
  await page.goto(path);
  const definition = await page.locator('#decision-graph-definition').evaluate((element) => JSON.parse(element.textContent!));
  await expect(page.locator('.react-flow__node')).toHaveCount(definition.nodes.length + definition.outcomes.length);
  await expect(page.locator('.react-flow__edge')).toHaveCount(definition.nodes.length * 2);
  await expect(page.getByRole('button', { name: 'Zoom In', exact: true })).toBeVisible();
  const viewport = page.locator('.react-flow__viewport');
  const before = await viewport.getAttribute('style');
  await page.getByRole('button', { name: 'Zoom In', exact: true }).click();
  await expect(viewport).not.toHaveAttribute('style', before!);
  await page.getByRole('button', { name: 'Fit View', exact: true }).click();
  await expect(page.locator('.react-flow__minimap')).toBeVisible();
  const node = page.locator('.react-flow__node').first();
  await expect(node).not.toHaveClass(/draggable/);
  await node.focus();
  await page.keyboard.press('Delete');
  await expect(page.locator('.react-flow__node')).toHaveCount(definition.nodes.length + definition.outcomes.length);
  const canvas = await page.locator('#decision-graph').boundingBox();
  const panBefore = await viewport.getAttribute('style');
  await page.mouse.move(canvas!.x + 30, canvas!.y + 80);
  await page.mouse.down();
  await page.mouse.move(canvas!.x + 130, canvas!.y + 100, { steps: 5 });
  await page.mouse.up();
  await expect(viewport).not.toHaveAttribute('style', panBefore!);
  await page.screenshot({ path: test.info().outputPath('decision-graphs.png'), fullPage: true });
  const clipped = await page.locator('.decision-node').evaluateAll((nodes) => nodes.some((node) => node.scrollHeight > node.clientHeight));
  expect(clipped).toBe(false);
  expect(errors).toEqual([]);
});

test('version navigation and narrow-screen dark mode retain the viewer', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 812 });
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto(path + '/sales/SubmitOrder?version=1');
  await expect(page.locator('.react-flow__node')).not.toHaveCount(0);
  await expect(page.getByText('Definition version 1 · Start: permitted')).toBeVisible();
  const overflows = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth);
  expect(overflows).toBe(false);
  const theme = page.getByRole('button', { name: 'Dark mode', exact: true });
  await expect(theme.locator('.theme-toggle__moon')).toBeVisible();
  await theme.click();
  await expect(theme).toHaveAttribute('aria-pressed', 'true');
  await expect(theme.locator('.theme-toggle__sun')).toBeVisible();
  await expect(theme.locator('.theme-toggle__moon')).toBeHidden();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  const colors = await page.locator('.decision-node').first().evaluate((node) => ({
    foreground: getComputedStyle(node).color, background: getComputedStyle(node).backgroundColor,
  }));
  expect(colors.foreground).not.toEqual(colors.background);
});

test('no-JavaScript retains the readable definition', async ({ browser }) => {
  const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto('http://127.0.0.1:5278' + path);
  await expect(page.locator('#decision-graph')).toContainText('Loading interactive graph.');
  await page.getByText('Text alternative: decisions and outcomes', { exact: true }).click();
  await expect(page.getByRole('table')).toBeVisible();
  await context.close();
});

test('other process definitions render without clipping labels', async ({ page }) => {
  for (const [process, operation] of [
    ['purchasing', 'SubmitPurchaseOrder'],
    ['planning', 'ConvertPurchaseProposals'],
    ['setup', 'ApplyDesign'],
    ['stock', 'StockPosting'],
  ]) {
    await page.goto(path + '/' + process + '/' + operation);
    const definition = await page.locator('#decision-graph-definition').evaluate((element) => JSON.parse(element.textContent!));
    await expect(page.locator('.react-flow__node')).toHaveCount(definition.nodes.length + definition.outcomes.length);
    await expect(page.locator('.react-flow__edge')).toHaveCount(definition.nodes.length * 2);
    expect(await page.locator('.decision-node').evaluateAll((nodes) => nodes.some((node) => node.scrollHeight > node.clientHeight))).toBe(false);
  }
});

test('start and terminal nodes have distinct shapes and muted semantic colors in both themes', async ({ page }) => {
  await page.goto(path);
  await expect(page.locator('.decision-start')).toHaveCount(1);
  await expect(page.locator('.decision-success')).toHaveCount(1);
  await expect(page.locator('.decision-failure')).toHaveCount(3);
  for (const theme of ['light', 'dark']) {
    await page.locator('html').evaluate((element, value) => element.setAttribute('data-theme', value), theme);
    const styles = await page.locator('.decision-node').evaluateAll((nodes) => nodes.map((node) => ({
      start: node.classList.contains('decision-start'),
      success: node.classList.contains('decision-success'),
      failure: node.classList.contains('decision-failure'),
      background: getComputedStyle(node).backgroundColor,
      radius: getComputedStyle(node).borderTopLeftRadius,
      border: getComputedStyle(node).borderTopStyle,
      clipped: node.scrollHeight > node.clientHeight,
    })));
    const start = styles.find((node) => node.start)!;
    const success = styles.find((node) => node.success)!;
    const failure = styles.find((node) => node.failure)!;
    const decision = styles.find((node) => !node.start && !node.success && !node.failure)!;
    expect(new Set([start.background, success.background, failure.background, decision.background]).size).toBe(4);
    expect(start.radius).not.toEqual(decision.radius);
    expect(success.radius).not.toEqual(start.radius);
    expect(success.border).toEqual('double');
    expect(failure.border).toEqual('double');
    expect(styles.some((node) => node.clipped)).toBe(false);
  }
});

test('hover and keyboard focus highlight immediate successors and dim unrelated branches', async ({ page }) => {
  await page.goto(path);
  const current = page.locator('.react-flow__node[data-id="customer_active"]');
  const next = page.locator('.react-flow__node[data-id="has_lines"]');
  const sharedOutcome = page.locator('.react-flow__node[data-id="rejected"]');
  await expect(current).toBeVisible();
  await current.hover();
  await expect(current).toHaveClass(/graph-current/);
  await expect(next).toHaveClass(/graph-next/);
  await expect(sharedOutcome).toHaveClass(/graph-next/);
  await expect(page.locator('.react-flow__node[data-id="tax_ready"]')).toHaveClass(/graph-dimmed/);
  await expect(page.locator('.react-flow__edge.graph-active')).toHaveCount(2);
  await expect(page.locator('.react-flow__edge[data-id="credit-no"]')).toHaveClass(/graph-dimmed/);
  await expect(page.locator('.decision-edge-label.graph-active')).toHaveCount(2);
  await expect(page.locator('.decision-edge-label.graph-dimmed').first()).toHaveCSS('opacity', '0.2');
  await page.screenshot({ path: test.info().outputPath('decision-graph-hover.png'), fullPage: true });
  await next.hover();
  await expect(next).toHaveClass(/graph-current/);
  await expect(current).toHaveClass(/graph-dimmed/);
  await page.getByRole('heading', { name: 'Decision graphs', exact: true }).hover();
  await expect(page.locator('.react-flow__node.graph-dimmed')).toHaveCount(0);
  await expect(page.locator('.decision-edge-label.graph-dimmed')).toHaveCount(0);
  await current.focus();
  await expect(current).toHaveClass(/graph-current/);
  await expect(sharedOutcome).toHaveClass(/graph-next/);
  await page.getByRole('button', { name: 'Zoom In', exact: true }).focus();
  await page.mouse.move(0, 0);
  await expect(page.locator('.react-flow__node.graph-dimmed')).toHaveCount(0);
  await sharedOutcome.hover();
  await expect(sharedOutcome).toHaveClass(/graph-current/);
  await expect(page.locator('.react-flow__node.graph-next')).toHaveCount(0);
  await expect(page.locator('.react-flow__edge.graph-active')).toHaveCount(0);
});

test('worker load failure shows actionable feedback', async ({ page }) => {
  await page.route('**/elk-worker.min.js', (route) => route.abort());
  await page.goto(path);
  await expect(page.getByRole('alert')).toContainText('Use the text alternative below.');
});
