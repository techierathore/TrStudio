import { test, expect, type APIRequestContext, type Page } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
import { choose, cutWords, openSession, optionsOf, settle } from './steps';

// The last repairs of 1 January 2027 before the installation, each pressed as the user would press it: a film whose story came from a chat is made on
// this Mac only; no story in Films is replaced without a way back (REQ-UI-220); what stood in a studio at the click is what is sent (REQ-UI-221).
// Every provider is pretended (tests/TrStudio.TestHost/TestTextModel.cs and TestVenice.cs): what would leave the Mac ends at the test host and is kept there.

const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'kept-and-sent');
const LM = 'LM Studio: Test Words (q4 gguf)';
const TYPED = 'A lamp stands on a wet stone table.';
const CHAT = 'Mira waits at the stop. Dev brings her a cup of tea.';
const DOT = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');

type Order = { kind: string; body: Record<string, unknown> };
const post = async (request: APIRequestContext, address: string, data?: unknown) => expect((await request.post(address, data === undefined ? undefined : { data })).ok(), address).toBeTruthy();
const orders = async (request: APIRequestContext) => (await (await request.get('/test/venice')).json()) as Order[];
const story = (page: Page) => page.getByTestId('cartoon-story').inputValue();
const aside = (page: Page, words: string) => page.getByTestId('film-aside').filter({ hasText: words.slice(0, 12) });

async function begin(page: Page, request: APIRequestContext, width: number, theme: string, name: string) {
  await page.setViewportSize({ width, height: 900 });
  await page.emulateMedia({ colorScheme: theme as 'light' | 'dark' });
  await page.addInitScript((dark) => document.addEventListener('DOMContentLoaded', () => document.documentElement.classList.toggle('dark', dark)), theme === 'dark');
  await openSession(page, request, `role=Owner&userId=kept-${name}-${width}-${Date.now()}`);
  for (const seed of ['prompt-studio', 'venice-stand-in?seconds=0']) await post(request, `/test/seed/${seed}`);
  await post(request, '/test/text-model', { answer: CHAT });
  await post(request, '/test/venice');
  await post(request, '/test/outage');
}

/** An entry of the menu; on a narrow window the menu is opened first. The page is not loaded anew, as in the app. */
async function go(page: Page, entry: string, route: string) {
  if ((page.viewportSize()?.width ?? 0) < 768) await page.getByRole('button', { name: /toggle sidebar/i }).first().click();
  await page.getByTestId(entry).click();
  await page.waitForURL((url) => url.pathname === route, { timeout: 30000 });
  await settle(page);
}

/** Asks in a new chat on this Mac and opens its answer in Films. */
async function filmOfAChat(page: Page) {
  await go(page, 'nav-chat', '/chat');
  await page.getByTestId('chat-new').click();
  await choose(page, 'chat-model', LM);
  await page.getByTestId('chat-text').fill('Write a short story');
  await page.getByTestId('chat-send').click();
  await expect(page.getByTestId('chat-assistant')).toContainText('Mira waits', { timeout: 30000 });
  await expect(page.getByTestId('chat-stop')).toHaveCount(0);
  await page.getByTestId('chat-make-film').click();
  await page.getByTestId('chat-make-live').click();
  await page.waitForURL((url) => url.pathname === '/cartoon-reels', { timeout: 30000 });
  await settle(page);
  await expect.poll(() => story(page)).toBe(CHAT);
}

async function readable(page: Page, name: string, ...ids: string[]) {
  for (const id of ids) {
    await page.getByTestId(id).first().scrollIntoViewIfNeeded();
    expect(await cutWords(page.getByTestId(id).first()), id).toEqual([]);
  }
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
  await page.screenshot({ path: path.join(SHOTS, `${name}.png`) });
}

test.setTimeout(150000);
test.beforeAll(async ({ request }) => {
  fs.mkdirSync(SHOTS, { recursive: true });
  test.skip((await request.get('/test/text-model')).status() !== 200, 'This host has no pretended text model.');
});

