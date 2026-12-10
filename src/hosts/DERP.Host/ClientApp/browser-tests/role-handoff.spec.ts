import { browserAuthenticationState } from '../browser-authentication';
import { test, expect, chromium } from '@playwright/test';
import { readFileSync } from 'node:fs';

// Isolated presentation fixture: no app server or business data is required.
const css = ['tokens', 'site', 'roles'].map(name =>
  readFileSync(new URL(`../../wwwroot/css/${name}.css`, import.meta.url), 'utf8')).join('\n');
const card = (handoff: boolean) => `
  <section class="decision-action department-action ${handoff ? 'role-handoff' : ''}" style="--role-color: #0e7490">
    <h2>${handoff ? 'Now put on your Planning hat' : 'Plan the remaining shipment'}</h2>
    <div class="role-action-header">
      <p class="decision-action__eyebrow">${handoff ? 'Role handoff' : 'Decision-graph action'}</p>
      <p class="role-action-header__owner">${handoff ? 'Next responsibility' : 'Performed by'} <span class="erp-role-badge">Planning</span></p>
    </div>
    <p>The order is accepted and fully funded; the goods still need to ship.</p>
    <p>Sales and payment → Planning. Choose where and when each remaining line is needed in the action below. Warehouse records the shipment later; scheduling does not reserve stock.</p>
    <div class="role-handoff__links"><a href="#action">Plan where and when to ship ↓</a><a href="#learn">Learn why</a></div>
  </section>`;

for (const native of [false, true]) {
  test(`role handoff wavy outline: ${native ? 'native border-shape' : 'fallback'}`, async () => {
    const browser = await chromium.launch({ args: native ? ['--enable-experimental-web-platform-features'] : [] });
    try {
      for (const colorScheme of ['light', 'dark'] as const) {
        for (const width of [320, 390, 768, 1440]) {
          const page = await browser.newPage({ storageState: browserAuthenticationState(), viewport: { width, height: 1100 }, colorScheme });
          await page.setContent(`<style>${css}</style><main style="padding: 16px">${card(true)}${card(false)}</main>`);
          const handoff = page.locator('.role-handoff');
          const action = page.locator('.decision-action').last();
          const supportsNative = await page.evaluate(() => CSS.supports('border-shape', 'shape(from 0 0, hline to 100%, vline to 100%, close)'));
          if (native) expect(supportsNative).toBe(true);
          const shape = await handoff.evaluate(el => getComputedStyle(el).getPropertyValue('border-shape'));
          if (supportsNative) {
            expect(shape).toContain('shape(');
            await expect(handoff).toHaveCSS('border-top-width', '2px');
            expect(await handoff.evaluate(el => getComputedStyle(el, '::before').display)).toBe('none');
          } else {
            expect(await handoff.evaluate(el => getComputedStyle(el, '::before').clipPath)).toContain('shape(');
          }
          expect(await action.evaluate(el => getComputedStyle(el).getPropertyValue('border-shape'))).toMatch(/^(none)?$/);
          await expect(action).toHaveCSS('border-left-width', '3px');
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          const headingBox = await handoff.locator('h2').boundingBox();
          const cardBox = await handoff.boundingBox();
          expect(headingBox!.x - cardBox!.x).toBeGreaterThan(24);
          const actionBox = await action.boundingBox();
          expect(actionBox!.x - cardBox!.x).toBe(12);
          expect(Math.abs((cardBox!.x + cardBox!.width) - (actionBox!.x + actionBox!.width))).toBeLessThan(1);
          const actionHeading = await action.locator('h2').boundingBox();
          expect(Math.abs(headingBox!.x - actionHeading!.x)).toBeLessThanOrEqual(1);
          const link = handoff.getByRole('link').first();
          await link.focus();
          await expect(link).toBeFocused();
          if (colorScheme === 'dark' && (width === 390 || width === 1440)) {
            await page.screenshot({ path: test.info().outputPath(`handoff-${native ? 'native' : 'fallback'}-${width}.png`), fullPage: true });
          }
          await page.close();
        }
      }
    } finally {
      await browser.close();
    }
  });
}
