import { defineConfig } from '@playwright/test';
import { browserAuthenticationState } from './browser-authentication';
import { browserProjects, lanes, validateManifest, type Lane } from './browser-suite-manifest';

validateManifest();
const selectedLane = process.env.DERP_BROWSER_LANE ?? 'all';
if (selectedLane !== 'all' && !lanes.includes(selectedLane as Lane)) {
  throw new Error(`Unknown browser lane: ${selectedLane}`);
}
if (process.env.DERP_BROWSER_RUNNER !== '1' && !process.argv.includes('--list')) {
  throw new Error('Use npm run test:browser so shared-state tests cannot overlap safe tests.');
}
let lane: Lane | undefined;
if (selectedLane !== 'all') lane = selectedLane as Lane;
let workers = 1;
if (lane === 'safe') workers = 4;
let webServer;
if (process.env.DERP_BROWSER_NO_SERVER !== '1') {
  let command = 'dotnet run --no-build --no-launch-profile --project .. --urls http://127.0.0.1:5278 --roles ui,api';
  // Replace the POSIX shell so Playwright owns the actual .NET launcher process group.
  if (process.platform !== 'win32') command = 'exec ' + command;
  webServer = {
    command,
    env: { ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development' },
    url: 'http://127.0.0.1:5278/livez',
    reuseExistingServer: false,
    gracefulShutdown: { signal: 'SIGTERM' as const, timeout: 5000 },
    timeout: 30000,
  };
}

export default defineConfig({
  testDir: './browser-tests',
  globalSetup: './browser-authentication.ts',
  fullyParallel: false,
  workers,
  projects: browserProjects(lane),
  outputDir: `./test-results/${selectedLane}/artifacts`,
  reporter: [['list'], ['json', { outputFile: `./test-results/${selectedLane}/results.json` }]],
  use: { baseURL: 'http://127.0.0.1:5278', browserName: 'chromium', storageState: browserAuthenticationState() },
  webServer,
});
