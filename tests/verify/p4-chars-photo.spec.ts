import { test, expect, Page, APIRequestContext } from '@playwright/test';
import * as path from 'path';

// 9 Dec 2026, cluster CHARS: REQ-UI-183 (Character library: Make from photo) and REQ-UI-184 (voice sample).
// Black box against the test host with its seeded Character library (user 4242). The test host has no ComfyUI, so the
// photo pick, the Local-only line and the Make from photo button are checked here; the real picture is proven by
// tests/unit/TrStudio.Tests.Unit/Characters/CharacterFromPhotoLiveTests.cs against the owner's ComfyUI.

const MEDIA = path.join('tests', 'assets', 'sample-media');
const PHOTO = path.join('tests', 'verify', 'fixtures', 'meera-test-picture.png');
const VOICE = path.join(MEDIA, 'sample-voice.wav'); // 2.0 seconds: the shortest a sample may be

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(600);
}

async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner&userId=4242');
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

async function noOverflow(page: Page) {
  const wide = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
  expect(wide, 'the page scrolls sideways').toBeFalsy();
}

test.describe('Character library: make from photo and voice sample', () => {
  test.beforeEach(async ({ page, request }) => {
    await request.post('/test/seed/character-library');
    await openSession(page, request);
    await page.goto('/avatar/characters');
    await settle(page);
  });

  test('New Character offers A photo; the photo is picked, the Local line shows, and no paid picture model is offered', async ({ page }) => {
    await expect(page.getByTestId('card-1')).toBeVisible({ timeout: 30000 });
    await page.getByTestId('btn-new-character').click();
    await expect(page.getByTestId('radio-from-photo')).toBeVisible();
    await expect(page.getByTestId('btn-create-character')).toBeVisible();
    await expect(page.getByTestId('btn-make-from-photo')).toHaveCount(0);

    await page.getByTestId('radio-from-photo').click();
    await expect(page.getByTestId('btn-pick-photo')).toBeVisible();
    await expect(page.getByTestId('btn-make-from-photo')).toBeVisible();
    await expect(page.getByTestId('btn-create-character')).toHaveCount(0);
    await expect(page.getByTestId('field-picture-model')).toHaveCount(0);
    await expect(page.getByText('The photo never leaves this Mac.')).toBeVisible();
    await expect(page.getByTestId('text-photo-path')).toHaveText('No photo picked yet');
    // The test host has no ComfyUI keep-the-face model: the line says what to save and Make from photo stays off.
    await expect(page.getByTestId('text-picture-price')).toContainText('keep the face', { timeout: 15000 });
    await expect(page.getByTestId('btn-make-from-photo')).toBeDisabled();

    await page.locator('[data-testid="btn-pick-photo"] input[type=file]').setInputFiles(PHOTO);
    await expect(page.getByTestId('text-photo-path')).toHaveText('meera-test-picture.png', { timeout: 15000 });
    await expect(page.getByTestId('field-character-name')).toHaveValue(/\S/);
    await noOverflow(page);
    await page.screenshot({ path: 'tests/.artifacts/verify/chars-photo/new-character-photo.png' });

    await page.getByTestId('btn-cancel').click();
    await expect(page.getByTestId('btn-pick-photo')).toHaveCount(0);
  });

  test('Bible shows the voice sample card; a 2 second clip is kept and plays; a wrong file is refused in plain words', async ({ page }) => {
    await expect(page.getByTestId('card-1')).toBeVisible({ timeout: 30000 });
    await page.getByTestId('btn-bible-character-1').click();
    const card = page.getByTestId('card-voice-sample');
    await expect(card).toBeVisible({ timeout: 15000 });
    await expect(card).toContainText('2 to 15 seconds');
    await expect(page.getByTestId('btn-pick-voice-sample')).toBeVisible();
    await expect(page.getByTestId('btn-speak-voice-sample')).toBeVisible();
    await expect(page.getByTestId('badge-real-person')).toHaveCount(0); // made from words, not from a photo

    await page.locator('[data-testid="btn-pick-voice-sample"] input[type=file]').setInputFiles(VOICE);
    await expect(page.getByTestId('btn-play-voice-sample')).toContainText('Play (2.0 s)', { timeout: 20000 });
    await expect(page.getByTestId('text-no-voice-sample')).toHaveCount(0);
    await page.getByTestId('btn-play-voice-sample').click();
    await expect(page.getByTestId('voice-sample-player').locator('audio')).toBeVisible({ timeout: 15000 });
    await noOverflow(page);
    await page.screenshot({ path: 'tests/.artifacts/verify/chars-photo/voice-sample.png' });

    // A picture is not a voice clip: the plain message shows and the kept sample stays.
    await page.locator('[data-testid="btn-pick-voice-sample"] input[type=file]').setInputFiles(PHOTO);
    await expect(page.getByText('A voice sample must be a WAV or MP3 clip.').first()).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('btn-play-voice-sample')).toContainText('Play (2.0 s)');
  });
});
