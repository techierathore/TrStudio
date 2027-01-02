import { test, expect, Page } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import * as fs from 'fs';
import * as path from 'path';

// REQ-UI-215, REQ-FN-196: Model Library is one page with four equal boxes and one table. Its numbers add up, and it asks nobody outside this Mac.
// Files are made here, in the test host's own model folder. They only have the form of a model; nothing is loaded and nothing is fetched.
const SHOTS = path.resolve('tests', '.artifacts', 'pictures');
const DATA = path.resolve('tests', '.artifacts', 'testhost-data');
const SIZES = [[390, 844], [1280, 800], [1430, 750], [2855, 1493]] as const;

/** The model folder of the test host that runs now: its data folder is the newest one. */
function modelFolder(): string {
  const newest = fs.readdirSync(DATA).map((name) => path.join(DATA, name)).sort((a, b) => fs.statSync(b).birthtimeMs - fs.statSync(a).birthtimeMs)[0];
  return path.join(newest, 'models');
}

/** A whole small safetensors file that no list knows, so nothing in the app can run it. */
function unknownModel(): Buffer {
  const head = Buffer.from(JSON.stringify({ 'odd.weight': { dtype: 'U8', shape: [64], data_offsets: [0, 64] } }));
  const size = Buffer.alloc(8);
  size.writeBigUInt64LE(BigInt(head.length));
  return Buffer.concat([size, head, Buffer.alloc(64)]);
}

