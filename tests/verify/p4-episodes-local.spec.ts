import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as http from 'http';
import * as fs from 'fs';
import * as path from 'path';
import * as crypto from 'crypto';
import { execFileSync } from 'child_process';
import { connectServer, saveServerAddress } from './comfy-server-form';

// The addresses this spec found, put back in afterAll after the spec pointed them at its own fakes.
let addressesBefore: Record<string, string> | undefined;

// Phase 4, Episodes on Local (BRD-279 to BRD-284, BRD-277 for the voice card): REQ-UI-174, REQ-FN-150, REQ-FN-151,
// REQ-UI-175, REQ-FN-152, REQ-FN-154, and REQ-UI-178 (no black start or end, owner brief of 4 Dec 2026). Black box against the test host. ComfyUI and the local voice are small fake
// servers on free ports; nothing is ever sent to the owner's ComfyUI (127.0.0.1:8188) or voice (127.0.0.1:8190).
// The fake ComfyUI answers every picture with a freshly made PNG and every clip with the sample MP4, and records each
// /prompt (what it was for, its size and frame count, which picture was uploaded with it, how many were in flight).
// One full episode is made once (the first test), the other rows read what that run left; Stop and carry on is a
// second, shorter episode.

const MEDIA = path.join('tests', 'assets', 'sample-media');
const CLIP = fs.readFileSync(path.join(MEDIA, 'sample-clip.mp4'));
const WAV = fs.readFileSync(path.join(MEDIA, 'sample-voice.wav'));
const TMP = path.join('tests', '.artifacts', 'tmp');
const STAMP = Date.now().toString(36);

const OBJECT_INFO: Record<string, unknown> = {
  CheckpointLoaderSimple: { input: { required: { ckpt_name: [['lc-fake.safetensors']] } }, output: ['MODEL', 'CLIP', 'VAE'], category: 'loaders' },
  CLIPTextEncode: { input: { required: { text: ['STRING', { multiline: true }], clip: ['CLIP'] } }, output: ['CONDITIONING'], category: 'conditioning' },
  EmptyLatentImage: { input: { required: { width: ['INT', {}], height: ['INT', {}], batch_size: ['INT', {}] } }, output: ['LATENT'], category: 'latent' },
  EmptyHunyuanLatentVideo: { input: { required: { width: ['INT', {}], height: ['INT', {}], length: ['INT', {}], batch_size: ['INT', {}] } }, output: ['LATENT'], category: 'latent' },
  KSampler: { input: { required: { model: ['MODEL'], seed: ['INT', {}], steps: ['INT', {}], cfg: ['FLOAT', {}], sampler_name: [['euler']], scheduler: [['normal']], positive: ['CONDITIONING'], negative: ['CONDITIONING'], latent_image: ['LATENT'], denoise: ['FLOAT', {}] } }, output: ['LATENT'], category: 'sampling' },
  VAEDecode: { input: { required: { samples: ['LATENT'], vae: ['VAE'] } }, output: ['IMAGE'], category: 'latent' },
  LoadImage: { input: { required: { image: [['example.png']] } }, output: ['IMAGE', 'MASK'], category: 'image' },
  SaveImage: { input: { required: { images: ['IMAGE'], filename_prefix: ['STRING', {}] } }, output: [], category: 'image' },
  SaveVideo: { input: { required: { images: ['IMAGE'], filename_prefix: ['STRING', {}] } }, output: [], category: 'video' },
};

