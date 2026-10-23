import { test, expect } from '@playwright/test';

// Run against a migrated disposable database; never downloads metadata or performs paid tests.
test('Setup contains LLM subitems and management reflows in both themes without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  const page = await context.newPage();
  for (const colorScheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme });
    for (const width of [320, 390, 768, 1440]) {
      await page.setViewportSize({ width, height: 1000 });
      for (const route of ['/llm', '/llm/providers', '/llm/models', '/llm/models/edit', '/llm/profiles', '/llm/profiles/edit']) {
        const response = await page.goto(route);
        expect(response?.status(), route).toBe(200);
        await expect(page.locator('h1')).toBeVisible();
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), `${route} ${width} ${colorScheme}`).toBe(true);
        const navigation = page.locator('nav.workspace-nav').first();
        const setup = navigation.locator('.nav-group').filter({ has: page.locator('.nav-heading', { hasText: /^Setup$/ }) });
        await expect(setup.locator('summary', { hasText: 'LLM management' })).toHaveCount(1);
        await expect(setup.getByRole('link', { name: 'Models and prices', includeHidden: true })).toHaveAttribute('href', '/llm/models');
      }
    }
  }
  await context.close();
});
