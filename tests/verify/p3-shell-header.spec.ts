import { test, expect, Page } from '@playwright/test';

// REQ-UI-112/113/114/005/080/070: the shell header. No API pill; the name opens a small menu and a single
// click signs nobody out; the role badge sits with the name; the Hardware page speaks in plain words.
// Runs on the test host's stand-in sign-in (no real account).

async function typeInto(page: Page, selector: string, value: string) {
  const field = page.locator(selector);
  await expect(async () => {
    await field.fill(value);
    await field.press('Tab');
    await expect(field).toHaveValue(value, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
}

test('REQ-UI-112 REQ-UI-113 REQ-UI-114 REQ-UI-005 REQ-UI-080 REQ-UI-070 shell header: name menu, role beside the name, plain Hardware header', async ({ page, request }) => {
  await request.post('/test/sign-in-mode?mode=fake');
  await page.goto('/login');
  await expect(page.getByTestId('card-1')).toBeVisible({ timeout: 30000 });
  await typeInto(page, '#email', 'asha.rao@studio.example');
  await typeInto(page, '#pwd', 'test-only-password');
  await expect(page.getByTestId('sign-in')).toBeEnabled({ timeout: 30000 });
  await page.getByTestId('sign-in').click();
  await page.waitForURL((u) => !u.pathname.startsWith('/login'), { timeout: 30000 });
  await page.goto('/admin/setup/hardware');
  const chip = page.getByTestId('user-chip');
  await expect(chip).toBeVisible({ timeout: 30000 });
  await expect(chip).not.toHaveText(/^\s*[A-Z]{1,2}\s*$/);
  await expect(page.getByTestId('topbar').getByTestId('badge-admin')).toBeVisible();
  await expect(page.getByTestId('sidebar').getByTestId('badge-admin')).toHaveCount(0);
  await expect(page.getByText(/^API$/)).toHaveCount(0);
  await expect(page.getByTestId('topbar')).not.toContainText(/node/i);
  await expect(page.getByTestId('badge-status').first()).toContainText(/This Mac can/);

  await chip.click();
  await expect(page.getByTestId('menu-account')).toBeVisible();
  await expect(page.getByTestId('menu-sign-out')).toBeVisible();
  expect(new URL(page.url()).pathname).toBe('/admin/setup/hardware');
  await page.getByTestId('menu-account').click();
  await page.waitForURL(/\/account$/, { timeout: 15000 });
  await expect(page.getByTestId('user-chip')).toBeVisible();
  await page.getByTestId('user-chip').click();
  await page.getByTestId('menu-sign-out').click();
  await page.waitForURL(/\/login/, { timeout: 15000 });
});
