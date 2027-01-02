import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import { cutWords, openSession, settle } from './steps';

// Save the film on Films (REQ-UI-222). The Mac's own window cannot be opened here: the test host answers in its place, and the copying is the app's own.
// The film is six seconds of a made test picture.

const ROOT = path.resolve('tests/.artifacts/tmp/save-film-spec');
const CHOSEN = path.join(ROOT, 'chosen');
const SHOTS = path.resolve('tests/.artifacts/pictures');
const NAME = 'The Last Tram.mp4';
const sum = (file: string) => createHash('sha256').update(readFileSync(file)).digest('hex');

test.describe.configure({ mode: 'serial' });

let page: Page;
let film = '';
const save = () => page.getByTestId('cartoon-save');
const said = () => page.getByTestId('cartoon-save-message');

async function answer(mode: string, folder = CHOSEN) {
  expect((await page.request.post(`/test/film-save?answer=${mode}&folder=${encodeURIComponent(folder)}`)).ok()).toBeTruthy();
}

async function openFilm() {
  await page.goto('/cartoon-reels');
  await settle(page);
  // The newest film is opened by the page itself; its Open button is then grey.
  const open = page.getByRole('button', { name: 'Open The Last Tram' }).first();
  await expect(open).toBeVisible({ timeout: 30000 });
  if (await open.isEnabled()) await open.click();
  await expect(save()).toBeEnabled({ timeout: 30000 });
}

test.beforeAll(async ({ browser, request }) => {
  for (const folder of [CHOSEN, SHOTS]) mkdirSync(folder, { recursive: true });
  film = path.join(ROOT, 'made.mp4');
  execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', 'testsrc2=s=360x640:r=24:d=6', '-f', 'lavfi', '-i', 'sine=f=330:d=6', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac', film]);
  page = await (await browser.newContext({ viewport: { width: 1280, height: 1000 } })).newPage();
  await openSession(page, request);
  await page.goto('/cartoon-reels');
  await settle(page);
  if ((await page.getByRole('button', { name: 'Open The Last Tram' }).count()) === 0) {
    await page.getByTestId('cartoon-add-title').fill('The Last Tram');
    await page.getByTestId('cartoon-add-file').locator('input').setInputFiles(film);
    await expect(page.getByTestId('card-cartoon-ready').locator('strong')).toHaveText('The Last Tram', { timeout: 30000 });
  }
});

test.afterAll(async () => {
  await answer('none');
  await page.context().close();
});

test('REQ-UI-222 in a browser the button says that it works in the Mac app', async () => {
  await answer('none');
  await openFilm();
  await save().click();
  await expect(said()).toHaveText('Not saved. Save the film works in the Mac app; this page is open in a browser.');
});

test('REQ-UI-222 saved whole, closed, and refused are each said, and the old file stays when nothing was saved', async () => {
  const target = path.join(CHOSEN, NAME);
  writeFileSync(target, 'the file that was there');
  await openFilm();

  await answer('closed');
  await save().click();
  await expect(said()).toHaveText('Not saved. The window was closed, and nothing was changed.');
  expect(readFileSync(target, 'utf8')).toBe('the file that was there');

  await answer('library');
  await save().click();
  await expect(said()).toContainText('Choose another folder.');
  await expect(said()).toHaveAttribute('role', 'alert');
  expect(readFileSync(target, 'utf8')).toBe('the file that was there');

  await answer('saved', path.join(ROOT, 'not there'));
  await save().click();
  await expect(said()).toHaveText('Not saved: the folder is no longer there. Nothing was put there.');

  await answer('saved');
  await save().click();
  await expect(said()).toHaveText(`Saved: ${target} (the file that was there was replaced)`);
  expect(sum(target)).toBe(sum(film));
  expect(readdirSync(CHOSEN)).toEqual([NAME]);
  expect(existsSync(target)).toBe(true);
  await expect(save()).toHaveText('Save the film');
});

for (const width of [1280, 390]) {
  for (const colour of ['light', 'dark']) {
    test(`REQ-UI-222 the button and its answer are whole at ${width}, ${colour}`, async () => {
      await page.setViewportSize({ width, height: 900 });
      await page.evaluate((dark) => document.documentElement.classList.toggle('dark', dark), colour === 'dark');
      await answer('saved');
      await openFilm();
      await page.evaluate((dark) => document.documentElement.classList.toggle('dark', dark), colour === 'dark');
      await save().click();
      await expect(said()).toContainText('Saved: ');
      const row = save().locator('xpath=..');
      await row.scrollIntoViewIfNeeded();
      expect(await cutWords(row)).toEqual([]);
      const [button, line] = [(await save().boundingBox())!, (await said().boundingBox())!];
      expect(line.y, 'the answer stands below the button').toBeGreaterThanOrEqual(button.y + button.height);
      expect(line.x + line.width).toBeLessThanOrEqual(width);
      expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), 'no sideways scroll').toBeLessThanOrEqual(0);
      expect(await page.evaluate(() => document.documentElement.classList.contains('dark'))).toBe(colour === 'dark');
      await page.screenshot({ path: path.join(SHOTS, `save-film-${width}-${colour}.png`) });
    });
  }
}
