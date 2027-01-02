import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';
import { execFileSync } from 'child_process';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// REQ-UI-213, REQ-UI-214, REQ-FN-192, REQ-FN-195, REQ-NFR-039 (1 Jan 2027): Realistic people, Films and local Episodes by clicks, with this Mac's
// own engines. The story is an invented one of six shots and about 60 seconds, the second shot silent, two invented adults, made-up voices.
// The test host needs this Mac's engines, real or as stand-ins (GET /test/stand-in); a host without them skips these checks and says so.
// The stand-in for silent shots makes five seconds at most, so the nine-second second shot is made in two parts.

test.use({ channel: 'chrome', launchOptions: { args: ['--disable-audio-output', '--disable-accelerated-video-decode'] } });
test.setTimeout(90000);

const ROOT = path.resolve('tests', '.artifacts', 'verify', 'films-this-mac');
const STORY = fs.readFileSync(path.resolve('tests/verify/fixtures/the-last-tram-six-shots.txt'), 'utf8');
const EPISODE = path.resolve('tests/verify/fixtures/the-last-tram-six-shots.json');
const USER = `films-${Date.now().toString(36)}`;
let context: BrowserContext;
let page: Page;
let errors: string[] = [];

type Asked = { task: string; label: string; version: string; people: string[] };
const standIn = async () => (await (await context.request.get('/test/stand-in')).json()) as { spoken: { text: string; voiceId: string; characterId: string | null }[]; asked: Asked[] };
// The second shot is longer than one clip: the plan names its parts and the words of each, and those are the words the engine gets.
const STOP = 'An empty tram stop at night, one yellow lamp, a wooden bench.';
const WORDS = ['Mira sits down on the bench and pulls her red scarf closer.', 'She breathes out slowly.'];
const parts = (seconds: number, after = '') => `Shot 2 lasts ${seconds} seconds and is made in 2 parts. Each part starts from the last picture of the one before. ${WORDS.map((words, i) => `Shot 2, part ${i + 1}: ${words}${after}`).join(' ')}`;
const engines = (query = '') => context.request.post(`/test/stand-in${query}`);
/** Every connection, name look-up and web request the app began since then; the screens' own calls into the engine stay inside the process and are left out. */
const outside = async (from: number) => ((await (await context.request.get('/test/outside')).json()) as string[]).slice(from).filter((line) => !/RequestStart https? trstudio\.local /.test(line));
const shot = (name: string) => page.screenshot({ path: path.join(ROOT, `${name}.png`), fullPage: true });

