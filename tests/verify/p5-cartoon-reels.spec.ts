import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as http from 'http';
import * as fs from 'fs';
import * as path from 'path';
import { execFileSync } from 'child_process';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import { address, filmComfy, listen, of, pointAt, read, tone, wav, words } from './film-comfy';

// Phase 5, Films, called Cartoon reels before (BRD-334 to BRD-346, BRD-376), made through ComfyUI: the screen, black box against the test host, at desktop and phone width.
// Stand-ins outside the app, small HTTP servers on free ports: the Local voice, the speech check and ComfyUI, which records every
// workflow and answers with a made-up picture, clip or tune. It has no tune model until `film.music` is set, and the screen says so. The
// writer is the test host's own stand-in: it gives each scene's staging and action back as the shot's first picture. The characters
// Gopi and Tara, their pictures and voices are made up here; nothing is sent to a real program.

// The finished film is H.264 and is played in the installed Chrome. Since Chrome's update of 22 Dec 2026 (159.0.8154.113), headless
// Chrome on this Mac cannot open the speakers: a film with sound stops at 0.02 s with MEDIA_ERR_DECODE "AUDIO_RENDERER_ERROR" (the
// picture decodes; the sound output fails). Its sound goes to Chrome's stand-in output instead, which still decodes the sound and keeps
// the film's clock, so the film is really played, picture and sound (triage-and-fix, 23 Dec 2026).
test.use({ channel: 'chrome', launchOptions: { args: ['--disable-audio-output', '--disable-accelerated-video-decode'] } });

const ROOT = path.resolve('tests', '.artifacts', 'verify', 'cartoon');
const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'screens');
const CLIP = path.join(ROOT, 'clip.mp4');
const USER = `cartoon-${Date.now().toString(36)}`;
const SCENES = {
  title: 'The Lost Kite', language: 'English',
  scenes: [
    { people: ['Gopi'], place: 'A sunny rooftop.', staging: 'Both hands are empty.', action: 'Gopi looks for his kite.', lines: [['Gopi', 'Where is my red kite?']] },
    { people: ['Gopi', 'Tara'], place: 'The same rooftop.', staging: 'Tara holds a red kite in her right hand.', action: 'Tara walks in.', lines: [['Tara', 'Here is your kite.'], ['Gopi', 'Thank you, Tara!']] },
  ],
};

let context: BrowserContext;
let page: Page;
let before: Record<string, string>;
let voice: http.Server;
let speech: http.Server;
// The model lists of that server: it holds a video model of its own (REQ-UI-204).
const WAN: Record<string, string[]> = {
  '': ['diffusion_models', 'text_encoders', 'vae'], '/diffusion_models': ['wan2.2_ti2v_5B_fp16.safetensors'],
  '/text_encoders': ['umt5_xxl_fp8.safetensors'], '/vae': ['wan2.2_vae.safetensors'],
};
let elsewhere: http.Server | undefined; // another saved ComfyUI server, the default once elsewhereIsDefault() ran; it answers until the end
const reached: string[] = []; // what reached it other than a look (GET)
// Its name is this run's own: a server left by an earlier run on the same host keeps its name, the app refuses a second server of
// that name, and the test would go on with the old one, whose address no longer answers (triage-and-fix, 23 Dec 2026).
const ELSEWHERE = `Elsewhere ${USER.slice('cartoon-'.length)}`;
let wrongUntil = 0; // how many clip checks still hear something else

const film = filmComfy({ clip: CLIP, frame: path.join(ROOT, 'Gopi.png'), tune: path.join(ROOT, 'tune.mp3') });
const { shots, tunes, loaded, pictures, asked } = film;
const kept = (name: string) => fs.readFileSync(path.join(ROOT, `${name}.png`));

function file(name: string, content: string) { const f = path.join(ROOT, name); fs.writeFileSync(f, content); return f; }

/** Episodes: the talking shots go through ComfyUI. Nobody is asked about it before Look for ComfyUI is pressed. */
async function throughComfy(p: Page) {
  const look = p.getByTestId('btn-other-ways');
  if (await look.isVisible()) {
    await look.click();
    await expect(look).toBeHidden({ timeout: 20000 });
  }
  await p.getByTestId('select-episode-talking').locator('button').or(p.locator('button[data-testid="select-episode-talking"]')).first().click();
  await p.getByRole('option', { name: /its own lip movement/ }).click();
  await p.waitForLoadState('networkidle');
}

