import { defineConfig, devices } from '@playwright/test';
import { existsSync } from 'fs';

/**
 * Phase 32 ("Testing/E2E"). Real end-to-end tests: a real Chromium browser
 * driving the real Angular app, talking to the real backend API against a
 * real Postgres database - not mocks at any layer. This is the one test
 * layer nothing else in this repo covers: RealEstateAI.Tests exercises the
 * backend directly (real DB, no browser); Karma/Jasmine specs exercise
 * Angular components directly (real TestBed, but HttpTestingController
 * mocks every HTTP call) - only Playwright here proves the actual frontend
 * and actual backend agree with each other over the wire.
 *
 * Uses the sandbox's existing system Chromium (see webServer.env note
 * below and docs/TESTING_E2E.md) rather than Playwright's own managed
 * browser download, since a working Chromium binary is already present
 * and already used for Karma - no reason to fetch a second one. On a host
 * without that binary (e.g. the Phase 34 CI runner), fall back to
 * Playwright's own managed browser (installed there via
 * `npx playwright install --with-deps chromium`) instead of a hardcoded
 * path that would only ever exist on this one sandbox.
 */
const systemChromium = '/usr/bin/chromium-browser';
const chromiumExecutablePath =
  process.env['PLAYWRIGHT_CHROMIUM_PATH'] ?? (existsSync(systemChromium) ? systemChromium : undefined);

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false, // tests share one real database - avoid cross-test interference
  retries: 0,
  workers: 1,
  reporter: [['list']],
  use: {
    baseURL: 'http://localhost:4200',
    trace: 'retain-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        launchOptions: {
          executablePath: chromiumExecutablePath,
          args: ['--no-sandbox'], // same reasoning as karma.conf.js's ChromeHeadlessNoSandbox - this sandbox has no user namespaces for Chrome's own sandbox
        },
      },
    },
  ],
  // Deliberately no `webServer` - this suite expects the real frontend
  // (`ng serve`) and real backend (`dotnet run`) to already be running
  // against a real database, the same way a person manually testing the
  // app would have both up. See docs/TESTING_E2E.md for how to run them.
});
