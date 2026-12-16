import { defineConfig, devices } from '@playwright/test'
import 'dotenv/config'

import { isLocalBaseURL } from './tests/e2e/helpers/test-environment'

/* On-demand scripts that create data on a deployed environment, such as the usability-testing
 * records. They are not tests: the e2e config's testDir (tests/e2e) never includes them, and they
 * only run through this config (`pnpm seed:usability-records`). */
const baseURL = process.env.PLAYWRIGHT_BASE_URL
if (!baseURL) {
  throw new Error('Set PLAYWRIGHT_BASE_URL to the environment to create the records on.')
}
const isLocal = isLocalBaseURL(baseURL)

export default defineConfig({
  testDir: './tests/seed',
  testMatch: /.*\.seed\.ts/,
  fullyParallel: false,
  forbidOnly: true,
  // Retrying would create duplicate records.
  retries: 0,
  workers: 1,
  outputDir: 'test-results/seed',
  reporter: [['list']],
  // Playwright's actions wait without a limit by default, so a label that doesn't match would
  // otherwise hang until the whole run's timeout. Fail fast, naming the locator, instead.
  expect: { timeout: 15_000 },
  use: {
    baseURL,
    actionTimeout: 15_000,
    navigationTimeout: 30_000,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    ignoreHTTPSErrors: isLocal,
  },
  projects: [
    {
      name: 'seed',
      use: {
        ...devices['Desktop Chrome'],
        ...(isLocal ? { launchOptions: { args: ['--ignore-certificate-errors'] } } : {}),
      },
    },
  ],
})
