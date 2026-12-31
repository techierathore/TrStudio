import { test, expect, Page, APIRequestContext } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// Jarvis, 23 Dec 2026, after the run "reels on the rented card": the video models came to the rented computer at 0.1 MB/s.
// REQ-UI-207: the Hugging Face key box beside the RunPod key. REQ-UI-208: the true size and speed of each file, one plain line when a
// file comes slower than 2 MB/s for two minutes, and the cost in sight. Against the test host's pretend computer in its slow mode
// (tests/TrStudio.TestHost/TestRentedComputer.cs): nothing is rented, and the key typed here is not a real one.
test.use({ actionTimeout: 20000 });

const SERVER = /^RunPod · NVIDIA RTX A5000/;
const SHOTS = 'tests/.artifacts/rented-downloads-fix/Delivery/screens';
// The fixed line of the rented computer's screens (TrStudio.Models.Contracts.RentedLines).
const READY = "Ready to install: the rented computer's ComfyUI answers.";

async function openSession(page: Page, request: APIRequestContext) {
  await guardScreenshots(page);
  const response = await request.post('/test/session?role=Owner&userId=rented-downloads-spec');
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

test.describe('downloads on the rented computer', () => {
  test.describe.configure({ mode: 'serial' });

  test.beforeAll(async ({ request }) => {
    await request.post('/test/seed/admin-registry');
    await request.post('/test/rented-computer?on=false');
    const on = await request.post('/test/rented-computer?on=true&slow=true');
    expect((await on.json()).problem).toBe('');
  });

  test.afterAll(async ({ request }) => {
    await request.post('/test/rented-computer?on=false');
  });

  test('REQ-UI-207 the Hugging Face key box sits beside the RunPod key, keeps nothing Hugging Face does not know, and never shows a key', async ({ page, request }) => {
    await openSession(page, request);
    await open(page, '/admin/ops');
    const row = page.getByTestId('row-huggingface-key');
    await expect(row).toBeVisible();
    const box = page.getByTestId('input-huggingface-key');
    await expect(box).toHaveAttribute('type', 'password');
    await expect(box).toHaveAttribute('placeholder', /Hugging Face key \(optional\)/);
    // Beside the RunPod key: the two rows follow each other in the computer card.
    const runPod = await page.getByTestId('row-runpod-key').boundingBox();
    const huggingFace = await row.boundingBox();
    expect(huggingFace!.y - (runPod!.y + runPod!.height)).toBeLessThan(40);
    await box.fill('hf_NotARealKeyForThisTest');
    await page.getByTestId('btn-huggingface-key-save').click();
    await expect(page.getByTestId('text-huggingface-key')).toContainText(/Nothing was saved|was not saved/, { timeout: 30000 });
    await expect(box).toHaveValue('');
    await expect(page.getByTestId('text-huggingface-key')).not.toContainText('hf_NotARealKeyForThisTest');
    await expect(box).toHaveAttribute('placeholder', /Hugging Face key \(optional\)/);
    await page.screenshot({ path: `${SHOTS}/web-01-huggingface-box.png`, fullPage: true });

    // The pretend computer for the next test.
    await page.getByTestId('select-runpod-card').click();
    await page.getByRole('option', { name: /RTX A5000/ }).click();
    await page.getByTestId('btn-runpod-start').click();
    // Jarvis, 23 Dec 2026: wait on the one fixed line, never on other words of the screen.
    await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 60000 });
  });

  test('REQ-UI-208 a file slower than 2 MB/s for two minutes says so in one line with the speed, the cost stays in sight, a waiting file says Waiting', async ({ page, request }) => {
    test.setTimeout(330000);
    await openSession(page, request);
    // Run alone (a verify of this row only), the computer the test above starts is not there: start it here.
    if (!(await (await request.get('/test/rented-computer')).json()).running) {
      await open(page, '/admin/ops');
      await page.getByTestId('select-runpod-card').click();
      await page.getByRole('option', { name: /RTX A5000/ }).click();
      await page.getByTestId('btn-runpod-start').click();
      await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 60000 });
    }
    await open(page, '/admin/models');
    await page.getByTestId('select-install-server').click();
    await page.getByRole('option', { name: SERVER }).click();
    await expect(page.getByTestId('ready-to-install')).toHaveText(READY, { timeout: 30000 });
    await page.getByTestId('btn-install-video-models').click();
    await expect(page.getByTestId('btn-install-video-models')).toBeDisabled({ timeout: 20000 });
    await expect(page.getByTestId('ready-to-install')).toHaveCount(0, { timeout: 20000 });
    await expect(page.getByTestId('all-files-in')).toHaveCount(0);
    const queue = page.getByTestId('card-install-queue');
    await expect(queue).toContainText('Waiting', { timeout: 20000 });
    await expect(queue).not.toContainText(/100%/);
    await expect(page.getByTestId('text-install-cost')).toContainText(/Rented computer · \$0\.270 an hour · ran \d+:\d\d · \$[\d.]+ so far/, { timeout: 30000 });
    await expect(queue).toContainText(/\d\.\d MB\/s/, { timeout: 30000 });
    await page.screenshot({ path: `${SHOTS}/web-02-queue-waiting-and-speed.png`, fullPage: true });

    const slow = page.getByTestId('text-install-error').filter({ hasText: 'Slow download:' });
    await expect(slow).toHaveCount(1, { timeout: 240000 });
    await expect(slow).toContainText(/Slow download: 0\.\d MB\/s for over 2 minutes\./);
    await expect(page.getByTestId('text-install-cost')).toBeVisible();
    // The file that comes is first in the queue, so its slow line sits just under the cost line.
    const first = await queue.locator('.q-item').first().textContent();
    expect(first).toContain('Slow download:');
    await slow.scrollIntoViewIfNeeded();
    await queue.screenshot({ path: `${SHOTS}/web-03-slow-line.png` });
  });
});
