import { test, expect } from '@playwright/test';
import * as path from 'path';
import { execFileSync } from 'child_process';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// BRD-343: a clip on Compare video is drawn and played by the same part as everywhere else (AssetMedia), so the Mac app's own player opens it.
test('REQ-UI-201 a finished clip on Compare video has its play button and shows whole', async ({ page, request }) => {
  await guardScreenshots(page);
  expect((await request.post('/test/sign-in-mode?mode=fake')).ok()).toBeTruthy();
  try {
    await page.goto('/login');
    await page.waitForLoadState('networkidle');
    await expect(async () => {
      await page.locator('input[type=email]').fill('owner@trstudio.test');
      await page.locator('input[type=password]').fill('made-up-pass-1');
      await expect(page.getByTestId('sign-in')).toBeEnabled({ timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await page.getByTestId('sign-in').click();
    await page.waitForURL((u) => !u.pathname.startsWith('/login'), { timeout: 30000 });
  } finally {
    await request.post('/test/sign-in-mode?mode=file');
  }
  // The sample comparison takes the user's newest videos: three made-up films, put in with Add a finished video.
  const film = path.resolve('tests', '.artifacts', 'verify', 'compare-clip.mp4');
  execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', 'testsrc2=s=768x1344:r=24:d=3', '-f', 'lavfi', '-i', 'sine=f=330:d=3', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac', film]);
  await page.goto('/cartoon-reels');
  await page.waitForLoadState('networkidle');
  for (const title of ['Clip one', 'Clip two', 'Clip three']) {
    await page.getByTestId('cartoon-add-title').fill(title);
    await page.getByTestId('cartoon-add-file').locator('input').setInputFiles(film);
    await expect(page.getByTestId('card-cartoon-ready').locator('strong')).toHaveText(title, { timeout: 30000 });
  }
  expect((await request.post('/test/seed/compare-video')).ok()).toBeTruthy();
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto('/compare/video');
    const clips = page.locator('.cmpm-clip');
    await expect(clips.first()).toBeVisible({ timeout: 30000 });
    const count = await clips.count();
    expect(count).toBeGreaterThan(1);
    await expect(clips.getByTestId('btn-play-clip')).toHaveCount(count, { timeout: 15000 });
    for (const clip of await clips.all()) {
      const box = (await clip.boundingBox())!;
      expect(box.width).toBeGreaterThan(100);
      expect(box.x + box.width).toBeLessThanOrEqual(width);
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
    await page.screenshot({ path: `tests/.artifacts/verify/screens/compare-video-clips-${width}.png`, fullPage: true });
  }
});