async function signIn(page: Page) {
  guardScreenshots(page);
  const token = (await (await page.request.post('/test/session?role=Owner&userId=models-page')).json()).token;
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  await expect(async () => {
    await page.locator('#devtoken').fill(token);
    await page.locator('#devtoken').press('Tab');
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

async function open(page: Page, width: number, height: number, theme: 'light' | 'dark') {
  await page.setViewportSize({ width, height });
  await page.emulateMedia({ colorScheme: theme });
  await page.goto('/admin/models');
  await expect(page.getByTestId('table-models')).toBeVisible({ timeout: 30000 });
  await page.evaluate((dark) => { document.documentElement.classList.toggle('dark', dark); document.documentElement.classList.toggle('light', !dark); }, theme === 'dark');
  // The colours of the buttons glide to the new theme.
  await page.waitForTimeout(400);
}

/** What the page asks for outside this Mac; it must stay empty. */
function outsideCalls(page: Page): string[] {
  const calls: string[] = [];
  page.on('request', (request) => { if (request.url().startsWith('http') && !['localhost', '127.0.0.1'].includes(new URL(request.url()).hostname)) calls.push(request.url()); });
  return calls;
}

/** All is always On this Mac plus Can be downloaded, and the table shows exactly as many rows. */
async function addsUp(page: Page) {
  const found = { all: -1, here: -1, get: -1 };
  await expect(async () => {
    for (const [name, key] of [['btn-here', 'here'], ['btn-get', 'get'], ['btn-all', 'all']] as const) {
      await page.getByTestId(name).click();
      await expect(page.getByTestId(name)).toHaveAttribute('aria-pressed', 'true', { timeout: 2000 });
      found[key] = Number(await page.getByTestId(name).locator('span').innerText());
      await expect(page.locator('[data-testid="table-models"] tr.mt-r')).toHaveCount(found[key], { timeout: 1000 });
    }
    expect(found.all).toBe(found.here + found.get);
  }).toPass({ timeout: 20000 });
  return { ...found };
}

test.beforeAll(() => fs.mkdirSync(SHOTS, { recursive: true }));

for (const [width, height] of SIZES) {
  for (const theme of ['light', 'dark'] as const) {
    test(`REQ-UI-215 the boxes, the table and their words fit at ${width}x${height}, ${theme}`, async ({ page }) => {
      const outside = outsideCalls(page);
      await signIn(page);
      await open(page, width, height, theme);

      await expect(page.getByTestId('text-sources-line')).toContainText('downloaded from Hugging Face');
      await expect(page.getByTestId('text-sources-line')).not.toContainText(/\b0 /);
      await expect(page.getByTestId('btn-back-to-studio')).toBeVisible();
      await expect(page.getByTestId('btn-guide')).toBeVisible();
      await expect(page.locator('.models-page')).not.toContainText(/licen[cs]e/i);

      const facts = await page.evaluate(() => {
        const box = (element: Element) => element.getBoundingClientRect();
        const boxes = [...document.querySelectorAll('.models-boxes > *')].map(box);
        const main = [...document.querySelectorAll('.mt-main')].map((button) => {
          const words = document.createRange();
          words.selectNodeContents(button);
          const inner = words.getBoundingClientRect(), edge = box(button);
          return Math.min(inner.left - edge.left, edge.right - inner.right);
        });
        const head = document.querySelectorAll('.mt th')[6], first = document.querySelector('.mt-main');
        return {
          over: document.documentElement.scrollWidth - innerWidth,
          widths: new Set(boxes.map((one) => Math.round(one.width))).size,
          heights: new Set(boxes.map((one) => Math.round(one.height))).size,
          reach: Math.max(...boxes.map((one) => one.right)) <= innerWidth && Math.min(...boxes.map((one) => one.left)) >= 0,
          tight: Math.min(...main),
          lines: [...document.querySelectorAll('.mt tbody + tbody .mt-r td')].filter((cell) => parseFloat(getComputedStyle(cell).borderTopWidth) > 0 && getComputedStyle(cell).borderTopStyle !== 'none').length,
          beside: head && first && box(head).width > 0 ? Math.abs(box(first).left - box(head).left - parseFloat(getComputedStyle(head).paddingLeft)) : 0,
        };
      });
      expect(facts.over).toBeLessThanOrEqual(0);
      expect(facts.widths).toBe(1);
      expect(facts.reach).toBeTruthy();
      expect(facts.tight).toBeGreaterThanOrEqual(8);
      // On a phone a row is a card: a line stands between two rows, not between its fields.
      if (width < 600) expect(facts.lines).toBe(0);
      if (width >= 1280) {
        expect(facts.heights).toBe(1);
        // The button begins exactly below the word Action.
        expect(facts.beside).toBeLessThanOrEqual(1);
      }

      await page.screenshot({ path: path.join(SHOTS, `models-${width}-${theme}.png`) });
      expect(outside).toEqual([]);
    });
  }
}

test('REQ-FN-196 the three numbers add up with a type, a search and files nothing can run, which stand under On this Mac', async ({ page }) => {
  await signIn(page);
  await open(page, 1430, 750, 'light');
  const before = await addsUp(page);
  const others = Number((await page.getByTestId('btn-cannot-run').innerText()).match(/\d+/)![0]);
  expect(others).toBeGreaterThan(0);

  // The quiet line opens a list without any button.
  await page.getByTestId('btn-cannot-run').click();
  await expect(page.getByTestId('list-cannot-run').locator('li')).toHaveCount(others);
  await expect(page.getByTestId('list-cannot-run').locator('button, a')).toHaveCount(0);

  for (const type of ['Video', 'Voice', 'Pictures']) {
    await page.getByTestId('select-model-type').click();
    await page.getByRole('option', { name: type, exact: true }).click();
    await expect(page.getByTestId('btn-all').locator('span')).not.toHaveText(String(before.all));
    expect((await addsUp(page)).all).toBeLessThan(before.all);
  }
  await page.getByTestId('field-search-models-e-g-avatar').fill('no such picture model');
  await expect(page.getByTestId('text-no-models')).toBeVisible();
  expect((await addsUp(page)).all).toBe(0);

  // A file no list knows, put there by another program: it is counted here, says why it cannot run, and has no button that fetches or runs it.
  const name = `odd-shapes-${Date.now()}`;
  const file = path.join(modelFolder(), 'odd-maker', `${name}.safetensors`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, unknownModel());
  await open(page, 1430, 750, 'light');
  const after = await addsUp(page);
  expect(after).toEqual({ all: before.all + 1, here: before.here + 1, get: before.get });
  const row = page.locator('[data-testid="table-models"] tbody[data-here="1"]').filter({ hasText: name });
  await expect(row).toContainText('Unavailable');
  await expect(row).toContainText('cannot tell what it is for');
  await expect(row.getByRole('button', { name: /^(download|finish|try it|check)/i })).toHaveCount(0);
  // What is here stands before everything that can be downloaded.
  const order = await page.locator('[data-testid="table-models"] tbody').evaluateAll((rows) => rows.map((one) => (one as HTMLElement).dataset.here === '1'));
  expect(order.slice(0, after.here)).toEqual(Array(after.here).fill(true));
  expect(order.slice(after.here)).toEqual(Array(after.get).fill(false));
  await page.screenshot({ path: path.join(SHOTS, 'models-file-nothing-runs.png') });
});

test('REQ-UI-215 a version with files missing is counted here, and its long button has room at every width', async ({ page }) => {
  await signIn(page);
  // One of the four files of LTX 2.5, as long as the real one on paper; it takes no room and is not read.
  const file = path.join(modelFolder(), 'media', 'ltx-2.5-distilled-q8', 'ltx-2.5-video-vae-conv-bf16.safetensors');
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, '');
  fs.truncateSync(file, 1452269922);
  try {
    for (const [width, height] of SIZES) {
      await open(page, width, height, 'light');
      const row = page.locator('[data-testid="table-models"] tbody[data-here="1"]').filter({ hasText: 'LTX 2.5 Distilled' });
      await expect(row).toContainText('Incomplete');
      const button = row.locator('.mt-main');
      await expect(button).toHaveText(/^Finish download 49\.\d GB$/);
      const room = await button.evaluate((element) => {
        const words = document.createRange();
        words.selectNodeContents(element);
        const inner = words.getBoundingClientRect(), edge = element.getBoundingClientRect();
        return Math.min(inner.left - edge.left, edge.right - inner.right);
      });
      expect(room).toBeGreaterThanOrEqual(8);
      await row.scrollIntoViewIfNeeded();
      await page.screenshot({ path: path.join(SHOTS, `models-incomplete-${width}.png`) });
    }
    await addsUp(page);
  } finally {
    fs.renameSync(file, path.resolve('tests', '.artifacts', 'tmp', 'made-empty-file.bin'));
  }
});

test('REQ-FN-196 the guide opens beside the page, a row opens for its files, and added sources are named', async ({ page }) => {
  const outside = outsideCalls(page);
  await signIn(page);
  await open(page, 1430, 750, 'light');
  await page.getByTestId('btn-guide').click();
  await expect(page.getByTestId('sheet-guide')).toContainText('one folder on this Mac that all apps share');
  await page.waitForTimeout(500);
  await page.screenshot({ path: path.join(SHOTS, 'models-guide.png') });
  await page.keyboard.press('Escape');

  const row = page.locator('[data-testid="table-models"] tbody').filter({ hasText: 'FLUX.2 klein 4B' });
  await row.locator('button[aria-expanded]').click();
  await expect(row.getByTestId('part-row')).toHaveCount(3);
  await expect(row).toContainText('SHA-256');
  await page.screenshot({ path: path.join(SHOTS, 'models-row-open.png') });

  // Sources the user added: the page names those that are on and asks none of them.
  expect((await page.request.post('/test/seed/admin-sources')).ok()).toBeTruthy();
  for (const [width, height] of SIZES) {
    await open(page, width, height, width === 1280 ? 'dark' : 'light');
    await expect(page.getByTestId('text-sources-line')).toContainText('downloaded from Hugging Face. Added by you: ');
    await expect(page.getByTestId('text-sources-line')).toContainText('Civitai');
    await expect(page.getByTestId('text-sources-line')).not.toContainText('Custom mirror');
    expect(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBeLessThanOrEqual(0);
    await page.screenshot({ path: path.join(SHOTS, `models-with-sources-${width}.png`) });
  }
  await addsUp(page);
  expect(outside).toEqual([]);
});
