import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: 'e2e',
  workers: 1,
  use: { baseURL: 'http://127.0.0.1:5090', launchOptions: { executablePath: process.env.CHROME_PATH || undefined, args: ['--no-proxy-server'] } },
  webServer: {
    // The clock stands still and nobody else scans, so the figures only change when a test changes them.
    command: 'dotnet run --no-launch-profile --project ../src/GarmentsFloor.Api -- --urls http://127.0.0.1:5090 --Demo:Live=false --Demo:Speed=0 --Alerts:EverySeconds=1',
    url: 'http://127.0.0.1:5090/health', timeout: 120_000, reuseExistingServer: false,
  },
});
