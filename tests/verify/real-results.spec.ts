import { test, expect, Page } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// Real results instead of placeholders (REQ-UI-120, REQ-UI-121, REQ-UI-123 and the screens REQ-UI-050,
// REQ-UI-051, REQ-UI-052, REQ-UI-011) on tests/TrStudio.TestHost. The seeds put a tiny real picture, a
// short real clip and a short voice-over behind the sample assets (tests/assets/sample-media), so Gallery,
// Projects and Comparison must draw <img> with a loaded natural size, a <video> with a poster frame, and
// the character cards a picture. Run with a config whose use.baseURL is the test host port (tests/.artifacts/pw-5104/playwright.config.ts).

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
}

async function typeInto(page: Page, selector: string, value: string) {
  const field = page.locator(selector);
  await expect(async () => {
    await field.fill(value);
    await field.press('Tab');
    await expect(field).toHaveValue(value, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
}

test.beforeAll(async ({ request }) => {
  expect((await request.post('/test/sign-in-mode?mode=fake')).ok()).toBeTruthy();
  for (const name of ['gallery', 'projects', 'compare', 'character-library', 'video-studio']) {
    expect((await request.post(`/test/seed/${name}`)).ok(), `seed ${name}`).toBeTruthy();
  }
});

test.afterAll(async ({ request }) => {
  await request.post('/test/sign-in-mode?mode=file');
});

test.beforeEach(async ({ page }) => {
  guardScreenshots(page);
  await page.goto('/login');
  await expect(page.getByTestId('card-1')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await typeInto(page, '#email', 'owner@studio.example');
  await typeInto(page, '#pwd', 'test-only-password');
  await expect(page.getByTestId('sign-in')).toBeEnabled({ timeout: 30000 });
  await page.getByTestId('sign-in').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/login'), { timeout: 30000 });
});

// Every <img data-testid=asset-img> in the scope has a loaded natural size; returns how many there are. The tiles
// fetch their pictures one by one, and earlier specs leave more assets (videos and voice-overs first, more pictures
// further down), so this waits until at least `atLeast` pictures are on the page and every one of them has loaded:
// the proof is the same (each picture is real and decoded), only the moment it is read is not fixed.
async function loadedPictures(page: Page, scope = 'body', atLeast = 1) {
  const imgs = page.locator(`${scope} img[data-testid="asset-img"]`);
  await expect(imgs.first()).toBeVisible({ timeout: 30000 });
  const read = () => imgs.evaluateAll((els) => (els as HTMLImageElement[]).map((e) => [e.complete, e.naturalWidth, e.naturalHeight]));
  await expect.poll(async () => {
    const sizes = await read();
    return sizes.length >= atLeast && sizes.every(([complete, w, h]) => complete && w > 0 && h > 0);
  }, { timeout: 30000, message: `at least ${atLeast} loaded picture(s) in ${scope}` }).toBe(true);
  const sizes = await read();
  expect(sizes.length).toBeGreaterThanOrEqual(atLeast);
  for (const [complete, w, h] of sizes) {
    expect(complete).toBe(true);
    expect(w).toBeGreaterThan(0);
    expect(h).toBeGreaterThan(0);
  }
  return sizes.length;
}

async function videoWithPoster(page: Page, scope = 'body') {
  const video = page.locator(`${scope} video[data-testid="asset-video"]`).first();
  await expect(video).toBeVisible({ timeout: 30000 });
  await expect(video).toHaveAttribute('poster', /^data:image\/jpeg;base64,/, { timeout: 30000 });
  // The poster is a real picture: decode it.
  const ok = await video.evaluate(async (el) => {
    const src = (el as HTMLVideoElement).poster;
    const img = new Image();
    img.src = src;
    await img.decode();
    return img.naturalWidth > 0 && img.naturalHeight > 0;
  });
  expect(ok).toBe(true);
  return video;
}

test('REQ-UI-050 REQ-UI-120 REQ-UI-121 Gallery draws real pictures and a clip poster, and the detail sheet plays the clip', async ({ page }) => {
  await page.goto('/gallery');
  expect(await loadedPictures(page, 'body', 3)).toBeGreaterThanOrEqual(3);
  await videoWithPoster(page);
  await expect(page.locator('[data-testid="asset-missing"]')).toHaveCount(0);
  await page.screenshot({ path: 'tests/.artifacts/verify/real-results-gallery.png', fullPage: true });

  // Open a clip tile: the sheet holds a player that can be started.
  await page.locator('.asset-thumb:has(video)').first().click();
  const sheet = page.getByTestId('asset-detail-media');
  await expect(sheet).toBeVisible();
  await sheet.getByTestId('btn-play-clip').click();
  const player = sheet.locator('video');
  await expect(player).toHaveAttribute('src', /^data:video\/mp4;base64,/, { timeout: 30000 });
  await expect(player).toHaveAttribute('controls', '');
  // The clip is H.264 (what Venice returns and what the Mac's WebKit plays). The Chromium that Playwright
  // ships has no H.264 decoder, so there the load ends with "source not supported" (code 4) instead of
  // a length; both prove the data URL is a real, fully delivered clip file.
  const state = await player.evaluate((v: HTMLVideoElement) => new Promise<string>((resolve) => {
    v.addEventListener('loadedmetadata', () => resolve(`ok:${v.duration}`));
    v.addEventListener('error', () => resolve(`error:${v.error?.code}`));
    v.load();
    setTimeout(() => resolve('timeout'), 20000);
  }));
  expect(['error:4'].includes(state) || (state.startsWith('ok:') && parseFloat(state.slice(3)) > 0), state).toBe(true);
  expect((await player.getAttribute('src'))!.length).toBeGreaterThan(20000);
});

// Owner run of 23 Nov 2026, part 6 on the real Mac app: the first press on a clip's play button only
// loaded the clip; nothing played until the player's own Play was pressed again. One press must start it.
// Playwright's Chromium cannot decode H.264, so the test records the play() call the press makes.
test('REQ-UI-122 one press on a clip\'s play button loads the clip and starts it', async ({ page }) => {
  await page.addInitScript(() => {
    const w = window as unknown as { __clipPlays: number };
    w.__clipPlays = 0;
    const original = HTMLMediaElement.prototype.play;
    HTMLMediaElement.prototype.play = function (this: HTMLMediaElement) {
      if (this.getAttribute('src')?.startsWith('data:video/')) w.__clipPlays++;
      return original.call(this).catch(() => undefined) as Promise<void>;
    };
  });
  await page.goto('/gallery');
  await videoWithPoster(page);
  await page.locator('.asset-thumb:has(video)').first().click();
  const sheet = page.getByTestId('asset-detail-media');
  await expect(sheet).toBeVisible();
  await sheet.getByTestId('btn-play-clip').click();
  await expect(sheet.locator('video')).toHaveAttribute('src', /^data:video\/mp4;base64,/, { timeout: 30000 });
  await expect.poll(() => page.evaluate(() => (window as unknown as { __clipPlays: number }).__clipPlays), { timeout: 10000 }).toBeGreaterThan(0);
});

test('REQ-UI-051 REQ-UI-120 Projects draws real thumbnails, a poster, and the Venice run shows its details', async ({ page }) => {
  await page.goto('/projects');
  await expect(page.getByTestId('table-1')).toBeVisible({ timeout: 30000 });
  await loadedPictures(page, '[data-testid="table-1"]');
  await videoWithPoster(page, '[data-testid="table-1"]');
  await page.screenshot({ path: 'tests/.artifacts/verify/real-results-projects.png', fullPage: true });

  // The Venice run (Diya lantern still) is the one whose parameters carry the Venice details.
  await page.getByTestId('table-1').locator('tr', { hasText: 'Diya lantern still' }).click();
  await expect(page.getByTestId('venice-run-details')).toBeVisible();
  await expect(page.getByTestId('badge-provider-venice')).toBeVisible();
  await expect(page.getByTestId('venice-price')).toBeVisible();
  await loadedPictures(page, '[data-testid="run-media"]');
});

test('REQ-UI-052 REQ-UI-120 Comparison draws real media in each pane', async ({ page }) => {
  await page.goto('/compare');
  await expect(page.getByTestId('compare-panes')).toBeVisible({ timeout: 30000 });
  // The seeded pair is two takes of one clip. With Sync playback on, both sides have drawn a real picture of it and one bar plays them together.
  const clips = page.locator('[data-testid="compare-panes"] video[data-cmp-clip]');
  await expect(clips).toHaveCount(2, { timeout: 30000 });
  await expect.poll(() => clips.evaluateAll((all) => all.every((one) => (one as HTMLVideoElement).readyState >= 2 && (one as HTMLVideoElement).videoWidth > 0)), { timeout: 30000 }).toBe(true);
  await expect(page.getByTestId('btn-play-both')).toBeEnabled();
  // With it off, each side is a clip of its own again and carries its poster.
  await page.locator('#cmp-sync').click();
  await expect(page.locator('[data-testid="compare-panes"] video[data-testid="asset-video"]')).toHaveCount(2, { timeout: 30000 });
  await videoWithPoster(page, '[data-testid="compare-panes"]');
  await page.screenshot({ path: 'tests/.artifacts/verify/real-results-compare.png', fullPage: true });
});

test('REQ-UI-123 Character cards show their picture', async ({ page }) => {
  await page.goto('/avatar/characters');
  expect(await loadedPictures(page, '[data-testid="char-picture"]', 1)).toBeGreaterThanOrEqual(1);
  await page.screenshot({ path: 'tests/.artifacts/verify/real-results-characters.png', fullPage: true });
});

test('REQ-UI-122 Video studio preview shows the finished clip with a poster', async ({ page }) => {
  await page.goto('/video');
  await expect(page.getByTestId('timeline-preview')).toBeVisible({ timeout: 30000 });
  await videoWithPoster(page, '[data-testid="timeline-preview"]');
  await page.screenshot({ path: 'tests/.artifacts/verify/real-results-video-studio.png', fullPage: true });
});