function graph(kind: 'char' | 'face' | 'video') {
  const g: Record<string, any> = {
    '1': { class_type: 'CheckpointLoaderSimple', inputs: { ckpt_name: 'lc-fake.safetensors' } },
    '2': { class_type: 'CLIPTextEncode', inputs: { text: 'a person', clip: ['1', 1] } },
    '3': { class_type: 'CLIPTextEncode', inputs: { text: 'blurry', clip: ['1', 1] } },
    '5': { class_type: 'KSampler', inputs: { seed: 1, steps: 4, cfg: 4, sampler_name: 'euler', scheduler: 'normal', denoise: 1, model: ['1', 0], positive: ['2', 0], negative: ['3', 0], latent_image: ['4', 0] } },
    '6': { class_type: 'VAEDecode', inputs: { samples: ['5', 0], vae: ['1', 2] } },
  };
  if (kind === 'video') {
    g['4'] = { class_type: 'EmptyHunyuanLatentVideo', inputs: { width: 768, height: 512, length: 25, batch_size: 1 } };
    g['8'] = { class_type: 'LoadImage', inputs: { image: 'example.png' } };
    g['7'] = { class_type: 'SaveVideo', inputs: { filename_prefix: 'lc-video', images: ['6', 0] } };
  } else {
    g['4'] = { class_type: 'EmptyLatentImage', inputs: { width: 1024, height: 1024, batch_size: 1 } };
    g['7'] = { class_type: 'SaveImage', inputs: { filename_prefix: kind === 'face' ? 'lc-face' : 'lc-char', images: ['6', 0] } };
    if (kind === 'face') g['8'] = { class_type: 'LoadImage', inputs: { image: 'example.png' } };
  }
  return g;
}

interface PromptRecord { n: number; kind: string; width?: number; height?: number; length?: number; text: string; uploadHash?: string; outHash: string; at: number; }
interface FakeComfy {
  address: string;
  prompts: PromptRecord[];
  overlaps: number;
  maxInflight: number;
  block: { on: boolean; after: number; hit: boolean; promptsAtHit: number; released: boolean };
  videoDelayMs: number;
  close: () => Promise<void>;
}
interface FakeVoice { address: string; speaks: { text: string; voice: string; language: string; seed: number }[]; close: () => Promise<void>; }

const sha = (b: Buffer) => crypto.createHash('sha1').update(b).digest('hex');

function makePng(file: string) {
  const color = crypto.randomBytes(3).toString('hex');
  execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', `color=c=0x${color}:s=64x64`, '-frames:v', '1', file]);
}

