import { test, expect, Page } from '@playwright/test';
import { spawn, ChildProcess } from 'child_process';
import * as fs from 'fs';
import * as path from 'path';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// Owner findings of 31 Dec 2026, points 1 to 3, and their two reviews the same day (REQ-UI-212, REQ-UI-030): the voice consent on Character library's Voice sample card, and the check before a
// film is made, through the app's own screens with a made-up adult and a made-up child. The check starts its own background test host on a new,
// empty data folder, so it can also close it and open it again. TechieRag is a stand-in: a request that passed the safety check ends in one
// line, so no model is looked for, fetched or loaded. Headless; no window.

const PORT = 5187;
const BASE = `http://localhost:${PORT}`;
const ROOT = path.resolve(__dirname, '..', '..');
const HOST = path.join(ROOT, 'tests/.artifacts/build/bin/TrStudio.TestHost/debug/TrStudio.TestHost.dll');
const WORK = path.join(ROOT, 'tests/.artifacts/tmp/voice-consent');
const DATA = path.join(WORK, 'data');
const SHOTS = path.join(WORK, 'screens');
const PICTURE = path.join(ROOT, 'tests/assets/sample-media/sample-a.png');
const VOICE = path.join(ROOT, 'tests/assets/sample-media/sample-voice.wav');

const ADULT_WORDS = 'This person agreed that I use their voice';
const PARENT_WORDS = 'I am the parent or guardian and agree';
const PASSED = 'the safety check let this through';

let host: ChildProcess | undefined;

async function openApp() {
  const log = fs.openSync(path.join(WORK, 'host.log'), 'a');
  host = spawn('dotnet', [HOST, '--urls', BASE, '--contentRoot', path.join(ROOT, 'tests/TrStudio.TestHost'), `--TestHost:DataFolder=${DATA}`, '--TestHost:TechieRag=stand-in-ready'],
    { cwd: ROOT, stdio: ['ignore', log, log] });
  for (let i = 0; i < 120; i++) {
    try { if ((await fetch(BASE + '/')).status < 500) return; } catch { /* not up yet */ }
    await new Promise((r) => setTimeout(r, 500));
  }
  throw new Error('the test host did not start; see ' + path.join(WORK, 'host.log'));
}

async function closeApp() {
  const gone = new Promise((r) => host?.once('exit', r));
  if (host?.kill('SIGTERM')) await gone;
  host = undefined;
}

async function post(route: string, query: Record<string, string>, data?: Buffer) {
  const answer = await fetch(`${BASE}${route}?${new URLSearchParams(query)}`, { method: 'POST', body: data ? new Uint8Array(data) : undefined });
  expect(answer.ok, route).toBeTruthy();
  return answer;
}

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(500);
}

