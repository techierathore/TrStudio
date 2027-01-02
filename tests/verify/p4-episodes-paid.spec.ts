import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as http from 'http';
import * as fs from 'fs';
import * as path from 'path';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import { cutWords } from './steps';

// The addresses this spec found, put back in afterAll after the spec pointed them at its own fakes.
let addressesBefore: Record<string, string> | undefined;

// Phase 4, Episodes on a paid model (BRD-271, BRD-274, BRD-275, BRD-276): REQ-FN-148, REQ-UI-169, REQ-UI-171, REQ-UI-172.
// Black box against the test host. Venice is a FAKE on 127.0.0.1 (its address is set through the test host's own route): it quotes a
// price for each size (480p 0.20, 720p 0.40, 1080p 0.80 a call), keeps a balance that goes down by the price of every call it
// queues, and answers every clip with the sample MP4. No paid provider and no service of the owner's is ever called.

const SAMPLE = fs.readFileSync(path.join('tests', 'assets', 'sample-media', 'sample-clip.mp4'));
const STAMP = Date.now().toString(36);
const ROOT = path.join('tests', '.artifacts', 'verify', 'episodes-paid');
const PRICE: Record<string, number> = { '480p': 0.2, '720p': 0.4, '1080p': 0.8 };

const VideoList = {
  data: [{
    id: 'fake-t2v', type: 'video',
    model_spec: { name: 'Fake T2V', constraints: { model_type: 'text-to-video', durations: ['5s', '10s', '15s'], resolutions: ['480p', '720p', '1080p'], aspect_ratios: ['16:9', '9:16'] } },
  }],
};

let server: http.Server;
let address = '';
// The balance starts at 0.50: the app keeps a balance it read for 20 seconds, so it is not changed between the first two tests.
let balance = 0.5;
// (set again at the start of the second test, so a re-run on the same host starts from the same state)
const queued: { resolution: string }[] = [];
// The order whose clip cannot be fetched at the moment, such as q-3; empty for none.
let down = '';