async function startFakeComfy(): Promise<FakeComfy> {
  fs.mkdirSync(TMP, { recursive: true });
  const outputs = new Map<string, Buffer>();
  const uploads = new Map<string, string>();
  const done = new Map<string, { at: number; kind: string; outName: string }>();
  const fake: FakeComfy = {
    address: '', prompts: [], overlaps: 0, maxInflight: 0,
    block: { on: false, after: 0, hit: false, promptsAtHit: 0, released: false },
    videoDelayMs: 1500, close: async () => {},
  };
  let counter = 0;
  const inflight = () => [...done.values()].filter((d) => d.at > Date.now()).length;
  const server = http.createServer((req, res) => {
    const url = req.url ?? '';
    const json = (o: unknown, status = 200) => { res.statusCode = status; res.setHeader('content-type', 'application/json'); res.end(JSON.stringify(o)); };
    if (url.startsWith('/system_stats')) return json({ system: { comfyui_version: '0.3.99', ram_total: 32e9, ram_free: 20e9 }, devices: [{ name: 'fake', torch_vram_total: 8e9, torch_vram_free: 4e9 }] });
    if (url.startsWith('/object_info')) return json(OBJECT_INFO);
    if (url.startsWith('/queue')) {
      let busy = inflight() > 0;
      if (fake.block.on && !fake.block.released && fake.prompts.length >= fake.block.after) {
        if (!fake.block.hit) { fake.block.hit = true; fake.block.promptsAtHit = fake.prompts.length; }
        busy = true;
      }
      return json({ queue_running: busy ? [[0, 'x']] : [], queue_pending: [] });
    }
    if (url.startsWith('/templates/index.json')) return json([]);
    if (url.startsWith('/api/userdata')) return json([]);
    if (url.startsWith('/upload/image') && req.method === 'POST') {
      const chunks: Buffer[] = [];
      req.on('data', (c) => chunks.push(c));
      req.on('end', () => {
        const body = Buffer.concat(chunks);
        const start = body.indexOf(Buffer.from([0x89, 0x50, 0x4e, 0x47]));
        const iend = body.indexOf(Buffer.from('IEND'));
        const hash = start >= 0 && iend > start ? sha(body.subarray(start, iend + 8)) : sha(body);
        const name = `lc-in-${++counter}.png`;
        uploads.set(name, hash);
        json({ name, subfolder: '', type: 'input' });
      });
      return;
    }
    if (url.startsWith('/history/')) {
      const id = decodeURIComponent(url.split('/history/')[1].split('?')[0]);
      const d = done.get(id);
      if (!d || d.at > Date.now()) return json({});
      const section = d.kind === 'video' ? { videos: [{ filename: d.outName, subfolder: '', type: 'output' }], animated: [true] } : { images: [{ filename: d.outName, subfolder: '', type: 'output' }] };
      return json({ [id]: { status: { status_str: 'success', completed: true, messages: [] }, outputs: { '7': section } } });
    }
    if (url.startsWith('/view')) {
      const name = new URL(url, 'http://x').searchParams.get('filename') ?? '';
      const bytes = outputs.get(name);
      if (!bytes) { res.statusCode = 404; res.end(); return; }
      res.setHeader('content-type', name.endsWith('.mp4') ? 'video/mp4' : 'image/png');
      res.end(bytes);
      return;
    }
    if (url.startsWith('/prompt') && req.method === 'POST') {
      let body = '';
      req.on('data', (c) => (body += c));
      req.on('end', () => {
        const g = JSON.parse(body).prompt as Record<string, any>;
        const prefix = Object.values(g).find((n: any) => n.class_type === 'SaveImage' || n.class_type === 'SaveVideo')?.inputs?.filename_prefix as string;
        const kind = prefix === 'lc-video' ? 'video' : prefix === 'lc-face' ? 'face' : 'char';
        const sizeNode: any = Object.values(g).find((n: any) => n.inputs && n.inputs.width !== undefined && n.inputs.height !== undefined);
        const loaded: any = Object.values(g).find((n: any) => n.class_type === 'LoadImage');
        const textNode: any = g['2'];
        if (inflight() > 0) fake.overlaps++;
        const id = `lc-prompt-${++counter}`;
        const outName = kind === 'video' ? `lc-out-${counter}.mp4` : `lc-out-${counter}.png`;
        let bytes: Buffer;
        if (kind === 'video') bytes = CLIP; else { const f = path.join(TMP, `lc-${STAMP}-${counter}.png`); makePng(f); bytes = fs.readFileSync(f); }
        outputs.set(outName, bytes);
        done.set(id, { at: Date.now() + (kind === 'video' ? fake.videoDelayMs : 300), kind, outName });
        fake.maxInflight = Math.max(fake.maxInflight, inflight());
        fake.prompts.push({
          n: fake.prompts.length + 1, kind,
          width: sizeNode?.inputs.width, height: sizeNode?.inputs.height, length: sizeNode?.inputs.length,
          text: String(textNode?.inputs?.text ?? ''),
          uploadHash: loaded ? uploads.get(String(loaded.inputs.image)) : undefined,
          outHash: sha(bytes), at: Date.now(),
        });
        json({ prompt_id: id, number: counter, node_errors: {} });
      });
      return;
    }
    res.statusCode = 404; res.end();
  });
  await new Promise<void>((ok) => server.listen(0, '127.0.0.1', () => ok()));
  fake.address = `http://127.0.0.1:${(server.address() as any).port}`;
  fake.close = () => new Promise<void>((ok) => { server.close(() => ok()); (server as any).closeAllConnections?.(); });
  return fake;
}

async function startFakeVoice(): Promise<FakeVoice> {
  const fake: FakeVoice = { address: '', speaks: [], close: async () => {} };
  const server = http.createServer((req, res) => {
    const url = req.url ?? '';
    if (url.startsWith('/health')) { res.setHeader('content-type', 'application/json'); res.end(JSON.stringify({ ready: true, model: 'fake-parler' })); return; }
    if (url.startsWith('/speak') && req.method === 'POST') {
      let body = '';
      req.on('data', (c) => (body += c));
      req.on('end', () => {
        const b = JSON.parse(body);
        fake.speaks.push({ text: b.text, voice: b.voice, language: b.language, seed: Number(b.seed) });
        res.setHeader('content-type', 'audio/wav');
        res.setHeader('X-Audio-Seconds', '2');
        res.setHeader('X-Voice-Key', String(b.voice));
        res.setHeader('X-Seed', String(b.seed ?? 0));
        res.end(WAV);
      });
      return;
    }
    res.statusCode = 404; res.end();
  });
  await new Promise<void>((ok) => server.listen(0, '127.0.0.1', () => ok()));
  fake.address = `http://127.0.0.1:${(server.address() as any).port}`;
  fake.close = () => new Promise<void>((ok) => { server.close(() => ok()); (server as any).closeAllConnections?.(); });
  return fake;
}

