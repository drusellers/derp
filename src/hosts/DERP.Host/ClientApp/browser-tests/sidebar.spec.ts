import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';

const css = ['tokens.css', 'site.css'].map(name =>
  readFileSync(new URL(`../../wwwroot/css/${name}`, import.meta.url), 'utf8')).join('\n');

const sidebarHeader = (name: string) => `<div class="sidebar-header">
  <p class="nav-heading sidebar-workspace-name">${name}</p>
  <div class="sidebar-quick-links">
    <a href="/" class="sidebar-icon" aria-label="Overview">⌖</a>
    <a href="/open-work" class="sidebar-icon" aria-label="Open Work">▣</a>
  </div>
</div>`;
const sidebarBottom = `<div class="sidebar-bottom">
  <form class="sidebar-account"><span>sa</span><button class="sidebar-icon" aria-label="Sign out">↪</button></form>
  <div class="sidebar-footer">
    <a class="sidebar-icon" href="/pages" aria-label="All pages">◆</a>
    <a class="sidebar-icon" href="/settings" aria-label="Settings">◆</a>
    <a class="sidebar-icon" href="/learning" aria-label="Learning">◆</a>
    <a class="sidebar-icon" href="/documentation" aria-label="Documentation">◆</a>
  </div>
</div>`;

