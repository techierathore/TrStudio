import { test, expect, Page, APIRequestContext } from '@playwright/test';
import * as path from 'path';
import { execFileSync, spawn, ChildProcess } from 'child_process';
import { mkdirSync, mkdtempSync, openSync, rmSync } from 'fs';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// REQ-UI-217 (BRD-383): two exact versions make the same thing from the same frozen inputs, one after the other. This check starts its own host
// (tests/TrStudio.CompareHost, built first with tf-build.sh), one for each worker on a port of its own from 5397 up, with made-up versions and tiny files made here, in a library of its
// own below tests/.artifacts/tmp. No model, no network, no library of the owner.
// Build the host with: bash .tfcore/utils/tf-build.sh build tests/TrStudio.CompareHost/TrStudio.CompareHost.csproj -- -p:TechieRagRepoRoot="$PWD/"
// (without the last part TechieRag's package puts a set of its help files into the host's folder).
const base = () => `http://127.0.0.1:${5397 + test.info().parallelIndex}`;
const host = path.resolve('tests/TrStudio.CompareHost');
mkdirSync('tests/.artifacts/tmp', { recursive: true });
mkdirSync('tests/.artifacts/verify/screens', { recursive: true });
let folder = '';
let running: ChildProcess | undefined;

test.use({ baseURL: async ({}, use) => use(base()) });
test.describe.configure({ mode: 'parallel' });

async function start() {
  const log = openSync(path.join(folder, 'host.log'), 'a');
  running = spawn('dotnet', [path.resolve('tests/.artifacts/build/bin/TrStudio.CompareHost/debug/TrStudio.TestHost.dll'), '--urls', base(), '--Compare:Data', path.join(folder, 'data'), '--Compare:Media', folder,
    '--Compare:Script', path.resolve('src/TrStudioDb/SqliteScripts/1930_LocalComparison.sql')], { cwd: host, stdio: ['ignore', log, log] });
  for (let i = 0; i < 100; i++) {
    if (running.exitCode !== null) throw new Error(`The host ended; see ${folder}/host.log`);
    try { if ((await fetch(`${base()}/test/compare`)).ok) return; } catch { /* not up yet */ }
    await new Promise((done) => setTimeout(done, 200));
  }
  throw new Error(`The host did not start; see ${folder}/host.log`);
}

async function stop() {
  if (!running || running.exitCode !== null) return;
  const ended = new Promise((done) => running?.once('exit', done));
  running.kill('SIGKILL');
  await ended;
}

test.beforeAll(async () => {
  folder = mkdtempSync(path.resolve('tests/.artifacts/tmp/compare-'));
  const make = (...args: string[]) => execFileSync('ffmpeg', ['-y', '-v', 'error', ...args]);
  make('-f', 'lavfi', '-i', 'testsrc=s=320x240', '-frames:v', '1', path.join(folder, 'a.png'));
  make('-f', 'lavfi', '-i', 'smptebars=s=320x240', '-frames:v', '1', path.join(folder, 'b.png'));
  // The headless browser has no H.264, so the clips are WebM inside; it goes by the content, not by the name.
  for (const [name, source, tone, seconds] of [['a', 'testsrc', 330, 3], ['b', 'smptebars', 550, 2]] as const) {
    make('-f', 'lavfi', '-i', `${source}=s=320x240:r=12:d=${seconds}`, '-f', 'lavfi', '-i', `sine=f=${tone}:d=${seconds}`, '-c:v', 'libvpx', '-g', '6', '-c:a', 'libopus', '-f', 'webm', path.join(folder, `${name}.mp4`));
  }
  await start();
});
test.afterAll(async () => {
  await stop();
  // The library was made for this check alone; after a failure it stays, with the host's log.
  if (test.info().errors.length === 0) rmSync(folder, { recursive: true, force: true });
});

