import { test, expect, Page, APIRequestContext } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// Phase 6, the owner's run of 22 Dec 2026: the rented RunPod computer from start to a finished clip, by clicks, against the test
// host's pretend computer (tests/TrStudio.TestHost/TestRentedComputer.cs). Nothing is rented and no real account is asked.
// The tests of the first group share one computer and run in order.
test.use({ actionTimeout: 20000 });

const H3 = 'MiniMax H3 · 10 s with voice';
const WAN = 'Wan 2.2 14B · 4 steps · 720p · 5 s';
const SERVER = /^RunPod · NVIDIA RTX A5000/;
const SHOTS = 'tests/.artifacts/verify/rented-computer';
// The three fixed lines of the rented computer's screens (TrStudio.Models.Contracts.RentedLines).
const READY = "Ready to install: the rented computer's ComfyUI answers.";
// Jarvis, 24 Dec 2026 (REQ-UI-208): Install fetches the 4 H3 files of a talking shot; the Wan files come only when asked for.
const ALL_IN = 'All files are in: 4 of 4.';
const ALL_IN_WITH_WAN = 'All files are in: 11 of 11.';

async function openSession(page: Page, request: APIRequestContext) {
  await guardScreenshots(page);
  const response = await request.post('/test/session?role=Owner&userId=rented-spec');
  expect(response.ok()).toBeTruthy();
  const { token } = await response.json();
  await page.setViewportSize({ width: 1400, height: 900 });
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  const field = page.locator('#devtoken');
  await expect(async () => {
    await field.fill(token);
    await field.press('Tab');
    await expect(field).toHaveValue(token, { timeout: 2000 });
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

async function open(page: Page, route: string) {
  await page.goto(route);
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
}

async function pick(page: Page, testId: string, option: string | RegExp) {
  await page.getByTestId(testId).click();
  await page.getByRole('option', { name: option }).click();
  await expect(page.getByTestId(testId)).toContainText(option instanceof RegExp ? 'RunPod · NVIDIA RTX A5000' : option);
}

// A test that needs the computer running starts it when no earlier test did, so it also runs when only its row is verified
// (verify of 23 Dec 2026: REQ-FN-171 alone found no computer to pick). Same clicks as REQ-FN-168, without its checks.
async function running(page: Page, request: APIRequestContext) {
  if ((await (await request.get('/test/rented-computer')).json()).running) return;
  await open(page, '/admin/ops');
  await page.getByTestId('select-runpod-card').click();
  await page.getByRole('option', { name: /RTX A5000/ }).click();
  await page.getByTestId('btn-runpod-start').click();
  // Jarvis, 23 Dec 2026: wait on the one fixed line, never on other words of the screen.
  await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 60000 });
}

test.describe('one rented computer from start to stop', () => {
test.describe.configure({ mode: 'serial' });

test.beforeAll(async ({ request }) => {
  // RunPod connected with the seed's obviously fake test key.
  await request.post('/test/seed/admin-registry');
  await request.post('/test/rented-computer?on=false');
  const on = await request.post('/test/rented-computer?on=true');
  expect((await on.json()).problem).toBe('');
});

test.afterAll(async ({ request }) => {
  await request.post('/test/rented-computer?on=false');
});

test('REQ-FN-168 Start shows the state and cost, and Check account shows the balance, computers and volumes', async ({ page, request }) => {
  await openSession(page, request);
  await open(page, '/admin/ops');
  await page.getByTestId('select-runpod-card').click();
  await page.getByRole('option', { name: /RTX A5000/ }).click();
  await expect(page.getByTestId('text-runpod-price')).toContainText('$0.270 an hour');
  await page.getByTestId('btn-runpod-start').click();
  await expect(page.getByTestId('text-runpod-state')).toContainText(/Starting|Running/, { timeout: 20000 });
  await expect(page.getByTestId('text-runpod-state')).toContainText('Running', { timeout: 60000 });
  await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 60000 });
  await expect(page.getByTestId('all-files-in')).toHaveCount(0);
  await expect(page.getByTestId('money-limit')).toHaveCount(0);
  await expect(page.getByTestId('text-runpod-cost')).toContainText(/\$0\.270 an hour · ran .+ · \$0\.\d+ so far|\$0\.270 an hour · ran .+ · \$0 so far/);
  await page.getByTestId('btn-runpod-check-account').click();
  await expect(page.getByTestId('text-runpod-account')).toContainText('$15.00', { timeout: 20000 });
  await expect(page.getByTestId('text-runpod-account')).toContainText(/volume/i);
  await page.screenshot({ path: `${SHOTS}/ops-running.png`, fullPage: true });
});

test('REQ-FN-169 Test on the RunPod server on Hardware & Setup shows its card and models', async ({ page, request }) => {
  await openSession(page, request);
  await open(page, '/admin/setup/hardware');
  const row = page.locator('[data-testid^="row-server-"]', { hasText: 'RunPod · NVIDIA RTX A5000' });
  await expect(row).toContainText('RunPod · Running');
  await row.getByRole('button', { name: 'Test' }).click();
  await expect(page.getByTestId('text-server-version')).toContainText('0.45.0', { timeout: 20000 });
  await expect(page.getByTestId('text-server-machine')).toContainText('NVIDIA RTX A5000');
  await expect(page.getByTestId('text-server-models')).toContainText('checkpoints');
  await page.screenshot({ path: `${SHOTS}/hardware-tested.png`, fullPage: true });
});

test('REQ-FN-171 Install video models downloads every file onto the computer and its ComfyUI lists them', async ({ page, request }) => {
  test.setTimeout(240000);
  await openSession(page, request);
  await running(page, request);
  await open(page, '/admin/models');
  await pick(page, 'select-install-server', SERVER);
  await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 30000 });
  await expect(page.getByTestId('all-files-in')).toHaveCount(0);
  // Before Install the screen says how many GB will come: the 4 H3 files only.
  await expect(page.getByTestId('text-install-video-gb')).toContainText('4 files, biggest first · 61.7 GB will come');
  await page.getByTestId('btn-install-video-models').click();
  await expect(page.getByTestId('btn-install-video-models')).toBeDisabled({ timeout: 20000 });
  await expect(page.getByTestId('ready-to-install')).toHaveCount(0, { timeout: 20000 });
  await page.screenshot({ path: `${SHOTS}/models-installing.png`, fullPage: true });
  // The one fixed line says every file is in; the pretend computer's own list agrees.
  await expect(page.getByTestId('all-files-in')).toHaveText(ALL_IN, { timeout: 180000 });
  const h3 = (await (await request.get('/test/rented-computer')).json()).files as string[];
  expect(h3.length).toBe(4);
  expect(h3.every((aFile) => aFile.includes('minimax_h3'))).toBeTruthy();
  await expect(page.getByTestId('ready-to-install')).toHaveCount(0);
  await expect(page.getByTestId('btn-install-video-models')).toBeEnabled({ timeout: 30000 });
  await expect(page.getByTestId('text-install-video-gb')).toContainText('0.0 GB will come', { timeout: 30000 });
  // A Wan shot (Video Studio, next test) asks for the Wan files: only then do they come.
  await page.getByTestId('btn-install-wan-models').click();
  await expect(page.getByTestId('all-files-in')).toHaveText(ALL_IN_WITH_WAN, { timeout: 180000 });
  expect((await (await request.get('/test/rented-computer')).json()).files.length).toBe(11);
  await expect(page.getByTestId('btn-install-video-models')).toBeEnabled({ timeout: 30000 });
  await expect(page.getByTestId('text-install-error')).toHaveCount(0);
  await page.screenshot({ path: `${SHOTS}/models-installed.png`, fullPage: true });
});

