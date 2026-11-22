import { test, expect, Page, APIRequestContext } from '@playwright/test';

// Owner run of 21 Nov 2026, point 3.2, on Registry & providers (test host, admin-registry seed):
// REQ-UI-117 "Only what I can use now" is on by default and lists only models whose provider is connected;
// REQ-UI-116 a model whose provider is not connected says "provider not connected";
// REQ-UI-115 no test row (Stub Echo, Stub Voice) is listed, with the switch on or off.

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
}

async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
  await settle(page);
  const field = page.locator('#devtoken');
  await expect(async () => {
    await field.fill(body.token);
    await field.press('Tab');
    await expect(field).toHaveValue(body.token, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 30000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

const isOn = async (page: Page) => {
  const sw = page.getByTestId('switch-only-usable');
  const state = (await sw.getAttribute('aria-checked')) ?? (await sw.getAttribute('data-state'));
  return state === 'true' || state === 'checked';
};

test('REQ-UI-117 REQ-UI-116 REQ-UI-115 Registry lists only usable models by default; switched off, the rest say provider not connected', async ({ page, request }) => {
  await request.post('/test/seed/admin-registry');
  await page.setViewportSize({ width: 1280, height: 900 });
  await openSession(page, request);
  await page.goto('/admin/registry');
  await settle(page);

  expect(await isOn(page), '"Only what I can use now" is not on when the page opens').toBeTruthy();
  await expect(page.getByTestId(/^badge-not-connected/)).toHaveCount(0);
  await expect(page.getByText(/Stub Echo|Stub Voice|spine verification/i)).toHaveCount(0);

  await page.getByTestId('switch-only-usable').click();
  await settle(page);
  expect(await isOn(page), 'the switch did not turn off').toBeFalsy();
  const notConnected = page.getByTestId(/^badge-not-connected/);
  expect(await notConnected.count(), 'with the switch off, no row says "provider not connected"').toBeGreaterThan(0);
  await expect(notConnected.first()).toHaveText(/provider not connected/i);
  await expect(page.getByText(/Stub Echo|Stub Voice|spine verification/i)).toHaveCount(0);
});