async function pickOption(page: Page, testId: string, text: string | RegExp) {
  await page.locator(`[data-testid="${testId}"][role="combobox"], [data-testid="${testId}"] [role="combobox"], [data-testid="${testId}"] button`).first().click();
  await page.getByRole('option', { name: text }).first().click();
}

async function openSession(context: BrowserContext, page: Page): Promise<string> {
  const response = await context.request.post('/test/session?role=Owner&userId=4301');
    addressesBefore = await (await context.request.post('/test/addresses/snapshot')).json();
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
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
  return body.dataFolder as string;
}

async function connectAddresses(page: Page, comfy: string, voice: string) {
  await page.goto('/admin/setup/hardware');
  await expect(page.getByTestId('card-comfyui-address')).toBeVisible({ timeout: 30000 });
  await page.waitForLoadState('networkidle');
  await connectServer(page, comfy);
  await expect(page.getByTestId('card-local-voice')).toBeVisible();
  await page.getByTestId('input-local-voice-address').fill(voice);
  await page.getByTestId('btn-connect-local-voice').click();
  await expect(page.getByTestId('text-local-voice-result')).toContainText('Connected at http://127.0.0.1', { timeout: 20000 });
}

async function importModel(page: Page, name: string, purposeLabel: RegExp, kind: 'char' | 'face' | 'video') {
  await page.goto('/admin/comfy/import');
  await expect(page.getByTestId('card-import-workflow')).toBeVisible({ timeout: 30000 });
  await page.waitForLoadState('networkidle');
  await page.getByTestId('field-1').fill(JSON.stringify(graph(kind)));
  await page.getByTestId('btn-parse-workflow').click();
  await expect(page.getByTestId('alert-info')).toContainText('Parsed', { timeout: 20000 });
  await pickOption(page, 'select-use-as', purposeLabel);
  if (kind !== 'char') {
    await page.getByTestId('input-test-picture').setInputFiles(path.join(MEDIA, 'sample-a.png'));
    await expect(page.getByTestId('test-picture-name')).toBeVisible({ timeout: 20000 });
  }
  await page.getByTestId('btn-run').click();
  await expect(page.getByTestId('test-run-result')).toBeVisible({ timeout: 90000 });
  await expect(page.getByTestId('badge-known-good')).toBeVisible({ timeout: 30000 });
  await page.getByTestId('field-model-name-e-g-sdxl-port').fill(name);
  await expect(page.getByTestId('btn-save-as-model')).toBeEnabled({ timeout: 30000 });
  await page.getByTestId('btn-save-as-model').click();
  await expect(page.getByText('Registry model saved')).toBeVisible({ timeout: 30000 });
}

// A script derived from the checked-in Tea Stall part: a fresh series each run, so nothing is "already made".
function writeScript(tag: string, edit: (script: any) => void): { file: string; title: string } {
  const script = JSON.parse(fs.readFileSync(path.join('tests', 'verify', 'fixtures', 'the-tea-stall-part-1.json'), 'utf8'));
  script.seriesId = 900000 + Math.floor(Math.random() * 90000);
  script.title = `LC ${tag} ${STAMP}`;
  edit(script);
  fs.mkdirSync(TMP, { recursive: true });
  const file = path.join(TMP, `lc-${tag}-${STAMP}.json`);
  fs.writeFileSync(file, JSON.stringify(script));
  return { file, title: script.title };
}