test('REQ-UI-193 a RunPod computer picked on Video studio lists its models with no other step and films the typed prompt', async ({ page, request }) => {
  test.setTimeout(240000);
  await openSession(page, request);
  await open(page, '/video');
  await page.getByText('Image → Video', { exact: true }).click();
  await pick(page, 'select-comfy-server', SERVER);
  await page.getByTestId('field-video-model').click();
  await expect(page.getByRole('option')).toHaveText([H3, WAN]);
  await page.getByRole('option', { name: H3 }).click();
  const prompt = page.getByTestId('rented-video-prompt').locator('textarea');
  await prompt.pressSequentially('A baker waves from a warm shop.');
  await expect(page.getByTestId('generate-btn')).toBeDisabled();
  await page.getByTestId('rented-spoken-line').locator('textarea').pressSequentially('Fresh bread is ready!');
  await expect(page.getByTestId('generate-btn')).toBeEnabled();
  await page.getByTestId('generate-btn').click();
  await expect(page.getByTestId('timeline-clip').locator('video')).toBeVisible({ timeout: 90000 });
  await page.screenshot({ path: `${SHOTS}/video-h3.png`, fullPage: true });
  await page.getByTestId('btn-export-mp4').click();
  await expect(page.getByTestId('download-mp4').or(page.getByTestId('export-message')).first()).toBeVisible({ timeout: 30000 });

  // Wan takes no spoken line.
  await pick(page, 'field-video-model', WAN);
  await expect(page.getByTestId('rented-spoken-line')).toHaveCount(0);
  await prompt.fill('Rain falls on the sea.');
  await page.getByTestId('generate-btn').click();
  await expect(page.locator('.vid-clip')).toHaveCount(2, { timeout: 90000 });

  const seen = await (await request.get('/test/rented-computer')).json();
  expect(seen.uploads, 'no picture of the creator is sent').toBe(0);
  expect(seen.prompts).toHaveLength(2);
  expect(seen.prompts[0]).toContain('A baker waves from a warm shop.');
  expect(seen.prompts[0]).toContain('Fresh bread is ready!');
  expect(seen.prompts[1]).toContain('Rain falls on the sea.');
  expect(seen.prompts[1]).not.toContain('Fresh bread');

  // The owner's finding of 23 Dec: after leaving and coming back a clip keeps its model's name and its length.
  // Since 30 Dec the length is the one measured in the file, and the pretend computer's file is 2 seconds long. Until the page is left the
  // strip shows the length that was asked for; this way of making clips is parked since 24 Dec, so that stays.
  await open(page, '/image');
  await open(page, '/video');
  await expect(page.locator('.vid-clip')).toHaveCount(2, { timeout: 30000 });
  expect(await page.locator('.vid-clip').allInnerTexts()).toEqual(['clip01 · 2s', 'clip02 · 2s']);
  await expect(page.getByTestId('timeline-clip').or(page.locator('.vid-clip')).first()).not.toContainText('comfy-test');
  await page.screenshot({ path: `${SHOTS}/video-after-return.png`, fullPage: true });
});

