import { browserAuthenticationState } from '../browser-authentication';
import { test, expect } from '@playwright/test';

for (const theme of ['light', 'dark']) {
  for (const width of [320, 1440]) {
    for (const javaScriptEnabled of [false, true]) {
      test(`Module widgets ${theme} ${width} JS=${javaScriptEnabled}`, async ({ browser, baseURL }) => {
        const context = await browser.newContext({ storageState: browserAuthenticationState(), viewport: { width, height: 1000 }, javaScriptEnabled });
        const page = await context.newPage();
        try {
          await page.goto(baseURL + '/documentation/modules');
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          await page.locator('#module-category-mdm > summary').click();
          const customers = page.locator('article[id="DERP.Customers"] .module-widgets');
          await expect(customers.getByRole('heading', { name: 'Contributed widgets', exact: true })).toBeVisible();
          await expect(customers.locator('[data-widget-definition="sales.customer-details"]')).toBeVisible();
          await expect(customers).not.toContainText('sales.customer-open-orders');
          await expect(customers).not.toContainText('receivables.customer-terms');
          await page.locator('#module-category-oms > summary').click();
          await expect(page.locator('article[id="DERP.Sales"] [data-widget-definition="sales.customer-open-orders"]')).toBeVisible();
          await page.locator('#module-category-fms > summary').click();
          const terms = page.locator('article[id="DERP.Receivables"] [data-widget-definition="receivables.customer-terms"]');
          await expect(terms).toBeVisible();
          await expect(terms).toContainText('ReadCustomerFinancialSettings');
          await page.locator('#module-category-platform > summary').click();
          await expect(page.locator('article[id="DERP.Data"] .module-widgets')).toContainText('No registered widgets.');
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await customers.getByRole('link', { name: 'Customer details', exact: true }).click();
          await expect(page).toHaveURL(/\/ui\/widgets\/sales.customer-details$/);
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          await expect(page.getByRole('heading', { level: 1 })).toHaveText('Customer details');
          await expect(page.getByRole('heading', { name: 'Widget registration', exact: true })).toBeVisible();
          await expect(page.getByRole('heading', { name: 'Code-defined placements', exact: true })).toBeVisible();
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await page.getByRole('link', { name: 'Widget registry', exact: true }).click();
          await expect(page).toHaveURL(/\/ui\/widgets$/);
          await page.getByLabel('Find a widget', { exact: true }).fill('receivables');
          await page.getByRole('button', { name: 'Find widgets', exact: true }).click();
          await expect(page.locator('tr[data-widget-definition]')).toHaveCount(1);
          await page.getByRole('link', { name: 'AR terms and credit', exact: true }).click();
          await expect(page).toHaveURL(/\/ui\/widgets\/receivables.customer-terms$/);
          await page.getByRole('link', { name: 'User interface', exact: true }).click();
          await expect(page).toHaveURL(/\/ui$/);
          await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
          const composition = page.getByRole('region', { name: 'Screen composition', exact: true });
          for (const [name, path] of [['Open screens', '/ui/screens'], ['Open screen templates', '/ui/templates'], ['Open widgets', '/ui/widgets']]) {
            await expect(composition.getByRole('link', { name, exact: true })).toHaveAttribute('href', path);
          }
          await expect(page.getByRole('region', { name: 'Workspace navigation', exact: true })
            .getByRole('link', { name: 'Open workspace navigation', exact: true })).toHaveAttribute('href', '/settings/workspaces');
          await expect(page.getByRole('region', { name: 'UI capability explorer', exact: true })
            .getByRole('link', { name: 'Open UI capability explorer', exact: true })).toHaveAttribute('href', '/ui/capabilities');
          expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
          await composition.getByRole('link', { name: 'Open widgets', exact: true }).click();
          await expect(page).toHaveURL(/\/ui\/widgets$/);
        } finally { await context.close(); }
      });
    }
  }
}
