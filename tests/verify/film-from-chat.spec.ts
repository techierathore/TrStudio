import { test, expect, type APIRequestContext, type Page } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
import { choose, cutWords, openSession, optionsOf, settle } from './steps';

// REQ-UI-220, REQ-UI-221, REQ-FN-203 (1 January 2027): a film, a clip or a picture out of a chat, and scenes for a plain story in Films.
// The text model is pretended (tests/TrStudio.TestHost/TestTextModel.cs, on the host's own loopback port), and so are this Mac's engines. What a real
// model writes is not proved here. The words in Films are compared with the words in the chat, and with what the pretended model was sent.

const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'film-from-chat');
const LM = 'LM Studio: Test Words (q4 gguf)';
const SIX = fs.readFileSync(path.resolve('tests/verify/fixtures/the-last-tram-six-shots.txt'), 'utf8').trim();
const HINDI = 'मीरा रात को खाली ट्राम स्टॉप पर बैठी है। देव दो कप चाय लेकर आता है और कहता है, “तुम हर बार देर से आती हो।”\n\nमीरा हँसती है। वह कुछ नहीं कहती।';
const SCENES = {
  title: 'आख़िरी ट्राम', language: 'Hindi', look: { मीरा: 'a woman of 34 with a short black bob', देव: 'a man of 41 with round glasses' },
  scenes: [
    { people: ['देव', 'मीरा'], place: 'An empty tram stop at night.', action: 'Dev brings two cups of tea.', lines: [['देव', 'तुम हर बार देर से आती हो।']] },
    { people: ['मीरा'], place: 'The same tram stop.', action: 'Mira laughs and says nothing.', lines: [], seconds: 5 },
  ],
};

type Sent = { model: string; messages: { role: string; content: string | { type: string; text?: string }[] }[] };
const says = async (request: APIRequestContext, data: Record<string, unknown>) => expect((await request.post('/test/text-model', { data })).ok()).toBeTruthy();
const sent = async (request: APIRequestContext) => (await (await request.get('/test/text-model')).json()) as Sent[];
const words = (content: Sent['messages'][0]['content']) => (typeof content === 'string' ? content : content.map((part) => part.text ?? '').join(''));
/** Pictures, clips and voices that were asked for since the host began. */
const made = async (request: APIRequestContext) => {
  const all = await (await request.get('/test/stand-in')).json();
  return all.asked.length + all.spoken.length;
};
/** What the app began to reach outside this Mac; its own calls stay in the process, and the pretended model is on this host. */
const outside = async (request: APIRequestContext) => ((await (await request.get('/test/outside')).json()) as string[]).filter((line) => !/RequestStart https? trstudio\.local /.test(line) && !/127[.,]0[.,]0[.,]1/.test(line));

async function look(page: Page, width: number, theme: string) {
  await page.setViewportSize({ width, height: 900 });
  await page.emulateMedia({ colorScheme: theme as 'light' | 'dark' });
  await page.addInitScript((dark) => document.addEventListener('DOMContentLoaded', () => document.documentElement.classList.toggle('dark', dark)), theme === 'dark');
}

async function fits(page: Page, ...ids: string[]) {
  for (const id of ids) expect(await cutWords(page.getByTestId(id).first()), id).toEqual([]);
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
}

async function shot(page: Page, name: string, id?: string) {
  if (id) await page.getByTestId(id).first().scrollIntoViewIfNeeded();
  await page.screenshot({ path: path.join(SHOTS, `${name}.png`) });
}

async function newChat(page: Page) {
  await page.goto('/chat');
  await settle(page);
  await page.getByTestId('chat-new').click();
  await choose(page, 'chat-model', LM);
}

async function ask(page: Page, text: string, answers: number) {
  await page.getByTestId('chat-text').fill(text);
  await page.getByTestId('chat-send').click();
  await expect(page.getByTestId('chat-assistant')).toHaveCount(answers, { timeout: 30000 });
  await expect(page.getByTestId('chat-stop')).toHaveCount(0);
}

const story = (page: Page) => page.getByTestId('cartoon-story').inputValue();

/** The messages of the chat the page shows, as they stand there. */
const shown = (page: Page) => page.locator('[data-testid=chat-user] .chat-text, [data-testid=chat-assistant] .chat-text').evaluateAll((all) => all.map((one) => one.textContent ?? ''));

test.setTimeout(180000);
test.beforeAll(async ({ request }) => {
  fs.mkdirSync(SHOTS, { recursive: true });
  test.skip((await request.get('/test/text-model')).status() !== 200, 'This host has no pretended text model.');
});