for (const [width, theme] of [[1280, 'light'], [390, 'dark']] as const) {
  const at = `${width}-${theme}`;

  test(`REQ-UI-220 a film from a chat is made on this Mac: the rented computer cannot be chosen while the story is the chat's, and one line says why, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'here');
    await page.goto('/cartoon-reels?look=live');
    await settle(page);
    const on = page.getByTestId('cartoon-shots-on');
    const rented = on.locator('option[value=rented]');
    await expect(rented).toBeEnabled();
    await expect(page.getByTestId('cartoon-only-here')).toHaveCount(0);
    await on.selectOption('rented');
    await expect(page.getByTestId('cartoon-rented-note')).toBeVisible();

    // The rented computer was chosen before: with the chat's story the page goes back to This Mac.
    await filmOfAChat(page);
    await expect(rented).toBeDisabled();
    await expect(page.getByTestId('cartoon-only-here')).toHaveText('This story came from a chat, so its film is made on this Mac. A rented computer cannot be used for it.');
    await expect(page.getByTestId('cartoon-rented-note')).toHaveCount(0);
    await expect(on).not.toHaveValue('rented');
    await readable(page, `1-only-here-${at}`, 'cartoon-only-here', 'film-from-chat');

    await page.getByTestId('film-clear').click();
    await expect(page.getByTestId('cartoon-only-here')).toHaveCount(0);
    await expect(rented).toBeEnabled();
  });

  test(`REQ-UI-220 a typed story, then a chat's story, then Clear: both can be brought back, and one goes only when it is thrown away, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'aside');
    await page.goto('/cartoon-reels?look=live');
    await settle(page);
    await page.getByTestId('cartoon-story').fill(TYPED);
    await page.getByTestId('cartoon-title').click();
    await filmOfAChat(page);
    await expect(aside(page, TYPED)).toHaveCount(1);
    await page.getByTestId('film-clear').click();
    await expect.poll(() => story(page)).toBe('');
    await expect(aside(page, CHAT)).toHaveCount(1);
    await expect(aside(page, TYPED)).toHaveCount(1);
    await readable(page, `5-both-kept-${at}`, 'film-aside');

    await aside(page, TYPED).getByTestId('film-bring-back').click();
    await expect.poll(() => story(page)).toBe(TYPED);
    await expect(page.getByTestId('film-from-chat')).toHaveCount(0);
    await aside(page, CHAT).getByTestId('film-bring-back').click();
    await expect.poll(() => story(page)).toBe(CHAT);
    await expect(page.getByTestId('film-from-chat')).toBeVisible();

    // Another page and back: the chat's story stands there, the typed one is still kept.
    await go(page, 'nav-image-studio', '/image');
    await go(page, 'nav-cartoon-reels', '/cartoon-reels');
    await expect.poll(() => story(page)).toBe(CHAT);
    await expect(aside(page, TYPED)).toHaveCount(1);
    await aside(page, TYPED).getByTestId('film-aside-remove').click();
    await expect(page.getByTestId('film-aside')).toHaveCount(0);
    await expect.poll(() => story(page)).toBe(CHAT);
  });

  test(`REQ-UI-221 Image studio sends what stood there at the click: words changed right after it are for the next picture, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'image');
    await page.goto('/image');
    await settle(page);
    await choose(page, 'field-1', (await optionsOf(page, 'field-1')).find((name) => name.includes('Stand-in picture'))!);
    await page.getByTestId('field-prompt').fill('A red kite over the roof');
    await expect(page.getByTestId('btn-generate')).toHaveText('Generate with Venice');
    await page.getByTestId('btn-generate').click();
    await page.getByTestId('field-prompt').fill('A letter that is private');
    await expect(page.getByTestId('result-picture').first()).toBeVisible({ timeout: 30000 });
    const sent = await orders(request);
    expect(sent).toHaveLength(1);
    expect(String(sent[0].body.prompt)).toContain('A red kite over the roof');
    expect(JSON.stringify(sent[0].body)).not.toContain('private');
    await expect(page.getByTestId('field-prompt')).toHaveValue('A letter that is private');
    await readable(page, `6-image-${at}`, 'btn-generate');
  });

  test(`REQ-UI-221 Video studio sends what stood there at the click, also while its picture is still going up, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'video');
    await page.goto('/video');
    await settle(page);
    await page.getByTestId('btn-image-video').click();
    await page.getByTestId('btn-paid').click();
    await choose(page, 'field-video-model', (await optionsOf(page, 'field-video-model')).find((name) => name.includes('Stand-in moving picture'))!);
    await page.getByTestId('first-frame-upload').locator('input[type=file]').setInputFiles({ name: 'start.png', mimeType: 'image/png', buffer: DOT });
    await choose(page, 'duration-select', '5s');
    await expect(page.getByTestId('generate-btn')).toHaveText('Generate from frame with Venice');
    await post(request, '/test/outage?path=/api/v1/video/frames&seconds=5&passes=true');
    try {
      await page.getByTestId('generate-btn').click();
      await choose(page, 'duration-select', '30s');
      expect(await orders(request), 'the picture is still going up').toHaveLength(0);
      await expect.poll(async () => (await orders(request)).length, { timeout: 30000 }).toBe(1);
    } finally {
      await post(request, '/test/outage');
    }
    const [sent] = await orders(request);
    expect(sent.kind).toBe('clip');
    expect(sent.body.duration).toBe('5s');
    await expect(page.getByTestId('duration-select')).toContainText('30s');
    await readable(page, `6-video-${at}`, 'generate-btn');
  });
}
