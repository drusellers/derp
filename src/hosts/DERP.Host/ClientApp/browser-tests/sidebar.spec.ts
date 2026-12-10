import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';

const css = ['tokens.css', 'site.css'].map(name =>
  readFileSync(new URL(`../../wwwroot/css/${name}`, import.meta.url), 'utf8')).join('\n');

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
            <div class="sidebar-header">Sales &amp; Receivables</div>
            <div class="sidebar-content" tabindex="0">${Array.from({ length: 50 }, (_, i) =>
            `<a href="#main">Navigation ${i}</a>`).join('')}</div>
            <div class="sidebar-footer"><a href="/settings">Settings</a></div>
          </nav></div><details class="mobile-navigation"><summary>Workspace navigation</summary><nav class="workspace-nav">Mobile pages<div class="sidebar-footer">Settings</div></nav></details></aside>
          <div class="workspace"><main id="main" ${tallContent ? 'style="min-block-size: 2000px"' : ''}>Workspace</main>
            <footer class="app-footer">Posted documents retain their history.</footer></div>
        </div></body></html>`);
      const initialFooter = await page.locator('.desktop-navigation .sidebar-footer').boundingBox();
      expect(initialFooter!.y + initialFooter!.height).toBeLessThanOrEqual(900);
      await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
      const sidebar = page.locator('.app-sidebar');
      const box = await sidebar.boundingBox();
      expect(box!.y).toBeCloseTo(0, 0);
      expect(box!.y + box!.height).toBeCloseTo(900, 0);
      const footer = sidebar.locator('.desktop-navigation .sidebar-footer');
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