for (const width of [1280, 390]) {
  for (const theme of ['light', 'dark']) {
    const at = `${width}-${theme}`;

    test(`REQ-UI-220 REQ-UI-221 REQ-FN-203 a Hindi answer and its picture become a film, a clip and a picture, at ${width}, ${theme}`, async ({ page, request }) => {
      await look(page, width, theme);
      await openSession(page, request, `role=Creator&userId=chat-film-${at}-${Date.now()}`);
      await says(request, { answer: HINDI, scenes: `Here are the scenes:\n\`\`\`json\n${JSON.stringify(SCENES)}\n\`\`\`` });
      const before = { made: await made(request), outside: (await outside(request)).length };

      await newChat(page);
      await page.getByTestId('chat-picture-file').setInputFiles({ name: 'stop.png', mimeType: 'image/png', buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64') });
      await expect(page.getByTestId('chat-attached')).toBeVisible({ timeout: 30000 });
      await ask(page, 'इस तस्वीर पर एक छोटी कहानी लिखो', 1);
      expect(await shown(page)).toEqual(['इस तस्वीर पर एक छोटी कहानी लिखो', HINDI]);
      await fits(page, 'chat-make');
      await shot(page, `1-answer-${at}`, 'chat-make');

      // Point 1: the look is asked first; nothing is typed twice.
      await page.getByTestId('chat-make-film').click();
      await expect(page.getByTestId('chat-make-live')).toHaveText('Realistic people');
      await expect(page.getByTestId('chat-make-cartoon')).toHaveText('Cartoon');
      await fits(page, 'chat-make');
      await shot(page, `1-look-${at}`, 'chat-make');
      await page.getByTestId('chat-make-live').click();
      await page.waitForURL((url) => url.pathname === '/cartoon-reels', { timeout: 30000 });
      await expect(page.getByTestId('film-scenes-write')).toHaveText('Write scenes', { timeout: 30000 });
      expect(await story(page)).toBe(HINDI);
      await expect(page.getByTestId('film-look')).toHaveValue('live');
      await expect(page.getByTestId('film-scenes-model')).toContainText('Test Words');
      await expect(page.getByTestId('film-step-story')).toHaveText('1 Story · becomes scenes first');
      await expect(page.getByTestId('film-missing')).toHaveCount(0);

      // Point 4: where the story came from.
      await expect(page.getByTestId('film-from-chat')).toContainText('इस तस्वीर पर');
      await fits(page, 'film-write-scenes', 'film-from-chat');
      await shot(page, `2-films-${at}`, 'film-write-scenes');
      expect(await sent(request)).toHaveLength(1);

      // Point 2 and 5: the chat's own model writes the scenes, once, from the words as they are.
      await page.getByTestId('film-scenes-write').click();
      await expect(page.getByTestId('film-step-shots')).toContainText('2 planned', { timeout: 30000 });
      expect(await story(page)).toBe('Title: आख़िरी ट्राम\nLanguage: Hindi\nमीरा: a woman of 34 with a short black bob\nदेव: a man of 41 with round glasses\n\nScene 1\nPeople: देव, मीरा\nPlace: An empty tram stop at night.\nAction: Dev brings two cups of tea.\nदेव: "तुम हर बार देर से आती हो।"\n\nScene 2\nPeople: मीरा\nPlace: The same tram stop.\nAction: Mira laughs and says nothing.\nSeconds: 5');
      const asked = await sent(request);
      expect(asked).toHaveLength(2);
      expect(asked[1].model).toBe('test-words');
      expect(words(asked[1].messages[1].content)).toContain(HINDI);
      await shot(page, `3-scenes-${at}`, 'cartoon-story');

      // The scenes can be changed before anything is made, and the words from before are still there.
      await page.getByTestId('cartoon-story').fill((await story(page)).replace('two cups of tea', 'two cups of hot tea'));
      await page.getByTestId('cartoon-title').click();
      await expect(page.getByTestId('film-step-story')).toHaveText('1 Story · read', { timeout: 15000 });
      await page.getByTestId('film-scenes-swap').click();
      await expect.poll(() => story(page)).toBe(HINDI);
      await page.getByTestId('film-scenes-swap').click();
      await expect.poll(() => story(page)).toContain('two cups of hot tea');
      await expect(page.getByTestId('card-cartoon-making')).toHaveCount(0);

      // The link leads back, and the chat is as it was.
      await page.getByTestId('film-from-chat').getByRole('link').click();
      await page.waitForURL((url) => url.pathname === '/chat', { timeout: 30000 });
      await expect(page.getByTestId('chat-assistant')).toHaveCount(1, { timeout: 30000 });
      expect(await shown(page)).toEqual(['इस तस्वीर पर एक छोटी कहानी लिखो', HINDI]);

      // Point 3: the studios get a short description and the picture; nothing starts.
      for (const [button, route, role, work] of [['chat-make-video', '/video', 'firstframe', 'Start from a picture'], ['chat-make-picture', '/image', 'reference', 'Edit with words']]) {
        await page.goto('/chat');
        await expect(page.getByTestId(button)).toBeVisible({ timeout: 30000 });
        await settle(page);
        await page.getByTestId(button).click();
        await page.waitForURL((url) => url.pathname === route, { timeout: 30000 });
        await expect(page.getByTestId(`local-input-${role}`)).toContainText('the picture from the chat', { timeout: 30000 });
        await expect(page.getByTestId('local-chat-picture')).toHaveText('The picture from the chat is given here. Nothing was started.');
        await expect(page.getByTestId('local-prompt').locator('textarea')).toHaveValue('मीरा रात को खाली ट्राम स्टॉप पर बैठी है। देव दो कप चाय लेकर आता है और कहता है, “तुम हर बार देर से आती हो।” मीरा हँसती है। वह कुछ नहीं कहती।');
        await expect(page.getByTestId('card-local-version').getByRole('button', { name: work })).toHaveAttribute('aria-pressed', 'true');
        // The picture was added by hand, so the rule for real people still asks who is in it.
        await expect(page.getByTestId('local-person')).toBeVisible();
        await fits(page, 'local-chat-picture');
        await settle(page);
        await shot(page, `4-${route.slice(1)}-${at}`, 'local-chat-picture');
      }

      expect(await sent(request)).toHaveLength(2);
      expect(await made(request)).toBe(before.made);
      expect((await outside(request)).slice(before.outside)).toEqual([]);
    });

    test(`REQ-UI-220 an English answer with scenes is used as it is, and marked messages become one story, at ${width}, ${theme}`, async ({ page, request }) => {
      await look(page, width, theme);
      await openSession(page, request, `role=Creator&userId=chat-scenes-${at}-${Date.now()}`);
      await says(request, { answer: SIX, scenes: JSON.stringify(SCENES) });
      await newChat(page);
      await ask(page, 'Write the last tram in six shots', 1);
      await page.getByTestId('chat-make-film').click();
      await page.getByTestId('chat-make-live').click();
      await expect(page.getByTestId('film-step-story')).toHaveText('1 Story · read', { timeout: 30000 });
      expect(await story(page)).toBe(SIX);
      await expect(page.getByTestId('film-write-scenes')).toHaveCount(0);
      expect(await sent(request)).toHaveLength(1);

      await page.getByTestId('film-from-chat').getByRole('link').click();
      await expect(page.getByTestId('chat-assistant')).toHaveCount(1, { timeout: 30000 });
      await settle(page);
      await says(request, { answer: 'Dev waits for her on the bridge.', scenes: JSON.stringify(SCENES) });
      await ask(page, 'What happens next?', 2);
      await page.getByTestId('chat-film').click();
      await expect(page.getByTestId('chat-film-count')).toHaveText('4 of 4 messages are marked.');
      await page.getByTestId('chat-mark').nth(1).uncheck();
      await page.getByTestId('chat-mark').nth(0).uncheck();
      await expect(page.getByTestId('chat-film-count')).toHaveText('2 of 4 messages are marked.');
      await fits(page, 'chat-film-marks');
      await shot(page, `5-marked-${at}`, 'chat-film-marks');
      await page.getByTestId('chat-film-cartoon').click();
      await expect(page.getByTestId('film-look')).toHaveValue('cartoon', { timeout: 30000 });
      expect(await story(page)).toBe('[Chat · You]\nWhat happens next?\n\n[Chat · Answer]\nDev waits for her on the bridge.');
      expect(await sent(request)).toHaveLength(1);
    });

    test(`REQ-FN-203 a typed story on This Mac waits for the button, a failure keeps it, and Retry works, at ${width}, ${theme}`, async ({ page, request }) => {
      await look(page, width, theme);
      await openSession(page, request, `role=Creator&userId=typed-${at}-${Date.now()}`);
      expect((await request.post('/test/seed/prompt-studio')).ok()).toBeTruthy();
      await says(request, { scenes: JSON.stringify(SCENES), how: 'error' });
      const before = (await outside(request)).length;
      const typed = 'Mira waits for a tram that never comes. Dev brings her tea.';

      await page.goto('/cartoon-reels?look=live');
      await settle(page);
      await page.getByTestId('cartoon-story').fill(typed);
      await page.getByTestId('cartoon-title').click();
      await expect(page.getByTestId('film-scenes-write')).toBeDisabled({ timeout: 30000 });
      await expect(page.getByTestId('film-missing')).toHaveCount(0);
      await expect(page.getByTestId('film-from-chat')).toHaveCount(0);
      expect(await sent(request)).toHaveLength(0);

      // A provider on the internet is named on the button. It is not pressed here.
      const far = (await optionsOf(page, 'film-scenes-model')).find((name) => name.includes('GPT-4o'))!;
      await choose(page, 'film-scenes-model', far);
      await expect(page.getByTestId('film-scenes-write')).toHaveText(/^Write scenes with .*GPT-4o/);
      await expect(page.getByTestId('film-scenes-line')).toContainText('They leave this Mac.');
      await fits(page, 'film-write-scenes');
      await shot(page, `6-named-${at}`, 'film-write-scenes');

      await choose(page, 'film-scenes-model', LM);
      await expect(page.getByTestId('film-scenes-write')).toHaveText('Write scenes');
      await page.getByTestId('film-scenes-write').click();
      await expect(page.getByTestId('film-scenes-problem')).toContainText('LM Studio could not answer with test-words (500).', { timeout: 30000 });
      await expect(page.getByTestId('film-scenes-problem')).toContainText('Your story is as it was.');
      await fits(page, 'film-write-scenes');
      await shot(page, `7-failed-${at}`, 'film-scenes-problem');
      expect(await story(page)).toBe(typed);

      await says(request, { scenes: JSON.stringify(SCENES), how: 'hang' });
      await expect(page.getByTestId('film-scenes-write')).toHaveText('Retry');
      await page.getByTestId('film-scenes-write').click();
      await expect(page.getByTestId('film-scenes-working')).toBeVisible();
      await expect(page.getByTestId('cartoon-make')).toBeDisabled();
      await page.getByTestId('film-scenes-stop').click();
      await expect(page.getByTestId('film-scenes-problem')).toContainText('Stopped.');
      expect(await story(page)).toBe(typed);

      await says(request, { scenes: JSON.stringify(SCENES) });
      await page.getByTestId('film-scenes-write').click();
      await expect(page.getByTestId('film-step-shots')).toContainText('2 planned', { timeout: 30000 });
      expect(words((await sent(request))[0].messages[1].content)).toContain(typed);
      expect((await outside(request)).slice(before)).toEqual([]);
    });

    test(`REQ-UI-220 REQ-FN-203 a very long chat is taken whole, is not sent to a model without room, and nothing is left out, at ${width}, ${theme}`, async ({ page, request }) => {
      await look(page, width, theme);
      await openSession(page, request, `role=Creator&userId=long-${at}-${Date.now()}`);
      await says(request, { scenes: JSON.stringify(SCENES), context: 4096 });
      const lines = Array.from({ length: 160 }, (_, i) => (i % 2 === 0 ? `Question ${i + 1}: what does Mira do now?` : `Answer ${i + 1}: मीरा नदी के किनारे चलती है। She counts the lamps, number ${i + 1}, and waits for Dev. ${'The water is quiet. '.repeat(6).trim()}`));
      const mapping: Record<string, unknown> = { root: { id: 'root', message: null, parent: null, children: ['m0'] } };
      lines.forEach((text, i) => {
        mapping[`m${i}`] = { id: `m${i}`, parent: i === 0 ? 'root' : `m${i - 1}`, children: i + 1 < lines.length ? [`m${i + 1}`] : [], message: { author: { role: i % 2 === 0 ? 'user' : 'assistant' }, create_time: 1700000000 + i, content: { content_type: 'text', parts: [text] } } };
      });
      await page.goto('/chat');
      await settle(page);
      await page.getByTestId('chat-tab-files').click();
      await page.getByTestId('chat-import-file').setInputFiles({ name: 'conversations.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify([{ title: 'A long evening', create_time: 1700000000, current_node: `m${lines.length - 1}`, mapping }])) });
      await expect(page.getByTestId('chat-import-result')).toContainText('160 messages', { timeout: 30000 });
      if ((await page.getByTestId('chat-assistant').count()) === 0) await page.getByTestId('chat-open').filter({ hasText: 'A long evening' }).first().click();
      await expect(page.getByTestId('chat-assistant')).toHaveCount(80, { timeout: 30000 });

      await page.getByTestId('chat-film').click();
      await expect(page.getByTestId('chat-film-count')).toHaveText('160 of 160 messages are marked.');
      await page.getByTestId('chat-film-live').click();
      await expect(page.getByTestId('film-write-scenes')).toBeVisible({ timeout: 30000 });
      const whole = lines.map((text, i) => `[Chat · ${i % 2 === 0 ? 'You' : 'Answer'}]\n${text}`).join('\n\n');
      expect(await story(page)).toBe(whole);

      await choose(page, 'film-scenes-model', LM);
      await page.getByTestId('film-scenes-write').click();
      await expect(page.getByTestId('film-scenes-problem')).toContainText('This is too long for Test Words: it has room for 4,096 tokens', { timeout: 30000 });
      await expect(page.getByTestId('film-scenes-problem')).toContainText('Nothing was sent and nothing was left out.');
      await fits(page, 'film-write-scenes');
      await shot(page, `8-too-long-${at}`, 'film-scenes-problem');
      expect(await sent(request)).toHaveLength(0);
      expect(await story(page)).toBe(whole);

      await says(request, { scenes: JSON.stringify(SCENES), context: 262144 });
      await page.getByTestId('film-scenes-look').click();
      await page.getByTestId('film-scenes-write').click();
      await expect(page.getByTestId('film-step-shots')).toContainText('2 planned', { timeout: 30000 });
      const asked = await sent(request);
      expect(asked).toHaveLength(1);
      expect(words(asked[0].messages[1].content)).toContain(whole);
    });
  }
}

for (const width of [1280, 390]) {
  for (const theme of ['light', 'dark']) {
    const at = `${width}-${theme}`;

    test(`REQ-FN-200 one provider key that cannot be unlocked stops only that provider, in Chat and in Films, at ${width}, ${theme}`, async ({ page, request }) => {
      const locked = 'A stored provider key could not be unlocked on this computer. Enter the key again on Registry & providers.';
      await look(page, width, theme);
      await openSession(page, request, `role=Creator&userId=locked-${at}-${Date.now()}`);
      expect((await request.post('/test/seed/prompt-studio')).ok()).toBeTruthy();
      await says(request, { answer: 'Good morning.', scenes: JSON.stringify(SCENES) });
      try {
        expect((await request.post('/test/provider-key?provider=gpt-4o-chat&locked=true')).ok()).toBeTruthy();

        // The list still has everyone; the one with the locked key says what to do, and LM Studio answers.
        await newChat(page);
        const far = (await optionsOf(page, 'chat-model')).find((name) => name.includes('GPT-4o'))!;
        await choose(page, 'chat-model', far);
        await expect(page.getByTestId('chat-model-line')).toHaveText(locked);
        await fits(page, 'chat-model-line');
        await shot(page, `10-locked-${at}`, 'chat-model-line');
        await choose(page, 'chat-model', LM);
        await ask(page, 'Hello', 1);
        await expect(page.getByTestId('chat-assistant')).toContainText('Good morning.');

        await page.goto('/cartoon-reels?look=live');
        await settle(page);
        await page.getByTestId('cartoon-story').fill('Mira waits for a tram that never comes.');
        await page.getByTestId('cartoon-title').click();
        await choose(page, 'film-scenes-model', far);
        await expect(page.getByTestId('film-scenes-line')).toHaveText(locked);
        await choose(page, 'film-scenes-model', LM);
        await page.getByTestId('film-scenes-write').click();
        await expect(page.getByTestId('film-step-shots')).toContainText('2 planned', { timeout: 30000 });
      } finally {
        expect((await request.post('/test/provider-key?provider=gpt-4o-chat&locked=false')).ok()).toBeTruthy();
      }

      // The key entered again: the same provider can be chosen without a word of trouble.
      await newChat(page);
      await choose(page, 'chat-model', (await optionsOf(page, 'chat-model')).find((name) => name.includes('GPT-4o'))!);
      await expect(page.getByTestId('chat-model-line')).not.toContainText('unlocked');
    });
  }
}

test('REQ-UI-216 the message box of Chat is inside the window, also when the window is low', async ({ page, request }) => {
  await openSession(page, request, `role=Creator&userId=box-${Date.now()}`);
  for (const size of [{ width: 1920, height: 960 }, { width: 1440, height: 800 }, { width: 1280, height: 800 }, { width: 1280, height: 720 }]) {
    await page.setViewportSize(size);
    await page.goto('/chat');
    await settle(page);
    const box = (await page.getByTestId('chat-send').boundingBox())!;
    expect(box.y + box.height, `${size.width} by ${size.height}`).toBeLessThanOrEqual(size.height);
    await shot(page, `9-box-${size.width}x${size.height}`);
  }
});
