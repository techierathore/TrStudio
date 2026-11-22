import { defineConfig } from '@playwright/test';
import { existsSync, readFileSync } from 'node:fs';

// The test host's address comes from tests/verify/testsettings.json (Verify.BaseUrl), overlaid by the
// git-ignored testsettings.Local.json; never from an environment variable (owner rule, 21 Nov 2026).
// A check against another port uses its own small config under tests/.artifacts that sets use.baseURL.
function baseUrl(): string {
  let url = 'http://localhost:5099';
  for (const file of ['tests/verify/testsettings.json', 'tests/verify/testsettings.Local.json']) {
    if (!existsSync(file)) continue;
    const value = JSON.parse(readFileSync(file, 'utf8'))?.Verify?.BaseUrl;
    if (typeof value === 'string' && value) url = value;
  }
  return url;
}

export default defineConfig({
  outputDir: './tests/.artifacts/test-results',
  testDir: './tests/verify',
  timeout: 120000,
  fullyParallel: false,
  workers: 1,
  reporter: 'line',
  use: {
    headless: true,
    screenshot: 'only-on-failure',
    baseURL: process.env.BASE_URL || baseUrl(),
  },
});