async function signIn(page: Page, request: APIRequestContext, userId: string): Promise<string> {
  await guardScreenshots(page);
  const { token } = await (await request.post('/test/session', { params: { userId } })).json();
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  await expect(async () => {
    await page.getByTestId('dev-token').fill(token);
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 1000 });
  }).toPass({ timeout: 15000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'));
  return token;
}

const tell = (request: APIRequestContext, params: Record<string, string>) => request.post('/test/compare', { params });
const state = async (request: APIRequestContext) => (await request.get('/test/compare')).json();
const model = (item: any) => item.modelVersionId.split('--')[0];

async function keep(request: APIRequestContext, userId: string, file: string): Promise<string> {
  return (await (await request.post('/test/asset', { params: { userId, file } })).json()).assetId;
}

async function look(page: Page, theme: string, width: number) {
  await page.addInitScript((value) => localStorage.setItem('trstudio-theme', value), theme);
  await page.setViewportSize({ width, height: 900 });
}

async function pick(page: Page, field: string, text: string | RegExp) {
  await page.getByTestId(field).click();
  await page.getByRole('option', { name: text }).first().click();
  await expect(page.getByRole('option')).toHaveCount(0);
}

async function fill(page: Page, a: string, b: string, words: string, runs = 1) {
  await pick(page, 'field-version-a', a);
  await pick(page, 'field-version-b', b);
  await page.getByTestId('field-prompt').fill(words);
  if (runs > 1) await pick(page, 'field-repeats', `${runs} runs`);
}

async function open(page: Page, address: string) {
  await page.goto(address);
  await expect(page.locator('[data-testid="card-new-setup"],[data-testid="card-saved-setup"],[data-testid="comparison"]')).toBeVisible();
}


/** Nothing is wider than the screen; only a table may scroll sideways, inside its own box. The page scrolls in a panel, so every box around it is measured. */
const fits = async (page: Page) => expect(await page.evaluate(() => {
  const wide: string[] = [];
  const top = document.querySelector('.cmpv-page')!;
  for (let box: Element | null = top; box; box = box.parentElement) if (box.scrollWidth > box.clientWidth + 1) wide.push(`around: ${box.className}`);
  top.querySelectorAll('*').forEach((item) => { if (!item.closest('.table-scroll') && item.getBoundingClientRect().right > innerWidth + 1) wide.push(`${item.tagName} ${item.className}`); });
  return wide;
})).toEqual([]);

/** The whole screen in one picture (masked by guardScreenshots, set in signIn): the panel that scrolls gets the height it needs for a moment. */
async function shot(page: Page, name: string) {
  const size = page.viewportSize()!;
  await page.setViewportSize({ width: size.width, height: 2600 });
  await page.screenshot({ path: `tests/.artifacts/verify/screens/compare-versions-${name}.png` });
  await page.setViewportSize(size);
}

const row = (page: Page, id: string) => page.getByTestId(id).locator('td');
const looks = [['light', 1280], ['light', 390], ['dark', 1280], ['dark', 390]] as const;

async function playedAsOne(page: Page) {
  const clips = page.locator('video[data-cmp-clip]');
  await expect(clips).toHaveCount(2);
  const read = () => clips.evaluateAll((all) => (all as HTMLVideoElement[]).map((clip) => ({ at: clip.currentTime, paused: clip.paused, muted: clip.muted })));
  const play = page.getByTestId('btn-play-both');
  await expect(play).toBeEnabled();
  await play.click();
  await expect(play).toHaveText('Pause both');
  await expect.poll(async () => (await read())[0].at).toBeGreaterThan(0.5);
  let now = await read();
  expect(Math.abs(now[0].at - now[1].at)).toBeLessThan(0.25);
  expect(now.map((clip) => clip.muted)).toEqual([false, true]);
  await page.getByTestId('btn-sound-b').click();
  expect((await read()).map((clip) => clip.muted)).toEqual([true, false]);
  await play.click();
  expect((await read()).every((clip) => clip.paused)).toBe(true);
  await page.getByTestId('seek-both').evaluate((slider: HTMLInputElement) => { slider.value = '1.5'; slider.dispatchEvent(new Event('input', { bubbles: true })); });
  await expect.poll(async () => (await read()).map((clip) => clip.at)).toEqual([1.5, 1.5]);
  await page.getByTestId('btn-sound-off').click();
  expect((await read()).map((clip) => clip.muted)).toEqual([true, true]);
  await page.getByTestId('btn-replay-both').click();
  await expect.poll(async () => (await read()).every((clip) => !clip.paused && clip.at < 1.4)).toBe(true);
  // The shorter one ends and stays; the longer one goes on to its end, and then both are stopped.
  await expect(play).toHaveText('Play both', { timeout: 6000 });
  now = await read();
  expect(now[0].at).toBeGreaterThan(2.7);
}

for (const [theme, width] of looks) {
  test(`REQ-UI-217 pictures: checked first, made one by one, measured and moved as one (${theme}, ${width})`, async ({ page, request }) => {
    const errors: string[] = [];
    page.on('pageerror', (error) => errors.push(error.message));
    await look(page, theme, width);
    await signIn(page, request, 'compare-owner');
    const before = (await state(request)).started.length;
    await open(page, '/compare/versions?kind=pictures&from=try');
    await expect(page.getByTestId('link-back')).toHaveText(/Back to Try it/);
    await fill(page, 'North', 'South', `A red kite ${theme} ${width}`, 3);
    await expect(page.getByTestId('field-width')).toHaveValue('512');
    await page.getByTestId('field-steps').fill('8');
    await page.getByTestId('btn-check').click();
    await expect(page.getByTestId('plan-differences')).toContainText('Steps');
    await expect(row(page, 'table-plan-steps')).toHaveText([/Steps \(differs\).*always uses 4 steps/s, '8', '8', '4']);
    expect((await state(request)).started.length).toBe(before);
    await fits(page);
    await shot(page, `plan-${theme}-${width}`);

    // A change after the check takes the plan away: nothing starts that was not looked at.
    await page.getByTestId('field-height').fill('400');
    await page.getByTestId('field-height').press('Tab');
    await expect(page.getByTestId('btn-start')).toHaveCount(0);
    await page.getByTestId('btn-check').click();
    await page.getByTestId('btn-start').click();
    await expect(page.getByTestId('comparison-source')).toHaveText('Measured on this Mac');
    await expect(page.getByTestId('btn-stop')).toHaveCount(0, { timeout: 20000 });
    await expect(page.getByTestId('pane-a').locator('img')).toBeVisible();
    await expect(page.getByTestId('pane-b').locator('img')).toBeVisible();

    // Cold and warm apart, each run and the median; a measured zero is 0.0 s and a missing value says so.
    await expect(row(page, 'times-a-cold')).toHaveText([/A · Cold/, '1', '9.0 s', '2.5 s', '3.2 GB']);
    await expect(row(page, 'times-a-warm')).toHaveText([/A · Warm/, '2', '4.5 s', '0.0 s', '3.2 GB']);
    await expect(row(page, 'times-b-notknown')).toHaveText([/B · Cold or warm not known/, '1', '7.0 s', 'Not measured', 'Not measured']);
    await expect(row(page, 'run-a-2').nth(3)).toHaveText('4.0 s');
    await expect(row(page, 'run-a-3').nth(3)).toHaveText('5.0 s');
    await expect(row(page, 'run-a-1').nth(7)).toHaveText('320 × 240');
    await expect(row(page, 'table-settings-steps').nth(3)).toHaveText('4');
    await expect(page.getByTestId('version-a')).toContainText('fixture-north--');

    // The same frozen inputs for all six, and never two at once.
    const after = await state(request);
    const made = after.started.slice(before);
    expect(made).toHaveLength(6);
    expect(new Set(made.map((item: any) => JSON.stringify([item.prompt, item.seed, item.settings, item.references]))).size).toBe(1);
    expect(made[0].seed).toBeGreaterThan(0);
    expect(after.mostAtOnce).toBe(1);

    // One zoom and one middle for both.
    const places = () => page.locator('[data-cmp-picture] img').evaluateAll((all) => all.map((img) => { const style = getComputedStyle(img); return `${style.transform} ${style.transformOrigin}`; }));
    await page.getByTestId('btn-zoom-in').click();
    await page.getByTestId('btn-zoom-in').click();
    await page.getByTestId('btn-move-right').click();
    await expect(page.getByTestId('zoom-text')).toHaveText('225%');
    const [one, two] = await places();
    expect(one).toBe(two);
    expect(one).toContain('matrix(2.25');
    await page.getByTestId('tile-a').scrollIntoViewIfNeeded();
    const box = (await page.getByTestId('tile-a').boundingBox())!;
    await page.mouse.move(box.x + 100, box.y + 100);
    await page.mouse.down();
    await page.mouse.move(box.x + 60, box.y + 80, { steps: 4 });
    await page.mouse.up();
    const [dragged, follows] = await places();
    expect(dragged).toBe(follows);
    expect(dragged).not.toBe(one);
    await page.getByTestId('btn-zoom-fit').click();
    await expect(page.getByTestId('zoom-text')).toHaveText('100%');

    // The opinion has its own card and changes no time.
    await page.getByTestId('btn-choice-b').click();
    await page.getByTestId('field-note-a').fill('The string is broken');
    await page.getByTestId('btn-save-opinion').click();
    await expect(page.getByTestId('opinion-saved')).toBeVisible();
    await expect(row(page, 'times-a-cold').nth(2)).toHaveText('9.0 s');
    await fits(page);
    await shot(page, `result-${theme}-${width}`);

    // Back to the form, which is still filled in, and to the comparison again from the list.
    await page.getByTestId('btn-source-new').click();
    await expect(page.getByTestId('field-prompt')).toHaveValue(`A red kite ${theme} ${width}`);
    await expect(page.getByTestId('comparison')).toHaveCount(0);
    await page.getByTestId('card-list-runs').getByRole('button', { name: 'Open' }).first().click();
    await expect(page.getByTestId('comparison').locator('h2')).toBeInViewport();
    await expect(page.getByTestId('card-new-setup')).toHaveCount(0);

    // Opened again, it is as it was, and nothing is made again.
    await page.reload();
    await expect(page.getByTestId('field-note-a')).toHaveValue('The string is broken');
    await expect(page.getByTestId('btn-choice-b')).toHaveAttribute('aria-pressed', 'true');
    await expect(row(page, 'times-a-warm').nth(2)).toHaveText('4.5 s');
    expect((await state(request)).started.length).toBe(before + 6);
    expect(errors).toEqual([]);
  });

  test(`REQ-UI-217 clips play, jump and start again as one, with one sound (${theme}, ${width})`, async ({ page, request }) => {
    await look(page, theme, width);
    await signIn(page, request, 'compare-owner');
    await open(page, '/compare/versions?kind=video');
    await fill(page, 'Film one', 'Film two', 'Waves on a beach');
    await page.getByTestId('btn-check').click();
    await page.getByTestId('btn-start').click();
    await expect(page.getByTestId('comparison')).toBeVisible();
    await expect(page.getByTestId('btn-stop')).toHaveCount(0, { timeout: 20000 });
    await playedAsOne(page);
    await expect(row(page, 'run-a-1').nth(7)).toHaveText('320 × 240, 3.0 s, 12 frames a second, with sound');
    await fits(page);
    await shot(page, `clips-${theme}-${width}`);
  });
}

test('REQ-UI-217 the second one fails: the first stays, and only the second is made again', async ({ page, request }) => {
  await signIn(page, request, 'compare-owner');
  await tell(request, { fail: 'fixture-south' });
  await open(page, '/compare/versions');
  await fill(page, 'North', 'South', 'A boat');
  await page.getByTestId('btn-check').click();
  await page.getByTestId('btn-start').click();
  await expect(page.getByTestId('empty-b')).toHaveText(/Did not work\. The engine stopped with an error\./, { timeout: 15000 });
  const first = page.getByTestId('pane-a').locator('img');
  await expect(first).toBeVisible();
  const source = await first.getAttribute('src');
  await expect(page.getByTestId('btn-retry-a')).toHaveCount(0);
  await page.getByTestId('btn-retry-b').click();
  await expect(page.getByTestId('pane-b').locator('img')).toBeVisible({ timeout: 15000 });
  expect(await first.getAttribute('src')).toBe(source);
  await expect(page.getByTestId('btn-retry-b')).toHaveCount(0);
  expect((await state(request)).started.filter((item: any) => item.prompt === 'A boat').map(model)).toEqual(['fixture-north', 'fixture-south', 'fixture-south']);
  // The run that failed is still told.
  await expect(row(page, 'run-b-1').nth(1)).toHaveText(/Did not work/);
  await expect(row(page, 'run-b-1').nth(3)).toHaveText('—');
});

test('REQ-UI-217 stopped in the middle: what is made stays', async ({ page, request }) => {
  await signIn(page, request, 'compare-owner');
  await tell(request, { hold: 'fixture-south' });
  await open(page, '/compare/versions');
  await fill(page, 'North', 'South', 'A lamp', 2);
  await page.getByTestId('btn-check').click();
  await page.getByTestId('btn-start').click();
  await expect(page.getByTestId('empty-b')).toHaveText(/Being made/, { timeout: 15000 });
  await page.getByTestId('btn-stop').click();
  await expect(page.getByTestId('btn-stop')).toHaveCount(0);
  await expect(page.getByTestId('empty-b')).toHaveText(/You stopped it/);
  await expect(page.getByTestId('pane-a').locator('img')).toBeVisible();
  await expect(row(page, 'run-b-2').nth(1)).toHaveText(/You stopped it/);
  await tell(request, { release: 'fixture-south' });
});

test('REQ-UI-217 inputs that do not fit are refused before the start, and saved results that differ are named', async ({ page, request }) => {
  await signIn(page, request, 'compare-owner');
  await keep(request, 'compare-owner', 'a.png');
  await open(page, '/compare/versions');
  await fill(page, 'North', 'Words only', 'A door');
  await pick(page, 'field-reference', /fixture/);
  await page.getByTestId('btn-check').click();
  await expect(page.getByTestId('plan-problem-b')).toContainText('does not take this input');
  await expect(page.getByTestId('btn-start')).toBeDisabled();
  await pick(page, 'field-version-b', 'North');
  await page.getByTestId('btn-check').click();
  await expect(page.getByTestId('plan-problem')).toHaveText('Choose two different versions.');
  await pick(page, 'field-reference', 'None');
  await pick(page, 'field-version-b', 'Not here yet');
  await expect(page.getByTestId('version-id-b')).toContainText('Not downloaded');
  await page.getByTestId('btn-check').click();
  await expect(page.getByTestId('plan-problem-b')).toContainText('are not all here');
  await expect(page.getByTestId('btn-start')).toBeDisabled();

  // Two saved pictures with other words are no test of the models, and nothing was measured for them here.
  const ids = [await keep(request, 'compare-owner', 'a.png'), await keep(request, 'compare-owner', 'b.png')];
  await open(page, `/compare/versions?results=${ids.join(',')}&from=gallery`);
  await expect(page.getByTestId('link-back')).toHaveText(/Back to Gallery/);
  await page.getByTestId('btn-show-saved').click();
  await expect(page.getByTestId('mismatch-alert')).toContainText('Words');
  await expect(page.getByTestId('comparison-source')).toHaveText('Not measured here');
  await expect(row(page, 'run-a-1').nth(3)).toHaveText('Not measured');
  await expect(page.getByTestId('btn-retry-a')).toHaveCount(0);
  await expect(page.getByTestId('card-list-savedresults').getByRole('button', { name: 'Open' })).toHaveCount(1);
});

test('REQ-FN-065 Sync playback on Compare plays two clips as one', async ({ page, request }) => {
  await signIn(page, request, 'compare-sync');
  const ids = [await keep(request, 'compare-sync', 'a.mp4'), await keep(request, 'compare-sync', 'b.mp4')];
  await page.goto(`/compare?assetIds=${ids.join(',')}`);
  await expect(page.getByTestId('compare-panes')).toBeVisible();
  await playedAsOne(page);
  await shot(page, 'sync-1280');
  await page.getByTestId('switch').click();
  await expect(page.getByTestId('compare-stage')).toHaveCount(0);
  await expect(page.getByTestId('compare-panes').getByTestId('btn-play-clip')).toHaveCount(2);
  await expect(page.getByTestId('link-compare-versions')).toHaveAttribute('href', /results=/);
});

test('REQ-UI-217 closed in the middle and opened again; and nobody else sees it', async ({ page, request }) => {
  await signIn(page, request, 'compare-owner');
  await tell(request, { hold: 'fixture-south' });
  await open(page, '/compare/versions');
  await fill(page, 'North', 'South', 'A clock');
  await page.getByTestId('btn-check').click();
  await page.getByTestId('btn-start').click();
  await expect(page.getByTestId('empty-b')).toHaveText(/Being made/, { timeout: 15000 });
  const id = new URL(page.url()).searchParams.get('id')!;
  const times = await row(page, 'run-a-1').allInnerTexts();
  await stop();
  await start();

  await signIn(page, request, 'compare-owner');
  await open(page, `/compare/versions?id=${id}`);
  await expect(page.getByTestId('pane-a').locator('img')).toBeVisible();
  await expect(page.getByTestId('empty-b')).toHaveText('TrStudio closed before this was made.');
  expect(await row(page, 'run-a-1').allInnerTexts()).toEqual(times);
  await expect(page.getByTestId('version-a')).toContainText('fixture-north--');
  expect((await state(request)).started).toHaveLength(0);
  await page.getByTestId('btn-retry-b').click();
  await expect(page.getByTestId('pane-b').locator('img')).toBeVisible({ timeout: 15000 });
  expect((await state(request)).started.map(model)).toEqual(['fixture-south']);

  await signIn(page, request, 'compare-stranger');
  await open(page, `/compare/versions?id=${id}`);
  await expect(page.getByTestId('compare-problem')).toHaveText('That comparison was not found.');
  await expect(page.getByTestId('comparison')).toHaveCount(0);
  await expect(page.getByTestId('card-list-runs')).toContainText('None yet.');
});