// Seen once on 23 Dec 2026: the prompt that was sent ended after "A baker w". Ten times over, as fast as the keys go.
test('REQ-UI-193 the typed prompt is sent whole, ten times', async ({ page, request }) => {
  test.setTimeout(300000);
  await openSession(page, request);
  const sentSoFar = async () => (await (await request.get('/test/rented-computer')).json()).prompts as string[];
  for (let turn = 1; turn <= 10; turn++) {
    await open(page, '/video');
    await page.getByText('Image → Video', { exact: true }).click();
    await pick(page, 'select-comfy-server', SERVER);
    await pick(page, 'field-video-model', H3);
    const text = `A baker waves from a warm shop, turn ${turn} of ten.`;
    const prompt = page.getByTestId('rented-video-prompt').locator('textarea');
    await prompt.pressSequentially(text);
    await page.getByTestId('rented-spoken-line').locator('textarea').pressSequentially('Fresh bread is ready!');
    const shown = await prompt.inputValue();
    const before = (await sentSoFar()).length;
    await page.getByTestId('generate-btn').click();
    await expect.poll(async () => (await sentSoFar()).length, { timeout: 30000 }).toBe(before + 1);
    const sent = JSON.parse((await sentSoFar())[before])['2'].inputs.text as string;
    expect.soft({ shown, sent: sent.slice(sent.indexOf('A baker')) }, `turn ${turn}`).toEqual({ shown: text, sent: text });
    await expect(page.getByTestId('generate-btn')).toBeEnabled({ timeout: 60000 });
  }
});

