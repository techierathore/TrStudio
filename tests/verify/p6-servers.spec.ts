import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as http from 'http';
import * as fs from 'fs';
import * as path from 'path';
import { address, filmComfy, listen, of, pointAt, read, tone, wav } from './film-comfy';

// Phase 6: the saved ComfyUI servers (REQ-UI-192, REQ-UI-197), the server picked for a job (REQ-FN-165) and a talking episode with a
// helper server picked (REQ-FN-167). Black box against the test host. Every server here is a small stand-in on a free port of this
// computer; the film's own ComfyUI is film-comfy.ts. The voice and speech check of this Mac are pointed at nothing, so a line that is
// spoken was spoken through the helper.

const MEDIA = path.join('tests', 'assets', 'sample-media');
const SCRIPT = path.join('docs', 'reference', 'The-Tea-Stall-Part-1-3shots.json');
const ROOT = path.resolve('tests', '.artifacts', 'verify', 'servers');
const STAMP = Date.now().toString(36);
const KEY = 'made-up-helper-key';

/** A ComfyUI with one picture model and, on the same port, a TrStudio helper that speaks and checks lines. */
function standIn() {
  const seen = { prompts: [] as string[], spoken: [] as string[], checked: [] as string[], refused: 0, busy: false };
  const server = http.createServer(async (req, res) => {
    const url = new URL(req.url!, 'http://x').pathname;
    const json = (o: unknown, status = 200) => { res.statusCode = status; res.setHeader('content-type', 'application/json'); res.end(JSON.stringify(o)); };
    if (url === '/system_stats') return json({ system: { comfyui_version: '0.3.99', ram_total: 64 * 1024 ** 3, ram_free: 40 * 1024 ** 3 }, devices: [{ name: 'Made-up M9' }] });
    if (url === '/queue') return json(seen.busy ? { queue_running: [[1]], queue_pending: [[2], [3]] } : { queue_running: [], queue_pending: [] });
    if (url === '/models') return json(['checkpoints', 'loras']);
    if (url === '/models/checkpoints') return json(['mini-pictures.safetensors']);
    if (url === '/models/loras') return json(['a.safetensors', 'b.safetensors']);
    if (url === '/object_info') return json({});
    if (url === '/prompt' && req.method === 'POST') { seen.prompts.push(JSON.stringify((await read(req)).prompt)); return json({ prompt_id: `mini-${seen.prompts.length}`, number: 1, node_errors: {} }); }
    if (url.startsWith('/history/')) {
      const id = url.split('/')[2], graph = JSON.parse(seen.prompts[Number(id.split('-')[1]) - 1] ?? '{}');
      const save = Object.keys(graph).find((n) => graph[n].class_type === 'SaveImage') ?? '7';
      return json({ [id]: { status: { status_str: 'success', completed: true, messages: [] }, outputs: { [save]: { images: [{ filename: 'mini.png', subfolder: '', type: 'output' }] } } } });
    }
    if (url === '/view') { res.setHeader('content-type', 'image/png'); return res.end(fs.readFileSync(path.join(MEDIA, 'sample-a.png'))); }
    // The helper: every call needs the key.
    if (url === '/health' || url.startsWith('/voice/') || url.startsWith('/speech/')) {
      if (!Object.values(req.headers).includes(KEY)) { seen.refused++; return json({ error: 'key' }, 401); }
      if (url.endsWith('/health')) return json({ ready: true, model: 'stand-in', chip: 'Made-up M9', memoryGb: 64, copiesSamples: true });
      const body = await read(req);
      if (url === '/voice/speak') {
        if (!body.text) return json({});
        seen.spoken.push(body.text);
        res.setHeader('content-type', 'audio/wav'); res.setHeader('X-Audio-Seconds', '3'); return res.end(wav(tone(body.text)));
      }
      seen.checked.push(body.text);
      return json({ heard: body.text, match: 98, same: true });
    }
    return json({}, 404);
  });
  return { server, seen };
}