async function signIn(page: Page, user: string) {
  const { token } = await (await post('/test/session', { role: 'Owner', userId: user })).json();
  await page.goto(BASE + '/dev/session');
  await settle(page);
  const field = page.locator('#devtoken');
  await expect(async () => {
    await field.fill(token);
    await field.press('Tab');
    await expect(field).toHaveValue(token, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 30000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

/** New Character, "A picture as it is": a photo of a real person with a voice clip, as the owner adds one. */
async function addPerson(page: Page, name: string, look: string) {
  await page.goto(BASE + '/avatar/characters');
  await settle(page);
  await page.getByTestId('btn-new-character').click();
  await page.getByTestId('radio-as-is').click();
  await page.getByTestId('field-character-name').fill(name);
  await page.getByTestId('field-character-name').press('Tab');
  await page.getByTestId('field-as-is-look').fill(look);
  await page.getByTestId('field-as-is-look').press('Tab');
  await page.getByTestId('btn-pick-picture').locator('input').setInputFiles(PICTURE);
  await expect(page.getByTestId('text-picture-name')).toContainText('sample-a.png');
  await page.getByTestId('check-real-person-photo').click();
  await page.getByTestId('btn-pick-voice').locator('input').setInputFiles(VOICE);
  await expect(page.getByTestId('text-voice-name')).toContainText('sample-voice.wav');
  await page.getByTestId('btn-add-as-is').click();
  await expect(page.getByTestId('card-1')).toContainText(name, { timeout: 30000 });
}

/** Opens Character library again and the character's Bible, as after closing the page. */
async function openCard(page: Page) {
  await page.goto(BASE + '/avatar/characters');
  await settle(page);
  await page.getByTestId('btn-bible-character-1').click();
  await expect(page.getByTestId('card-voice-sample')).toBeVisible({ timeout: 30000 });
  await settle(page);
}

async function shot(page: Page, name: string) {
  await page.getByTestId('card-voice-sample').scrollIntoViewIfNeeded();
  await page.screenshot({ path: path.join(SHOTS, name + '.png') });
}

/** Voice studio's Clone a voice card, down to its button. */
async function cloneShot(page: Page, name: string) {
  await clone(page).scrollIntoViewIfNeeded();
  await page.screenshot({ path: path.join(SHOTS, name + '.png') });
}

/** Adult or Under 18 on the Voice sample card; the card then shows the words that belong to it. */
async function choose(page: Page, choice: 'age-adult' | 'age-under-18', words: string) {
  await page.getByTestId(choice).click();
  await expect(page.getByTestId('voice-consent')).toContainText(words);
  await expect(page.getByTestId(choice)).toBeChecked();
}

/** The bytes of a made-up recording; another `tail` is another recording, whatever its file is called. */
const recording = (tail: number) => Buffer.concat([fs.readFileSync(VOICE), Buffer.alloc(tail)]);

/** Asks for a clone of this person's recording without recording a consent first; true when it is refused. */
async function cloneRefused(userId: string, name: string, tail: number): Promise<boolean> {
  return (await (await post('/test/clone', { userId, name }, recording(tail))).json()).blocked;
}

const clone = (page: Page) => page.getByTestId('btn-create-clone-blocked-until-c');
const tick = (page: Page) => page.getByTestId('field-this-is-a-synthetic-char');

async function openVoiceStudio(page: Page) {
  await page.goto(BASE + '/voice');
  await settle(page);
}

/** Voice studio, Clone a voice: a recording with this name. */
async function attach(page: Page, name: string, tail: number) {
  await page.getByTestId('voice-clone-upload').locator('input[type=file]').setInputFiles({ name, mimeType: 'audio/wav', buffer: recording(tail) });
  await expect(page.getByText('Attached: ' + name)).toBeVisible();
  await expect(page.getByTestId('select-clone-voice-of')).toBeEnabled();
}

/** Whose voice it is, the tick, and Create clone. */
async function createClone(page: Page, person: string) {
  await page.getByTestId('select-clone-voice-of').selectOption({ label: person });
  await tick(page).click();
  await clone(page).click();
  await expect(page.getByText('Attached:')).toHaveCount(0);
}

async function give(page: Page) {
  await page.getByTestId('check-voice-consent').check();
  await page.getByTestId('btn-save-voice-consent').click();
  await expect(page.getByTestId('text-voice-consent-given')).toBeVisible();
}

/** REQ-FN-192: this person is from a photo, so they are shown realistically only with the agreement to exactly that photo; the card must be open. */
async function agreesToPhoto(page: Page) {
  await page.getByTestId('photo-adult').check();
  await page.getByTestId('photo-agreed').check();
  await page.getByTestId('btn-photo-consent-save').click();
  await expect(page.getByTestId('btn-photo-consent-withdraw')).toBeVisible();
}

/** Avatar studio, This Mac (TechieRag), Render: the line the screen ends with. */
async function makeFilm(page: Page): Promise<string> {
  await page.goto(BASE + '/avatar');
  await settle(page);
  await page.getByTestId('btn-techierag').click();
  await page.getByTestId('field-2').fill('Namaste, this is a test.');
  await page.getByTestId('field-2').press('Tab');
  await page.getByTestId('btn-render').click();
  await expect(page.getByTestId('render-message')).toBeVisible({ timeout: 30000 });
  return (await page.getByTestId('render-message').innerText()).trim();
}

test.describe.configure({ mode: 'serial' });

test.beforeEach(async ({ page }) => { await guardScreenshots(page); });

test.beforeAll(async () => {
  test.skip(!fs.existsSync(HOST), 'the test host is not built: dotnet build tests/TrStudio.TestHost --artifacts-path tests/.artifacts/build');
  fs.rmSync(WORK, { recursive: true, force: true });
  fs.mkdirSync(SHOTS, { recursive: true });
  await openApp();
});

test.afterAll(async () => { await closeApp(); });

test('REQ-UI-212 a made-up adult and a made-up child: the card asks for the choice first, then shows its own words, and the choice stays when the look is saved', async ({ page }) => {
  await signIn(page, 'words-adult');
  await addPerson(page, 'Test Tara', 'a made-up woman of about forty, a green sari');
  await openCard(page);
  await expect(page.getByTestId('age-not-chosen')).toBeChecked();
  await expect(page.getByTestId('text-voice-choose-first')).toBeVisible();
  await expect(page.getByTestId('check-voice-consent')).toHaveCount(0);
  await expect(page.getByTestId('btn-save-voice-consent')).toHaveCount(0);
  await expect(page.getByTestId('voice-consent')).not.toContainText(ADULT_WORDS);
  await expect(page.getByTestId('voice-consent')).not.toContainText('parent');
  await shot(page, '1-not-chosen-yet');
  await choose(page, 'age-adult', ADULT_WORDS);
  await expect(page.getByTestId('voice-consent')).not.toContainText('parent');
  await shot(page, '1-adult-card');

  await signIn(page, 'words-child');
  await addPerson(page, 'Test Chintu', 'a made-up boy of about seven, a blue shirt');
  await openCard(page);
  await choose(page, 'age-under-18', PARENT_WORDS);
  await expect(page.getByTestId('voice-consent')).not.toContainText(ADULT_WORDS);
  await shot(page, '1-child-card');
  await give(page);
  await page.getByTestId('field-character-look').fill('a made-up boy of about seven, a red shirt');
  await page.getByTestId('field-character-look').press('Tab');
  await page.getByTestId('btn-save-look').click();
  await settle(page);
  await openCard(page);
  await expect(page.getByTestId('field-character-look')).toHaveValue(/red shirt/);
  await expect(page.getByTestId('age-under-18')).toBeChecked();
  await expect(page.getByTestId('text-voice-consent-given')).toBeVisible();

  // The other choice: the parent's consent no longer counts, and the adult's words are asked for.
  await choose(page, 'age-adult', ADULT_WORDS);
  await expect(page.getByTestId('text-voice-consent-given')).toHaveCount(0);
  await shot(page, '1-choice-changed-asks-again');
});

test('REQ-UI-212 a consent taken back is not shown as given and opens no film and no clone, also with a newer consent for another recording of the same file name, and after the app was closed and opened again', async ({ page }) => {
  const user = 'taken-back';
  await signIn(page, user);
  await addPerson(page, 'Test Tara', 'a made-up woman of about forty, a green sari');
  await post('/test/consent', { userId: user, subject: 'Test Tara', kind: 'face', granted: 'true' });

  // While nothing is chosen no film is made with the recording, no clone can be asked for, and both screens say what to do.
  expect(await makeFilm(page)).toContain('Choose Adult and record that this person agreed to this photo');
  await openVoiceStudio(page);
  await attach(page, 'test-tara.wav', 0);
  await expect(clone(page)).toBeDisabled();
  await page.getByTestId('select-clone-voice-of').selectOption({ label: 'Test Tara' });
  await expect(page.getByTestId('text-clone-choose-age')).toContainText('First choose Adult or Under 18');
  await expect(tick(page)).toBeDisabled();
  await expect(clone(page)).toBeDisabled();
  await cloneShot(page, '4-clone-not-chosen-yet');
  expect(await cloneRefused(user, 'Test Tara', 0)).toBe(true);
  await openCard(page);
  await choose(page, 'age-adult', ADULT_WORDS);
  // The name-wide agreement recorded above does not stand for the photo; the one on the card does.
  expect(await makeFilm(page)).toContain('agreed to this photo');
  await openCard(page);
  await agreesToPhoto(page);
  await expect(page.getByTestId('text-voice-consent-given')).toHaveCount(0);

  // A consent as it was recorded before, under the file name only: history, it gives nothing.
  await post('/test/consent', { userId: user, subject: 'test-tara', kind: 'voice-studio', granted: 'true' });
  expect(await cloneRefused(user, 'Test Tara', 0)).toBe(true);
  expect(await makeFilm(page)).toContain('nothing was made');

  // Another recording in the first one's place, also one with the same name, takes the person and the tick away.
  await openVoiceStudio(page);
  await attach(page, 'test-tara.wav', 2);
  for (const next of ['another.wav', 'another.wav', 'test-tara.wav']) {
    await page.getByTestId('select-clone-voice-of').selectOption({ label: 'Test Tara' });
    await tick(page).click();
    await expect(clone(page)).toBeEnabled();
    await attach(page, next, 0);
    await expect(clone(page)).toBeDisabled();
    await expect(tick(page)).toBeDisabled();
    await expect(page.getByTestId('select-clone-voice-of')).toHaveValue('');
  }
  await cloneShot(page, '4-replaced-recording-no-tick');

  // Recording A: a clone and a film with the consent, then Withdraw on the card ends both.
  await createClone(page, 'Test Tara');
  expect(await cloneRefused(user, 'Test Tara', 0)).toBe(false);
  await openCard(page);
  await give(page);
  expect(await makeFilm(page)).toContain(PASSED);
  await openCard(page);
  await page.getByTestId('btn-withdraw-voice-consent').click();
  await expect(page.getByTestId('btn-save-voice-consent')).toBeVisible();
  expect(await cloneRefused(user, 'Test Tara', 0)).toBe(true);

  // Recording B with the same file name and its own consent: B is allowed, A stays refused, and no film uses the card's recording.
  await openVoiceStudio(page);
  await attach(page, 'test-tara.wav', 2);
  await createClone(page, 'Test Tara');
  expect(await cloneRefused(user, 'Test Tara', 2)).toBe(false);
  expect(await cloneRefused(user, 'Test Tara', 0)).toBe(true);
  expect(await makeFilm(page)).toContain('nothing was made');
  await openCard(page);
  await expect(page.getByTestId('btn-save-voice-consent')).toBeVisible();
  await expect(page.getByTestId('text-voice-consent-given')).toHaveCount(0);

  await closeApp();
  await openApp();
  await signIn(page, user);
  await openCard(page);
  await expect(page.getByTestId('btn-save-voice-consent')).toBeVisible();
  await expect(page.getByTestId('text-voice-consent-given')).toHaveCount(0);
  await shot(page, '2-taken-back-after-reopening');
  const refused = await makeFilm(page);
  expect(refused).toContain("Test Tara's voice");
  expect(refused).toContain('nothing was made');

  // Given again on the card, then taken back under the file name: the other way round.
  await openCard(page);
  await give(page);
  expect(await makeFilm(page)).toContain(PASSED);
  await post('/test/consent', { userId: user, subject: 'test-tara', kind: 'voice-studio', granted: 'false' });
  await openCard(page);
  await expect(page.getByTestId('btn-save-voice-consent')).toBeVisible();
  await expect(page.getByTestId('text-voice-consent-given')).toHaveCount(0);
  expect(await makeFilm(page)).toContain('nothing was made');
  expect(await cloneRefused(user, 'Test Tara', 2)).toBe(true);
});

test('REQ-UI-030 Clone a voice: a character under 18 has the parent\'s words, and someone who is not a character gets a consent for that recording only', async ({ page }) => {
  const user = 'whose-voice';
  await signIn(page, user);
  await addPerson(page, 'Test Chintu', 'a made-up boy of about seven, a blue shirt');
  await openCard(page);
  await choose(page, 'age-under-18', PARENT_WORDS);

  await openVoiceStudio(page);
  await attach(page, 'test-chintu.wav', 0);
  await page.getByTestId('select-clone-voice-of').selectOption({ label: 'Test Chintu' });
  await expect(page.getByTestId('text-clone-consent')).toHaveText(PARENT_WORDS);
  await tick(page).click();
  await cloneShot(page, '4-clone-under-18');

  // Another person starts without the tick, in other words.
  await page.getByTestId('select-clone-voice-of').selectOption({ label: 'Someone who is not a character' });
  await expect(page.getByTestId('text-clone-consent')).not.toContainText('parent');
  await expect(clone(page)).toBeDisabled();
  await createClone(page, 'Someone who is not a character');
  expect(await cloneRefused(user, 'someone', 0)).toBe(false);
  expect(await cloneRefused(user, 'someone', 2)).toBe(true);
  expect(await cloneRefused(user, 'Test Chintu', 0)).toBe(true);

  await attach(page, 'test-chintu.wav', 0);
  await createClone(page, 'Test Chintu');
  expect(await cloneRefused(user, 'Test Chintu', 0)).toBe(false);
});

test('REQ-UI-212 a real person whose voice TrStudio made is never asked for voice consent; a recording and one of unknown origin are', async ({ page }) => {
  const user = 'own-voice';
  const wav = fs.readFileSync(VOICE);
  await signIn(page, user);
  await addPerson(page, 'Test Tara', 'a made-up woman of about forty, a green sari');
  await post('/test/consent', { userId: user, subject: 'Test Tara', kind: 'face', granted: 'true' });

  await openCard(page);
  await choose(page, 'age-adult', ADULT_WORDS);
  await expect(page.getByTestId('check-voice-consent')).toBeVisible();
  await agreesToPhoto(page);
  expect(await makeFilm(page)).toContain("Test Tara's voice");

  await post('/test/character-voice', { userId: user, name: 'Test Tara', origin: 'unknown' }, wav);
  await openCard(page);
  await expect(page.getByTestId('text-voice-consent-needed')).toContainText('We cannot tell');
  await shot(page, '3-unknown-origin-asks');
  expect(await makeFilm(page)).toContain("Test Tara's voice");

  await post('/test/character-voice', { userId: user, name: 'Test Tara', origin: 'spoken' }, wav);
  await openCard(page);
  await expect(page.getByTestId('btn-play-voice-sample')).toBeVisible();
  await expect(page.getByTestId('voice-consent')).toHaveCount(0);
  await shot(page, '3-own-voice-no-box');
  expect(await makeFilm(page)).toContain(PASSED);
  await page.screenshot({ path: path.join(SHOTS, '3-own-voice-film-check.png') });
});
