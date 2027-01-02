import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as http from 'http';
import * as fs from 'fs';
import * as path from 'path';
// @ts-ignore the framework's own mask for page pictures (no secret is ever in one)
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import { address, filmComfy, Graph, listen, of, pointAt, read, tone, wav, words } from './film-comfy';

// Phase 4 (BRD-287, BRD-293 to BRD-298): a talking shot made from Episodes, as the workflow ComfyUI gets (REQ-FN-155, REQ-FN-158 to
// REQ-FN-161, REQ-UI-181), and the speech check on the run card and on Hardware & Setup (REQ-UI-180). Black box against the test host.
// Stand-ins outside the app, small HTTP servers on free ports: ComfyUI (film-comfy.ts), the Local voice and the speech check. The writer
// is the test host's own: it gives each shot's staging and action back as the shot's first picture. Nothing reaches a real program.
// The script is docs/reference/The-Tea-Stall-Part-1-3shots.json with a fresh series id and title, and a fourth shot where two people talk.
// The tests share one finished episode; they are not serial, so one that fails does not hide the others.

const ROOT = path.resolve('tests', '.artifacts', 'verify', 'speech');
const MEDIA = path.join('tests', 'assets', 'sample-media');
const STAMP = Date.now().toString(36);
const USER = `speech-${STAMP}`;
const SCRIPT = path.join('docs', 'reference', 'The-Tea-Stall-Part-1-3shots.json');
const HEARD_WRONG = 'दूद उबल गया';
const AGE: Record<string, string> = { Ravi: '60-year-old', Sunil: '24-year-old', Meera: '28-year-old' };
const TALK = {
  shotNumber: 4, seen: 'Meera looks at the glasses and Sunil nods.', characters: ['Meera', 'Sunil'], seconds: 8,
  lines: [{ by: 'Meera', words: 'एक कटिंग, भैया।' }, { by: 'Sunil', words: 'अभी लाया, दीदी।' }],
};
type Line = { by: string; words: string };
const linesOf = (shot: any): Line[] => shot.lines ?? [{ by: shot.spokenBy, words: shot.spoken }];

const film = filmComfy({ clip: path.join(MEDIA, 'sample-clip.mp4'), frame: path.join(MEDIA, 'sample-a.png') });
// The still a line is spoken from: the words it is drawn with, and what each picture it is drawn from shows, in order.
function still(g: Graph, line: number) {
  const id = g[g[`speak${line}`].inputs.avatar[0]].inputs.image[0] as string;
  const from = Object.keys(g).filter((k) => new RegExp(`^${id}-fit\\d+$`).test(k)).sort();
  return { text: g[`${id}-yes`].inputs.text as string, from: from.map((k) => film.asked(film.loaded(g, g[k].inputs.image[0]))) };
}

interface Made { title: string; shots: any[]; jobs: Graph[]; speaks: { text: string; seed: number }[]; checks: { kind: 'sound' | 'file'; text: string; same: boolean }[]; estimate: string; doing: string[]; facts: string; }

