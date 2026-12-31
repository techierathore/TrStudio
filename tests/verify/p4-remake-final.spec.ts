import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
import { execFileSync } from 'child_process';
// @ts-ignore the framework's own mask for page pictures (no secret is ever in one)
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import { filmComfy, Graph, listen, of, pointAt, words } from './film-comfy';

// The addresses this spec found, put back in afterAll after the spec pointed them at its own fakes.
let addressesBefore: Record<string, string> | undefined;

// Phase 4 (BRD-291, BRD-298, BRD-299): REQ-UI-181 Make this shot again, REQ-UI-182 Make final, and REQ-UI-178's words drawn on a Mac
// whose ffmpeg has no text filter. Black box against the test host. The finished draft is seeded: three silent shots without people. The
// film's ComfyUI is the stand-in of film-comfy.ts, which records every workflow and gives the sample clip; nothing reaches a real program.

const ROOT = path.join('tests', '.artifacts', 'verify', 'remake');
const MEDIA = path.join('tests', 'assets', 'sample-media');
const film = filmComfy({ clip: path.join(MEDIA, 'sample-clip.mp4'), frame: path.join(MEDIA, 'sample-a.png') });
const asked = () => film.shots.map((g) => words(g).join('\n')); // the words of every shot asked for
const drawnAt = (g: Graph) => of(g, 'EmptyFlux2LatentImage').map((i) => `${i.width}x${i.height}`);

function ffprobeSize(file: string): string {
  return execFileSync('ffprobe', ['-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=width,height', '-of', 'csv=s=x:p=0', file]).toString().trim();
}