test.describe.serial('Episodes on a paid model', () => {
  let context: BrowserContext;
  let page: Page;
  let dataFolder = '';
  let title = '';
  let scriptFile = '';

  test.beforeAll(async ({ browser }) => {
    fs.mkdirSync(ROOT, { recursive: true });
    server = http.createServer((req, res) => {
      const url = new URL(req.url ?? '/', 'http://127.0.0.1');
      const json = (status: number, body: unknown) => { res.writeHead(status, { 'Content-Type': 'application/json' }); res.end(JSON.stringify(body)); };
      if (url.pathname.endsWith('/models')) return json(200, url.searchParams.get('type') === 'video' ? VideoList : { data: [] });
      if (url.pathname.endsWith('/api_keys/rate_limits')) return json(200, { data: { balances: { USD: balance, DIEM: 0, BUNDLED_CREDITS: 0 } } });
      let body = '';
      req.on('data', (c) => (body += c));
      req.on('end', () => {
        const b = body ? JSON.parse(body) : {};
        if (url.pathname.endsWith('/video/quote')) return json(200, { quote: PRICE[b.resolution ?? '720p'] ?? 0.4 });
        if (url.pathname.endsWith('/video/queue')) {
          queued.push({ resolution: b.resolution });
          balance = Math.round((balance - (PRICE[b.resolution ?? '720p'] ?? 0.4)) * 100) / 100;
          return json(200, { model: 'fake-t2v', queue_id: `q-${queued.length}` });
        }
        if (url.pathname.endsWith('/video/retrieve') && down && b.queue_id === down) return json(503, { error: 'busy (test)' });
        if (url.pathname.endsWith('/video/retrieve')) { res.writeHead(200, { 'Content-Type': 'video/mp4' }); res.end(SAMPLE); return; }
        if (url.pathname.endsWith('/video/complete')) return json(200, { success: true });
        json(404, { error: 'no fake route' });
      });
    });
    await new Promise<void>((ok) => server.listen(0, '127.0.0.1', () => ok()));
    address = `http://127.0.0.1:${(server.address() as any).port}/api/v1`;

    // A fresh two-shot script (two calls: 9 seconds each, never joined into one 15-second call), nobody in the shots, so no character picture is needed.
    const script = JSON.parse(fs.readFileSync(path.join('tests', 'verify', 'fixtures', 'the-tea-stall-part-1.json'), 'utf8'));
    script.seriesId = 700000 + Math.floor(Math.random() * 90000);
    title = `PAID ${STAMP}`;
    script.title = title;
    script.characters = [];
    script.parts[0].shots = [0, 1].map((i) => ({ shotNumber: i + 1, seen: `A tea stall at dawn, shot ${i + 1}.`, characters: [], spoken: '', seconds: 9 }));
    script.parts[0].totalSeconds = 18;
    scriptFile = path.join(ROOT, `script-${STAMP}.json`);
    fs.writeFileSync(scriptFile, JSON.stringify(script));

    const baseURL = test.info().project.use.baseURL as string;
    context = await browser.newContext({ baseURL, viewport: { width: 1280, height: 1000 } });
    page = await context.newPage();
    guardScreenshots(page);
    const response = await context.request.post('/test/session?role=Owner&userId=4302');
    addressesBefore = await (await context.request.post('/test/addresses/snapshot')).json();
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

    // Venice at the fake, connected with a made-up key, and its one video model ticked.
    expect((await context.request.post(`/test/provider-address?provider=venice&address=${encodeURIComponent(address)}`)).ok()).toBeTruthy();
    await page.goto('/admin/registry/provider/venice');
    await expect(page.getByTestId('card-connect')).toBeVisible({ timeout: 30000 });
    await page.waitForLoadState('networkidle');
    const key = page.locator('[data-testid=field-provider-key]');
    await expect(async () => {
      await key.fill('fake-venice-key-7Qx2');
      await key.press('Tab');
      await expect(key).toHaveValue('fake-venice-key-7Qx2', { timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await page.getByTestId('btn-connect').click();
    await expect(page.getByTestId('connect-result')).toBeVisible({ timeout: 30000 });
    await page.waitForLoadState('networkidle');
    await page.goto('/admin/registry/provider/venice');
    // Venice's own list is one searchable drop-down with tick boxes; the one video model is ticked there.
    await page.waitForLoadState('networkidle');
    await page.getByTestId('field-model-picker').click();
    await page.getByRole('option', { name: /Fake T2V/ }).first().click();
    await page.keyboard.press('Escape');
    await expect(page.getByTestId('chosen-fake-t2v')).toBeVisible({ timeout: 30000 });
  });

  test.afterAll(async () => {
    // Put back every address this spec pointed at its own fake, so the next spec starts from what it found.
    if (addressesBefore) await context.request.post('/test/addresses/restore', { data: addressesBefore }).catch(() => {});
    await context?.close();
    await new Promise<void>((ok) => { server?.close(() => ok()); (server as any)?.closeAllConnections?.(); });
  });

  async function pick(testId: string, text: string | RegExp) {
    await page.locator(`[data-testid="${testId}"][role="combobox"], [data-testid="${testId}"] [role="combobox"], [data-testid="${testId}"] button`).first().click();
    await page.getByRole('option', { name: text }).first().click();
  }

  async function openScript() {
    await page.goto('/episodes');
    await expect(page.getByTestId('page-episodes')).toBeVisible({ timeout: 30000 });
    await page.waitForLoadState('networkidle');
    await page.locator('[data-testid="btn-pick-file"] input[type="file"]').setInputFiles(scriptFile);
    await expect(page.getByTestId('episode-read')).toBeVisible({ timeout: 20000 });
    await pick('select-episode-model', /Fake T2V/);
    await expect(page.getByTestId('seg-episode-resolution')).toBeVisible({ timeout: 30000 });
  }

  test('REQ-FN-148 Make episode offers 480p, 720p and 1080p with the price of each before anything is sent', async () => {
    test.setTimeout(180000);
    const before = queued.length;
    await openScript();
    // Two calls at each size: 0.40, 0.80 and 1.60 dollars.
    await expect(page.getByTestId('btn-resolution-480p')).toContainText('$0.40', { timeout: 30000 });
    await expect(page.getByTestId('btn-resolution-720p')).toContainText('$0.80');
    await expect(page.getByTestId('btn-resolution-1080p')).toContainText('$1.60');
    for (const size of ['480p', '720p', '1080p']) await expect(page.getByTestId(`btn-resolution-${size}`)).toContainText(size);
    await page.getByTestId('btn-resolution-1080p').click();
    await expect(page.getByTestId('text-episode-price')).toContainText('$1.60', { timeout: 30000 });
    await page.getByTestId('btn-resolution-480p').click();
    await expect(page.getByTestId('text-episode-price')).toContainText('$0.40', { timeout: 30000 });
    await page.screenshot({ path: path.join(ROOT, 'sizes.png'), fullPage: true });
    expect(queued.length, 'nothing is sent before Make episode is pressed').toBe(before);
  });

  test('REQ-UI-171 and REQ-UI-172 the balance shows beside the price; a call above it is not sent, the missing amount is said, and Make episode carries on', async () => {
    test.setTimeout(420000);
    balance = 0.5;
    const before = queued.length;
    // The app reuses a balance it read for 20 seconds, so a balance left by an earlier run is read again on a later visit.
    await expect(async () => {
      await openScript();
      await page.getByTestId('btn-resolution-720p').click();
      await expect(page.getByTestId('text-episode-price')).toContainText('$0.80', { timeout: 30000 });
      // REQ-UI-171: the provider's balance beside the price.
      await expect(page.getByTestId('text-episode-balance')).toContainText('Venice balance: 0.50 USD', { timeout: 5000 });
    }).toPass({ timeout: 90000, intervals: [5000] });
    // REQ-UI-172: the whole episode costs more than the balance; the screen says how much is missing.
    await expect(page.getByTestId('text-episode-missing')).toContainText('$0.30 is missing', { timeout: 30000 });
    await page.screenshot({ path: path.join(ROOT, 'missing.png'), fullPage: true });
    const make = page.getByTestId('btn-make-episode');
    await expect(make).toBeEnabled({ timeout: 30000 });
    await make.click();
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: title });
    await expect(card.getByTestId('badge-run-state')).toContainText(/Stopped/i, { timeout: 180000 });
    await expect(card).toContainText('Paused before a call');
    // Only the call the balance paid for was sent (0.40 of 0.50); the second (0.40 against 0.10 left) was not.
    expect(queued.length - before, 'the call above the balance is not sent').toBe(1);
    await page.screenshot({ path: path.join(ROOT, 'paused.png'), fullPage: true });

    // Money is added; the next press carries on and sends only the call that was not made.
    balance = 5;
    await expect(make).toContainText('Carry on', { timeout: 30000 });
    await expect(make).toBeEnabled();
    await make.click();
    await expect(card.getByTestId('episode-player'), await card.innerText().catch(() => '')).toBeVisible({ timeout: 240000 }).catch(async (e) => { console.log('CARD>>', await card.innerText(), 'QUEUED', JSON.stringify(queued)); throw e; });
    expect(queued.length - before, 'the finished call is not paid for again').toBe(2);
    expect(queued.every((q) => q.resolution === '720p')).toBeTruthy();
  });

  test('REQ-UI-169 a finished episode shows a table of every call with totals, a .csv beside the MP4, and file names that carry the resolution', async () => {
    test.setTimeout(120000);
    await page.goto('/episodes');
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: title });
    await expect(card.getByTestId('episode-player')).toBeVisible({ timeout: 60000 });
    const table = card.getByTestId('table-episode-calls');
    await expect(table).toBeVisible();
    for (const head of ['Price shown', 'Price paid', 'Balance', 'Sent', 'Received', 'Taken']) await expect(table.locator('thead')).toContainText(head);
    const rows = table.locator('tbody tr');
    expect(await rows.count()).toBeGreaterThanOrEqual(2);
    const cells = await rows.evaluateAll((trs) => trs.map((tr) => Array.from(tr.querySelectorAll('td')).map((td) => (td.textContent ?? '').trim())));
    for (const c of cells) {
      expect(c[2], `${c[1]} price shown`).toContain('$0.40');
      expect(c[3], `${c[1]} price paid`).toContain('0.40');
      expect(c[4], `${c[1]} balance`).toMatch(/\(left \$\d/);
      for (const i of [5, 6, 7]) expect(c[i], `${c[1]} sent, received and taken`).not.toMatch(/^(—|)$/);
    }
    const totals = card.getByTestId('episode-call-totals');
    await expect(totals).toContainText('Calls 2');
    await expect(totals).toContainText('Price paid $0.80');
    await expect(totals).toContainText('First request to finished file');
    await expect(totals).toContainText('Longest call');
    // REQ-UI-171: the totals carry the balance too, from before the first call to after the last.
    await expect(totals).toContainText(/Balance\s*\$?\d/);
    await expect(card.getByTestId('btn-show-csv')).toBeVisible();
    // The file names carry the resolution, and the .csv sits beside the MP4.
    const dir = path.join(dataFolder, 'Exports');
    const files = fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => f.startsWith(`${title} - Part 1`)) : [];
    const mp4 = files.find((f) => f.endsWith('.mp4'));
    const csv = files.find((f) => f.endsWith('.csv'));
    expect(mp4, 'the finished .mp4').toBeTruthy();
    expect(csv, 'the .csv beside it').toBeTruthy();
    expect(mp4).toContain('720p');
    expect(csv).toContain('720p');
    expect(csv!.replace(/\.csv$/, '')).toBe(mp4!.replace(/\.mp4$/, ''));
    const text = fs.readFileSync(path.join(dir, csv!), 'utf8');
    expect(text.split('\n')[0]).toContain('Venice balance before USD');
    expect(text.split('\n')[0]).toContain('Venice balance after USD');
    expect(text).toContain('Total price paid USD,0.40'.replace('0.40', '0.80'));
    expect(text).toContain('First request to finished file');
    expect(text).toContain('Longest call');
    expect(text).toMatch(/Venice balance at the first call USD,\d/);
    await page.screenshot({ path: path.join(ROOT, 'finished.png'), fullPage: true });
  });

  test('REQ-NFR-007 a paid shot whose clip could not be fetched is left out and never ordered again by itself; its two buttons are on the card, and fetching it finishes the episode', async () => {
    test.setTimeout(420000);
    const before = queued.length;
    balance = 9;
    down = `q-${before + 1}`;
    title = `LEFT OUT ${STAMP}`;
    const script = JSON.parse(fs.readFileSync(scriptFile, 'utf8'));
    Object.assign(script, { title, seriesId: script.seriesId + 1 });
    scriptFile = path.join(ROOT, `script-left-out-${STAMP}.json`);
    fs.writeFileSync(scriptFile, JSON.stringify(script));
    await expect(async () => {
      await openScript();
      await page.getByTestId('btn-resolution-480p').click();
      await expect(page.getByTestId('text-episode-balance')).toContainText('9.00 USD', { timeout: 5000 });
    }).toPass({ timeout: 90000, intervals: [5000] });
    await page.getByTestId('btn-make-episode').click();

    const card = page.getByTestId('card-episode-run-1').filter({ hasText: title });
    const order = card.locator('[data-testid^="take-order-"]');
    await expect(order).toHaveCount(1, { timeout: 180000 });
    await expect(order).toContainText('Venice may already have charged for this shot.');
    await expect(card.locator('[data-testid^="btn-take-new-"]')).toBeEnabled({ timeout: 60000 });
    await expect(card).toContainText('Left out: ');
    expect(queued.length - before, 'each shot is ordered once').toBe(2);
    for (const width of [1280, 390]) {
      await page.setViewportSize({ width, height: 1000 });
      await order.scrollIntoViewIfNeeded();
      expect(await cutWords(order), `${width}`).toEqual([]);
      await page.screenshot({ path: path.join(ROOT, `left-out-${width}.png`) });
    }

    down = '';
    await card.locator('[data-testid^="btn-take-fetch-"]').click();
    await expect(order).toHaveCount(0, { timeout: 180000 });
    await expect(card.getByTestId('badge-run-state')).not.toContainText(/Running|Waiting/i, { timeout: 180000 });
    await expect(card.getByTestId('episode-player')).toBeVisible({ timeout: 60000 });
    await expect(card).not.toContainText('Left out: ');
    expect(queued.length - before, 'fetching orders nothing').toBe(2);
  });
});
