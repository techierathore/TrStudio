import { test, expect, Page, APIRequestContext } from '@playwright/test';
import * as http from 'http';
import * as fs from 'fs';
import * as path from 'path';
import { connectServer, saveServerAddress } from './comfy-server-form';

// REQ-FN-153 (BRD-277) and REQ-FN-149 (BRD-278): a local ComfyUI runs a workflow and its picture comes back;
// a ComfyUI error names the step that failed; ComfyUI Import reads a workflow from the connected ComfyUI,
// swaps a model and a sampler, and saves it as a model. The ComfyUI here is a small fake on a free port; nothing
// is ever sent to the owner's real ComfyUI.

const PNG = fs.readFileSync(path.join('tests', 'assets', 'sample-media', 'sample-a.png'));

const GRAPH = {
  '1': { class_type: 'CheckpointLoaderSimple', inputs: { ckpt_name: 'old-model.safetensors' } },
  '2': { class_type: 'CLIPTextEncode', inputs: { text: 'a cat in a hat', clip: ['1', 1] } },
  '3': { class_type: 'CLIPTextEncode', inputs: { text: 'blurry', clip: ['1', 1] } },
  '4': { class_type: 'EmptyLatentImage', inputs: { width: 512, height: 512, batch_size: 1 } },
  '5': { class_type: 'KSampler', inputs: { seed: 1, steps: 4, cfg: 4, sampler_name: 'uni_pc', scheduler: 'normal', denoise: 1, model: ['1', 0], positive: ['2', 0], negative: ['3', 0], latent_image: ['4', 0] } },
  '6': { class_type: 'VAEDecode', inputs: { samples: ['5', 0], vae: ['1', 2] } },
  '7': { class_type: 'SaveImage', inputs: { filename_prefix: 'fake', images: ['6', 0] } },
};

const OBJECT_INFO = {
  CheckpointLoaderSimple: { input: { required: { ckpt_name: [['new-model-a.safetensors', 'new-model-b.safetensors']] } }, output: ['MODEL', 'CLIP', 'VAE'], category: 'loaders' },
  CLIPTextEncode: { input: { required: { text: ['STRING', { multiline: true }], clip: ['CLIP'] } }, output: ['CONDITIONING'], category: 'conditioning' },
  EmptyLatentImage: { input: { required: { width: ['INT', { default: 512 }], height: ['INT', { default: 512 }], batch_size: ['INT', { default: 1 }] } }, output: ['LATENT'], category: 'latent' },
  KSampler: { input: { required: { model: ['MODEL'], seed: ['INT', { default: 0 }], steps: ['INT', { default: 20 }], cfg: ['FLOAT', { default: 8 }], sampler_name: [['euler', 'uni_pc', 'dpmpp_2m']], scheduler: [['normal', 'karras']], positive: ['CONDITIONING'], negative: ['CONDITIONING'], latent_image: ['LATENT'], denoise: ['FLOAT', { default: 1 }] } }, output: ['LATENT'], category: 'sampling' },
  VAEDecode: { input: { required: { samples: ['LATENT'], vae: ['VAE'] } }, output: ['IMAGE'], category: 'latent' },
  SaveImage: { input: { required: { images: ['IMAGE'], filename_prefix: ['STRING', { default: 'ComfyUI' }] } }, output: [], category: 'image' },
};

interface Fake { address: string; prompts: any[]; close: () => Promise<void>; }