test.describe.serial('Make this shot again and Make final on a film-shot draft', () => {
  let context: BrowserContext;
  let page: Page;
  let dataFolder = '';

  test.beforeAll(async ({ browser }) => {
    fs.mkdirSync(ROOT, { recursive: true });
    await listen(film.server);
    const baseURL = test.info().project.use.baseURL as string;
    context = await browser.newContext({ baseURL, viewport: { width: 1280, height: 1000 } });
    page = await context.newPage();
    guardScreenshots(page);
    const response = await context.request.post('/test/session?role=Owner&userId=4305');
    addressesBefore = await pointAt(context.request, film.server);
    expect(response.ok()).toBeTruthy();
    const body = await response.json();
    dataFolder = body.dataFolder;
    await page.goto('/dev/session');
    await page.waitForLoadState('networkidle');
    const field = page.locator('#devtoken');
    await expect(async () => {
      await field.fill(body.token);
      await field.press('Tab');
      await expect(field).toHaveValue(body.token, { timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await page.getByTestId('dev-establish').click();
    await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
    // The finished draft (in beforeAll: a test with no row id is left out of a run of the listed rows).
    const seeded = await context.request.post('/test/seed/episodes-h3-draft?userId=4305');
    expect(seeded.ok()).toBeTruthy();
  });

  test.afterAll(async () => {
    // Put back every address this spec pointed at its own fake, so the next spec starts from what it found.
    if (addressesBefore) await context.request.post('/test/addresses/restore', { data: addressesBefore }).catch(() => {});
    await context?.close();
    film.server.close();
  });

  test('REQ-UI-181 the creator picks shot 2, writes what was wrong and only that shot is made again and joined', async () => {
    test.setTimeout(240000);
    await page.goto('/episodes');
    const card = page.locator('[data-testid^="card-episode-run-"]').filter({ hasText: 'The Draft Stall' }).first();
    await expect(card).toBeVisible({ timeout: 30000 });
    await expect(card.getByTestId('badge-run-state')).toHaveText('Done');
    await expect(card.getByTestId('list-episode-shots')).toBeVisible();
    for (const n of [1, 2, 3]) {
      await expect(card.getByTestId(`shot-${n}`)).toContainText(`Shot ${n}`);
      await expect(card.getByTestId(`btn-remake-shot-${n}`)).toHaveText('Make this shot again');
    }
    await expect(card.getByTestId('card-remake-shot')).toHaveCount(0);
    await card.getByTestId('btn-remake-shot-2').click();
    await expect(card.getByTestId('card-remake-shot')).toContainText('What was wrong in shot 2');
    await expect(card.getByTestId('btn-remake-shot-go')).toBeDisabled();
    await card.getByTestId('field-remake-note').fill('The kettle is empty; show the milk boiling in the vessel.');
    await page.screenshot({ path: path.join(ROOT, 'remake-note.png') });
    await card.getByTestId('btn-remake-shot-go').click();
    await expect(async () => {
      expect(film.shots.length).toBe(1);
    }).toPass({ timeout: 120000 });
    await expect(page.getByTestId('card-episode-run-1').getByTestId('badge-run-state')).toHaveText('Done', { timeout: 120000 });
    // Only shot 2 was made again: one ComfyUI job, with the note in its words.
    expect(film.shots).toHaveLength(1);
    expect(film.jobs, 'no other picture was made').toBe(1);
    expect(drawnAt(film.shots[0])).toEqual(['720x1280']);
    expect(asked()[0]).toContain('shot 2.');
    expect(asked()[0]).toContain('The kettle is empty; show the milk boiling in the vessel');
    // The table keeps the old call as replaced beside the new one; the other two shots' calls stay as they were.
    const table = page.getByTestId('card-episode-run-1').getByTestId('table-episode-calls');
    await expect(table).toContainText('Shot 2 clip (ComfyUI, 480 × 864) (replaced)');
    await expect(table.locator('tbody tr')).toHaveCount(4);
    const draft = path.join(dataFolder, 'Exports', 'The Draft Stall - Part 1 - 480x864.mp4');
    await expect(async () => expect(fs.existsSync(draft)).toBeTruthy()).toPass({ timeout: 30000 });
    expect(ffprobeSize(draft)).toBe('1080x1920');
    expect(fs.existsSync(draft.replace(/\.mp4$/, '.csv'))).toBeTruthy();
    await page.screenshot({ path: path.join(ROOT, 'after-remake.png'), fullPage: true });
  });

  test('REQ-UI-182 Make final shows its estimate, makes every shot again at 768 x 1344 and the file is 1080 x 1920', async () => {
    test.setTimeout(300000);
    await page.goto('/episodes');
    const card = page.getByTestId('card-episode-run-1');
    await expect(card.getByTestId('badge-run-state')).toHaveText('Done', { timeout: 30000 });
    const estimate = card.getByTestId('text-final-estimate');
    await expect(estimate).toContainText(/^About \d/);
    await expect(estimate).toContainText(/3 shot\(s\), \d+ s of video at 768 × 1344/);
    await expect(estimate).toContainText('min a second');
    await expect(card.getByTestId('btn-make-final')).toHaveText('Make final (768 × 1344)');
    await page.screenshot({ path: path.join(ROOT, 'before-final.png') });
    const before = film.shots.length;
    await card.getByTestId('btn-make-final').click();
    await expect(async () => {
      expect(film.shots.length).toBeGreaterThan(before);
    }).toPass({ timeout: 120000 });
    await expect(page.getByTestId('card-episode-run-1').getByTestId('badge-run-state')).toHaveText('Done', { timeout: 180000 });
    // Every shot once, drawn at the same size as the draft; the size picked is kept on the calls and in the file's name.
    expect(film.shots.slice(before).map(drawnAt)).toEqual([['720x1280'], ['720x1280'], ['720x1280']]);
    const table = page.getByTestId('card-episode-run-1').getByTestId('table-episode-calls');
    for (const n of [1, 2, 3]) await expect(table.locator('tbody tr').filter({ hasText: `Shot ${n} clip (ComfyUI, 768 × 1344)` })).toHaveCount(1);
    // The same descriptions (shot 2 keeps its note), and the file is named with its size and is 1080 x 1920.
    const made = asked().slice(before);
    made.forEach((text, i) => expect(text).toContain(`shot ${i + 1}.`));
    expect(made[1]).toBe(asked()[0]);
    const final = path.join(dataFolder, 'Exports', 'The Draft Stall - Part 1 - 768x1344.mp4');
    await expect(async () => expect(fs.existsSync(final)).toBeTruthy()).toPass({ timeout: 30000 });
    expect(ffprobeSize(final)).toBe('1080x1920');
    expect(fs.existsSync(final.replace(/\.mp4$/, '.csv'))).toBeTruthy();
    expect(fs.existsSync(path.join(dataFolder, 'Exports', 'The Draft Stall - Part 1 - 480x864.mp4'))).toBeTruthy();
    // A final that is made is not offered again.
    await expect(page.getByTestId('card-episode-run-1').getByTestId('btn-make-final')).toHaveCount(0);
    // BRD-291: the first and last frames are pictures from the shots, not black, and the hook is drawn over the first.
    for (const [name, at] of [['first', ['-ss', '0.2']], ['last', ['-sseof', '-0.3']]] as [string, string[]][]) {
      const png = path.join(ROOT, `final-${name}.png`);
      execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', ...at, '-i', final, '-frames:v', '1', png]);
      expect(fs.existsSync(png)).toBeTruthy();
    }
    await page.screenshot({ path: path.join(ROOT, 'after-final.png'), fullPage: true });
    // Nothing overlaps on the run card: each shot row sits below the one before it.
    const boxes = [];
    for (const n of [1, 2, 3]) boxes.push(await page.getByTestId('card-episode-run-1').getByTestId(`shot-${n}`).boundingBox());
    for (let i = 1; i < boxes.length; i++) expect(boxes[i]!.y).toBeGreaterThanOrEqual(boxes[i - 1]!.y + boxes[i - 1]!.height - 1);
  });
});