async function noSidewaysScroll(p: Page) {
  expect(await p.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
}

async function open(p: Page) {
  await p.goto('/cartoon-reels');
  await expect(p.getByTestId('cartoon-make')).toBeVisible({ timeout: 30000 });
  await p.waitForLoadState('networkidle');
  await p.getByTestId('film-look').selectOption('cartoon');
  await p.getByTestId('cartoon-shots-on').selectOption('mac');
}

test.describe.serial('Films through ComfyUI', () => {
  test.beforeAll(async ({ browser }) => {
    fs.mkdirSync(ROOT, { recursive: true });
    fs.mkdirSync(SHOTS, { recursive: true });
    execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', 'testsrc=s=480x864:r=24:d=4', '-f', 'lavfi', '-i', 'sine=f=300:d=4', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac', CLIP]);
    execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', 'sine=f=200:d=3', path.join(ROOT, 'voice.wav')]);
    for (const [name, color] of [['Gopi', 'blue'], ['Tara', 'yellow']]) execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', `color=c=${color}:s=256x256`, '-frames:v', '1', path.join(ROOT, `${name}.png`)]);
    execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', 'sine=f=440:d=20', path.join(ROOT, 'tune.mp3')]);
    voice = http.createServer(async (req, res) => {
      if (req.url === '/health') return res.end(JSON.stringify({ ready: true, model: 'parler (stand-in)', copiesSamples: true }));
      const body = await read(req);
      if (body.free) return res.end('{}');
      if (!body.voice) expect(body.sampleBase64?.length).toBeGreaterThan(1000);
      res.setHeader('content-type', 'audio/wav'); res.end(wav(tone(body.text)));
    });
    speech = http.createServer(async (req, res) => {
      if (req.url === '/health') return res.end(JSON.stringify({ ready: true }));
      const body = await read(req);
      const isClip = Buffer.from(body.audioBase64, 'base64').subarray(4, 8).toString() === 'ftyp';
      const heard = isClip && wrongUntil-- > 0 ? 'something else was said' : body.text;
      const times = heard.split(' ').map((w: string, i: number) => [w, i * 0.3, i * 0.3 + 0.25]);
      res.end(JSON.stringify({ heard, match: 100, same: true, letters: 100, times, heardPieces: heard, timesPieces: times }));
    });
    await listen(voice); await listen(speech); await listen(film.server);

    const baseURL = test.info().project.use.baseURL as string;
    context = await browser.newContext({ baseURL, viewport: { width: 1280, height: 1000 } });
    page = await context.newPage();
    guardScreenshots(page);
    before = await pointAt(context.request, film.server, voice, speech);

    const token = (await (await context.request.post(`/test/session?role=Creator&userId=${USER}`)).json()).token;
    await page.goto('/dev/session');
    await page.waitForLoadState('networkidle');
    await expect(async () => {
      await page.locator('#devtoken').fill(token);
      await page.locator('#devtoken').press('Tab');
      await expect(page.locator('#devtoken')).toHaveValue(token, { timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await page.getByTestId('dev-establish').click();
    await page.waitForURL((u) => !u.pathname.startsWith('/dev/session'), { timeout: 30000 });
  });

  test.afterAll(async () => {
    if (before) await context.request.post('/test/addresses/restore', { data: before }).catch(() => {});
    await context?.close();
    voice?.close(); speech?.close(); film.server.close();
    elsewhere?.close(); elsewhere?.closeAllConnections();
  });

  async function addCharacter(name: string) {
    const made = await (await context.request.post(`/test/character?name=${name}&look=${encodeURIComponent('a made-up cartoon child')}&userId=${USER}`)).json();
    expect((await context.request.post(`/test/character-picture?characterId=${made.characterId}&userId=${USER}`, { data: fs.readFileSync(path.join(ROOT, `${name}.png`)), headers: { 'content-type': 'image/png' } })).ok()).toBeTruthy();
    return made.characterId as string;
  }

  test('REQ-UI-200 the menu opens the screen: a story box, a file button, Make film and Make the sheets first', async () => {
    await page.goto('/');
    await page.getByRole('link', { name: 'Films', exact: true }).first().click();
    await expect(page.getByRole('heading', { name: 'Films', exact: true })).toBeVisible();
    await expect(page.getByTestId('cartoon-story')).toBeVisible();
    await expect(page.getByTestId('cartoon-file')).toBeVisible();
    await expect(page.getByTestId('cartoon-list')).toContainText('No films yet.');
    await expect(page.getByTestId('film-look')).toHaveValue('live');
    await expect(page.getByRole('link', {name: 'Film plan'})).toHaveCount(0);
    await expect(page.getByTestId('page-cartoon-reels').locator('button')).toHaveText(['Make film', 'Make the sheets first']);
  });

  test('REQ-UI-200 REQ-FN-173 an empty box and plain text without a text model each say one line', async () => {
    await open(page);
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-message')).toHaveText('Put in a story first: paste it, type it, or choose a file.');
    await page.getByTestId('cartoon-story').fill('Gopi lost his kite. Tara found it.');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-message')).toContainText('No text model is chosen');
  });

  test('REQ-FN-179 REQ-FN-180 a name not in Characters, then a character without a voice, is told before anything is made', async () => {
    await addCharacter('Gopi');
    const story = file('kite.json', JSON.stringify(SCENES));
    await open(page);
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(story);
    await expect(page.getByTestId('cartoon-file-name')).toHaveText('kite.json');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-message')).toContainText('Tara is not in Characters. Add Tara there first; nothing was made.');
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-unknown-1280.png'), fullPage: true });
    await addCharacter('Tara');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-message')).toContainText('has no voice in Characters');
    expect(film.jobs).toBe(0);
    // Keep a voice sample on each card, through the Character library's own screen.
    await page.goto('/avatar/characters');
    await page.waitForLoadState('networkidle');
    for (const place of [0, 1]) {
      await page.locator('[data-testid^="btn-bible-character-"]').nth(place).click();
      await expect(page.getByTestId('text-no-voice-sample')).toBeVisible();
      await page.getByTestId('btn-pick-voice-sample').locator('input').setInputFiles(path.join(ROOT, 'voice.wav'));
      await expect(page.getByTestId('btn-play-voice-sample')).toBeVisible({ timeout: 30000 });
      // REQ-UI-212: a recording speaks only with the agreement for exactly these bytes, given on the card.
      await page.getByTestId('age-adult').click();
      await expect(page.getByTestId('age-adult')).toBeChecked();
      await page.getByTestId('check-voice-consent').check();
      await page.getByTestId('btn-save-voice-consent').click();
      await expect(page.getByTestId('text-voice-consent-given')).toBeVisible();
      await page.getByTestId('btn-action-2').click();
      await expect(page.getByTestId('card-voice-sample')).toBeHidden();
    }
  });

  // One line names what is missing and where to add it; nothing is sent to ComfyUI.
  const MISSING: [string, RegExp][] = [
    ...['klein4b-distilled.safetensors', 'qwen_3_4b.safetensors', 'flux2-vae.safetensors', 'ltxv-2b-0.9.8-distilled.safetensors', 't5xxl_fp16.safetensors']
      .map((name): [string, RegExp] => [name, new RegExp(`${name.replace(/\./g, '\\.')}.*Model Library`)]),
    ['TalkingheadSpeak', /talking node.*https:\/\/github\.com\/voidash\/ComfyUI-talkinghead/],
  ];

  test('REQ-FN-185 Films names each missing file or the talking node in one line and makes nothing', async () => {
    await open(page);
    // Only a story with a silent scene needs the model that moves a picture, so this one has one.
    const silent = { ...SCENES, scenes: [...SCENES.scenes, { people: ['Gopi'], place: 'A sunny rooftop.', staging: 'Both hands are empty.', action: 'Gopi waves at the sky.', lines: [] }] };
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(file('kite-silent.json', JSON.stringify(silent)));
    await expect(page.getByTestId('cartoon-file-name')).toHaveText('kite-silent.json');
    const jobs = film.jobs;
    try {
      for (const [name, line] of MISSING) {
        film.lacks = [name];
        await page.getByTestId('cartoon-make').click();
        await expect(page.getByTestId('cartoon-message'), name).toHaveText(line, { timeout: 20000 });
      }
      await page.waitForTimeout(2000);
      expect(film.jobs, 'nothing is started').toBe(jobs);
      await expect(page.getByTestId('cartoon-scenes')).toHaveCount(0);
    } finally { film.lacks = []; }
  });

  test('REQ-UI-206 REQ-FN-186 Made on: This Mac first, then ComfyUI; Rented computer with none running draws every first picture here, then says press Start', async () => {
    await open(page);
    const shotsOn = page.getByTestId('cartoon-shots-on');
    await expect(shotsOn.locator('option')).toHaveText(['This Mac', 'This Mac (ComfyUI)', 'This Mac (ComfyUI, with TechieRag for talking scenes)', 'Rented computer · MiniMax H3 with voice']);
    await expect(shotsOn).toHaveValue('mac');
    await expect(page.getByTestId('cartoon-rented-note')).toHaveCount(0);
    await shotsOn.selectOption('rented');
    await expect(page.getByTestId('cartoon-rented-note')).toContainText('It costs money while it runs.');
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(path.join(ROOT, 'kite.json'));
    await expect(page.getByTestId('cartoon-file-name')).toHaveText('kite.json');
    const jobs = film.jobs;
    await page.getByTestId('cartoon-make').click();
    // Jarvis, 23 Dec 2026: the first pictures are drawn on this Mac before Start, so the paid time holds only the install and the shots.
    await expect(page.getByTestId('cartoon-pictures-ready')).toHaveText('Every first picture is ready (2 of 2), drawn on this Mac. Now open RunPod & Ops and press Start (then Install video models if the files are not there), and press Make film again: the rented computer makes only the shots.', { timeout: 45000 });
    await expect(page.getByTestId('card-cartoon-making')).toContainText('Pictures ready');
    await expect(page.getByTestId('cartoon-scene-1')).toContainText('Waiting');
    expect(film.jobs, 'the first pictures were drawn on this Mac').toBeGreaterThan(jobs);
    await expect(page.getByTestId('card-cartoon-ready')).toHaveCount(0);
    await noSidewaysScroll(page);
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-rented-1280.png'), fullPage: true });
    await page.setViewportSize({ width: 390, height: 844 });
    const box = await shotsOn.boundingBox();
    expect(box!.x + box!.width).toBeLessThanOrEqual(390);
    await noSidewaysScroll(page);
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-rented-390.png'), fullPage: true });
    await page.setViewportSize({ width: 1280, height: 1000 });
  });

  test('REQ-FN-175 REQ-FN-181 REQ-UI-201 one press makes the whole cartoon, and the finished video plays', async () => {
    await open(page);
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(path.join(ROOT, 'kite.json'));
    await expect(page.getByTestId('cartoon-file-name')).toHaveText('kite.json');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-scenes')).toBeVisible();
    await expect(page.getByTestId('cartoon-progress')).toContainText('Making scene 2 of 2', { timeout: 60000 });
    await expect(page.getByTestId('cartoon-scene-1')).toContainText('Done');
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-making-1280.png'), fullPage: true });
    await expect(page.getByTestId('card-cartoon-ready')).toContainText('Ready', { timeout: 60000 });
    await expect(page.getByTestId('cartoon-note')).toContainText('There is no tune in it');
    // The player shows the film's first picture; one press loads the film and starts it.
    await page.getByTestId('cartoon-player').getByTestId('btn-play-clip').click();
    const video = page.getByTestId('cartoon-player').locator('video');
    await expect(video).toBeVisible();
    await expect.poll(() => video.evaluate((v: HTMLVideoElement) => v.duration), { timeout: 30000 }).toBeGreaterThan(11);
    expect(await video.evaluate(async (v: HTMLVideoElement) => { v.muted = true; await v.play(); await new Promise((r) => setTimeout(r, 1500)); return v.currentTime; })).toBeGreaterThan(0.5);

    // One workflow for each scene, in the story's order: the kept pictures byte for byte, the place, the prop, the scene's own words.
    expect(shots).toHaveLength(2);
    for (const [i, scene] of SCENES.scenes.entries()) {
      const g = shots[i], text = words(g).join('\n'), seen = pictures(g);
      for (const part of [scene.staging, scene.action, 'Animated cartoon', ...(scene.people.length === 1 ? ['24 mm'] : scene.people.map((name) => `Medium close-up of ${name} alone. Image 1 is ${name}. Image 2 is the setting only.`))]) expect(text).toContain(part);
      expect(text).not.toMatch(/live.action|real people/i);
      expect(seen).toHaveLength(scene.people.length + 2);
      scene.people.forEach((name, at) => expect(seen[at].equals(kept(name)), `${name}'s own picture`).toBeTruthy());
      expect(asked(seen[scene.people.length])).toMatch(/Wide establishing shot.*A sunny rooftop/);
      expect(asked(seen[scene.people.length + 1])).toContain('Studio catalogue product photograph');
      // Each spoken line is one sound with that line's words, given to a picture drawn from its own speaker.
      expect(of(g, 'LoadAudio')).toHaveLength(scene.lines.length);
      expect(of(g, 'TalkingheadSpeak')).toHaveLength(scene.lines.length);
      for (const [n, [by, said]] of scene.lines.entries()) {
        const speak = g[`speak${n}`].inputs;
        expect(loaded(g, speak.audio[0]).includes(tone(said)), said).toBeTruthy();
        const face = g[`${g[speak.avatar[0]].inputs.image[0]}-fit0`].inputs.image[0];
        expect(loaded(g, face).equals(kept(by)), `${by} says it`).toBeTruthy();
      }
      expect(g.clip.inputs.audio, 'the clip carries the lines').toBeTruthy();
    }
    await expect(page.getByTestId('film-shot').first()).toContainText('ARRI Alexa · 24 mm');
    await noSidewaysScroll(page);
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-ready-1280.png'), fullPage: true });
    await page.getByTestId('cartoon-finder').click();
    await expect(page.getByText(/The file is at .*The Lost Kite.*\.mp4/)).toBeVisible();
  });

  test('REQ-UI-205 REQ-FN-177 saying what is wrong makes only that scene again; the old video stays until then', async () => {
    await expect(page.getByTestId('film-shot')).toHaveCount(2);
    await expect(page.getByTestId('film-shot').last()).toContainText('50 mm');
    await page.getByTestId('film-job').locator('summary').click();
    await expect(page.getByTestId('film-job')).toContainText('Here is your kite.');
    await expect(page.getByTestId('film-sheet')).toHaveCount(4);
    const old = await page.getByTestId('cartoon-player').locator('video').getAttribute('src');
    expect(old).toMatch(/^data:video/);
    await page.getByTestId('cartoon-redo').click();
    await expect(page.getByTestId('cartoon-wrong-message')).toContainText('Say what is wrong in scene 1 first.');
    await page.getByTestId('cartoon-wrong-scene').selectOption('2');
    await page.getByTestId('cartoon-wrong-text').fill('The kite must be in her left hand');
    wrongUntil = 1; // its first clip says something else, so it is made once more
    await page.getByTestId('cartoon-redo').click();
    await expect(page.getByTestId('cartoon-progress')).toContainText('scene 2', { timeout: 20000 });
    await expect(page.getByTestId('cartoon-player').locator('video')).toHaveAttribute('src', old!); // the old film can still be played
    await expect(page.getByTestId('card-cartoon-ready').getByText('Ready', { exact: true })).toBeVisible({ timeout: 60000 });
    const sent = shots.slice(2);
    expect(sent).toHaveLength(2);
    for (const g of sent) {
      expect(words(g)).toHaveLength(2); // the first picture of each speaker
      for (const text of words(g)) {
        expect(text).toContain(SCENES.scenes[1].action);
        expect(text).toContain('Most important, get this right: The kite must be in her left hand.');
      }
    }
    await page.getByTestId('cartoon-player').getByTestId('btn-play-clip').click();
    await expect(page.getByTestId('cartoon-player').locator('video')).toHaveAttribute('src', /^data:video/, { timeout: 30000 });
  });

  test('REQ-FN-181 a scene that stays wrong is named and the cartoon is not Ready', async () => {
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(file('kite2.json', JSON.stringify({ ...SCENES, title: 'The Second Kite' })));
    wrongUntil = 4;
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-progress')).toContainText('Scene 1 could not be made right', { timeout: 90000 });
    await expect(page.getByTestId('cartoon-scene-1')).toContainText('Not finished');
    await expect(page.getByTestId('cartoon-scene-2')).toContainText('Done');
    await expect(page.getByTestId('card-cartoon-ready')).toHaveCount(0);
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-failed-1280.png'), fullPage: true });
  });

  test('REQ-FN-179 a picture put in as it is under Characters is the very file the video request gets', async () => {
    await page.goto('/avatar/characters');
    await page.waitForLoadState('networkidle');
    const tiles = await page.locator('[data-testid^="btn-bible-character-"]').count();
    const picture = path.join(ROOT, 'Meenu.png');
    execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', 'testsrc=s=300x400', '-frames:v', '1', picture]);
    const fill = async (name: string) => {
      await page.getByTestId('btn-new-character').click();
      await page.getByTestId('radio-as-is').click();
      await expect(page.getByTestId('btn-add-as-is')).toBeDisabled();
      for (const gone of ['field-picture-model', 'text-picture-price', 'btn-create-character', 'btn-make-from-photo']) await expect(page.getByTestId(gone)).toHaveCount(0);
      await page.getByTestId('field-character-name').fill(name);
      await page.getByTestId('field-as-is-look').fill('a made-up girl of eight, two plaits, an orange kurta');
      await page.getByTestId('btn-pick-picture').locator('input').setInputFiles(picture);
      await expect(page.getByTestId('text-picture-name')).toHaveText('Meenu.png');
      await page.getByTestId('btn-pick-voice').locator('input').setInputFiles(path.join(ROOT, 'voice.wav'));
      await expect(page.getByTestId('text-voice-name')).toHaveText('voice.wav');
    };
    await fill('Meenu');
    const dark = await page.evaluate(() => document.documentElement.classList.contains('dark'));
    for (const on of [false, true]) {
      await page.evaluate((d) => document.documentElement.classList.toggle('dark', d), on);
      await page.waitForTimeout(800); // the colours change over a moment
      await page.screenshot({ path: path.join(SHOTS, `character-as-is-1280-${on ? 'dark' : 'light'}.png`) });
    }
    await page.evaluate((d) => document.documentElement.classList.toggle('dark', d), dark);
    await page.setViewportSize({ width: 390, height: 844 });
    await noSidewaysScroll(page);
    await page.waitForTimeout(800);
    await page.getByTestId('btn-add-as-is').scrollIntoViewIfNeeded();
    const box = (await page.getByTestId('btn-add-as-is').boundingBox())!;
    expect(box.x >= 0 && box.x + box.width <= 390 && box.y + box.height <= 844).toBeTruthy();
    await page.screenshot({ path: path.join(SHOTS, 'character-as-is-390.png') });
    await page.getByTestId('btn-cancel').scrollIntoViewIfNeeded();
    // A scroll stops on a whole pixel, so an edge may stay outside by half a pixel, and by no more.
    const cancel = (await page.getByTestId('btn-cancel').boundingBox())!, edge = 0.5;
    expect(cancel.x).toBeGreaterThanOrEqual(-edge);
    expect(cancel.y).toBeGreaterThanOrEqual(-edge);
    expect(cancel.x + cancel.width).toBeLessThanOrEqual(390 + edge);
    expect(cancel.y + cancel.height).toBeLessThanOrEqual(844 + edge);
    await page.setViewportSize({ width: 1280, height: 1000 });
    await page.getByTestId('btn-add-as-is').click();
    await expect(page.getByText('Meenu is added, with the picture as it is and the voice clip.').first()).toBeVisible({ timeout: 15000 });
    await expect(page.locator('[data-testid^="btn-bible-character-"]')).toHaveCount(tiles + 1);
    await expect(page.getByTestId('card-1')).toContainText('Meenu');
    await expect(page.getByTestId('card-1').getByTestId('char-picture').locator('img')).toBeVisible();

    await fill('meenu');
    await page.getByTestId('btn-add-as-is').click();
    await expect(page.getByText('A character called meenu is already in Characters. Nothing was changed.').first()).toBeVisible({ timeout: 15000 });
    await page.getByTestId('btn-cancel').click();
    await expect(page.locator('[data-testid^="btn-bible-character-"]')).toHaveCount(tiles + 1);

    const before = shots.length;
    wrongUntil = 0;
    expect(tunes).toHaveLength(0);
    film.music = true; // from here on ComfyUI has the tune model
    await open(page);
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(file('mango.json', JSON.stringify({
      title: 'The Mango', language: 'English',
      scenes: [{ people: ['Meenu'], place: 'A garden.', staging: 'Meenu holds a mango.', action: 'Meenu looks up.', lines: [['Meenu', 'This mango is sweet.']] }],
    })));
    await expect(page.getByTestId('cartoon-file-name')).toHaveText('mango.json');
    // A recording without its agreement never speaks; the parent's agreement on the card opens it, for these bytes only.
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('cartoon-message')).toContainText('There is no consent in force for the voice of Meenu', { timeout: 20000 });
    expect(shots).toHaveLength(before);
    await page.goto('/avatar/characters');
    await page.waitForLoadState('networkidle');
    await page.getByTestId('btn-bible-character-1').click();
    await page.getByTestId('age-under-18').click();
    await expect(page.getByTestId('age-under-18')).toBeChecked();
    await page.getByTestId('check-voice-consent').check();
    await page.getByTestId('btn-save-voice-consent').click();
    await expect(page.getByTestId('text-voice-consent-given')).toBeVisible();
    await open(page);
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(path.join(ROOT, 'mango.json'));
    await expect(page.getByTestId('cartoon-file-name')).toHaveText('mango.json');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('card-cartoon-ready').getByText('Ready', { exact: true })).toBeVisible({ timeout: 60000 });
    const sent = shots.slice(before);
    expect(sent).toHaveLength(1);
    expect(pictures(sent[0])[0].equals(fs.readFileSync(picture))).toBeTruthy();
    expect(words(sent[0]).join('\n')).toContain('Draw exactly the same face, hair and clothes as in the pictures.');
    // The look written on the card goes to the writer, who keeps it on the film's own sheet of her.
    await expect(page.getByTestId('film-subject').filter({ hasText: 'Meenu' })).toContainText('a made-up girl of eight, two plaits, an orange kurta');
    expect(tunes).toHaveLength(1);
    await expect(page.getByTestId('cartoon-note')).toHaveCount(0);
  });

  // Another ComfyUI server that holds Wan 2.2, saved on Hardware & Setup by the owner and made the default (REQ-NFR-035, REQ-UI-204).
  // Each test that needs it calls this, so it also runs when only that test is picked; the server is saved once per run.
  async function elsewhereIsDefault() {
    if (elsewhere) return;
    const other = http.createServer((req, res) => {
      if (req.method !== 'GET') reached.push(`${req.method} ${req.url}`);
      res.setHeader('content-type', 'application/json');
      res.end(req.url === '/system_stats' ? JSON.stringify({ system: { comfyui_version: '0.3.99' }, devices: [] }) : req.url?.startsWith('/models') ? JSON.stringify(WAN[req.url.slice('/models'.length)] ?? []) : '{}');
    });
    await listen(other);
    elsewhere = other;
    const key = ELSEWHERE.toLowerCase().replace(/[^a-z0-9]/g, '-');
    const admin = await context.browser()!.newContext({ baseURL: test.info().project.use.baseURL as string, viewport: { width: 1280, height: 1000 } });
    try {
      const { token } = await (await admin.request.post(`/test/session?role=Owner&userId=${USER}-admin`)).json();
      const setup = await admin.newPage();
      await setup.goto('/dev/session');
      await setup.waitForLoadState('networkidle');
      await expect(async () => {
        await setup.locator('#devtoken').fill(token);
        await setup.locator('#devtoken').press('Tab');
        await expect(setup.locator('#devtoken')).toHaveValue(token, { timeout: 2000 });
      }).toPass({ timeout: 30000 });
      await setup.getByTestId('dev-establish').click();
      await setup.waitForURL((u) => !u.pathname.startsWith('/dev/session'), { timeout: 30000 });
      await setup.goto('/admin/setup/hardware');
      await setup.waitForLoadState('networkidle');
      await setup.getByTestId('btn-add-server').click();
      await setup.getByTestId('input-server-name').fill(ELSEWHERE);
      await setup.getByTestId('input-comfyui-address').fill(address(other));
      await setup.getByTestId('btn-connect-comfyui').click();
      const row = setup.getByTestId(`row-server-${key}`);
      await expect(row).toBeVisible({ timeout: 20000 });
      await expect(row).toContainText(address(other));
      if (!(await row.getByTestId('badge-server-default').count())) await setup.getByTestId(`btn-default-server-${key}`).click();
      await expect(row.getByTestId('badge-server-default')).toBeVisible({ timeout: 20000 });
    } finally { await admin.close(); }
  }

  test('REQ-NFR-035 with another ComfyUI server as the default, a cartoon is still made on this Mac and sends nothing to it or to a paid service', async () => {
    await elsewhereIsDefault();
    const before = [shots.length, film.jobs];
    wrongUntil = 0;
    await open(page);
    await page.getByTestId('cartoon-file').locator('input').setInputFiles(file('mango2.json', JSON.stringify({
      title: 'The Second Mango', language: 'English',
      scenes: [{ people: ['Meenu'], place: 'A garden.', staging: 'Meenu holds a mango.', action: 'Meenu looks up.', lines: [['Meenu', 'This mango is ripe.']] }],
    })));
    await expect(page.getByTestId('cartoon-file-name')).toHaveText('mango2.json');
    await page.getByTestId('cartoon-make').click();
    await expect(page.getByTestId('card-cartoon-ready').locator('strong')).toHaveText('The Second Mango', { timeout: 60000 });
    await expect(page.getByTestId('card-cartoon-ready').getByText('Ready', { exact: true })).toBeVisible({ timeout: 60000 });
    expect(shots.length - before[0], 'the shot is made in the ComfyUI on this Mac').toBe(1);
    expect(film.jobs - before[1], 'its pictures too').toBeGreaterThan(1);
    expect(reached, 'nothing is sent to the other computer').toEqual([]);
  });

  test('REQ-UI-202 a finished film made elsewhere is added with its title, plays, and has no scene part', async () => {
    await page.setViewportSize({ width: 1280, height: 1000 });
    await open(page);
    const films = page.getByTestId('cartoon-list').getByRole('button', { name: /^Open / });
    const count = await films.count();
    const film = path.join(ROOT, 'Family film.mp4');
    execFileSync('ffmpeg', ['-y', '-v', 'error', '-f', 'lavfi', '-i', 'testsrc2=s=768x1344:r=24:d=6', '-f', 'lavfi', '-i', 'sine=f=330:d=6', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac', film]);
    const pick = (f: string) => page.getByTestId('cartoon-add-file').locator('input').setInputFiles(f);

    await page.getByTestId('cartoon-add-title').fill('Our Picnic');
    await pick(film);
    const ready = page.getByTestId('card-cartoon-ready');
    await expect(ready.locator('strong')).toHaveText('Our Picnic', { timeout: 30000 });
    await expect(ready.getByText('Ready', { exact: true })).toBeVisible();
    await expect(films).toHaveCount(count + 1);
    for (const gone of ['cartoon-redo', 'cartoon-wrong-scene', 'cartoon-wrong-text']) await expect(page.getByTestId(gone)).toHaveCount(0);
    const video = page.getByTestId('cartoon-player').locator('video');
    await expect(video).toHaveAttribute('poster', /^data:image\/jpeg/, { timeout: 15000 });
    await page.getByTestId('cartoon-player').getByTestId('btn-play-clip').click();
    // It plays: its clock moves past half a second with no media error, not muted, and both its picture and its sound were decoded.
    const played = () => video.evaluate((v: HTMLVideoElement & { webkitVideoDecodedByteCount?: number; webkitAudioDecodedByteCount?: number }) => ({
      time: v.currentTime, error: v.error ? `${v.error.code} ${v.error.message}` : null, muted: v.muted,
      picture: v.webkitVideoDecodedByteCount ?? 0, sound: v.webkitAudioDecodedByteCount ?? 0,
      paused: v.paused, ready: v.readyState, network: v.networkState, duration: v.duration, src: v.currentSrc.slice(0, 30),
    }));
    let last = await played();
    try {
      await expect.poll(async () => {
        last = await played();
        if (last.error) throw new Error(`media error ${last.error}`);
        return last.time;
      }, { timeout: 30000 }).toBeGreaterThan(0.5);
    } catch {
      throw new Error(`the film did not play: ${JSON.stringify(last)}`);
    }
    const state = await played();
    expect(state.error).toBeNull();
    expect(state.muted, 'the film plays with its sound on').toBe(false);
    expect(state.picture, 'its picture was decoded').toBeGreaterThan(0);
    expect(state.sound, 'its sound was decoded').toBeGreaterThan(0);
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-film-1280.png'), fullPage: true });

    // The same title again changes nothing and says so; a file that is no video is refused; without a title the file's name is used.
    await page.getByTestId('cartoon-add-title').fill('our picnic');
    await pick(film);
    await expect(page.getByTestId('cartoon-add-message')).toContainText('A film called our picnic is already in Your films. Nothing was changed.');
    await page.getByTestId('cartoon-add-title').fill('Broken');
    await pick(file('broken.mp4', 'not a film'));
    await expect(page.getByTestId('cartoon-add-message')).toContainText('broken.mp4 cannot be opened as a video');
    await expect(films).toHaveCount(count + 1);
    await page.getByTestId('cartoon-add-title').fill('');
    await pick(film);
    await expect(ready.locator('strong')).toHaveText('Family film', { timeout: 30000 });
    await expect(page.getByTestId('cartoon-add-message')).toHaveCount(0);
  });

  test('REQ-UI-200 REQ-UI-201 at phone width nothing is cut off', async () => {
    await page.setViewportSize({ width: 390, height: 844 });
    await open(page);
    await noSidewaysScroll(page);
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-failed-390.png'), fullPage: true });
    await page.getByRole('button', { name: 'Open The Lost Kite' }).click();
    await expect(page.getByTestId('cartoon-player')).toBeVisible();
    for (const id of ['cartoon-shots-on', 'cartoon-title', 'cartoon-story', 'cartoon-file', 'cartoon-make', 'cartoon-player', 'cartoon-finder', 'cartoon-wrong-scene', 'cartoon-wrong-text', 'cartoon-redo', 'cartoon-list', 'cartoon-add-title', 'cartoon-add-file']) {
      const box = await page.getByTestId(id).boundingBox();
      expect(box, id).not.toBeNull();
      expect(box!.x, id).toBeGreaterThanOrEqual(0);
      expect(box!.x + box!.width, id).toBeLessThanOrEqual(390);
    }
    await noSidewaysScroll(page);
    await page.screenshot({ path: path.join(SHOTS, 'cartoon-ready-390.png'), fullPage: true });
  });

  test('REQ-UI-203 REQ-FN-183 REQ-FN-184 both creators make the live film and bind real picture files', async () => {
    const story = {
      shapeVersion: 1, title: 'The watchmaker', language: 'English',
      characters: [{ name: 'Ami', look: 'A woman sculpted in warm brown clay, blue apron, stop-motion cartoon' }],
      parts: [{ partNumber: 1, hook: 'Morning', closingLine: 'Time!',
        shots: [{ shotNumber: 1, characters: ['Ami'], seconds: 4, place: 'Clock shop.', staging: 'At a bench.',
          seen: 'Handmade clay cartoon. Ami sets a clock on the bench.' }] }]
    };
    await page.setViewportSize({width: 1280, height: 1000});
    for (const episode of [false, true]) {
      const before = shots.length;
      await page.goto(episode ? '/episodes' : '/cartoon-reels');
      await page.waitForLoadState('networkidle');
      await page.getByTestId('film-look').selectOption('live');
      if (!episode) await page.getByTestId('cartoon-shots-on').selectOption('mac');
      await page.getByTestId(episode ? 'btn-pick-file' : 'cartoon-file').locator('input')
        .setInputFiles(file('clock.json', JSON.stringify(story)));
      await expect(page.getByTestId(episode ? 'episode-read' : 'cartoon-file-name')).toBeVisible();
      // This Mac is what Episodes takes at first; this check is about ComfyUI, so that is chosen.
      if (episode) await throughComfy(page);
      await page.getByTestId(episode ? 'btn-make-episode' : 'cartoon-make').click();
      await expect(page.getByTestId('film-steps')).toContainText('Ami', {timeout: 45000});
      await expect(page.getByTestId('film-sheet')).toHaveCount(3, {timeout: 45000});
      await expect(page.getByTestId('film-shot')).toContainText('ARRI Alexa · 24 mm');
      await expect(page.getByTestId(episode ? 'episode-player' : 'cartoon-player')).toBeVisible({timeout: 60000});
      const sent = shots.slice(before);
      expect(sent).toHaveLength(1);
      const text = words(sent[0]).join('\n'), seen = pictures(sent[0]).map(asked);
      for (const part of ['live action', 'Real people with real skin', 'Ami sets a clock on the bench.', '24 mm']) expect(text).toContain(part);
      // Her face, the same person standing, the shop and the clock: each the very picture ComfyUI drew for its sheet.
      const sheets = [/frontal head portrait/, /standing figure facing directly forward/, /Wide establishing shot.*Clock shop/, /catalogue product photograph/];
      expect(seen).toHaveLength(sheets.length);
      sheets.forEach((sheet, at) => expect(seen[at]).toMatch(sheet));
      expect(seen[0]).toContain('one real living human');
      for (const told of [text, ...seen]) expect(told).not.toMatch(/animated cartoon|clay cartoon|stop-motion|sculpted/i);
      // Nobody speaks: a movement between pictures, no talking picture and no sound.
      expect(of(sent[0], 'LTXVAddGuide').length).toBeGreaterThan(0);
      expect([...of(sent[0], 'TalkingheadSpeak'), ...of(sent[0], 'LoadAudio')]).toHaveLength(0);
      await noSidewaysScroll(page);
    }
  });

  test('REQ-UI-204 in Episodes Film look shows for film shots on Local only, not for a ComfyUI video model', async () => {
    const choose = async (id: string, name: RegExp) => {
      if (id === 'select-episode-talking' && await page.getByTestId('btn-other-ways').isVisible()) {
        await page.getByTestId('btn-other-ways').click();
        await expect(page.getByTestId('btn-other-ways')).toBeHidden({ timeout: 20000 });
      }
      await page.locator(`button[data-testid="${id}"], [data-testid="${id}"] button`).first().click();
      await page.getByRole('option', { name }).first().click();
      await page.waitForLoadState('networkidle');
    };
    await elsewhereIsDefault();
    await page.goto('/episodes');
    await page.waitForLoadState('networkidle');
    await choose('select-episode-model', /^Local/);
    await choose('select-episode-talking', /its own lip movement/);
    await expect(page.getByTestId('film-look')).toBeVisible();
    await choose('select-episode-talking', /Wan 2\.2/);
    await expect(page.getByTestId('film-look')).toHaveCount(0);
    await choose('select-episode-talking', /its own lip movement/);
    await expect(page.getByTestId('film-look')).toBeVisible();
  });

  test('REQ-FN-185 Episodes names each missing file or the talking node in one line and makes nothing', async () => {
    const jobs = film.jobs;
    try {
      for (const [name, line] of MISSING) {
        film.lacks = [name];
        await page.goto('/episodes');
        await page.waitForLoadState('networkidle');
        await page.getByTestId('btn-pick-file').locator('input').setInputFiles(path.join('docs', 'reference', 'The-Tea-Stall-Part-1-3shots.json'));
        await expect(page.getByTestId('episode-read')).toBeVisible({ timeout: 20000 });
        await page.getByTestId('select-episode-model').locator('button').or(page.locator('button[data-testid="select-episode-model"]')).first().click();
        await page.getByRole('option', { name: /^Local/ }).click();
        await page.waitForLoadState('networkidle');
        // The page names the file once the user looked for ComfyUI. When only the silent shots miss theirs, ComfyUI is still a choice and Make episode says it.
        await page.getByTestId('btn-other-ways').click();
        await expect(page.getByTestId('btn-other-ways')).toBeHidden({ timeout: 20000 });
        await page.getByTestId('select-episode-talking').locator('button').or(page.locator('button[data-testid="select-episode-talking"]')).first().click();
        const offered = page.getByRole('option', { name: /its own lip movement/ });
        await expect(page.getByRole('listbox').getByRole('option').first()).toBeVisible();
        if (await offered.isVisible()) {
          await offered.click();
          await page.waitForLoadState('networkidle');
          const make = page.getByTestId('btn-make-episode');
          if (await make.isEnabled()) await make.click();
        } else {
          await page.keyboard.press('Escape');
        }
        await expect.soft(page.getByTestId('page-episodes'), name).toContainText(line, { timeout: 8000 });
      }
      expect(film.jobs, 'nothing is started').toBe(jobs);
    } finally { film.lacks = []; }
  });
});
