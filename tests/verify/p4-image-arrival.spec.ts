import { test, expect } from '@playwright/test';
import { openSession, settle } from './steps';

// REQ-UI-141: Image studio opened with a new prompt shows that prompt and no earlier picture.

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