test('REQ-FN-168 Stop removes the computer and the account check then shows none', async ({ page, request }) => {
  await openSession(page, request);
  await open(page, '/admin/ops');
  await page.getByTestId('btn-runpod-stop').click();
  await expect(page.getByTestId('text-runpod-last')).toContainText('stopped', { timeout: 20000 });
  expect((await (await request.get('/test/rented-computer')).json()).running).toBe(false);
  await page.getByTestId('btn-runpod-check-account').click();
  await expect(page.getByTestId('text-runpod-account')).toContainText('$15.00', { timeout: 20000 });
  await open(page, '/admin/setup/hardware');
  await expect(page.locator('[data-testid^="row-server-"]', { hasText: 'RunPod · NVIDIA RTX A5000' })).toContainText('RunPod · Stopped');
  await page.screenshot({ path: `${SHOTS}/hardware-stopped.png`, fullPage: true });
});

// Jarvis, 24 Dec 2026, fourth paid try: a new computer with no files showed the last computer's "All files are in: 11 of 11" and never
// "Ready to install". The last computer's rows are kept above (every file completed); a new one starts and must not say the files are in.
test('REQ-UI-209 a new rented computer shows Ready to install and never the last computer\'s All files are in', async ({ page, request }) => {
  test.setTimeout(120000);
  await openSession(page, request);
  await open(page, '/admin/ops');
  await page.getByTestId('select-runpod-card').click();
  await page.getByRole('option', { name: /RTX A5000/ }).click();
  await page.getByTestId('btn-runpod-start').click();
  await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 60000 });
  await expect(page.getByTestId('all-files-in')).toHaveCount(0);
  expect((await (await request.get('/test/rented-computer')).json()).files.length).toBe(0);
  await open(page, '/admin/models');
  await pick(page, 'select-install-server', SERVER);
  await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 30000 });
  await expect(page.getByTestId('all-files-in')).toHaveCount(0);
  await expect(page.getByTestId('text-install-video-gb')).toContainText('61.7 GB will come');
  await page.screenshot({ path: `${SHOTS}/new-computer-ready.png`, fullPage: true });
  await open(page, '/admin/ops');
  await page.getByTestId('btn-runpod-stop').click();
  await expect(page.getByTestId('text-runpod-last')).toContainText('stopped', { timeout: 20000 });
});
});