async function startFakeComfy(mode: 'works' | 'refuses'): Promise<Fake> {
  const prompts: any[] = [];
  const server = http.createServer((req, res) => {
    const url = req.url ?? '';
    const json = (o: unknown, status = 200) => { res.statusCode = status; res.setHeader('content-type', 'application/json'); res.end(JSON.stringify(o)); };
    if (url.startsWith('/system_stats')) return json({ system: { comfyui_version: '0.3.99', ram_total: 16e9, ram_free: 8e9 }, devices: [] });
    if (url.startsWith('/object_info')) return json(OBJECT_INFO);
    if (url.startsWith('/queue')) return json({ queue_running: [], queue_pending: [] });
    if (url.startsWith('/templates/index.json')) return json([{ title: 'Fake pack', templates: [{ name: 'fake_klein_text', title: 'Klein text to picture' }, { name: 'fake_other', title: 'Other thing' }] }]);
    if (url.startsWith('/templates/')) return json(GRAPH);
    if (url.startsWith('/api/userdata/')) return json(GRAPH);
    if (url.startsWith('/api/userdata')) return json([]);
    if (url.startsWith('/upload/image')) return json({ name: 'up.png', subfolder: '', type: 'input' });
    if (url.startsWith('/history/')) {
      const id = decodeURIComponent(url.split('/history/')[1].split('?')[0]);
      return json({ [id]: { status: { status_str: 'success', completed: true, messages: [] }, outputs: { '7': { images: [{ filename: 'fake_00001_.png', subfolder: '', type: 'output' }] } } } });
    }
    if (url.startsWith('/view')) { res.setHeader('content-type', 'image/png'); res.end(PNG); return; }
    if (url.startsWith('/prompt') && req.method === 'POST') {
      let body = '';
      req.on('data', (c) => (body += c));
      req.on('end', () => {
        try { prompts.push(JSON.parse(body)); } catch { /* ignore */ }
        if (mode === 'refuses') {
          return json({ error: { type: 'prompt_outputs_failed_validation', message: 'Prompt outputs failed validation', details: '' }, node_errors: { '1': { class_type: 'CheckpointLoaderSimple', errors: [{ type: 'value_not_in_list', message: 'Value not in list', details: 'ckpt_name: old-model.safetensors not in list', extra_info: { input_name: 'ckpt_name' } }] } } }, 400);
        }
        json({ prompt_id: 'fake-prompt-1', number: 1, node_errors: {} });
      });
      return;
    }
    res.statusCode = 404; res.end();
  });
  await new Promise<void>((ok) => server.listen(0, '127.0.0.1', () => ok()));
  const port = (server.address() as any).port;
  return { address: `http://127.0.0.1:${port}`, prompts, close: () => new Promise<void>((ok) => { server.close(() => ok()); (server as any).closeAllConnections?.(); }) };
}

async function openSession(page: Page, request: APIRequestContext, role: string) {
  const response = await request.post(`/test/session?role=${role}`);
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
}

async function connect(page: Page, address: string) {
  await page.goto('/admin/setup/hardware');
  await expect(page.getByTestId('card-comfyui-address')).toBeVisible({ timeout: 30000 });
  await page.waitForLoadState('networkidle');
  await connectServer(page, address);
}

async function pasteAndParse(page: Page) {
  await page.goto('/admin/comfy/import');
  await expect(page.getByTestId('card-import-workflow')).toBeVisible({ timeout: 30000 });
  await page.waitForLoadState('networkidle');
}

async function pickOption(page: Page, testId: string, text: string | RegExp) {
  await page.locator(`[data-testid="${testId}"][role="combobox"], [data-testid="${testId}"] [role="combobox"], [data-testid="${testId}"] button`).first().click();
  await page.getByRole('option', { name: text }).first().click();
}

test('REQ-FN-153 a workflow run on the connected local ComfyUI brings its picture back, and a refusal names the step', async ({ page, request }) => {
  const good = await startFakeComfy('works');
  const bad = await startFakeComfy('refuses');
  try {
    await openSession(page, request, 'Operator');

    // The run on a ComfyUI that works: the picture comes back to the screen.
    await connect(page, good.address);
    await pasteAndParse(page);
    await page.getByTestId('field-1').fill(JSON.stringify(GRAPH));
    await page.getByTestId('btn-parse-workflow').click();
    await expect(page.getByTestId('alert-info')).toContainText('Parsed', { timeout: 20000 });
    await page.getByTestId('btn-run').click();
    await expect(page.getByTestId('test-run-result')).toBeVisible({ timeout: 60000 });
    await expect(page.getByTestId('test-run-result').locator('img')).toBeVisible({ timeout: 30000 });
    await expect(page.getByTestId('test-run-summary')).toContainText('It worked');
    expect(good.prompts.length).toBeGreaterThan(0);
    expect(good.prompts[0].prompt['1'].class_type).toBe('CheckpointLoaderSimple');
    await page.screenshot({ path: 'tests/.artifacts/verify/p4-comfy-run-ok.png', fullPage: true });

    // The run on a ComfyUI that refuses: an error in plain words naming the failed step.
    await connect(page, bad.address);
    await pasteAndParse(page);
    await page.getByTestId('field-1').fill(JSON.stringify(GRAPH));
    await page.getByTestId('btn-parse-workflow').click();
    await expect(page.getByTestId('alert-info')).toContainText('Parsed', { timeout: 20000 });
    await page.getByTestId('btn-run').click();
    const failed = page.getByTestId('alert-test-run-failed');
    await expect(failed).toBeVisible({ timeout: 60000 });
    await expect(failed).toContainText('CheckpointLoaderSimple');
    await expect(failed).toContainText('ckpt_name');
    await page.screenshot({ path: 'tests/.artifacts/verify/p4-comfy-run-refused.png', fullPage: true });
  } finally {
    await good.close();
    await bad.close();
  }
});

