import { test, expect, type BrowserContext, type Page } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import { cutWords, openSession, settle } from './steps';

// REQ-UI-223 (2 January 2027): Make the sheets first. The film draws its sheets and waits for the person's look; no voice, first picture or clip is made
// before the approval, also after the page was opened again. An invented story of two shots. The host needs this Mac's engines as stand-ins
// (start it with --TestHost:Engines=stand-in); a host without them skips these checks and says so.

test.setTimeout(120000);
test.describe.configure({ mode: 'serial' });

const ROOT = path.resolve('tests', '.artifacts', 'verify', 'film-sheets');
const STAMP = Date.now().toString(36);
const TITLE = `Two Cups ${STAMP}`;
// The host keeps every line it ever spoke, so each run has a line of its own.
const LINE = `Both cups are ready for ${STAMP}.`;
const STORY = `Title: ${TITLE}
Language: English
Characters:
Mira: a woman of 34 with a short black bob and a green cardigan

Scene 1
People: Mira
Place: A narrow kitchen at night, one lamp over the table.
Action: Mira puts two cups on the table.
Mira: "${LINE}"

Scene 2
People: Mira
Place: The same place.
Action: Mira looks at the door.
Seconds: 4`;

let context: BrowserContext;
let page: Page;
const errors: string[] = [];

type StandIn = { spoken: { text: string }[]; asked: { task: string; label: string }[] };
const standIn = async () => (await (await context.request.get('/test/stand-in')).json()) as StandIn;
const made = async () => (await standIn()).asked.filter((one) => one.label.startsWith(`${TITLE}:`)).map((one) => one.label.slice(TITLE.length + 2));
const spoken = async () => (await standIn()).spoken.filter((one) => one.text === LINE).length;
const sheets = () => page.getByTestId('film-sheets');

/** Every picture of the sheets is drawn on the screen, not only asked for. */
async function everyPictureIsSeen() {
  await expect(sheets()).toBeVisible({ timeout: 60000 });
  await expect(sheets().locator('img')).toHaveCount(5, { timeout: 30000 });
  await expect.poll(() => sheets().locator('img').evaluateAll((all) => all.every((one) => (one as HTMLImageElement).complete && (one as HTMLImageElement).naturalWidth > 0))).toBe(true);
}

test.beforeAll(async ({ browser }) => {
  fs.mkdirSync(ROOT, { recursive: true });
  context = await browser.newContext({ baseURL: test.info().project.use.baseURL as string, viewport: { width: 1280, height: 1000 } });
  test.skip((await context.request.get('/test/stand-in')).status() !== 200, 'This host has no stand-ins for the engines of this Mac.');
  page = await context.newPage();
  page.on('console', (message) => { if (message.type() === 'error') errors.push(message.text()); });
  guardScreenshots(page);
  await openSession(page, context.request, `role=Creator&userId=sheets-${Date.now().toString(36)}`);
});

test.afterAll(async () => { await context?.close(); });

test('REQ-UI-223 Make the sheets first draws only the sheets and waits, also when the page is opened again', async () => {
  await page.goto('/cartoon-reels');
  await expect(page.getByTestId('cartoon-make')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await page.getByTestId('film-look').selectOption('live');
  await page.getByTestId('cartoon-story').fill(STORY);
  await page.getByTestId('cartoon-title').click();
  await expect(page.getByTestId('film-step-story')).toHaveText('1 Story · read', { timeout: 15000 });
  await expect(page.getByTestId('film-sheets-first')).toHaveText('Make the sheets first');
  await expect(page.getByTestId('film-steps-line')).toContainText('You do not have to approve anything');
  await page.getByTestId('film-sheets-first').click();

  await everyPictureIsSeen();
  await expect(page.getByTestId('film-sheet-character_mira')).toContainText('Mira');
  await expect(page.getByTestId('film-sheet-character_mira')).toContainText('Model: Test Pictures Test');
  await expect(page.getByTestId('film-sheet-character_mira').getByTestId('film-sheet-path')).toContainText('character_mira.png');
  await expect(page.getByTestId('film-steps-line')).toContainText('The sheets wait for your look');
  await expect(page.getByTestId('cartoon-progress')).toContainText('The sheets are ready.');
  expect((await made()).every((label) => /^(character|location)_/.test(label))).toBe(true);
  expect(await spoken()).toBe(0);

  await page.reload();
  await everyPictureIsSeen();
  expect(await spoken()).toBe(0);
});

for (const width of [1280, 390]) {
  for (const theme of ['light', 'dark'] as const) {
    test(`REQ-UI-223 the sheets fit and read well at ${width}, ${theme}`, async () => {
      // The page scrolls inside itself, so the window is made tall enough to show every sheet in one picture.
      await page.setViewportSize({ width, height: width > 400 ? 2400 : 5200 });
      await page.mouse.move(0, 0);
      await page.evaluate((dark) => document.documentElement.classList.toggle('dark', dark), theme === 'dark');
      await everyPictureIsSeen();
      expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
      expect(await cutWords(sheets())).toEqual([]);
      // Large: a view is at least 200 wide, also on a phone.
      for (const box of await sheets().locator('img').evaluateAll((all) => all.map((one) => one.getBoundingClientRect().width))) expect(box).toBeGreaterThan(200);
      await expect(page.getByTestId('film-sheets-use')).toBeEnabled();
      // The colours glide from one look to the other.
      await page.waitForTimeout(500);
      await sheets().screenshot({ path: path.join(ROOT, `sheets-${width}-${theme}.png`) });
      await page.getByTestId('card-cartoon-story').screenshot({ path: path.join(ROOT, `buttons-${width}-${theme}.png`) });
    });
  }
}

test('REQ-UI-223 Make film goes no further than the sheets, one sheet is made again, and the film is made from the approved ones', async () => {
  await page.setViewportSize({ width: 1280, height: 1000 });
  const before = (await made()).length;
  await page.getByTestId('cartoon-make').click();
  // The sheets are all there, so the look comes back at once and nothing new was drawn or spoken.
  await everyPictureIsSeen();
  expect((await made()).length).toBe(before);
  expect(await spoken()).toBe(0);

  const where = (name: string) => page.getByTestId(`film-sheet-${name}`).getByTestId('film-sheet-path').innerText();
  const kitchen = (await sheets().locator('section').nth(1).getAttribute('data-testid'))!.replace('film-sheet-', '');
  const [mira, place] = [await where('character_mira'), await where(kitchen)];
  await page.getByTestId('film-sheet-again-character_mira').click();
  await expect.poll(async () => (await sheets().isVisible()) ? where('character_mira') : mira, { timeout: 60000 }).not.toBe(mira);
  await everyPictureIsSeen();
  expect(await where(kitchen)).toBe(place);
  expect((await made()).length).toBe(before + 3);
  expect(await spoken()).toBe(0);

  await page.getByTestId('film-sheets-use').click();
  await expect(page.getByTestId('card-cartoon-ready')).toBeVisible({ timeout: 90000 });
  await expect(sheets()).toHaveCount(0);
  // Two first pictures, two clips and the tune; no sheet was drawn after the approval.
  const after = (await made()).slice(before + 3);
  expect(after.filter((label) => label.startsWith('scene ')).length).toBe(4);
  expect(after.filter((label) => /^(character|location|prop)_/.test(label))).toEqual([]);
  expect(await spoken()).toBe(1);
  expect(errors.filter((line) => !/favicon|404/.test(line))).toEqual([]);
});