test.describe('Episodes, talking film shots: shot direction and the speech check', () => {
  let context: BrowserContext;
  let page: Page;
  let before: Record<string, string> | undefined;
  let right: Made | undefined;
  const speaks: Made['speaks'] = [];
  const checks: Made['checks'] = [];
  let wrong = new Set<string>(); // lines that are always heard as HEARD_WRONG

  const voice = http.createServer(async (req, res) => {
    // Only a server that names a parler model is taken for a Local voice of the user's; anything else on this Mac leaves the line to the app's own voice.
    if (req.url === '/health') return res.end(JSON.stringify({ ready: true, model: 'parler (stand-in)' }));
    const body = await read(req);
    if (!body.text) return res.end('{}');
    speaks.push({ text: body.text, seed: Number(body.seed) });
    res.setHeader('content-type', 'audio/wav'); res.setHeader('X-Audio-Seconds', '3'); res.end(wav(tone(body.text)));
  });
  const speech = http.createServer(async (req, res) => {
    if (req.url === '/health') return res.end(JSON.stringify({ ready: true, model: 'stand-in' }));
    const body = await read(req), same = !wrong.has(body.text);
    checks.push({ kind: body.path ? 'file' : 'sound', text: body.text, same });
    res.end(JSON.stringify(same ? { heard: body.text, match: 98, same } : { heard: HEARD_WRONG, match: 41, same }));
  });

  test.beforeAll(async ({ browser }) => {
    fs.mkdirSync(ROOT, { recursive: true });
    await listen(voice); await listen(speech); await listen(film.server);
    context = await browser.newContext({ baseURL: test.info().project.use.baseURL as string, viewport: { width: 1280, height: 1000 } });
    page = await context.newPage();
    guardScreenshots(page);
    page.setDefaultTimeout(30000);
    before = await pointAt(context.request, film.server, voice, speech);
    await context.request.post('/test/h3-rates/clear'); // nothing measured yet: the shipped estimate shows
    const { token } = await (await context.request.post(`/test/session?role=Owner&userId=${USER}`)).json();
    await page.goto('/dev/session');
    await page.waitForLoadState('networkidle');
    await expect(async () => {
      await page.locator('#devtoken').fill(token);
      await page.locator('#devtoken').press('Tab');
      await expect(page.locator('#devtoken')).toHaveValue(token, { timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await page.getByTestId('dev-establish').click();
    await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
    // The running app takes a new voice address from Hardware & Setup only.
    await page.goto('/admin/setup/hardware');
    await expect(page.getByTestId('card-local-voice')).toBeVisible({ timeout: 30000 });
    await page.waitForLoadState('networkidle');
    await page.getByTestId('input-local-voice-address').fill(address(voice));
    await page.getByTestId('btn-connect-local-voice').click();
    await expect(page.getByTestId('text-local-voice-result')).toContainText(`Connected at ${address(voice)}`, { timeout: 20000 });
  });

  test.afterAll(async () => {
    if (before) await context.request.post('/test/addresses/restore', { data: before }).catch(() => {});
    await context?.close();
    for (const server of [voice, speech, film.server]) { server.close(); server.closeAllConnections(); }
  });

  /** Another way than This Mac shows only after Look for ComfyUI is pressed. */
  async function lookForOthers() {
    const look = page.getByTestId('btn-other-ways');
    if (await look.isVisible()) {
      await look.click();
      await expect(look).toBeHidden({ timeout: 20000 });
      await page.waitForLoadState('networkidle');
    }
  }

  async function pickOption(testId: string, text: RegExp) {
    if (testId === 'select-episode-talking') await lookForOthers();
    await page.locator(`[data-testid="${testId}"][role="combobox"], [data-testid="${testId}"] [role="combobox"], [data-testid="${testId}"] button`).first().click();
    await page.getByRole('option', { name: text }).first().click({ timeout: 20000 });
  }

  async function makeEpisode(tag: string, wrongLines: string[]): Promise<Made> {
    const script = JSON.parse(fs.readFileSync(SCRIPT, 'utf8'));
    script.seriesId = 800000 + Math.floor(Math.random() * 90000);
    script.title = `Speech ${tag} ${STAMP}`;
    script.parts[0].shots.push(TALK);
    script.parts[0].totalSeconds += TALK.seconds;
    const file = path.join(ROOT, `speech-${tag}.json`);
    fs.writeFileSync(file, JSON.stringify(script));
    wrong = new Set(wrongLines);
    await page.goto('/episodes');
    await expect(page.getByTestId('page-episodes')).toBeVisible({ timeout: 30000 });
    await page.waitForLoadState('networkidle');
    await page.locator('[data-testid="btn-pick-file"] input[type="file"]').setInputFiles(file);
    await expect(page.getByTestId('episode-read')).toBeVisible({ timeout: 20000 });
    await pickOption('select-episode-model', /^Local/);
    await expect(page.getByTestId('block-h3')).toBeVisible({ timeout: 20000 });
    await page.waitForLoadState('networkidle');
    await pickOption('select-episode-talking', /picture \+ voice line, its own lip movement/);
    await page.getByTestId('btn-h3-size-480x864').click();
    await pickOption('select-episode-voice', /^Local voice/);
    const from = [film.shots.length, speaks.length, checks.length];
    await expect(page.getByTestId('btn-make-episode')).toBeEnabled({ timeout: 30000 });
    const estimate = await page.getByTestId('text-h3-estimate').innerText();
    await page.getByTestId('btn-make-episode').click();
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: script.title });
    const doing = new Set<string>(); // what the run card says while it works
    await expect.poll(async () => {
      for (const text of await card.getByTestId('take-h3-current').allInnerTexts()) doing.add(text.replace(/\s+/g, ' '));
      return card.getByTestId('badge-run-state').innerText({ timeout: 60000 });
    }, { timeout: 240000, intervals: [250] }).toMatch(/Done|Failed|Stopped/);
    const facts = await card.getByTestId('episode-facts').innerText({ timeout: 5000 }).catch(() => '');
    await page.screenshot({ path: path.join(ROOT, `${tag}.png`), fullPage: true });
    return { title: script.title, shots: script.parts[0].shots, jobs: film.shots.slice(from[0]), speaks: speaks.slice(from[1]), checks: checks.slice(from[2]), estimate, doing: [...doing], facts };
  }

  // The first episode: every line is heard right, so each shot is one ComfyUI job.
  async function runRight(): Promise<Made> {
    right ??= await makeEpisode('right', []);
    expect(right.jobs, 'one ComfyUI job for each shot').toHaveLength(right.shots.length);
    return right;
  }

  test('REQ-FN-155 a talking shot is one ComfyUI job: each line and a picture drawn from its own speaker go to the talkinghead node, 25 frames a second', async () => {
    test.setTimeout(600000);
    const r = await runRight();
    r.shots.forEach((shot, i) => {
      const g = r.jobs[i], lines = linesOf(shot);
      expect(of(g, 'TalkingheadSpeak'), `shot ${i + 1}: one talking picture for each line`).toHaveLength(lines.length);
      expect(of(g, 'LoadAudio')).toHaveLength(lines.length);
      lines.forEach((line, n) => {
        expect(film.loaded(g, g[`speak${n}`].inputs.audio[0]).includes(tone(line.words)), `shot ${i + 1} says "${line.words}"`).toBeTruthy();
        expect(still(g, n).from[0], `${line.by} says it`).toContain(AGE[line.by]);
      });
      expect(g.clip.inputs.fps).toBe(25);
      // Several lines are seen and heard one after the other.
      expect(g.clip.inputs.images[0]).toBe(lines.length > 1 ? 'cut1' : 'speak0');
      expect(g.clip.inputs.audio[0]).toBe(lines.length > 1 ? 'then1' : 'line0');
      expect(of(g, 'LTXVAddGuide'), 'no silent movement in a talking shot').toHaveLength(0);
    });
    const talk = r.jobs[3];
    expect([talk.cut1.inputs.image1[0], talk.cut1.inputs.image2[0], talk.then1.inputs.audio1[0], talk.then1.inputs.audio2[0]]).toEqual(['speak0', 'speak1', 'line0', 'line1']);
  });

  test('REQ-UI-177 the time it will take shows before Make episode, 36 seconds for each second of film, and "Shot n of m" while it runs', async () => {
    test.setTimeout(600000);
    const r = await runRight();
    const told = /About (\d+) min.*?([\d.]+) s of video.*?0\.6 min a second/s.exec(r.estimate);
    expect(told, r.estimate).not.toBeNull();
    expect(Math.abs(Number(told![1]) - Number(told![2]) * 0.6), r.estimate).toBeLessThanOrEqual(1);
    r.shots.forEach((_, i) => expect(r.doing.join(' | ')).toMatch(new RegExp(`Shot ${i + 1} of ${r.shots.length}`)));
  });

  test('REQ-FN-156 film shots offer three sizes, and 480 x 864 gives a vertical file of 1080 x 1920', async () => {
    test.setTimeout(600000);
    const r = await runRight();
    expect(r.facts.replace(/\s+/g, '')).toMatch(/1080[x×]1920/);
    await page.goto('/episodes');
    await page.waitForLoadState('networkidle');
    await pickOption('select-episode-model', /^Local/);
    await expect(page.getByTestId('seg-h3-size').getByRole('radio')).toHaveCount(3, { timeout: 20000 });
    for (const size of ['768x1344', '480x864', '640x640']) await expect(page.getByTestId(`btn-h3-size-${size}`)).toBeVisible();
    await page.getByTestId('btn-h3-size-480x864').click();
    await expect(page.getByTestId('select-h3-big-shot')).toBeVisible();
    await page.getByTestId('btn-h3-size-768x1344').click();
    await expect(page.getByTestId('select-h3-big-shot')).toHaveCount(0);
  });

  test('REQ-UI-185 a shot of two people with a line each is one clip: one speaks her line in her own picture, then the other his', async () => {
    test.setTimeout(600000);
    const r = await runRight(), g = r.jobs[3];
    expect(of(g, 'SaveVideo'), 'one clip').toHaveLength(1);
    expect(of(g, 'TalkingheadLoadAvatar'), 'a picture for each speaker').toHaveLength(2);
    TALK.lines.forEach((line, n) => {
      const { text, from } = still(g, n), other = TALK.lines[1 - n].by;
      expect(film.loaded(g, g[`speak${n}`].inputs.audio[0]).includes(tone(line.words)), `line ${n + 1} is ${line.by}'s`).toBeTruthy();
      expect(from[0]).toContain(AGE[line.by]);
      expect(text).toContain(`${line.by} alone`);
      expect(text).not.toContain(`${other} alone`);
      expect(text, `${line.by}'s own picture is not told to show both`).not.toMatch(/two-shot|together|both faces|all faces|facing each other/i);
    });
    expect([g.cut1.inputs.image1[0], g.cut1.inputs.image2[0]], 'one after the other').toEqual(['speak0', 'speak1']);
  });

  test('REQ-FN-158 every spoken line is drawn as a close-up or medium close-up of its speaker facing the camera, never wide', async () => {
    test.setTimeout(600000);
    const r = await runRight();
    r.shots.forEach((shot, i) => linesOf(shot).forEach((line, n) => {
      const { text } = still(r.jobs[i], n), which = `shot ${i + 1}, ${line.by}`;
      expect.soft(text, `${which} is a close-up or medium close-up`).toMatch(/(medium )?close-up/i);
      expect.soft(text, `${which} faces the camera`).toMatch(/facing the camera|straight to the camera/i);
      expect.soft(text.replace(/never a wide shot/gi, ''), `${which} is not wide`).not.toMatch(/\b(wide|long|establishing|full)[ -]?(shot|angle)\b/i);
    }));
  });

  test('REQ-FN-159 when Sunil speaks to Meera he is alone and close, looking a little off camera towards her, never one behind the other', async () => {
    test.setTimeout(600000);
    const { text } = still((await runRight()).jobs[2], 0);
    expect(text).toContain('Sunil');
    expect(text.replace(/neither behind the other/gi, ''), 'nobody is behind anybody').not.toMatch(/\bbehind\b|over[- ]the[- ]shoulder/i);
    expect(text, 'he is alone and close').toMatch(/close-up of Sunil alone/i);
    expect(text, 'never both in the frame').not.toMatch(/facing each other|both faces/i);
    expect(text, 'he looks a little off camera towards her').toMatch(/looking a little off camera towards/i);
  });

  test('REQ-FN-160 every character of a shot goes as an own picture, the speaker first, and the words say which picture is which person', async () => {
    test.setTimeout(600000);
    const r = await runRight();
    const people = [['Ravi'], ['Sunil'], ['Sunil', 'Meera'], ['Meera', 'Sunil']];
    people.forEach((names, i) => names.forEach((name, at) => {
      const seen = film.asked(film.pictures(r.jobs[i])[at]);
      expect(seen, `shot ${i + 1}, picture ${at + 1} is ${name}`).toContain(AGE[name]);
      expect(seen).toMatch(/frontal head portrait/);
    }));
    // The numbers in the words of a still are the numbers of the pictures that still is drawn from.
    r.shots.forEach((shot, i) => linesOf(shot).forEach((line, n) => {
      const { text, from } = still(r.jobs[i], n);
      const named = [...text.matchAll(/Image (\d+) is (Ravi|Sunil|Meera)/g)];
      expect.soft(named.map((m) => m[2]), `shot ${i + 1}: the words name ${line.by}`).toContain(line.by);
      for (const [said, number, name] of named) expect.soft(from[Number(number) - 1] ?? 'no such picture', `shot ${i + 1}, ${line.by}'s line: "${said}"`).toContain(AGE[name]);
    }));
  });

  test('REQ-FN-161 a shot shows what its line speaks of (the flame; milk in the vessel, crushed ginger) and keeps one hard action', async () => {
    test.setTimeout(600000);
    const r = await runRight();
    const [ravi, sunil] = [0, 1].map((i) => still(r.jobs[i], 0).text);
    expect.soft(ravi, 'the flame').toMatch(/flame on the burner/i);
    expect.soft(sunil, 'the milk').toMatch(/milk[^.]*vessel/i);
    expect.soft(sunil, 'the ginger').toMatch(/crushed ginger/i);
    // Shot 1 of the script lifts the shutter and lights the stove; one of the two is kept.
    expect.soft((ravi.match(/\b(lifts|lights)\b/gi) ?? []).length, 'one hard action').toBeLessThanOrEqual(1);
  });

  test('REQ-UI-181 a talking shot of an episode is made again alone, with the note in its request', async () => {
    test.setTimeout(600000);
    const r = await runRight();
    const from = [film.jobs, speaks.length];
    await page.goto('/episodes');
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: r.title });
    await expect(card.getByTestId('badge-run-state')).toHaveText('Done', { timeout: 60000 });
    await card.getByTestId('btn-remake-shot-2').click();
    await card.getByTestId('field-remake-note').fill('The milk can must be in his left hand.');
    await card.getByTestId('btn-remake-shot-go').click();
    await expect.poll(() => film.jobs, { timeout: 120000 }).toBeGreaterThan(from[0]);
    await expect(card.getByTestId('badge-run-state')).toHaveText('Done', { timeout: 120000 });
    expect([film.jobs - from[0], speaks.length - from[1]], 'one clip, no new picture and no new voice line').toEqual([1, 0]);
    const again = film.shots.at(-1)!;
    expect(still(again, 0).from[0]).toContain(AGE.Sunil);
    expect(words(again).join('\n'), 'the note is in the request').toContain('The milk can must be in his left hand');
  });

  test('REQ-UI-180 a line heard wrong is made again up to three tries then fails on the run card with what was heard; a right line shows its check; Hardware & Setup says whether the speech check answers', async () => {
    test.setTimeout(900000);
    const ok = await runRight();
    // Right lines: every voice line and every finished shot's sound was checked, once.
    for (const shot of ok.shots) {
      for (const line of linesOf(shot)) expect(ok.checks.filter((c) => c.kind === 'sound' && c.text === line.words), `voice line "${line.words}"`).toHaveLength(1);
      const all = linesOf(shot).map((line) => line.words).join(' ');
      expect(ok.checks.filter((c) => c.kind === 'file' && c.text === all), `the sound of shot ${shot.shotNumber}`).toHaveLength(1);
    }
    await page.goto('/episodes');
    const okRun = page.getByTestId('card-episode-run-1').filter({ hasText: ok.title });
    await expect(okRun.getByTestId('badge-run-state')).toHaveText('Done', { timeout: 60000 });
    for (const shot of ok.shots) await expect(okRun.getByTestId(`badge-speech-${shot.shotNumber}`)).toHaveText('Words right');
    await expect(okRun.getByTestId('badge-voice-failed')).toHaveCount(0);

    // Shot 2's line is always heard as something else.
    const line2 = ok.shots[1].spoken;
    const bad = await makeEpisode('wrong', [line2]);
    expect(bad.checks.filter((c) => c.kind === 'sound' && c.text === line2).map((c) => c.same), 'the line is made and heard three times in all').toEqual([false, false, false]);
    const made = bad.speaks.filter((s) => s.text === line2);
    expect(made, 'the voice made the line three times').toHaveLength(3);
    expect(new Set(made.map((s) => s.seed)).size, 'each try with a new seed').toBe(3);
    for (const g of bad.jobs) expect(of(g, 'LoadAudio').some((_, n) => film.loaded(g, `line${n}`).includes(tone(line2))), 'no video from the wrong line').toBeFalsy();
    const card = page.getByTestId('card-episode-run-1').filter({ hasText: bad.title });
    await expect(card.getByTestId('badge-voice-failed')).toContainText('Failed after 3 tries', { timeout: 30000 });
    await expect(card.getByTestId('badge-voice-failed')).toContainText(HEARD_WRONG);
    await expect(card.getByTestId('shot-voice-failed')).toContainText('Shot 2 voice');
    await page.screenshot({ path: path.join(ROOT, 'voice-failed.png'), fullPage: true });
    // The lines heard right were not made again (at most the one making; an earlier run's kept line is used as it is).
    for (const shot of [ok.shots[0], ok.shots[2]]) expect(bad.speaks.filter((s) => s.text === shot.spoken).length).toBeLessThanOrEqual(1);

    // Hardware & Setup: the Local voice card says whether the speech check answers.
    await page.goto('/admin/setup/hardware');
    await expect(page.getByTestId('card-local-voice')).toBeVisible({ timeout: 30000 });
    await page.waitForLoadState('networkidle');
    const at = address(speech);
    await page.getByTestId('btn-connect-local-voice').click();
    await expect(page.getByTestId('text-speech-check')).toContainText(`Speech check: answers at ${at}`, { timeout: 30000 });
    await page.screenshot({ path: path.join(ROOT, 'hardware-speech-up.png') });
    speech.close(); speech.closeAllConnections();
    await page.getByTestId('btn-connect-local-voice').click();
    await expect(page.getByTestId('text-speech-check')).toContainText(`Speech check: does not answer at ${at}`, { timeout: 60000 });
    await page.screenshot({ path: path.join(ROOT, 'hardware-speech-down.png') });
  });
});
