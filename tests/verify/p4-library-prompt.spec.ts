import { test, expect, Page, APIRequestContext } from '@playwright/test';

// REQ-FN-127 (Library presets reach the studios) and REQ-UI-149 (Prompt studio's picture label follows the
// model), black box on the test host with the screens' seeds. Signs in through the test host's dev session.

async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner&userId=4242');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle').catch(() => undefined);
  const field = page.locator('#devtoken');
  await expect(async () => {
    await field.fill(body.token);
    await field.press('Tab');
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 60000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

test.use({ viewport: { width: 1280, height: 900 } });

async function makePreset(page: Page, type: string, name: string, content: string) {
  await page.goto('/library');
  // The test host sends the drawn page first and makes it live after that; a click before it is live is lost. One click, once it is.
  await page.waitForLoadState('networkidle');
  await page.getByTestId('btn-new-preset').click();
  const ed = page.getByTestId('preset-editor');
  await expect(ed).toBeVisible({ timeout: 30000 });
  await ed.locator('input').first().fill(name);
  await ed.locator('textarea').fill(content);
  await ed.locator('[role=combobox]').first().click();
  await page.getByRole('option', { name: type }).click();
  await page.getByTestId('save-preset-btn').click();
  await expect(page.locator('[data-testid^="card-"]', { hasText: name }).first()).toBeVisible({ timeout: 30000 });
}

test('REQ-FN-127 a Script preset fills the Avatar script box and a Style preset shows a removable chip on the studio', async ({ page, request }) => {
  await request.post('/test/seed/image-studio').catch(() => undefined);
  await request.post('/test/seed/avatar-studio').catch(() => undefined);
  await openSession(page, request);
  const stamp = Date.now().toString().slice(-6);
  const style = `Verify Watercolour ${stamp}`, script = `Verify Script ${stamp}`;
  const scriptText = `Hello from the verify script ${stamp}.`;
  await makePreset(page, 'Style preset', style, 'soft watercolour wash');
  await makePreset(page, 'Script', script, scriptText);

  await page.goto('/library');
  await page.locator('[data-testid^="card-"]', { hasText: style }).first().locator('[data-testid^="btn-use"]').first().click();
  await page.waitForURL((u) => !u.pathname.startsWith('/library'), { timeout: 30000 });
  const chip = page.locator('[data-testid*="chip"]', { hasText: style }).first();
  await expect(chip).toBeVisible({ timeout: 30000 });
  const remove = chip.locator('button, [role=button], [data-testid*="remove"]').first();
  await expect(remove).toBeVisible();
  await remove.click();
  await expect(page.locator('[data-testid*="chip"]', { hasText: style })).toHaveCount(0);

  await page.goto('/library');
  await page.locator('[data-testid^="card-"]', { hasText: script }).first().locator('[data-testid^="btn-use"]').first().click();
  await page.waitForURL((u) => !u.pathname.startsWith('/library'), { timeout: 30000 });
  await expect(async () => {
    const values = await page.locator('textarea').evaluateAll((els) => els.map((e) => (e as HTMLTextAreaElement).value));
    expect(values.some((v) => v.includes(scriptText))).toBeTruthy();
  }).toPass({ timeout: 30000 });
});

test('REQ-UI-149 the Prompt studio label beside the model says whether the model takes a picture', async ({ page, request }) => {
  await request.post('/test/seed/prompt-studio').catch(() => undefined);
  await openSession(page, request);
  await page.goto('/prompt-studio');
  const picker = page.getByTestId('field-llmsel');
  await expect(picker).toBeVisible({ timeout: 30000 });
  const label = page.locator('[data-testid=card-1] [data-testid=badge-status]').first();
  const pick = async (name: RegExp) => {
    await expect(async () => {
      if (!(await page.getByRole('option').first().isVisible())) await picker.click();
      await page.getByRole('option', { name }).first().click({ timeout: 3000 });
    }).toPass({ timeout: 30000 });
  };
  await pick(/Claude Sonnet/);
  await expect(label).toHaveText(/Takes a picture/);
  await pick(/Llama/);
  await expect(label).toHaveText(/Text only/);
  await pick(/GPT-4o/);
  await expect(label).toHaveText(/Takes a picture/);
});
