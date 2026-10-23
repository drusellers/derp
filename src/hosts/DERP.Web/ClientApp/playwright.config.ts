import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './browser-tests',
  workers: 1,
  use: { baseURL: 'http://127.0.0.1:5278', browserName: 'chromium' },
  webServer: {
    command: 'dotnet run --no-build --no-launch-profile --project .. --urls http://127.0.0.1:5278',
    url: 'http://127.0.0.1:5278/livez',
    reuseExistingServer: false,
    timeout: 30000,
  },
});
