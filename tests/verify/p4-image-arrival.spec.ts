import { test, expect, Page, APIRequestContext } from '@playwright/test';

// REQ-UI-141: Image studio opened with a new prompt shows that prompt and no earlier picture.
async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner&userId=4242');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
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

test.use({ viewport: { width: 1280, height: 900 } });

test('REQ-UI-141 Image studio opened with a new prompt shows it and no earlier result', async ({ page, request }) => {
  await request.post('/test/seed/image-studio').catch(() => undefined);
  await openSession(page, request);
  await page.goto('/image');
  await expect(page.getByTestId('result-tile').first()).toBeVisible({ timeout: 30000 });
  await page.goto('/image?prompt=a%20brand%20new%20lighthouse');
  await expect(page.getByTestId('field-prompt')).toHaveValue(/brand new lighthouse/, { timeout: 30000 });
  await page.waitForTimeout(1500);
  expect(await page.getByTestId('result-tile').count(), 'no earlier result on view').toBe(0);
});