for (const width of [390, 961, 1440]) {
  test(`Sidebar separates navigation groups consistently at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });
    const links = '<li><a href="#main">First</a></li><li><a href="#main">Second</a></li>';
    const navigation = `<nav class="workspace-nav">
      ${sidebarHeader('Inventory &amp; Warehouse')}
      <div class="sidebar-content">
        <div class="nav-group"><p class="nav-heading">Planning</p><ul>${links}</ul></div>
        <div class="nav-group"><p class="nav-heading">Warehouse</p><ul>${links}</ul></div>
      </div>
      ${sidebarBottom}
    </nav>`;
    await page.setContent(`<!doctype html><html data-density="compact"><head><style>${css}</style></head><body>
      <header class="app-header">DERP</header><div class="app-shell"><aside class="app-sidebar">
      <div class="desktop-navigation">${navigation}</div>
      <details class="mobile-navigation" open><summary>Workspace navigation</summary>${navigation}</details>
      </aside><div class="workspace"><main id="main">Workspace</main></div></div></body></html>`);
    const nav = page.locator('.workspace-nav:visible');
    const spacing = await nav.evaluate(element => {
      const rect = (selector: string) => element.querySelector(selector)!.getBoundingClientRect();
      const [first, second] = [...element.querySelectorAll('.nav-group')].map(group => group.getBoundingClientRect());
      const link = element.querySelector('.nav-group a')!;
      const style = getComputedStyle(link);
      const overview = rect('.sidebar-quick-links a:first-child');
      const inbox = rect('.sidebar-quick-links a:last-child');
      return {
        afterGlobalLinks: first.top - rect('.sidebar-header').bottom,
        afterGroups: rect('.sidebar-bottom').top - second.bottom,
        titleAboveLinks: rect('.sidebar-workspace-name').bottom <= overview.top,
        linksSideBySide: overview.right < inbox.left && overview.top === inbox.top,
        linkWidths: [overview.width, inbox.width],
        linkHeight: overview.height,
        menuEntryPadding: parseFloat(style.paddingBlockStart),
        betweenGroups: second.top - first.bottom,
        withinGroup: rect('.nav-group li + li a').top - rect('.nav-group li:first-child a').bottom
          + parseFloat(style.paddingBlockStart) + parseFloat(style.paddingBlockEnd),
      };
    });
    expect(spacing.menuEntryPadding).toBe(4);
    expect(spacing.betweenGroups).toBeGreaterThan(spacing.withinGroup);
    expect(spacing.afterGlobalLinks).toBeCloseTo(spacing.betweenGroups);
    expect(spacing.afterGroups).toBeGreaterThan(spacing.withinGroup);
    expect(spacing.titleAboveLinks).toBe(true);
    expect(spacing.linksSideBySide).toBe(true);
    expect(spacing.linkWidths[0]).toBeCloseTo(spacing.linkWidths[1]);
    expect(spacing.linkWidths[0]).toBeGreaterThan(spacing.linkHeight);
    expect(spacing.linkHeight).toBeGreaterThanOrEqual(36);
    expect(spacing.linkHeight).toBeLessThan(44);

    const account = await nav.locator('.sidebar-account').boundingBox();
    const signOut = (await nav.getByRole('button', { name: 'Sign out' }).boundingBox())!;
    const documentation = (await nav.getByRole('link', { name: 'Documentation' }).boundingBox())!;
    expect(signOut.x).toBeCloseTo(documentation.x);
    expect(signOut.width).toBeCloseTo(documentation.width);
    const footer = await nav.locator('.sidebar-footer').boundingBox();
    expect(account!.y + account!.height).toBeLessThan(footer!.y);
    for (const link of await nav.locator('.sidebar-footer a').all()) {
      const box = (await link.boundingBox())!;
      expect(box.y).toBeCloseTo(footer!.y);
      expect(box.x + box.width).toBeLessThanOrEqual(footer!.x + footer!.width + 0.5);
      expect(box.width).toBeGreaterThanOrEqual(32);
      expect(box.width).toBeLessThanOrEqual(40);
    }
  });
}

for (const theme of ['light', 'dark']) {
  test(`Previous Razor navigation stays readable with current CSS: ${theme}`, async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.setContent(`<!doctype html><html data-theme="${theme}"><head><style>${css}</style></head><body>
      <header class="app-header">DERP</header><div class="app-shell"><aside class="app-sidebar">
      <div class="desktop-navigation"><nav class="workspace-nav" aria-label="Main navigation">${Array.from({ length: 13 }, (_, i) =>
        `<div class="nav-group"><p class="nav-heading">Group ${i}</p><ul>${Array.from({ length: 5 }, (_, j) =>
          `<li><a href="#main">Page ${i}.${j}</a></li>`).join('')}</ul></div>`).join('')}</nav></div>
      </aside><div class="workspace"><main id="main">Workspace</main></div></div></body></html>`);
    const groups = page.locator('.nav-group');
    for (let i = 1; i < await groups.count(); i++) {
      const previous = await groups.nth(i - 1).boundingBox();
      const next = await groups.nth(i).boundingBox();
      expect(next!.y).toBeGreaterThanOrEqual(previous!.y + previous!.height);
      const previousLink = await groups.nth(i - 1).getByRole('link').last().boundingBox();
      expect(next!.y).toBeGreaterThanOrEqual(previousLink!.y + previousLink!.height);
    }
    const navigation = page.locator('.desktop-navigation');
    await navigation.evaluate(element => { element.scrollTop = element.scrollHeight; });
    const lastLink = await navigation.getByRole('link').last().boundingBox();
    expect(lastLink!.y).toBeGreaterThanOrEqual(0);
    expect(lastLink!.y + lastLink!.height).toBeLessThanOrEqual(900);
  });
  for (const tallContent of [false, true]) {
    test(`Sidebar fills the viewport at the bottom: ${theme}, tall=${tallContent}`, async ({ page }) => {
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.setContent(`<!doctype html><html data-theme="${theme}" data-density="compact">
        <head><style>${css}</style></head><body>
        <header class="app-header">DERP · Learning ERP</header>
        <div class="app-shell">
          <aside class="app-sidebar"><div class="desktop-navigation"><nav class="workspace-nav">
            ${sidebarHeader('Sales &amp; Receivables')}
            <div class="sidebar-content" tabindex="0">${Array.from({ length: 50 }, (_, i) =>
            `<a href="#main">Navigation ${i}</a>`).join('')}</div>
            ${sidebarBottom}
          </nav></div><details class="mobile-navigation"><summary>Workspace navigation</summary><nav class="workspace-nav">Mobile pages<div class="sidebar-footer">Settings</div></nav></details></aside>
          <div class="workspace"><main id="main" ${tallContent ? 'style="min-block-size: 2000px"' : ''}>Workspace</main>
            <footer class="app-footer">Posted documents retain their history.</footer></div>
        </div></body></html>`);
      const initialFooter = await page.locator('.desktop-navigation .sidebar-bottom').boundingBox();
      expect(initialFooter!.y + initialFooter!.height).toBeLessThanOrEqual(900);
      await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
      const sidebar = page.locator('.app-sidebar');
      const box = await sidebar.boundingBox();
      expect(box!.y).toBeCloseTo(0, 0);
      expect(box!.y + box!.height).toBeCloseTo(900, 0);
      const footer = sidebar.locator('.desktop-navigation .sidebar-bottom');
      const footerBefore = await footer.boundingBox();
      const content = sidebar.locator('.sidebar-content');
      await content.evaluate(element => { element.scrollTop = element.scrollHeight; });
      const lastLink = await content.getByRole('link').last().boundingBox();
      expect(lastLink!.y).toBeGreaterThanOrEqual(0);
      expect(lastLink!.y + lastLink!.height).toBeLessThanOrEqual(footerBefore!.y);
      expect(await footer.boundingBox()).toEqual(footerBefore);
      expect(footerBefore!.y + footerBefore!.height).toBeLessThanOrEqual(900);
      await content.evaluate(element => { element.textContent = 'Short navigation'; });
      expect(await footer.boundingBox()).toEqual(footerBefore);

      // The mobile disclosure must remain content-sized rather than a viewport tall.
      await page.setViewportSize({ width: 390, height: 900 });
      await expect(sidebar.locator('.mobile-navigation')).toBeVisible();
      expect(await sidebar.evaluate(element => getComputedStyle(element).position)).toBe('static');
      expect((await sidebar.boundingBox())!.height).toBeLessThan(100);
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
    });
  }
}
