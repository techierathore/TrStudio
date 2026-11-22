import { test, expect, Page, APIRequestContext } from '@playwright/test';

// REQ-UI-086 / REQ-UI-010 / REQ-UI-040 / REQ-UI-119 (owner point 4, 22 Nov 2026): a studio keeps waiting
// until its job has finished. The test host's stand-in Venice (tests/TrStudio.TestHost/TestVenice.cs)
// answers after a REAL 8 s delay, longer than the 2 s the studios used to give a job. No network, no
// paid call: the stand-in takes every Venice call. Run against a test host with a baseURL (see
// tests/.artifacts/playwright-5103.config.ts).
const DELAY_SECONDS = 8;

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(500);
}

async function typeInto(page: Page, selector: string, value: string) {
  const field = page.locator(selector);
  await expect(async () => {
    await field.fill(value);
    await field.press('Tab');
    await expect(field).toHaveValue(value, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
}

async function signIn(page: Page) {
  await page.goto('/login');
  await expect(page.getByTestId('card-1')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await typeInto(page, '#email', 'verify-owner@trstudio.test');
  await typeInto(page, '#pwd', 'fake-mode-any-password');
  await expect(page.getByTestId('sign-in')).toBeEnabled({ timeout: 30000 });
  await page.getByTestId('sign-in').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/login'), { timeout: 30000 });
}

async function prepare(request: APIRequestContext) {
  expect((await request.post('/test/sign-in-mode?mode=fake')).ok()).toBeTruthy();
  expect((await request.post('/test/seed/image-studio')).ok()).toBeTruthy();
  expect((await request.post(`/test/seed/venice-stand-in?seconds=${DELAY_SECONDS}`)).ok()).toBeTruthy();
}

test('REQ-UI-119 REQ-UI-086 Image studio keeps working for the 8 s the picture provider takes, then shows the picture', async ({ page, request }) => {
  await prepare(request);
  await signIn(page);
  await page.goto('/image');
  await settle(page);

  const model = page.getByTestId('field-1');
  await expect(async () => {
    await model.selectOption('venice-stand-in-image');
    await expect(model).toHaveValue('venice-stand-in-image', { timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await typeInto(page, '[data-testid=field-prompt]', 'A brass diya lantern on marble');

  const started = Date.now();
  await page.getByTestId('btn-generate').click();

  // Watch the screen for the whole wait: from the first "Generating" until a picture shows, the
  // studio must never read "Ready" with no picture.
  let sawWorking = false;
  let readyWithoutPicture = 0;
  let pictureAt = 0;
  while (Date.now() - started < 40000) {
    const status = (await page.locator('.flex-between .muted-sm').first().innerText().catch(() => '')).trim();
    const pictures = await page.getByTestId('result-picture').count();
    if (status.startsWith('Generating')) sawWorking = true;
    if (pictures > 0) { pictureAt = Date.now() - started; break; }
    if (sawWorking && status === 'Ready') readyWithoutPicture++;
    await page.waitForTimeout(250);
  }

  console.log(`REQ-UI-086 image: working seen=${sawWorking}, picture after ${pictureAt} ms, "Ready" with no picture seen ${readyWithoutPicture} times`);
  expect(sawWorking, 'the studio showed it was working').toBeTruthy();
  expect(readyWithoutPicture, 'the studio fell back to Ready with no picture').toBe(0);
  expect(pictureAt, 'the picture arrived only after the provider finished').toBeGreaterThanOrEqual((DELAY_SECONDS - 1) * 1000);
  const src = await page.getByTestId('result-picture').first().getAttribute('src');
  expect(src ?? '').toMatch(/^data:image\//);
  await expect(page.getByTestId('btn-generate')).toBeEnabled();
});

test('REQ-UI-119 REQ-UI-040 Video studio keeps working for the 8 s the clip provider takes, then adds the clip', async ({ page, request }) => {
  await prepare(request);
  await signIn(page);
  await page.goto('/video');
  await settle(page);
  await page.getByTestId('btn-text-video').click();

  const model = page.getByTestId('field-video-model');
  await expect(async () => {
    await model.selectOption('venice-stand-in-t2v');
    await expect(model).toHaveValue('venice-stand-in-t2v', { timeout: 2000 });
  }).toPass({ timeout: 30000 });

  const started = Date.now();
  await page.getByTestId('generate-btn').click();
  await page.waitForTimeout(3000);
  await expect(page.getByTestId('generate-btn')).toBeDisabled();
  await expect(page.getByText(/clip\d+ generated/)).toHaveCount(0);

  await expect(page.getByText(/clip\d+ generated/).first()).toBeVisible({ timeout: 60000 });
  const took = Date.now() - started;
  console.log(`REQ-UI-086 video: clip added after ${took} ms`);
  expect(took).toBeGreaterThanOrEqual((DELAY_SECONDS - 1) * 1000);
});
