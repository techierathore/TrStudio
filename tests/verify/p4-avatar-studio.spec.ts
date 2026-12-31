import { test, expect, type Page } from '@playwright/test';

// Avatar studio (/avatar) on the test host's stand-in sign-in with the avatar-studio seed. No model is
// connected and twins are off here, so these check what the screen shows and refuses; no paid call is made.

async function openAvatar(page: Page, request: import('@playwright/test').APIRequestContext) {
  await request.post('/test/seed/avatar-studio').catch(() => undefined);
  const response = await request.post('/test/session?role=Owner&userId=4242');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  const field = page.locator('#devtoken');
  await expect(async () => {
    await field.fill('');
    await field.fill(body.token);
    await field.press('Tab');
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 60000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
  await page.goto('/avatar');
  await expect(page.getByTestId('card-render-tier')).toBeVisible({ timeout: 30000 });
}

test('REQ-FN-131 Render with nothing connected names what to connect and makes no clip', async ({ page, request }) => {
  await openAvatar(page, request);
  for (const tier of ['btn-local', 'btn-paid']) {
    await page.getByTestId(tier).click();
    await expect(page.getByTestId('text-no-model')).toContainText(/connect/i);
    await page.getByTestId('btn-render').click();
    const message = page.getByTestId('render-message');
    await expect(message).toBeVisible({ timeout: 30000 });
    await expect(message).toContainText(/connect/i);
    await expect(page.getByTestId('preview-box').locator('video')).toHaveCount(0);
    await expect(page.getByText(/rendered/i).locator('visible=true')).toHaveCount(0);
  }
  await expect(page.getByTestId('text-no-model')).toContainText(/paid service/i);
});

test('REQ-UI-143 each tier shows only its own detail and its own model list', async ({ page, request }) => {
  await openAvatar(page, request);
  const detail = page.getByTestId('text-tier-detail');
  const empty = page.getByTestId('text-no-model');
  await page.getByTestId('btn-local').click();
  await expect(page.getByTestId('btn-local')).toHaveAttribute('aria-checked', 'true');
  await expect(page.getByTestId('btn-paid')).toHaveAttribute('aria-checked', 'false');
  const localDetail = (await detail.innerText()).trim();
  const localEmpty = (await empty.innerText()).trim();
  await expect(detail).toHaveCount(1);
  await page.getByTestId('btn-paid').click();
  await expect(page.getByTestId('btn-paid')).toHaveAttribute('aria-checked', 'true');
  await expect(page.getByTestId('btn-local')).toHaveAttribute('aria-checked', 'false');
  await expect(detail).toHaveCount(1);
  const paidDetail = (await detail.innerText()).trim();
  const paidEmpty = (await empty.innerText()).trim();
  expect(paidDetail).not.toBe(localDetail);
  expect(paidEmpty).not.toBe(localEmpty);
  // With nothing connected the model list is empty and off for either tier.
  await expect(page.getByTestId('field-model')).toContainText('No model connected');
  await page.getByTestId('btn-local').click();
  await expect(detail).toHaveText(localDetail);
});

test('REQ-FN-140 Digital twin refuses without twins on and says why', async ({ page, request }) => {
  await openAvatar(page, request);
  await page.getByTestId('tab-digital-twin').click();
  const panel = page.getByTestId('card-digital-twin');
  await expect(panel).toBeVisible();
  await expect(page.getByTestId('badge-twins-off')).toHaveText('Twins are off');
  await expect(panel).toContainText(/turned off/i);
  for (const id of ['input-twin-name', 'input-twin-person', 'file-twin-clip', 'btn-record-twin-consent', 'btn-create-twin']) {
    await expect(page.getByTestId(id)).toBeVisible();
  }
  // Consent can be recorded only for a named person; a twin cannot be created while twins are off.
  await expect(page.getByTestId('btn-record-twin-consent')).toBeDisabled();
  await page.getByTestId('input-twin-person').fill('Asha Rao');
  await expect(page.getByTestId('btn-record-twin-consent')).toBeEnabled();
  await expect(page.getByTestId('btn-create-twin')).toBeDisabled();
  await expect(page.getByTestId('btn-make-twin-clip')).toBeDisabled();
});
