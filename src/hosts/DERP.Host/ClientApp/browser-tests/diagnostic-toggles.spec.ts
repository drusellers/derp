import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

// Native form navigation fixture; Razor serialization and local access gating are covered in Web tests.
const web = fileURLToPath(new URL('../../', import.meta.url));
const css = (path: string) => readFileSync(web + 'wwwroot/css/' + path, 'utf8');
const encode = (value: string) => value.replaceAll('&', '&amp;').replaceAll('"', '&quot;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');

for (const theme of ['light', 'dark']) {
  for (const width of [320, 1440]) {
    for (const javaScriptEnabled of [false, true]) {
      test(`Header Trace and footer Grid ${theme} ${width} JS=${javaScriptEnabled}`, async ({ browser }) => {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), javaScriptEnabled, viewport: { width, height: 900 } });
        const page = await context.newPage();
        const methods: string[] = [];
        page.on('request', request => methods.push(request.method()));
        await page.route('https://toggles.test/**', route => {
          const url = new URL(route.request().url());
          const plain = url.pathname === '/plain';
          const [traceControl, gridControl] = ['debug', 'grid'].map(mode => {
            const active = [...url.searchParams.keys()].some(key => key.toLowerCase() === mode);
            const inputs = [...url.searchParams].filter(([key]) => key.toLowerCase() !== mode)
              .map(([key, value]) => `<input type="hidden" name="${encode(key)}" value="${encode(value)}">`).join('');
            return `<form method="get" class="diagnostic-toggle-form" autocomplete="off">${inputs}
              <button type="submit" ${active ? '' : 'name="' + mode + '"'} value="" aria-pressed="${active}" ${plain ? 'disabled' : ''}>${mode === 'debug' ? 'Trace' : 'Grid'}</button></form>`;
          });
          return route.fulfill({ contentType: 'text/html', body: `<!doctype html><html lang="en" data-theme="${theme}"><head>
            <meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <style>${css('tokens.css')}\n${css('site.css')}</style></head><body>
            <header class="app-header"><a class="brand" href="/">DERP <span>Learning ERP</span></a>
              <div class="header-tools"><form method="post" id="workspace-role-form" class="workspace-role-form">
                <label>Work as <select><option>Sales</option></select></label><button>Open work</button>
              </form>${traceControl}
              <button type="button" class="theme-toggle">Dark mode</button></div>
            </header><main><h1>Customer</h1></main>
            <footer class="app-footer"><span>DERP · Learning ERP</span><div class="view-tools">
              <small>Configurable view · Role layout</small>${gridControl}
            </div></footer></body></html>` });
        });
        try {
          await page.goto('https://toggles.test/customer/detail?q=alpha%26beta&tag=one&tag=two#customer-terms');
          const trace = page.locator('.app-header').getByRole('button', { name: 'Trace', exact: true });
          const grid = page.locator('.app-footer').getByRole('button', { name: 'Grid', exact: true });
          for (const [control, debugOn, gridOn] of [[grid, false, true], [trace, true, true], [grid, true, false], [trace, false, false]] as const) {
            await control.focus();
            await page.keyboard.press('Space');
            await expect(trace).toHaveAttribute('aria-pressed', String(debugOn));
            await expect(grid).toHaveAttribute('aria-pressed', String(gridOn));
            const url = new URL(page.url());
            expect(url.pathname).toBe('/customer/detail');
            expect(url.searchParams.get('q')).toBe('alpha&beta');
            expect(url.searchParams.getAll('tag')).toEqual(['one', 'two']);
            expect(url.hash).toBe('#customer-terms');
            expect(url.searchParams.has('debug')).toBe(debugOn);
            expect(url.searchParams.has('grid')).toBe(gridOn);
          }
          expect(methods.every(method => method === 'GET')).toBe(true);
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await page.goto('https://toggles.test/plain');
          await expect(page.getByRole('button', { name: 'Trace', exact: true })).toBeDisabled();
          await expect(page.getByRole('button', { name: 'Grid', exact: true })).toBeDisabled();
        } finally { await context.close(); }
      });
    }
  }
}
