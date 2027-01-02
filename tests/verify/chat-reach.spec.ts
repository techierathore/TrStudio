import { test, expect, type APIRequestContext, type Page } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
import { choose, cutWords, openSession, optionsOf, settle } from './steps';

// The repairs of 1 January 2027 after the check of the film from a chat (REQ-UI-220, REQ-UI-221, REQ-FN-203), each pressed as the user would press it:
// what is begun in Films stays when another page is opened; what comes from a chat goes online only to the provider chosen in that chat, by a button
// that names it; a choice that could not be saved opens nothing; a provider is asked once for one click, with one instruction.
// Every provider is pretended (tests/TrStudio.TestHost/TestTextModel.cs and TestVenice.cs): what would leave the Mac ends at the test host and is counted.

const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'chat-reach');
const LM = 'LM Studio: Test Words (q4 gguf)';
const PLAIN = 'A brass lamp stands on a wet stone table. Mira lifts it and looks for Dev.';
const SCENES = JSON.stringify({
  title: 'The Lamp', language: 'English', look: { Mira: 'a woman of 34 with a short black bob' },
  scenes: [{ people: ['Mira'], place: 'A wet stone table at night.', action: 'Mira lifts a brass lamp.', lines: [], seconds: 5 }],
});

type Far = { messages: { role: string; content: string }[] };
type Order = { kind: string; body: Record<string, unknown> };
const post = async (request: APIRequestContext, address: string, data?: unknown) => expect((await request.post(address, data === undefined ? undefined : { data })).ok(), address).toBeTruthy();
const far = async (request: APIRequestContext) => (await (await request.get('/test/far-text')).json()) as Far[];
const orders = async (request: APIRequestContext) => (await (await request.get('/test/venice')).json()) as Order[];

async function begin(page: Page, request: APIRequestContext, width: number, theme: string, name: string) {
  await page.setViewportSize({ width, height: 900 });
  await page.emulateMedia({ colorScheme: theme as 'light' | 'dark' });
  await page.addInitScript((dark) => document.addEventListener('DOMContentLoaded', () => document.documentElement.classList.toggle('dark', dark)), theme === 'dark');
  await openSession(page, request, `role=Owner&userId=reach-${name}-${width}-${Date.now()}`);
  for (const seed of ['prompt-studio', 'far-text', 'venice-stand-in?seconds=0']) await post(request, `/test/seed/${seed}`);
  await post(request, '/test/venice');
  await post(request, '/test/outage');
}

/** An entry of the menu; on a narrow window the menu is opened first. The page is not loaded anew, as in the app. */
async function go(page: Page, entry: string, route: string) {
  if ((page.viewportSize()?.width ?? 0) < 768) await page.getByRole('button', { name: /toggle sidebar/i }).first().click();
  await (entry === 'Models' ? page.getByRole('link', { name: 'Models', exact: true }) : page.getByTestId(entry)).click();
  await page.waitForURL((url) => url.pathname === route, { timeout: 30000 });
  await settle(page);
}

const online = async (page: Page, list: string, name: string) => (await optionsOf(page, list)).find((one) => one.includes(name));
const story = (page: Page) => page.getByTestId('cartoon-story').inputValue();

async function chatWith(page: Page, model: string, answer: string) {
  await page.goto('/chat');
  await settle(page);
  await page.getByTestId('chat-new').click();
  await choose(page, 'chat-model', (await online(page, 'chat-model', model))!);
  await page.getByTestId('chat-text').fill('Write a short scene about a lamp');
  await page.getByTestId('chat-send').click();
  await expect(page.getByTestId('chat-assistant')).toContainText(answer.slice(0, 20), { timeout: 30000 });
  await expect(page.getByTestId('chat-stop')).toHaveCount(0);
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
  test.skip((await request.get('/test/far-text')).status() !== 200, 'This host has no pretended text provider.');
});