test.describe.serial('ComfyUI servers', () => {
  const mini = standIn(), book = standIn();
  const film = filmComfy({ clip: path.join(MEDIA, 'sample-clip.mp4'), frame: path.join(MEDIA, 'sample-a.png') });
  const gone = http.createServer();
  let away = ''; // an address where nothing answers
  let context: BrowserContext;
  let page: Page;
  let before: Record<string, string> | undefined;

  test.beforeAll(async ({ browser }) => {
    fs.mkdirSync(ROOT, { recursive: true });
    for (const s of [mini.server, book.server, film.server, gone]) await listen(s);
    away = address(gone);
    await new Promise<void>((ok) => gone.close(() => ok()));
    context = await browser.newContext({ baseURL: test.info().project.use.baseURL as string, viewport: { width: 1280, height: 1000 } });
    page = await context.newPage();
    page.setDefaultTimeout(30000);
    before = await pointAt(context.request, film.server);
    const { token } = await (await context.request.post(`/test/session?role=Owner&userId=servers-${STAMP}`)).json();
    await page.goto('/dev/session');
    await page.waitForLoadState('networkidle');
    await expect(async () => {
      await page.locator('#devtoken').fill(token);
      await page.locator('#devtoken').press('Tab');
      await expect(page.locator('#devtoken')).toHaveValue(token, { timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await page.getByTestId('dev-establish').click();
    await page.waitForURL((u) => !u.pathname.startsWith('/dev/session'), { timeout: 30000 });
  });

  test.afterAll(async () => {
    if (before) await context.request.post('/test/addresses/restore', { data: before }).catch(() => {});
    await context?.close();
    for (const s of [mini.server, book.server, film.server]) { s.close(); s.closeAllConnections(); }
  });

  async function hardware() {
    await page.goto('/admin/setup/hardware');
    await expect(page.getByTestId('card-comfyui-address')).toBeVisible();
    await page.waitForLoadState('networkidle');
  }

  async function add(name: string, at: string, helper = false) {
    await page.getByTestId('btn-add-server').click();
    await page.getByTestId('input-server-name').fill(name);
    await page.getByTestId('input-comfyui-address').fill(at);
    if (helper) {
      const form = page.getByTestId('form-server');
      await form.locator('input').nth(2).fill(at);
      await form.locator('input[type="password"]').fill(KEY);
    }
    await page.getByTestId('btn-connect-comfyui').click();
    await expect(page.getByTestId(`row-server-${name.toLowerCase()}`)).toBeVisible();
  }

  async function pick(testId: string, name: RegExp) {
    await page.locator(`button[data-testid="${testId}"], [data-testid="${testId}"] button`).first().click();
    await page.getByRole('option', { name }).first().click();
    await page.waitForLoadState('networkidle');
  }

  test('REQ-UI-197 one saved server that answers makes ComfyUI Connected and the default, and each row says whether it answered', async () => {
    await hardware();
    await add('Away', away);
    await expect(page.getByTestId('text-server-state-away')).toContainText('No answer');
    await expect(page.getByTestId('badge-comfyui-connected')).toHaveText(/Not connected/);
    await expect(page.getByTestId('row-server-away').getByTestId('badge-server-default')).toBeVisible();

    await add('Mini', address(mini.server), true);
    await expect(page.getByTestId('text-server-state-mini')).toContainText('Answers');
    await hardware(); // as an operator opens it
    await expect(page.getByTestId('badge-comfyui-connected')).toHaveText('Connected');
    await expect(page.getByTestId('text-server-state-away')).toContainText('No answer');
    await expect(page.getByTestId('text-server-state-mini')).toContainText('Answers');
    await expect(page.getByTestId('row-server-mini').getByTestId('badge-server-default')).toBeVisible();
    await expect(page.getByTestId('row-server-away').getByTestId('badge-server-default')).toHaveCount(0);
  });

  test('REQ-UI-192 Test shows the version, chip, memory, models in each folder and the queue of a server', async () => {
    await hardware();
    mini.seen.busy = true;
    await page.getByTestId('btn-test-server-mini').click();
    await expect(page.getByTestId('text-server-version')).toContainText('0.3.99');
    await expect(page.getByTestId('text-server-machine')).toContainText('Made-up M9 · 64 GB');
    await expect(page.getByTestId('text-server-models')).toContainText('checkpoints 1 · loras 2');
    await expect(page.getByTestId('text-server-queue')).toContainText('1 running · 2 waiting');
    mini.seen.busy = false;
    await expect(page.getByTestId('text-server-tested')).toContainText('its helper answers');
  });

  test('REQ-FN-165 the server picked on Image studio makes the picture, and the result names it', async () => {
    await hardware();
    await add('Book', address(book.server));
    await page.getByTestId('btn-default-server-book').click();
    await expect(page.getByTestId('row-server-book').getByTestId('badge-server-default')).toBeVisible();
    await page.goto('/image');
    await page.waitForLoadState('networkidle');
    await expect(page.getByTestId('select-comfy-server')).toContainText('Book (default)');
    await pick('select-comfy-server', /^Mini/);
    await pick('field-1', /pictures.*Local/i);
    await page.getByTestId('field-prompt').fill('A red kite over a roof');
    await page.getByTestId('btn-generate').click();
    await expect(page.getByTestId('result-picture').first()).toBeVisible({ timeout: 60000 });
    expect([mini.seen.prompts.length, book.seen.prompts.length], 'made on Mini, nothing on Book').toEqual([1, 0]);
    expect(mini.seen.prompts[0]).toContain('A red kite over a roof');
    await expect(page.getByTestId('card-results'), 'the result says which server made it').toContainText('Mini');
  });
});

test.describe('a talking episode with a helper server picked', () => {
  const mini = standIn();
  const film = filmComfy({ clip: path.join(MEDIA, 'sample-clip.mp4'), frame: path.join(MEDIA, 'sample-a.png') });

  let serverNote = '';

  test('REQ-FN-167 its lines are spoken and checked on that server, its shots are made in the ComfyUI on this Mac, and the file is kept', async ({ browser }) => {
    test.setTimeout(400000);
    await listen(mini.server); await listen(film.server);
    const context = await browser.newContext({ baseURL: test.info().project.use.baseURL as string, viewport: { width: 1280, height: 1000 } });
    const page = await context.newPage();
    page.setDefaultTimeout(30000);
    const before = await pointAt(context.request, film.server);
    try {
      const { token } = await (await context.request.post(`/test/session?role=Owner&userId=helper-${STAMP}`)).json();
      await page.goto('/dev/session');
      await page.waitForLoadState('networkidle');
      await expect(async () => {
        await page.locator('#devtoken').fill(token);
        await page.locator('#devtoken').press('Tab');
        await expect(page.locator('#devtoken')).toHaveValue(token, { timeout: 2000 });
      }).toPass({ timeout: 30000 });
      await page.getByTestId('dev-establish').click();
      await page.waitForURL((u) => !u.pathname.startsWith('/dev/session'), { timeout: 30000 });
      await page.goto('/admin/setup/hardware');
      await page.waitForLoadState('networkidle');
      await page.getByTestId('btn-add-server').click();
      await page.getByTestId('input-server-name').fill('Helper');
      await page.getByTestId('input-comfyui-address').fill(address(mini.server));
      await page.getByTestId('form-server').locator('input').nth(2).fill(address(mini.server));
      await page.getByTestId('form-server').locator('input[type="password"]').fill(KEY);
      await page.getByTestId('btn-connect-comfyui').click();
      await expect(page.getByTestId('text-server-state-helper')).toContainText('Answers');

      const script = JSON.parse(fs.readFileSync(SCRIPT, 'utf8'));
      script.seriesId = 700000 + Math.floor(Math.random() * 90000);
      script.title = `Helper ${STAMP}`;
      const file = path.join(ROOT, 'helper.json');
      fs.mkdirSync(ROOT, { recursive: true });
      fs.writeFileSync(file, JSON.stringify(script));
      const pick = async (testId: string, name: RegExp) => {
        await page.locator(`button[data-testid="${testId}"], [data-testid="${testId}"] button`).first().click();
        await page.getByRole('option', { name }).first().click();
        await page.waitForLoadState('networkidle');
      };
      await page.goto('/episodes');
      await page.waitForLoadState('networkidle');
      await page.locator('[data-testid="btn-pick-file"] input[type="file"]').setInputFiles(file);
      await expect(page.getByTestId('episode-read')).toBeVisible();
      await pick('select-episode-model', /^Local/);
      // Another way than This Mac, and the servers, show only after Look for ComfyUI is pressed.
      await page.getByTestId('btn-other-ways').click();
      await expect(page.getByTestId('btn-other-ways')).toBeHidden({ timeout: 20000 });
      await pick('select-comfy-server', /^Helper/);
      await pick('select-episode-talking', /its own lip movement/);
      await pick('select-episode-voice', /^Local voice/);
      const note = await page.getByTestId('text-server-note').innerText();
      await expect(page.getByTestId('btn-make-episode')).toBeEnabled();
      await page.getByTestId('btn-make-episode').click();
      const card = page.getByTestId('card-episode-run-1').filter({ hasText: script.title });
      await expect(card.getByTestId('badge-run-state')).toHaveText('Done', { timeout: 240000 });

      const lines: string[] = script.parts[0].shots.flatMap((s: any) => (s.lines ? s.lines.map((l: any) => l.words) : s.spoken ? [s.spoken] : []));
      expect(mini.seen.spoken, 'every line is spoken on the helper').toEqual(expect.arrayContaining(lines));
      expect(mini.seen.checked, 'every line is checked on the helper').toEqual(expect.arrayContaining(lines));
      expect(mini.seen.prompts, 'no picture and no shot is made on the picked server').toEqual([]);
      expect(film.shots, 'one shot each in the ComfyUI on this Mac').toHaveLength(script.parts[0].shots.length);
      for (const g of film.shots) expect(of(g, 'TalkingheadSpeak').length).toBeGreaterThan(0);
      await card.getByTestId('btn-show-in-finder').first().click();
      const folder = (await page.locator('.ep-folder').innerText()).match(/go to (.+?), with/)![1];
      const kept = fs.readdirSync(folder, { recursive: true }).map(String).filter((f) => f.includes(script.title));
      expect(kept.some((f) => f.endsWith('.mp4')), kept.join()).toBeTruthy();
      expect(kept.some((f) => f.endsWith('.txt')), kept.join()).toBeTruthy();
      serverNote = note;
    } finally {
      await context.request.post('/test/addresses/restore', { data: before }).catch(() => {});
      await context.close();
      for (const s of [mini.server, film.server]) { s.close(); s.closeAllConnections(); }
    }
  });

  test('REQ-FN-165 Episodes does not say the film shots are made on the picked server: they are made on this Mac', async () => {
    expect(serverNote, 'the episode of the test before ran').not.toBe('');
    expect(serverNote).not.toMatch(/Talking shots[^.]* (made in ComfyUI on|run on) Helper/);
  });
});