async function signIn(user: string) {
  const token = (await (await context.request.post(`/test/session?role=Creator&userId=${user}`)).json()).token;
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  await expect(async () => {
    await page.locator('#devtoken').fill(token);
    await page.locator('#devtoken').press('Tab');
    await expect(page.locator('#devtoken')).toHaveValue(token, { timeout: 2000 });
    // The page may not listen yet when the text goes in; then the button stays off and the text goes in again.
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((u) => !u.pathname.startsWith('/dev/session'), { timeout: 30000 });
  // A library with no model source of its own opens on the set-up page, which has no menu; Gallery has it.
  await page.goto('/gallery');
  await expect(page.getByRole('link', { name: 'Gallery', exact: true }).first()).toBeVisible({ timeout: 30000 });
}

/** Opens Films by its menu link, picks the look and types the story. */
async function story(look: 'live' | 'cartoon', text: string) {
  await page.getByRole('link', { name: 'Films', exact: true }).first().click();
  await expect(page.getByTestId('cartoon-make')).toBeVisible({ timeout: 30000 });
  await page.getByTestId('film-look').selectOption(look);
  await page.getByTestId('cartoon-story').fill(text);
  await page.getByTestId('cartoon-title').click();
  await expect(page.getByTestId('film-step-story')).toHaveText('1 Story · read', { timeout: 15000 });
}

/** Puts Mira and Dev in Characters with a made-up picture each; the cartoon look takes saved Characters. */
async function savesTheCast() {
  for (const name of ['Mira', 'Dev']) {
    const made = await (await context.request.post(`/test/character?name=${name}&look=${encodeURIComponent('a cartoon grown-up with a scarf')}&userId=${USER}`)).json();
    expect((await context.request.post(`/test/character-picture?characterId=${made.characterId}&userId=${USER}`, { data: fs.readFileSync(path.join(ROOT, 'photo-two.png')), headers: { 'content-type': 'image/png' } })).ok()).toBeTruthy();
  }
}

/** Plays the open video a little and gives back its length and size. */
async function plays(scope: ReturnType<Page['getByTestId']>) {
  // The player shows the first picture; one press loads the film and starts it.
  await scope.getByTestId('btn-play-clip').first().click({ timeout: 30000 });
  const video = scope.locator('video').first();
  await expect.poll(() => video.evaluate((v: HTMLVideoElement) => v.readyState), { timeout: 30000 }).toBeGreaterThanOrEqual(2);
  await video.evaluate(async (v: HTMLVideoElement) => { v.muted = true; await v.play(); });
  await expect.poll(() => video.evaluate((v: HTMLVideoElement) => v.currentTime), { timeout: 20000 }).toBeGreaterThan(0.5);
  return video.evaluate((v: HTMLVideoElement) => { v.pause(); return { seconds: v.duration, width: v.videoWidth, height: v.videoHeight }; });
}

/** Opens a signed-in page with the engines all in place; every part below signs in for itself, so the parts can run side by side on hosts of their own. */
function opens() {
  test.beforeAll(async ({ browser }) => {
    errors = [];
    fs.mkdirSync(ROOT, { recursive: true });
    context = await browser.newContext({ baseURL: test.info().project.use.baseURL as string, viewport: { width: 1280, height: 1000 } });
    test.skip((await context.request.get('/test/stand-in')).status() !== 200, 'This host has no engines of this Mac and no stand-ins for them.');
    await engines();
    page = await context.newPage();
    guardScreenshots(page);
    page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
    for (const [name, color] of [['photo-one', 'teal'], ['photo-two', 'olive']]) execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', `testsrc=s=512x512:d=1,drawbox=c=${color}:t=fill:x=60:y=60:w=390:h=390`, '-frames:v', '1', path.join(ROOT, `${name}.png`)]);
    await signIn(USER);
  });

  test.afterAll(async () => { await engines().catch(() => {}); await context?.close(); });
}

async function fitsAPhone(pages: readonly (readonly [string, string])[]) {
  await page.setViewportSize({ width: 390, height: 844 });
  for (const [route, id] of pages) {
    await page.goto(route);
    await expect(page.getByTestId(id)).toBeVisible({ timeout: 30000 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
    await shot(`13-phone${route.replace('/', '-')}`);
  }
  await page.setViewportSize({ width: 1280, height: 1000 });
  expect(errors.filter((e) => !/favicon|404/.test(e))).toEqual([]);
}

test.describe.serial('Part 1, Realistic people and a realistic film on this Mac', () => {
  opens();

  test('REQ-UI-213 the menu opens Realistic people, empty at first, with its two buttons', async () => {
    await page.getByRole('link', { name: 'Realistic people', exact: true }).first().click();
    await expect(page.getByRole('heading', { name: 'Realistic people' })).toBeVisible();
    await expect(page.getByTestId('people-empty')).toContainText('No realistic people yet');
    await expect(page.getByTestId('people-new')).toHaveText('New character');
    await expect(page.getByTestId('people-make-film')).toHaveText('Make realistic film');
    await shot('01-realistic-people-empty');
  });

  test('REQ-FN-192 a realistic person from a photo needs Adult and the agreement; the server refuses it without them', async () => {
    await page.getByTestId('people-new').click();
    await expect(page.getByTestId('choice-look')).toBeVisible({ timeout: 30000 });
    await expect(page.getByTestId('choice-look')).toContainText('Realistic person');
    await shot('02-new-character-words');
    await page.getByTestId('radio-from-photo').click();
    await expect(page.getByTestId('choice-look')).toBeVisible();
    await expect(page.getByTestId('card-photo-consent')).toBeVisible();
    await page.getByTestId('btn-pick-photo').locator('input[type=file]').setInputFiles(path.join(ROOT, 'photo-one.png'));
    await page.getByTestId('field-character-name').fill('Asha');
    const make = page.getByTestId('btn-make-from-photo');
    await expect(make).toBeDisabled();
    await page.getByTestId('photo-adult').check();
    await expect(make).toBeDisabled();
    await page.getByTestId('photo-under-18').check();
    await page.getByTestId('photo-agreed').check();
    await expect(make).toBeDisabled();
    await page.getByTestId('photo-adult').check();
    await expect(make).toBeEnabled();
    await shot('03-new-character-photo');
    await make.click();
    await expect(page.getByTestId('person-1')).toContainText('Asha', { timeout: 30000 });
    await expect(page.getByTestId('person-1-choose')).toBeVisible();
    await shot('04-realistic-people-with-one');
  });

  test('REQ-FN-192 the agreement is taken back in the Bible, the film is refused, and it is given again', async () => {
    await page.getByTestId('person-1-open').click();
    await expect(page.getByTestId('btn-photo-consent-withdraw')).toBeVisible({ timeout: 30000 });
    await shot('05-bible-agreed');
    await page.getByTestId('btn-photo-consent-withdraw').click();
    await expect(page.getByTestId('btn-photo-consent-save')).toBeVisible();
    await page.getByTestId('btn-action-2').click();
    await story('live', STORY.replaceAll('Dev', 'Asha'));
    await expect(page.getByTestId('film-missing')).toContainText('only the cartoon look can be used');
    await expect(page.getByTestId('film-cast-Asha')).toContainText('cartoon look only');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-message')).toContainText('only the cartoon look can be used');
    expect((await standIn()).asked).toHaveLength(0);
    await shot('06-film-refused');
    await page.getByRole('link', { name: 'Realistic people', exact: true }).first().click();
    await page.getByTestId('person-1-consent').click();
    await page.getByTestId('photo-adult').check();
    await page.getByTestId('photo-agreed').check();
    await page.getByTestId('btn-photo-consent-save').click();
    await expect(page.getByTestId('btn-photo-consent-withdraw')).toBeVisible();
    await page.getByTestId('btn-action-2').click();
  });

  test('REQ-UI-214 REQ-FN-195 the six-shot story becomes a playable film of about 60 seconds with realistic people', async () => {
    const from = ((await (await context.request.get('/test/outside')).json()) as string[]).length;
    const before = await standIn();
    await story('live', STORY);
    await expect(page.getByTestId('film-step-shots')).toHaveText('3 Shots · 6 planned');
    await expect(page.getByTestId('film-step-film')).toHaveText('4 Film · about 1 minute');
    await expect(page.getByTestId('film-missing')).toHaveCount(0);
    await expect(page.getByTestId('film-parts')).toHaveText(parts(9));
    await shot('07-film-planned');
    // The picture of the first silent clip jumps, so that part is made once more.
    await engines('?slide=1');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('card-cartoon-ready')).toBeVisible({ timeout: 75000 });
    for (const step of ['story', 'sheets', 'shots', 'film']) await expect(page.getByTestId(`film-step-${step}`)).toHaveText(/read|done|minute|seconds/);
    await expect(page.getByTestId('film-step-shots')).toHaveText('3 Shots · 6 done');
    const facts = await plays(page.getByTestId('cartoon-player'));
    expect(facts.seconds).toBeGreaterThan(56);
    expect(facts.seconds).toBeLessThan(64);
    expect([facts.width, facts.height]).toEqual([1080, 1920]);
    const now = await standIn();
    const asked = now.asked.slice(before.asked.length);
    expect(asked.filter((a) => a.task === 'LipSync')).toHaveLength(5);
    expect(asked.filter((a) => a.task === 'ImageToVideo').map((a) => a.label)).toEqual([1, 1, 2].map((part) => `The Last Tram: scene 2, part ${part} of 2`));
    const spoken = now.spoken.slice(before.spoken.length);
    expect(new Set(spoken.map((s) => s.voiceId)).size).toBe(2);
    expect(spoken.every((s) => s.characterId === null)).toBe(true);
    expect(await outside(from)).toEqual([]);
    await shot('08-film-ready-realistic');
  });

  test('REQ-UI-214 a chosen person comes along from Realistic people and an old film opens again', async () => {
    await page.getByRole('link', { name: 'Realistic people', exact: true }).first().click();
    await page.getByTestId('person-1-choose').check();
    await page.getByTestId('people-make-film').click();
    await expect(page.getByTestId('film-look')).toHaveValue('live', { timeout: 30000 });
    await expect(page.getByTestId('film-cast-chosen')).toContainText('Asha');
    await page.getByRole('button', { name: 'Open The Last Tram' }).click();
    await expect(page.getByTestId('film-step-shots')).toHaveText('3 Shots · 6 done', { timeout: 15000 });
    await plays(page.getByTestId('cartoon-player'));
  });

  test('REQ-UI-213 REQ-UI-214 Realistic people and Films fit a phone', () => fitsAPhone([['/realistic-people', 'people-list'], ['/cartoon-reels', 'film-steps-bar']]));
});

test.describe.serial('Part 2, a cartoon film on this Mac', () => {
  opens();

  test('REQ-FN-195 a missing engine is named before the start, and nothing else is used in its place', async () => {
    await savesTheCast();
    const before = (await standIn()).asked.length;
    await engines('?without=test-moving');
    await story('cartoon', STORY);
    await expect(page.getByTestId('film-missing')).toContainText('Silent shots need a video version that starts from a picture.');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-message')).toContainText('Silent shots need a video version that starts from a picture.');
    await expect(page.getByTestId('cartoon-list')).toContainText('No films yet.');
    // A story in which everyone speaks does not need it.
    await page.getByTestId('cartoon-story').fill(STORY.replace(/Scene 2[\s\S]*?(?=Scene 3)/, ''));
    await expect(page.getByTestId('film-step-shots')).toHaveText('3 Shots · 5 planned');
    await expect(page.getByTestId('film-missing')).toHaveCount(0);
    expect((await standIn()).asked).toHaveLength(before);
    await engines();
  });

  test('REQ-FN-195 with the cartoon look a failed shot is named, and Make film goes on with only that shot', async () => {
    const from = ((await (await context.request.get('/test/outside')).json()) as string[]).length;
    await engines('?fail=scene 2, part 2 of 2');
    await story('cartoon', STORY.replace('The Last Tram', 'The Last Tram, drawn'));
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-failed-scene-2')).toContainText('The engine ran out of memory', { timeout: 75000 });
    await expect(page.getByTestId('film-step-shots')).toHaveText('3 Shots · 5 of 6, 1 not right');
    await shot('09-film-failed-shot');
    const before = await standIn();
    await engines();
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('card-cartoon-ready')).toBeVisible({ timeout: 75000 });
    const now = await standIn();
    expect(now.spoken).toHaveLength(before.spoken.length);
    expect(now.asked.slice(before.asked.length).map((a) => a.task)).toEqual(['ImageToVideo', 'ImageToVideo', 'TextToMusic'].filter((t) => now.asked.slice(before.asked.length).some((a) => a.task === t)));
    const facts = await plays(page.getByTestId('cartoon-player'));
    expect(facts.seconds).toBeGreaterThan(56);
    expect(await outside(from)).toEqual([]);
    await shot('10-film-ready-cartoon');
  });

  test('REQ-FN-195 one shot is made again and the others are kept', async () => {
    const before = await standIn();
    await page.getByTestId('cartoon-wrong-scene').selectOption('3');
    await page.getByTestId('cartoon-wrong-text').fill('the lamp is off');
    await page.getByTestId('cartoon-redo').click();
    await expect.poll(async () => (await standIn()).asked.slice(before.asked.length).map((a) => a.task), { timeout: 60000 }).toEqual(['ImageToImage', 'LipSync']);
    await expect(page.getByTestId('card-cartoon-making')).toHaveCount(0, { timeout: 60000 });
    await plays(page.getByTestId('cartoon-player'));
  });
});

for (const [part, look] of [['Part 3', 'live'], ['Part 4', 'cartoon']] as const) {
  test.describe.serial(`${part}, an episode on this Mac, ${look}`, () => {
    opens();

    test(`REQ-UI-214 REQ-FN-195 Episodes on this Mac, ${look}: the same steps, a failed shot, going on, and a playable episode`, async () => {
      if (look === 'cartoon') await savesTheCast();
      const from = ((await (await context.request.get('/test/outside')).json()) as string[]).length;
      await page.getByRole('link', { name: 'Episodes', exact: true }).first().click();
      await expect(page.getByTestId('btn-make-episode')).toBeVisible({ timeout: 30000 });
      await expect(page.getByTestId('select-episode-talking')).toContainText('This Mac', { timeout: 15000 });
      await page.getByTestId('film-look').selectOption(look);
      await page.getByTestId('btn-pick-file').locator('input[type=file]').setInputFiles(EPISODE);
      await expect(page.getByTestId('film-step-shots')).toHaveText('3 Shots · 6 planned', { timeout: 15000 });
      await expect(page.getByTestId('btn-make-episode')).toBeEnabled({ timeout: 15000 });
      await expect(page.getByTestId('film-parts')).toHaveText(parts(10, ` ${STOP}`));
      await shot(`11-episode-planned-${look}`);
      // Without the engine for silent shots the plan names it, and Make episode starts nothing.
      const none = (await standIn()).asked.length;
      await engines('?without=test-moving');
      await page.getByTestId('film-look').selectOption(look === 'live' ? 'cartoon' : 'live');
      await page.getByTestId('film-look').selectOption(look);
      await expect(page.getByTestId('film-missing')).toContainText('Silent shots need a video version that starts from a picture.', { timeout: 15000 });
      await expect(page.getByTestId('btn-make-episode')).toBeDisabled();
      expect((await standIn()).asked).toHaveLength(none);
      await engines();
      await page.getByTestId('film-look').selectOption(look === 'live' ? 'cartoon' : 'live');
      await page.getByTestId('film-look').selectOption(look);
      await expect(page.getByTestId('film-missing')).toHaveCount(0, { timeout: 15000 });
      await expect(page.getByTestId('btn-make-episode')).toBeEnabled({ timeout: 15000 });
      await engines('?fail=shot 2, part 2 of 2');
      await page.getByTestId('btn-make-episode').click();
      await expect(page.getByTestId('film-step-shots')).toHaveText('3 Shots · 5 of 6, 1 not right', { timeout: 75000 });
      await expect(page.getByTestId('badge-run-state').first()).toHaveText('Done', { timeout: 60000 });
      await expect(page.getByTestId('card-episode-run-1').first()).toContainText('The engine ran out of memory');
      const before = await standIn();
      await engines('?slide=1');
      await expect(page.getByTestId('btn-make-episode')).toBeEnabled({ timeout: 30000 });
      await page.getByTestId('btn-make-episode').click();
      await expect(page.getByTestId('card-episode-run-1').first()).not.toContainText('ran out of memory', { timeout: 60000 });
      await expect(page.getByTestId('badge-run-state').first()).toHaveText('Done', { timeout: 120000 });
      const now = await standIn();
      expect(now.asked.slice(before.asked.length).map((a) => `${a.task} ${a.label.slice(-11)}`)).toEqual([1, 1, 2].map((part) => `ImageToVideo part ${part} of 2`));
      expect(now.spoken).toHaveLength(before.spoken.length);
      const facts = await plays(page.getByTestId('card-episode-run-1').first());
      expect(facts.seconds).toBeGreaterThan(50);
      expect(await outside(from)).toEqual([]);
      await shot(`12-episode-ready-${look}`);
    });

    test('REQ-UI-214 Episodes fits a phone', () => fitsAPhone([['/episodes', 'film-steps-bar']]));
  });
}