test.describe('the server box', () => {
const LONG = 'RunPod · NVIDIA RTX PRO 6000 Blackwell Server Edition';

test.afterAll(async ({ request }) => {
  await request.post('/test/rented-computer?on=false');
});

test('REQ-UI-193 the ComfyUI server box keeps a long RunPod name on one line inside its column, at both widths, light and dark', async ({ page, request }) => {
  test.setTimeout(300000);
  await request.post('/test/seed/admin-registry');
  await request.post('/test/rented-computer?on=true');
  await openSession(page, request);
  await guardScreenshots(page); // every picture below goes through the secret mask
  await open(page, '/admin/ops');
  await page.getByTestId('select-runpod-card').click();
  await page.getByRole('option', { name: /RTX PRO 6000/ }).click();
  await page.getByTestId('btn-runpod-start').click();
  await expect(page.getByTestId('text-runpod-state')).toContainText('Running', { timeout: 60000 });
  for (const [name, route, box] of [['video', '/video', 'select-comfy-server'], ['image', '/image', 'select-comfy-server'], ['models', '/admin/models', 'select-install-server'],
    ['comfy-import', '/admin/comfy/import', 'select-comfy-server'], ['episodes', '/episodes', 'select-comfy-server']]) {
    for (const width of [1280, 390]) {
      for (const theme of ['light', 'dark'] as const) {
        await page.setViewportSize({ width, height: 900 });
        await page.emulateMedia({ colorScheme: theme });
        await open(page, route);
        // Put the theme on the page as the app's own switch does (a class on the root).
        await page.evaluate((aTheme) => {
          document.documentElement.classList.toggle('dark', aTheme === 'dark');
          document.documentElement.classList.toggle('light', aTheme === 'light');
        }, theme);
        if (name === 'video') await page.getByText('Image → Video', { exact: true }).click();
        const trigger = page.getByTestId(box);
        if (name === 'episodes' && !(await trigger.isVisible())) {
          // Episodes shows the box once its model is the Local one.
          await page.getByText('Pick a video model').or(page.getByTestId('select-episode-model')).first().click();
          await page.getByRole('option', { name: /Local/ }).first().click();
          await page.waitForLoadState('networkidle');
          const look = page.getByTestId('btn-other-ways'); // the servers show once the creator asked for ComfyUI
          if (await look.isVisible()) await look.click();
        }
        await expect(trigger).toBeVisible();
        if (!(await trigger.textContent())!.includes(LONG)) {
          await trigger.click();
          await page.getByRole('option', { name: LONG }).click();
        }
        await expect(trigger).toContainText(LONG);
        await trigger.scrollIntoViewIfNeeded();
        await page.waitForTimeout(300);
        const r = (await trigger.boundingBox())!;
        const clip = { x: Math.max(0, r.x - 12), y: Math.max(0, r.y - 30), width: Math.min(r.width + 24, width - Math.max(0, r.x - 12)), height: r.height + 45 };
        await page.screenshot({ path: `${SHOTS}/box-${name}-${width}-${theme}.png`, clip });
        await page.screenshot({ path: `${SHOTS}/page-${name}-${width}-${theme}.png` });
        const found = await trigger.evaluate((aBox) => {
          const outer = aBox.getBoundingClientRect();
          const walker = document.createTreeWalker(aBox, NodeFilter.SHOW_TEXT);
          const tops = new Set<number>();
          let inside = true;
          for (let node = walker.nextNode(); node; node = walker.nextNode()) {
            if (!node.textContent?.trim()) continue;
            const range = document.createRange();
            range.selectNodeContents(node);
            for (const rect of Array.from(range.getClientRects())) {
              tops.add(Math.round(rect.top));
              if (rect.top < outer.top || rect.bottom > outer.bottom) inside = false;
            }
          }
          // The box and every card around it stay inside the column that holds them, and inside the window.
          let widens = 0;
          for (let at: Element = aBox; at.parentElement && at.parentElement !== document.body; at = at.parentElement) {
            widens = Math.max(widens, Math.round(at.getBoundingClientRect().right - at.parentElement.getBoundingClientRect().right));
          }
          const text = aBox.firstElementChild as HTMLElement;
          const style = getComputedStyle(text);
          const shortened = text.scrollWidth <= text.clientWidth || (style.textOverflow === 'ellipsis' && style.overflowX === 'hidden');
          const arrow = aBox.querySelector('svg')!.getBoundingClientRect();
          return { lines: tops.size, inside, pastItsColumnPx: Math.max(0, widens), shortened, arrowInside: arrow.width > 0 && arrow.right <= outer.right, wideEnough: outer.width >= 180 };
        });
        expect.soft(found, `${name} at ${width} in ${theme}`).toEqual({ lines: 1, inside: true, pastItsColumnPx: 0, shortened: true, arrowInside: true, wideEnough: true });
      }
    }
  }
});
});

