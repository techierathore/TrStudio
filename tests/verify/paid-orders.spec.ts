import { test, expect, type APIRequestContext, type Page } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
import { choose, cutWords, openSession, optionsOf, settle } from './steps';

// REQ-NFR-007 (1 January 2027): TrStudio places a paid order once for one click. When nothing came back, the studio says that the provider may already
// have charged, and 'Fetch the same order' and 'Place a new paid order' are two different buttons. Venice is pretended (TestVenice.cs) and counts orders.

const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'paid-orders');
const post = async (request: APIRequestContext, address: string) => expect((await request.post(address)).ok(), address).toBeTruthy();
const orders = async (request: APIRequestContext) => ((await (await request.get('/test/venice')).json()) as { kind: string }[]).map((one) => one.kind);

async function begin(page: Page, request: APIRequestContext, width: number, theme: string, name: string) {
  await page.setViewportSize({ width, height: 900 });
  await page.emulateMedia({ colorScheme: theme as 'light' | 'dark' });
  await page.addInitScript((dark) => document.addEventListener('DOMContentLoaded', () => document.documentElement.classList.toggle('dark', dark)), theme === 'dark');
  await openSession(page, request, `role=Creator&userId=paid-${name}-${width}-${Date.now()}`);
  await post(request, '/test/seed/venice-stand-in?seconds=0');
}

async function notice(page: Page, name: string) {
  const box = page.getByTestId('paid-order');
  await expect(box).toHaveCount(1, { timeout: 60000 });
  await expect(box).toContainText('Venice may already have charged for this order');
  await box.scrollIntoViewIfNeeded();
  expect(await cutWords(box)).toEqual([]);
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
  await page.screenshot({ path: path.join(SHOTS, `${name}.png`) });
}

test.setTimeout(180000);
test.beforeAll(() => fs.mkdirSync(SHOTS, { recursive: true }));
test.afterEach(async ({ request }) => post(request, '/test/venice'));

for (const [width, theme] of [[1280, 'light'], [390, 'dark']] as const) {
  const at = `${width}-${theme}`;

  test(`REQ-NFR-007 a picture whose answer was lost is ordered once; a second order is the user's own click, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'picture');
    await post(request, '/test/venice?how=lost');
    await page.goto('/image');
    await settle(page);
    await choose(page, 'field-1', (await optionsOf(page, 'field-1')).find((name) => name.includes('Stand-in picture'))!);
    await page.getByTestId('field-prompt').fill('A brass lamp on a wet table');
    await page.getByTestId('btn-generate').click();
    await notice(page, `picture-${at}`);
    await expect(page.getByTestId('btn-fetch-order')).toHaveCount(0);
    await expect(page.getByTestId('paid-order-what')).toContainText('A brass lamp on a wet table');
    await page.waitForTimeout(8000);
    expect(await orders(request)).toEqual(['picture']);

    await post(request, '/test/venice?keep=true');
    await page.getByTestId('btn-new-order').click();
    await expect(page.getByTestId('result-picture').first()).toBeVisible({ timeout: 30000 });
    await expect(page.getByTestId('paid-order')).toHaveCount(0);
    expect(await orders(request)).toEqual(['picture', 'picture']);
  });

  test(`REQ-NFR-007 a clip that could not be fetched keeps its order, also after another page; fetching it never orders again, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'clip');
    await post(request, '/test/venice?how=fetch');
    await page.goto('/video');
    await settle(page);
    await page.getByTestId('video-studio').getByRole('radio', { name: /text/i }).first().click();
    await page.getByTestId('btn-paid').click();
    await choose(page, 'field-video-model', (await optionsOf(page, 'field-video-model')).find((name) => name.includes('Stand-in clip'))!);
    await page.getByTestId('generate-btn').click();
    await notice(page, `clip-${at}`);
    expect(await orders(request)).toEqual(['clip']);

    // Still down: the click asks again and orders nothing. Then from a page that was opened anew.
    await page.getByTestId('btn-fetch-order').click();
    await expect(page.getByTestId('generate-btn')).toContainText('Rendering', { timeout: 15000 });
    await expect(page.getByTestId('btn-fetch-order')).toBeVisible({ timeout: 60000 });
    expect(await orders(request)).toEqual(['clip']);
    await page.goto('/image');
    await settle(page);
    await expect(page.getByTestId('paid-order')).toHaveCount(0);
    await post(request, '/test/venice?keep=true');
    await page.goto('/video');
    await expect(page.getByTestId('btn-fetch-order')).toBeVisible({ timeout: 30000 });
    await settle(page);
    await page.getByTestId('btn-fetch-order').click();
    await expect(page.getByTestId('paid-order')).toHaveCount(0, { timeout: 30000 });
    await expect(page.getByTestId('add-clip')).toHaveText(/^\+ add/, { timeout: 30000 });
    await expect(page.getByTestId('generate-btn')).not.toContainText('Rendering', { timeout: 60000 });
    await page.waitForTimeout(3000);
    await expect(page.getByTestId('paid-order')).toHaveCount(0);
    expect(await orders(request)).toEqual(['clip']);
  });
}