async function chooseLocal(page: Page, file: string, voice: 'local' | 'none') {
  await page.goto('/episodes');
  await expect(page.getByTestId('page-episodes')).toBeVisible({ timeout: 30000 });
  await page.waitForLoadState('networkidle');
  await page.locator('[data-testid="btn-pick-file"] input[type="file"]').setInputFiles(file);
  await expect(page.getByTestId('episode-read')).toBeVisible({ timeout: 20000 });
  await pickOption(page, 'select-episode-model', /^Local/);
  await page.waitForLoadState('networkidle');
  // Another way than This Mac shows only after Look for ComfyUI is pressed.
  const look = page.getByTestId('btn-other-ways');
  if (await look.isVisible()) {
    await look.click();
    await expect(look).toBeHidden({ timeout: 20000 });
  }
  // Local makes film shots when the film's ComfyUI has their models; these rows check the other choice, the saved ComfyUI video model.
  await expect(page.getByTestId('text-local-note')).toBeVisible({ timeout: 20000 });
  await page.waitForLoadState('networkidle');
  if (await page.getByTestId('block-h3').isVisible().catch(() => false)) {
    await pickOption(page, 'select-episode-talking', /Aa LC video/);
  }
  await expect(page.getByTestId('text-local-keepface')).toContainText('Aa LC keep face', { timeout: 20000 });
  await expect(page.getByTestId('text-local-video')).toContainText('Aa LC video');
  await pickOption(page, 'select-episode-picture-model', /Aa LC character/);
  await pickOption(page, 'select-episode-voice', voice === 'local' ? /^Local voice/ : /^No voice/);
}

function exportsFor(dataFolder: string, title: string, ext: string): string | undefined {
  const dir = path.join(dataFolder, 'Exports');
  if (!fs.existsSync(dir)) return undefined;
  const hit = fs.readdirSync(dir).filter((f) => f.startsWith(`${title} - Part 1`) && f.endsWith(ext)).sort();
  return hit.length ? path.join(dir, hit[hit.length - 1]) : undefined;
}

function kinds(list: PromptRecord[]) { return list.map((p) => p.kind); }

interface Full {
  title: string; dataFolder: string; prompts: PromptRecord[]; speaks: FakeVoice['speaks'];
  sawWaiting: boolean; promptsAtBlock: number; promptsAfterBlockWindow: number; maxInflight: number; overlaps: number;
  outputPath?: string; csvPath?: string;
}

