import { test, expect, Page } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import * as fs from 'fs';
import * as path from 'path';

// BRD-381: a text model that only lies in the shared model folder is used in Chat after one yes. The file is made here: the first lines of a GGUF and no model
// behind them, so nothing is loaded, and nothing is fetched.
const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'own-model');
const DATA = path.resolve('tests', '.artifacts', 'testhost-data');

// The model folder of the test host that runs now: its data folder is the newest one.
const modelFolder = () => path.join(fs.readdirSync(DATA).map((name) => path.join(DATA, name)).sort((a, b) => fs.statSync(b).ctimeMs - fs.statSync(a).ctimeMs)[0], 'models');

function tinyGguf(): Buffer {
  const number = (value: number) => { const all = Buffer.alloc(4); all.writeUInt32LE(value); return all; };
  const long = (value: number) => { const all = Buffer.alloc(8); all.writeBigUInt64LE(BigInt(value)); return all; };
  const words = (text: string) => Buffer.concat([long(text.length), Buffer.from(text, 'ascii')]);
  return Buffer.concat([Buffer.from('GGUF'), number(3), long(0), long(4), words('general.architecture'), number(8), words('llama'), words('general.type'), number(8), words('model'),
    words('llama.context_length'), number(4), number(2048), words('tokenizer.ggml.model'), number(8), words('llama')]);
}

async function signIn(page: Page) {
  guardScreenshots(page);
  const token = (await (await page.request.post('/test/session?role=Owner&userId=own-model')).json()).token;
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

test.beforeAll(() => fs.mkdirSync(SHOTS, { recursive: true }));

for (const width of [1280, 390]) {
  for (const theme of ['light', 'dark'] as const) {
    test(`REQ-FN-200 REQ-UI-215 an own file in the shared folder is used in Chat after one yes, at ${width}, ${theme}`, async ({ page }) => {
      const file = path.join(modelFolder(), 'some-maker', 'Small-Words-GGUF', `Small-Words-${width}-${theme}-Q4_K_M.gguf`);
      fs.mkdirSync(path.dirname(file), { recursive: true });
      fs.writeFileSync(file, tinyGguf());
      const before = fs.statSync(file).mtimeMs;
      const shot = async (name: string) => page.screenshot({ path: path.join(SHOTS, `${name}-${width}-${theme}.png`) });

      await page.setViewportSize({ width, height: 900 });
      await page.emulateMedia({ colorScheme: theme });
      await signIn(page);
      await page.goto('/admin/models');
      await page.evaluate((dark) => document.documentElement.classList.toggle('dark', dark), theme === 'dark');

      const row = page.locator(`[data-testid="card-techierag-models"] [data-version^="small-words-${width}-${theme}"]`);
      await expect(row).toContainText('Your own file', { timeout: 30000 });
      await expect(row.getByRole('button', { name: 'Try it' })).toHaveCount(0);
      await row.getByRole('button', { name: 'Use in Chat' }).click();
      await expect(page.getByTestId('text-own-file')).toContainText('not compared with a list');
      await page.getByTestId('card-own-file').scrollIntoViewIfNeeded();
      await shot('asked');

      // The card stays inside the page at every width.
      const box = (await page.getByTestId('card-own-file').boundingBox())!;
      expect(box.x).toBeGreaterThanOrEqual(0);
      expect(box.x + box.width).toBeLessThanOrEqual(width);

      await page.getByTestId('btn-own-no').click();
      await expect(page.getByTestId('card-own-file')).toHaveCount(0);
      await expect(row.getByRole('button', { name: 'Use in Chat' })).toBeVisible();

      await row.getByRole('button', { name: 'Use in Chat' }).click();
      await page.getByTestId('btn-own-yes').click();
      await expect(row).toContainText('You said yes to it', { timeout: 30000 });
      await expect(row).not.toContainText('erified');
      await row.scrollIntoViewIfNeeded();
      await shot('yes');
      const version = await row.getAttribute('data-version');

      await row.getByRole('button', { name: 'Try it' }).click();
      await page.waitForURL((url) => url.pathname === '/chat', { timeout: 30000 });
      const who = page.getByTestId('chat-model').first();
      await expect(who).toContainText('· your own file', { timeout: 30000 });
      await expect(who).not.toContainText('cannot answer');
      await expect(who).not.toContainText('Q4_K_M Q4_K_M');
      await expect(page.getByTestId('chat-model-line')).toHaveText('Your own file, not compared with a list.');

      // The name stays inside its box, however long it is.
      const over = await who.evaluate((el) => {
        const range = document.createRange();
        range.selectNodeContents(el);
        const words = range.getBoundingClientRect(), edge = el.getBoundingClientRect();
        return Math.max(edge.top - words.top, words.bottom - edge.bottom, edge.left - words.left, words.right - edge.right);
      });
      expect(over).toBeLessThanOrEqual(0);
      expect(new URL(page.url()).searchParams.get('version') ?? version).toBe(version);
      await shot('chat');

      // The file is only read, and nothing is written beside it.
      expect(fs.readdirSync(path.dirname(file)).filter((name) => !name.endsWith('.gguf'))).toEqual([]);
      expect(fs.statSync(file).mtimeMs).toBe(before);
    });
  }
}