for (const [width, theme] of [[1280, 'light'], [390, 'dark']] as const) {
  const at = `${width}-${theme}`;

  test(`REQ-UI-220 point 1: a story typed in Films and its changed scenes are there again after Models, until they are cleared, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'stay');
    await post(request, '/test/text-model', { scenes: SCENES });
    await page.goto('/cartoon-reels?look=live');
    await settle(page);
    await page.getByTestId('cartoon-title').fill('My own lamp');
    await page.getByTestId('cartoon-story').fill(PLAIN);
    await page.getByTestId('cartoon-title').click();
    await go(page, 'Models', '/admin/models');
    await page.getByTestId('btn-back-to-studio').click();
    await page.waitForURL((url) => url.pathname === '/cartoon-reels', { timeout: 30000 });
    await settle(page);
    expect(await story(page)).toBe(PLAIN);
    await expect(page.getByTestId('cartoon-title')).toHaveValue('My own lamp');
    await expect(page.getByTestId('film-look')).toHaveValue('live');

    await choose(page, 'film-scenes-model', LM);
    await page.getByTestId('film-scenes-write').click();
    await expect(page.getByTestId('film-step-shots')).toContainText('1 planned', { timeout: 30000 });
    await page.getByTestId('cartoon-story').fill((await story(page)).replace('brass lamp', 'green brass lamp'));
    await page.getByTestId('cartoon-title').click();
    await expect(page.getByTestId('film-step-story')).toHaveText('1 Story · read', { timeout: 15000 });
    await go(page, 'nav-image-studio', '/image');
    await go(page, 'nav-cartoon-reels', '/cartoon-reels');
    expect(await story(page)).toContain('Mira lifts a green brass lamp.');
    await page.getByTestId('film-scenes-swap').click();
    await expect.poll(() => story(page)).toBe(PLAIN);
    await readable(page, `1-stays-${at}`, 'film-clear');

    await page.getByTestId('film-clear').click();
    await expect.poll(() => story(page)).toBe('');
    await go(page, 'nav-image-studio', '/image');
    await go(page, 'nav-cartoon-reels', '/cartoon-reels');
    expect(await story(page)).toBe('');
    await expect(page.getByTestId('cartoon-title')).toHaveValue('');
  });

  test(`REQ-FN-203 points 2, 5 and 6: scenes for a chat's story go only to the provider of that chat, once for one click, with one instruction, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'films');
    await post(request, '/test/text-model', { answer: PLAIN, scenes: 'I am sorry, I can not do that.' });
    await chatWith(page, 'Venice test words', PLAIN);

    // Point 5: an ordinary question goes out with the chat's own instruction or none, never with Prompt Studio's.
    const asked = await far(request);
    expect(asked).toHaveLength(1);
    expect.soft(asked[0].messages.filter((one) => one.role === 'system').length, 'point 5').toBeLessThanOrEqual(1);
    expect.soft(JSON.stringify(asked[0]), 'point 5').not.toContain('generation prompt');
    expect(asked[0].messages.at(-1)).toEqual({ role: 'user', content: 'Write a short scene about a lamp' });

    await page.getByTestId('chat-make-film').click();
    await page.getByTestId('chat-make-live').click();
    await expect(page.getByTestId('film-scenes-write')).toHaveText('Write scenes with Venice test words', { timeout: 30000 });
    expect.soft(await online(page, 'film-scenes-model', 'GPT-4o'), 'point 2').toBeUndefined();
    await expect.soft(page.getByTestId('film-scenes-from-chat'), 'point 2').toContainText('Venice test words, chosen there, or a model on this Mac can write its scenes.');
    await readable(page, `2-films-${at}`, 'film-write-scenes');

    // Point 6: an answer without scenes is not asked for a second time by itself.
    await page.getByTestId('film-scenes-write').click();
    await expect(page.getByTestId('film-scenes-problem')).toContainText('Your story is as it was.', { timeout: 30000 });
    await page.waitForTimeout(1500);
    expect.soft(await far(request), 'point 6').toHaveLength(2);
    await expect(page.getByTestId('film-scenes-write')).toHaveText('Retry with Venice test words');
    await readable(page, `6-once-${at}`, 'film-scenes-problem');
    await post(request, '/test/text-model', { answer: PLAIN, scenes: SCENES, how: 'error' });
    await page.getByTestId('film-scenes-write').click();
    await expect(page.getByTestId('film-scenes-working')).toHaveCount(0, { timeout: 30000 });
    await expect(page.getByTestId('film-scenes-problem')).toBeVisible();
    await page.waitForTimeout(1500);
    await page.waitForTimeout(4000);
    expect(await far(request)).toHaveLength(1);

    await post(request, '/test/text-model', { answer: PLAIN, scenes: SCENES });
    await page.getByTestId('film-scenes-write').click();
    await expect(page.getByTestId('film-step-shots')).toContainText('1 planned', { timeout: 30000 });
    const sent = await far(request);
    expect(sent).toHaveLength(1);
    expect(sent[0].messages.map((one) => one.role)).toEqual(['system', 'user']);
    expect(sent[0].messages[0].content).toMatch(/^You turn a story into the scenes/);
    expect(sent[0].messages[1].content).toContain(PLAIN);

    // The line leads to the chat. Answered on this Mac, its story has no online model to go to.
    await page.getByTestId('film-scenes-swap').click();
    await page.getByTestId('film-scenes-from-chat').getByRole('link').click();
    await page.waitForURL((url) => url.pathname === '/chat', { timeout: 30000 });
    await expect(page.getByTestId('chat-assistant')).toHaveCount(1, { timeout: 30000 });
    await settle(page);
    await choose(page, 'chat-model', LM);
    await page.getByTestId('chat-make-film').click();
    await page.getByTestId('chat-make-live').click();
    await expect(page.getByTestId('film-scenes-write')).toHaveText('Write scenes', { timeout: 30000 });
    for (const name of ['GPT-4o', 'Venice test words']) expect(await online(page, 'film-scenes-model', name), name).toBeUndefined();
    await expect(page.getByTestId('film-scenes-from-chat')).toContainText('a model on this Mac writes its scenes');
  });

  test(`REQ-UI-220 point 3: when the chosen model could not be saved, Films does not open and the chat says why, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'saved');
    await post(request, '/test/text-model', { answer: PLAIN, scenes: SCENES });
    await chatWith(page, 'Test Words (q4', PLAIN);
    await post(request, '/test/outage?path=/api/v1/studio/chat/sessions&method=PUT&seconds=4');
    try {
      await choose(page, 'chat-model', (await online(page, 'chat-model', 'Venice test words'))!);
      await page.getByTestId('chat-make-film').click();
      await page.getByTestId('chat-make-live').click();
      await expect(page.getByTestId('chat-error')).toBeVisible({ timeout: 30000 });
      await page.waitForTimeout(1500);
      expect(new URL(page.url()).pathname).toBe('/chat');
      await readable(page, `3-not-opened-${at}`, 'chat-error');
    } finally {
      await post(request, '/test/outage');
    }
    expect(await far(request)).toHaveLength(0);
  });

  test(`REQ-UI-221 point 4: a description from a chat starts on this Mac, goes online only to that chat's provider by a button with its name, at ${at}`, async ({ page, request }) => {
    await begin(page, request, width, theme, 'studios');
    await post(request, '/test/text-model', { answer: PLAIN });
    await chatWith(page, 'Venice test words', PLAIN);

    await page.getByTestId('chat-make-picture').click();
    await page.waitForURL((url) => url.pathname === '/image', { timeout: 30000 });
    await expect(page.getByTestId('btn-generate')).toBeVisible({ timeout: 30000 });
    await settle(page);
    await expect.soft(page.getByTestId('studio-from-chat'), 'point 4').toContainText('or to Venice, which is chosen in that chat.');
    await expect.soft(page.getByTestId('btn-generate')).toHaveText(/^\s*Generate\s*$/);
    expect(await orders(request)).toHaveLength(0);
    await choose(page, 'field-1', (await online(page, 'field-1', 'Stand-in picture'))!);
    await expect(page.getByTestId('field-prompt')).toHaveValue(PLAIN);
    await expect.soft(page.getByTestId('btn-generate'), 'point 4').toHaveText('Generate with Venice');
    await readable(page, `4-image-${at}`, 'studio-from-chat', 'btn-generate');
    await page.getByTestId('btn-generate').click();
    await expect(page.getByTestId('result-picture').first()).toBeVisible({ timeout: 30000 });
    const pictures = await orders(request);
    expect(pictures.map((one) => one.kind)).toEqual(['picture']);
    expect(String(pictures[0].body.prompt)).toContain('A brass lamp');

    await page.goto('/chat');
    await expect(page.getByTestId('chat-make-video')).toBeVisible({ timeout: 30000 });
    await settle(page);
    await page.getByTestId('chat-make-video').click();
    await page.waitForURL((url) => url.pathname === '/video', { timeout: 30000 });
    await expect(page.getByTestId('studio-from-chat')).toBeVisible({ timeout: 30000 });
    await settle(page);
    await page.getByTestId('btn-paid').click();
    await choose(page, 'field-video-model', (await online(page, 'field-video-model', 'Stand-in clip'))!);
    await expect(page.getByTestId('generate-btn')).toHaveText('Generate from prompt with Venice');
    await expect(page.getByTestId('add-clip')).toHaveText('+ add clip with Venice');
    await readable(page, `4-video-${at}`, 'studio-from-chat', 'generate-btn');
    await page.getByTestId('generate-btn').click();
    await expect.poll(async () => (await orders(request)).length, { timeout: 30000 }).toBe(2);
    expect(String((await orders(request))[1].body.prompt)).toContain('A brass lamp');

    // The same chat answered on this Mac: neither studio offers the provider for these words, and nothing more goes out.
    await page.goto('/chat');
    await expect(page.getByTestId('chat-make-video')).toBeVisible({ timeout: 30000 });
    await settle(page);
    await choose(page, 'chat-model', LM);
    await page.getByTestId('chat-make-picture').click();
    await expect(page.getByTestId('studio-from-chat')).toContainText('it stays on your own computers', { timeout: 30000 });
    await settle(page);
    expect((await optionsOf(page, 'field-1')).filter((name) => name.includes('Venice') || name.includes('Stand-in'))).toEqual([]);
    await page.getByTestId('studio-from-chat').getByRole('link').click();
    await page.waitForURL((url) => url.pathname === '/chat', { timeout: 30000 });
    await expect(page.getByTestId('chat-make-video')).toBeVisible({ timeout: 30000 });
    expect(await orders(request)).toHaveLength(2);

    // What is typed in the studio itself is free, and the button still says who gets it.
    // The studio opens with the last picture's words, so they are still the chat's, until the user writes an own description.
    await go(page, 'nav-image-studio', '/image');
    await expect(page.getByTestId('studio-from-chat')).toBeVisible();
    await page.getByTestId('studio-own-words').click();
    await expect(page.getByTestId('field-prompt')).toHaveValue('');
    await expect(page.getByTestId('studio-from-chat')).toHaveCount(0);
    await choose(page, 'field-1', (await online(page, 'field-1', 'Stand-in picture'))!);
    await page.getByTestId('field-prompt').fill('A red kite');
    await expect(page.getByTestId('btn-generate')).toHaveText('Generate with Venice');
  });
}