test.describe('the money limit', () => {
test.beforeAll(async ({ request }) => {
  await request.post('/test/seed/admin-registry');
  await request.post('/test/rented-computer?on=false');
  expect((await (await request.post('/test/rented-computer?on=true')).json()).problem).toBe('');
});

test.afterAll(async ({ request }) => {
  await request.post('/test/money-limit?dollars=3.00');
  await request.post('/test/rented-computer?on=false');
});

// Jarvis, 24 Dec 2026: the read-only money limit line, and the plan before Start counted with the slowest download seen (120 MB/s). A limit
// smaller than the plan's cost is said plainly and Start stays off, so a try that cannot finish inside its limit is never started.
test('REQ-UI-209 before Start the money limit line, the plan in minutes and dollars, and Start held off when the limit is smaller than the cost', async ({ page, request }) => {
  await openSession(page, request);
  await request.post('/test/money-limit?dollars=0.55');
  await open(page, '/admin/ops');
  await expect(page.getByTestId('text-runpod-money-limit')).toHaveText('Money limit: $0.55. TrStudio stops the computer by itself when it has cost this much.');
  await page.getByTestId('select-runpod-card').click();
  await page.getByRole('option', { name: /RTX A5000/ }).click();
  // The pretend card costs $0.27 an hour: 17.5 minutes is $0.08, inside $0.55.
  await expect(page.getByTestId('text-runpod-plan')).toHaveText('One shot, counted with the slowest download seen (120 MB/s): Start 2.0 min + Install 0.2 min + 61.7 GB of files 8.6 min + the shot up to 6.5 min + Stop 0.2 min = about 17.5 minutes, about $0.08 at $0.27 an hour.');
  await expect(page.getByTestId('text-runpod-plan-over-limit')).toHaveCount(0);
  await expect(page.getByTestId('btn-runpod-start')).toBeEnabled();
  await request.post('/test/money-limit?dollars=0.05');
  await open(page, '/admin/ops');
  await page.getByTestId('select-runpod-card').click();
  await page.getByRole('option', { name: /RTX A5000/ }).click();
  await expect(page.getByTestId('text-runpod-money-limit')).toHaveText('Money limit: $0.05. TrStudio stops the computer by itself when it has cost this much.');
  await expect(page.getByTestId('text-runpod-plan-over-limit')).toHaveText("The money limit ($0.05) is smaller than this try's cost ($0.08): the computer would be stopped before the clip is made. Start stays off until RunPod:MoneyLimitDollars in the settings file is at least $0.08.");
  await expect(page.getByTestId('btn-runpod-start')).toBeDisabled();
  await page.screenshot({ path: `${SHOTS}/ops-plan-over-limit.png`, fullPage: true });
  await request.post('/test/money-limit?dollars=3.00');
  expect((await (await request.get('/test/rented-computer')).json()).running).toBe(false);
});

// Jarvis, 23 Dec 2026: a run passed its money stop by $0.05 because a watcher had to press Stop. The app presses it itself.
test('REQ-UI-209 at the money limit of the settings file the app stops the rented computer by itself and says so in one fixed line', async ({ page, request }) => {
  test.setTimeout(180000);
  await openSession(page, request);
  await running(page, request);
  await open(page, '/admin/ops');
  await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 60000 });
  await expect(page.getByTestId('all-files-in')).toHaveCount(0);
  await expect(page.getByTestId('money-limit')).toHaveCount(0);
  // $0.0001 is passed within seconds at the pretend card's $0.270 an hour; nobody presses Stop.
  await request.post('/test/money-limit?dollars=0.0001');
  await expect(page.getByTestId('money-limit')).toHaveText('Money limit reached ($0.00): the rented computer was stopped.', { timeout: 90000 });
  await expect(page.getByTestId('btn-runpod-stop')).toHaveCount(0);
  expect((await (await request.get('/test/rented-computer')).json()).running).toBe(false);
  await page.screenshot({ path: `${SHOTS}/ops-money-limit.png`, fullPage: true });
});
});