test('REQ-FN-149 ComfyUI Import reads a workflow from the connected ComfyUI, swaps a model and a sampler, and saves it as a character-picture model', async ({ page, request }) => {
  const fake = await startFakeComfy('works');
  try {
    await openSession(page, request, 'Operator');
    await connect(page, fake.address);
    await pasteAndParse(page);

    await page.getByTestId('btn-load-sources').click();
    await expect(page.getByTestId('sources-count')).toContainText('2 of 2', { timeout: 30000 });
    await page.getByTestId('field-search-sources').fill('klein');
    await expect(page.getByTestId('sources-count')).toContainText('1 of 2', { timeout: 10000 });
    await page.getByTestId('list-from-comfyui').getByLabel(/Klein text to picture/).check();
    await page.getByTestId('btn-import-from-comfyui').click();
    await expect(page.getByTestId('alert-info')).toContainText('Parsed', { timeout: 30000 });

    // The model file and the sampler are the ones this ComfyUI holds; the sampler known to fail on a Mac is named.
    await expect(page.getByTestId('card-change-a-value')).toBeVisible({ timeout: 20000 });
    await expect(page.getByTestId('card-change-a-value')).toContainText('the files and samplers this ComfyUI has');
    await expect(page.getByTestId('card-change-a-value')).toContainText('old-model.safetensors is not installed in this ComfyUI');
    await expect(page.getByTestId('card-change-a-value')).toContainText('uni_pc fails on a Mac');
    const ckpt = page.getByTestId('card-change-a-value').locator('[data-testid^="choice-"]').filter({ hasText: 'ckpt_name' });
    await ckpt.locator('[role="combobox"], button').first().click();
    await page.getByRole('option', { name: 'new-model-b.safetensors' }).click();
    const sampler = page.getByTestId('card-change-a-value').locator('[data-testid^="choice-"]').filter({ hasText: 'sampler_name' });
    await sampler.locator('[role="combobox"], button').first().click();
    await page.getByRole('option', { name: 'dpmpp_2m', exact: true }).click();

    await pickOption(page, 'select-use-as', /Character picture/);
    await expect(page.getByTestId('purpose-note')).toBeVisible();

    await page.getByTestId('btn-run').click();
    await expect(page.getByTestId('test-run-result')).toBeVisible({ timeout: 60000 });
    // the graph that ComfyUI got carries the swapped model and sampler
    expect(fake.prompts.length).toBeGreaterThan(0);
    const sent = fake.prompts[fake.prompts.length - 1].prompt;
    expect(sent['1'].inputs.ckpt_name).toBe('new-model-b.safetensors');
    expect(sent['5'].inputs.sampler_name).toBe('dpmpp_2m');

    await page.getByTestId('field-model-name-e-g-sdxl-port').fill('Verify klein pic');
    await expect(page.getByTestId('btn-save-as-model')).toBeEnabled({ timeout: 20000 });
    await page.getByTestId('btn-save-as-model').click();
    await expect(page.getByText('Saved "Verify klein pic" as verify-klein-pic')).toBeVisible({ timeout: 20000 });
    await page.screenshot({ path: 'tests/.artifacts/verify/p4-comfy-import-saved.png', fullPage: true });
  } finally {
    await fake.close();
  }
});