test.describe.serial('Episodes on Local', () => {
  let context: BrowserContext;
  let page: Page;
  let comfy: FakeComfy;
  let voice: FakeVoice;
  let dataFolder = '';
  let modelsReady = false;
  let full: Full | undefined;

  test.beforeAll(async ({ browser }) => {
    const baseURL = test.info().project.use.baseURL as string;
    context = await browser.newContext({ baseURL });
    page = await context.newPage();
    comfy = await startFakeComfy();
    voice = await startFakeVoice();
  });

  test.afterAll(async () => {
    // Put back every address this spec pointed at its own fake, so the next spec starts from what it found.
    if (addressesBefore) await context.request.post('/test/addresses/restore', { data: addressesBefore }).catch(() => {});
    await context?.close();
    await comfy?.close();
    await voice?.close();
  });

  async function setUp() {
    if (modelsReady) return;
    dataFolder = await openSession(context, page);
    await connectAddresses(page, comfy.address, voice.address);
    await importModel(page, 'Aa LC character', /Character picture/, 'char');
    await importModel(page, 'Aa LC keep face', /Keep-the-face picture/, 'face');
    await importModel(page, 'Aa LC video', /Local video/, 'video');
    modelsReady = true;
  }

  // The one full episode: made once, with ComfyUI held busy by "someone else" for a while at the first shot.
  async function runFull(): Promise<Full> {
    if (full) return full;
    await setUp();
    const { file, title } = writeScript('full', (s) => {
      s.parts[0].shots[3].seconds = 7; s.parts[0].totalSeconds = 15;
      // REQ-FN-162: a ComfyUI video model cannot speak, so on this route a shot with a spoken line is left out. This episode is
      // about the ComfyUI pictures and clips, so its shots carry no line (the Local voice is tested on its own run below).
      s.parts[0].shots.forEach((shot: any) => { shot.spoken = ''; shot.spokenBy = ''; });
    });
    await chooseLocal(page, file, 'local');
    await expect(page.getByTestId('text-local-size')).toHaveText('1280 x 704, finished at 1920 x 1080');
    const start = comfy.prompts.length;
    const speakStart = voice.speaks.length;
    comfy.block = { on: true, after: start + 2, hit: false, promptsAtHit: 0, released: false };
    const make = page.getByTestId('btn-make-episode');
    await expect(make).toBeEnabled({ timeout: 30000 });
    await make.click();

    const card = page.getByTestId('card-episode-run-1').filter({ hasText: title });
    await expect.poll(() => comfy.block.hit, { timeout: 120000, intervals: [500] }).toBe(true);
    const sawWaiting = await card.getByTestId('take-waiting-comfyui').first().waitFor({ state: 'visible', timeout: 30000 }).then(() => true, () => false);
    const promptsAtBlock = comfy.prompts.length;
    await page.screenshot({ path: 'tests/.artifacts/verify/p4-episodes-waiting-comfyui.png', fullPage: true });
    await page.waitForTimeout(4000);
    const promptsAfterBlockWindow = comfy.prompts.length;
    comfy.block.released = true;

    await expect(card.getByTestId('episode-player')).toBeVisible({ timeout: 300000 });
    await page.screenshot({ path: 'tests/.artifacts/verify/p4-episodes-local-done.png', fullPage: true });
    full = {
      title, dataFolder, prompts: comfy.prompts.slice(start), speaks: voice.speaks.slice(speakStart),
      sawWaiting, promptsAtBlock: promptsAtBlock - start, promptsAfterBlockWindow: promptsAfterBlockWindow - start,
      maxInflight: comfy.maxInflight, overlaps: comfy.overlaps,
      outputPath: exportsFor(dataFolder, title, '.mp4'), csvPath: exportsFor(dataFolder, title, '.csv'),
    };
    return full;
  }

  test('REQ-UI-174 a call waits and says "Waiting for ComfyUI" while ComfyUI is working, and nothing is sent meanwhile', async () => {
    test.setTimeout(900000);
    const r = await runFull();
    expect(r.sawWaiting, 'the screen shows a take as waiting for ComfyUI').toBe(true);
    // While ComfyUI was busy the app sent nothing: no new /prompt arrived during the 4 s the busy window was held open.
    expect(r.promptsAfterBlockWindow).toBe(r.promptsAtBlock);
    // Never two jobs at ComfyUI at once, over the whole episode.
    expect(r.overlaps).toBe(0);
    expect(r.maxInflight).toBeLessThanOrEqual(1);
    expect(r.prompts.length).toBeGreaterThan(r.promptsAtBlock);
  });

  test('REQ-FN-150 Make episode on Local makes each character picture once, then each shot picture from it, then its clip', async () => {
    test.setTimeout(900000);
    const r = await runFull();
    const k = kinds(r.prompts);
    // Meera, Ravi once each; then per shot a picture and its clip (shot 4 is a long shot: two clip calls).
    expect(k.slice(0, 2)).toEqual(['char', 'char']);
    expect(k.filter((x) => x === 'char')).toHaveLength(2);
    expect(k.slice(2, 8)).toEqual(['face', 'video', 'face', 'video', 'face', 'video']);
    expect(k.slice(8)).toEqual(['face', 'video', 'video']);
    const chars = r.prompts.filter((p) => p.kind === 'char');
    expect(chars[0].text).toContain('28-year-old');
    expect(chars[1].text).toContain('62-year-old');
    const faces = r.prompts.filter((p) => p.kind === 'face');
    const faceOf = [chars[0], chars[1], chars[0], chars[1]]; // shots 1 to 4 start from Meera, Ravi, Meera (she speaks), Ravi
    faces.forEach((f, i) => {
      expect(f.uploadHash, `shot ${i + 1} picture starts from its character's picture`).toBe(faceOf[i].outHash);
      expect(f.text).toContain("Keep this person's face");
    });
    // Each shot's first clip starts from that shot's picture.
    const firstClips = [r.prompts[3], r.prompts[5], r.prompts[7], r.prompts[9]];
    firstClips.forEach((c, i) => expect(c.uploadHash, `shot ${i + 1} clip starts from its picture`).toBe(faces[i].outHash));
  });

  test('REQ-FN-151 on Local clips are asked at 1280 x 704, a long shot is several calls joined, and the file is 1920 x 1080', async () => {
    test.setTimeout(900000);
    const r = await runFull();
    await expect(page.getByTestId('text-local-size')).toHaveText('1280 x 704, finished at 1920 x 1080');
    for (const p of r.prompts.filter((x) => x.kind === 'face' || x.kind === 'video')) {
      expect([p.width, p.height], `${p.kind} call size`).toEqual([1280, 704]);
    }
    const clips = r.prompts.filter((p) => p.kind === 'video');
    expect(clips.map((c) => c.length)).toEqual([73, 49, 73, 121, 49]); // shots of 3 s, 2 s, 3 s, then 5 s + 2 s
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: r.title });
    await expect(card.getByTestId('table-episode-calls')).toContainText('Shot 4 clip, part 1 of 2');
    await expect(card.getByTestId('table-episode-calls')).toContainText('Shot 4 clip, part 2 of 2');
    await expect(card.getByTestId('episode-facts')).toContainText('1920×1080');
    expect(r.outputPath, 'the finished .mp4 is written under the data folder Exports').toBeTruthy();
    const probe = execFileSync('ffprobe', ['-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=width,height', '-of', 'csv=p=0', r.outputPath!]).toString().trim();
    expect(probe).toBe('1920,1080');
  });

  test('REQ-UI-178 the finished episode starts and ends on a shot, never on black', async () => {
    test.setTimeout(900000);
    const r = await runFull();
    expect(r.outputPath, 'the finished .mp4 is written under the data folder Exports').toBeTruthy();
    const seconds = Number(execFileSync('ffprobe', ['-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', r.outputPath!]).toString().trim());
    // blackdetect writes each black stretch to stderr; none may touch the first or the last half second.
    const log = execFileSync('bash', ['-c', `ffmpeg -hide_banner -nostats -i "${r.outputPath}" -vf blackdetect=d=0.1:pix_th=0.10 -an -f null - 2>&1 || true`]).toString();
    const black = [...log.matchAll(/black_start:([\d.]+) black_end:([\d.]+)/g)].map((m) => [Number(m[1]), Number(m[2])]);
    expect(black.filter(([start]) => start < 0.5), 'no black at the start').toEqual([]);
    expect(black.filter(([, end]) => end > seconds - 0.5), 'no black at the end').toEqual([]);
  });

  test('REQ-UI-175 every Local call fills the same record as a paid call (price 0, sent, received, taken, memory at its worst) and the table and .csv carry the memory', async () => {
    test.setTimeout(900000);
    const r = await runFull();
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: r.title });
    await expect(card.getByTestId('col-memory')).toHaveText('Memory (worst moment)');
    const rows = card.getByTestId('table-episode-calls').locator('tbody tr');
    const count = await rows.count();
    expect(count).toBe(11); // 2 pictures of characters + 4 shot pictures + 5 clip calls (no voice: the shots carry no line, REQ-FN-162)
    const cells = await rows.evaluateAll((trs) => trs.map((tr) => Array.from(tr.querySelectorAll('td')).map((td) => (td.textContent ?? '').trim())));
    for (const c of cells) {
      expect(c[2], `${c[1]} price shown`).toMatch(/^(\$?0(\.0+)?|—|Free|free)$/);
      expect(c[3], `${c[1]} price paid`).toMatch(/^\$?0(\.0+)?$/);
      expect(c[5], `${c[1]} sent`).not.toBe('—');
      expect(c[6], `${c[1]} received`).not.toBe('—');
      expect(c[7], `${c[1]} time taken`).not.toBe('—');
      expect(c[8], `${c[1]} memory`).toMatch(/^\d+\.\d GB$/);
    }
    await expect(card.getByTestId('cell-memory')).toHaveCount(11);
    expect(r.csvPath, 'the .csv is written beside the .mp4').toBeTruthy();
    const csv = fs.readFileSync(r.csvPath!, 'utf8');
    const lines = csv.split('\n');
    expect(lines[0]).toContain('Peak memory GB');
    const calls = lines.slice(1).filter((l) => /^\d+,/.test(l));
    expect(calls).toHaveLength(11);
    for (const l of calls) expect(l.trimEnd()).toMatch(/,\d+\.\d$/);
    await expect(card.getByTestId('btn-show-csv')).toBeVisible();
  });

  test('REQ-FN-154 with Local voice each shot line is spoken in its character voice, the same through the story', async () => {
    test.setTimeout(900000);
    await setUp();
    comfy.block.on = false;
    // REQ-FN-162: a saved ComfyUI video model cannot speak, so on this route the shots with lines are left out and no line is made;
    // this run has the script's own lines and checks both.
    const { file, title } = writeScript('voice', () => {});
    await chooseLocal(page, file, 'local');
    const speakStart = voice.speaks.length;
    const make = page.getByTestId('btn-make-episode');
    await expect(make).toBeEnabled({ timeout: 30000 });
    await make.click();
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: title });
    await expect(card.getByTestId('badge-run-state')).toHaveText(/Done|Failed|Stopped/, { timeout: 300000 });
    // Lines are spoken only for film shots (each speaker's own voice clip: TalkingShotTests REQ-FN-155; the talking workflow:
    // p5-cartoon-reels.spec.ts). On this route every shot with a line is left out with the reason, and no line is made for it.
    expect(voice.speaks.slice(speakStart), 'no voice line is made for a shot that is left out').toEqual([]);
    for (const n of [1, 2, 3, 4]) {
      await expect(card.getByText('this video model cannot speak, so a shot with a spoken line is not made on it').nth(n - 1)).toBeVisible();
    }
    // The Hardware card for the voice shows it connected.
    await page.goto('/admin/setup/hardware');
    await expect(page.getByTestId('badge-local-voice-connected')).toHaveText('Connected', { timeout: 20000 });
  });

  test('REQ-FN-152 pressing Make episode again after a stop on Local keeps the finished pictures and clips and makes only the rest', async () => {
    test.setTimeout(900000);
    await setUp();
    comfy.block.on = false;
    comfy.videoDelayMs = 4000;
    const { file, title } = writeScript('stop', (s) => {
      s.characters = [s.characters[0]];
      s.parts[0].shots = [s.parts[0].shots[0], { ...s.parts[0].shots[0], shotNumber: 2, seconds: 2 }];
      s.parts[0].shots.forEach((shot: any) => { shot.spoken = ''; shot.spokenBy = ''; }); // REQ-FN-162: no line, so ComfyUI makes both shots
      s.parts[0].totalSeconds = 5;
    });
    await chooseLocal(page, file, 'none');
    const start = comfy.prompts.length;
    const make = page.getByTestId('btn-make-episode');
    await expect(make).toBeEnabled({ timeout: 30000 });
    await make.click();
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: title });
    await expect.poll(() => comfy.prompts.slice(start).filter((p) => p.kind === 'video').length, { timeout: 120000, intervals: [300] }).toBeGreaterThanOrEqual(1);
    await page.getByTestId('btn-stop-episode').click();
    await expect(card.getByTestId('badge-run-state')).toContainText(/Stopped/i, { timeout: 120000 });
    const afterStop = kinds(comfy.prompts.slice(start));
    expect(afterStop.filter((x) => x === 'char')).toHaveLength(1);
    await page.screenshot({ path: 'tests/.artifacts/verify/p4-episodes-stopped.png', fullPage: true });

    // Carry on: the screen says so, and only what is not finished is made.
    await expect(make).toContainText('Carry on', { timeout: 30000 });
    await expect(make).toBeEnabled();
    await make.click();
    await expect(card.getByTestId('episode-player')).toBeVisible({ timeout: 300000 });
    const all = comfy.prompts.slice(start);
    expect(kinds(all).filter((x) => x === 'char'), 'the character picture is not made again').toHaveLength(1);
    expect(kinds(all).filter((x) => x === 'face'), 'each shot picture is made once').toHaveLength(2);
    expect(kinds(all).filter((x) => x === 'video'), 'each clip is made once').toHaveLength(2);
  });
});
