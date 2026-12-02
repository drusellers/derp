import { test, expect } from '@playwright/test';

// Run against a migrated disposable database; never downloads metadata or performs paid tests.
test('Configuration contains one LLM Settings link and management reflows in both themes without JavaScript', async ({ browser }) => {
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
        const configuration = navigation.locator('.nav-group').filter({ has: page.locator('.nav-heading', { hasText: /^Configuration$/ }) });
        const llmSettings = configuration.getByRole('link', { name: 'LLM Settings', exact: true, includeHidden: true });
        await expect(llmSettings).toHaveAttribute('href', '/llm');
        await expect(llmSettings).toHaveAttribute('aria-current', route === '/llm' ? 'page' : 'location');
        await expect(configuration.locator('a[href^="/llm"]')).toHaveCount(1);
        await expect(configuration.locator('summary')).toHaveCount(0);
        if (route === '/llm/profiles') {
          const select = await page.locator('#profileId').boundingBox();
          const button = await page.getByRole('button', { name: 'Set default', exact: true }).boundingBox();
          const table = await page.locator('main .table-scroll').boundingBox();
          expect(select).not.toBeNull();
          expect(button).not.toBeNull();
          expect(table).not.toBeNull();
          const horizontalGap = button!.x - (select!.x + select!.width);
          const verticalGap = button!.y - (select!.y + select!.height);
          expect(horizontalGap >= 8 || verticalGap >= 8, 'Separate the dropdown and button, including when wrapped').toBe(true);
          expect(table!.y - (button!.y + button!.height), 'Separate the form from the table').toBeGreaterThanOrEqual(8);
        }
      }
    }
  }
  await context.close();
});
