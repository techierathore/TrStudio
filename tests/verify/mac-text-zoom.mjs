// Real Mac app: does text grow with zoom, and is it big enough? (REQ-NFR-025, REQ-UI-109, REQ-UI-110,
// REQ-UI-111; owner run of 21 Nov 2026, point 1.3.)
//
// Why this exists: every earlier zoom check ran in a browser on the test host and measured where boxes
// sat. In the Mac app's own WebKit (the iPad-family engine) text-size-adjust divided every font size by
// the zoom, so boxes grew and text did not, and no check looked at text on the real screen. This one
// drives the BUILT app through Appium's mac2 driver on this Mac's real screen and measures the height of
// the real text runs macOS's accessibility reports, in screen points, on every screen it can reach:
//
//   1. at the first-open level (the app's own rule: screen width / ReferenceWidthPoints in
//      src/TrStudio/MainPage.xaml.cs, between 1.0 and 3.0), and
//   2. after two Cmd+= steps (level + 0.2), then Cmd+- twice to put the level back.
//
// It FAILS a screen when
//   - a text run did not grow with the level (grew less than half of what the level grew), or
//   - a text run, divided by the level, is under the floor: a run's height is its line box, at least
//     its font size, so height / level < 13 means text smaller than 13 px at actual size; or
//   - the left menu's entries, divided by the level, are under 15 (body text).
//
//   node tests/verify/mac-text-zoom.mjs [--app <path to TrStudio.app>] [--user <n>] [--level <first level>]
//   Appium must answer on the boot file's url (tests/.artifacts/verify/boot-4723.json) or localhost:4723.
//   The app must have no saved zoom level (a level equal to the screen's own is never saved).
//   Test users come from tests/verify/testsettings*.json; nothing secret is printed.
// Prints one line per screen and a summary; writes tests/.artifacts/verify/mac-text-zoom.json.
// Exit 0 every screen passed, 1 a screen failed, 2 the app or Appium could not be reached.
import { readFileSync, writeFileSync, mkdirSync, existsSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { openSession, parseSource, appPid, windowShot } from '../../.tfcore/utils/tf-appium.mjs';
import { ensureTestLibrary, testLibraryName } from './mac-test-library.mjs';
import { testSettings } from '../../.tfcore/utils/tf-testsettings.mjs';

const arg = (name, fallback) => { const i = process.argv.indexOf(`--${name}`); return i > 0 ? process.argv[i + 1] : fallback; };
const BOOT_FILE = 'tests/.artifacts/verify/boot-4723.json';
const BOOT = existsSync(BOOT_FILE) ? JSON.parse(readFileSync(BOOT_FILE, 'utf8')) : {};
const URL = BOOT.url || 'http://localhost:4723';
const BUNDLE = 'com.techierathore.trstudio';
const APP = arg('app', BOOT.app_path || '/Applications/TrStudio.app');
const USER = arg('user', '1');
const OUT = 'tests/.artifacts/verify/mac-text-zoom';
mkdirSync(OUT, { recursive: true });
const sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
const q = (t) => t.replace(/\\/g, '\\\\').replace(/'/g, "\\'");

const FLOOR_PX = 13;
const BODY_PX = 15;
const STEP = 0.1;

// ---- the level the app opens at on this screen: the same rule the app uses -------------------------
function firstLevel() {
  const fixed = arg('level', '');
  if (fixed) return +fixed;
  const src = readFileSync('src/TrStudio/MainPage.xaml.cs', 'utf8');
  const ref = +(src.match(/ReferenceWidthPoints\s*=\s*([0-9.]+)/) || [])[1];
  const width = +execFileSync('osascript', ['-l', 'JavaScript', '-e',
    "ObjC.import('AppKit'); $.NSScreen.mainScreen.frame.size.width"]).toString().trim();
  return Math.min(3, Math.max(1, Math.round((width / ref) * 10) / 10));
}

// ---- Appium helpers --------------------------------------------------------------------------------
let s;
const nodes = async () => parseSource(await s.source());
const activate = () => execFileSync('osascript', ['-e', `tell application id "${BUNDLE}" to activate`]);
async function keys(key, times) {
  // Cmd+= / Cmd+- through mac2's own key events (XCUIKeyModifierCommand = 1 << 4)
  for (let i = 0; i < times; i++) {
    await s.call('POST', '/execute/sync', { script: 'macos: keys', args: [{ keys: [{ key, modifierFlags: 16 }] }] });
    await sleep(500);
  }
  await sleep(1500);
}
async function control(text, types = '9, 10, 12, 14, 42, 54, 75') {
  for (const v of [`elementType IN {${types}} AND (label ==[c] '${q(text)}' OR title ==[c] '${q(text)}')`,
    `elementType IN {${types}} AND (label CONTAINS[c] '${q(text)}' OR title CONTAINS[c] '${q(text)}')`]) {
    const el = await s.find('-ios predicate string', v).catch(() => null);
    if (el) return el;
  }
  return null;
}
async function click(text) {
  const el = await control(text);
  if (!el) return false;
  await s.click(el);
  await sleep(2500);
  return true;
}

// The text runs on view: StaticText with words, inside the window below its title bar, not zero-sized.
function textRuns(all) {
  const win = all.find((n) => n.type === 'Window');
  if (!win) return [];
  return all.filter((n) => n.type === 'StaticText' && (n.value || n.label).trim().length > 0 && n.h >= 4 && n.w >= 4
    && n.y >= win.y + 30 && n.y + n.h <= win.y + win.h && n.x >= win.x && n.x + n.w <= win.x + win.w)
    .filter((n) => !(n.parent >= 0 && /ProgressIndicator|Slider|LevelIndicator|ValueIndicator/.test(all[n.parent].type)))
    // A progress bar reports its value ("82.64") as a run whose box is the bar itself, far wider than its
    // characters could draw; that is not text on screen.
    .filter((n) => !(/^[0-9.,%\s]+$/.test((n.value || n.label).trim()) && n.w > n.h * (n.value || n.label).trim().length * 1.5))
    .map((n) => ({ text: (n.value || n.label).trim().slice(0, 60), x: n.x - win.x, y: n.y - win.y, h: n.h, w: n.w,
      parent: n.parent >= 0 ? all[n.parent].type : '' }));
}

// The left menu's entries: text runs whose words are a menu label, in the sidebar's column.
const MENU = ['Avatar Studio', 'Characters', 'Image Studio', 'Video Studio', 'Voice Studio', 'Prompt Studio', 'Gallery',
  'Projects', 'Library', 'Account', 'Hardware & Setup', 'RunPod & Ops', 'Model Sources', 'Model Library',
  'Registry & Providers', 'ComfyUI Import', 'Content Policy'];

// ---- one screen --------------------------------------------------------------------------------------
async function measure(name, L0) {
  const L2 = Math.round((L0 + 2 * STEP) * 10) / 10;
  activate(); await sleep(800);
  const before = textRuns(await nodes());
  const pid = appPid(APP);
  if (pid) windowShot(pid, `${OUT}/${name}-first.png`);
  await keys('=', 2);
  const after = textRuns(await nodes());
  if (pid) windowShot(pid, `${OUT}/${name}-plus2.png`);
  await keys('-', 2);

  const expected = L2 / L0;
  const minGrowth = 1 + (expected - 1) / 2;
  const count = (list, t) => list.filter((x) => x.text === t).length;
  const pairs = [];
  for (const b of before) {
    if (count(before, b.text) !== 1 || count(after, b.text) !== 1) continue;
    const a = after.find((x) => x.text === b.text);
    // A run grew when its height or its width grew by at least half the level's step (width allows 1 pt of
    // rounding: macOS reports whole points), because WebKit reports some labels' heights a line box short
    // (seen 21 Nov 2026: "Disk free" visibly larger on screen, its height 21 → 22 pt, its width 1.13×).
    const hRatio = a.h / b.h;
    const wRatio = (a.w + 1) / b.w;
    pairs.push({ text: b.text, h1: b.h, h2: a.h, w1: b.w, w2: a.w, ratio: a.h / b.h, grew: Math.max(hRatio, wRatio) });
  }
  const notGrown = pairs.filter((p) => p.grew < minGrowth);
  const small = before.filter((t) => (t.h + 1) / L0 < FLOOR_PX);
  const menu = before.filter((t) => MENU.includes(t.text) && t.x < 500);
  const smallMenu = menu.filter((t) => (t.h + 1) / L0 < BODY_PX);
  const ratios = pairs.map((p) => p.ratio).sort((a, b) => a - b);
  const median = ratios.length ? ratios[Math.floor(ratios.length / 2)] : 0;
  const minPx = before.length ? Math.min(...before.map((t) => t.h / L0)) : 0;
  const problems = [];
  if (!before.length) problems.push('no text on view');
  if (pairs.length && notGrown.length) problems.push(`${notGrown.length} of ${pairs.length} text runs did not grow with the level (e.g. "${notGrown[0].text}" ${notGrown[0].h1} → ${notGrown[0].h2} pt)`);
  if (small.length) problems.push(`${small.length} text runs under ${FLOOR_PX} px at actual size (e.g. "${small[0].text}" ${(small[0].h / L0).toFixed(1)} px)`);
  if (smallMenu.length) problems.push(`menu entries under ${BODY_PX} px (e.g. "${smallMenu[0].text}" ${(smallMenu[0].h / L0).toFixed(1)} px)`);
  return { screen: name, level: L0, levelAfter: L2, expectedGrowth: +expected.toFixed(3), medianGrowth: +median.toFixed(3),
    texts: before.length, paired: pairs.length, smallestPx: +minPx.toFixed(1), menuSmallestPx: menu.length ? +Math.min(...menu.map((t) => t.h / L0)).toFixed(1) : null,
    pass: problems.length === 0, problems, notGrown, small: small.map((t) => ({ ...t, px: +(t.h / L0).toFixed(1) })), sample: pairs.slice(0, 6) };
}

// ---- sign-in through the form, test user from the settings files (never printed) ----------------------
// Typing through Appium does not reach the Mac app's web view fields (seen 21 Nov 2026), so sign-in goes
// through the repo's tools/mac-drive/signin.sh: CGEvent clicks and System Events key codes, values read
// from the settings file by the script itself and never passed on a command line or printed.
async function signIn(remember) {
  const u = (testSettings().TestUsers || {})[USER];
  if (!u || !u.Email || !u.Password) return 'test user has no email and password in the settings files';
  const all = await nodes();
  const centre = (n) => [Math.round(n.x + n.w / 2), Math.round(n.y + n.h / 2)];
  const email = all.find((n) => n.type === 'TextField' && /Email/i.test(n.label));
  const pwd = all.find((n) => n.type === 'SecureTextField' && /Password/i.test(n.label));
  const btn = all.find((n) => n.type === 'Button' && /^Sign in$/i.test(n.label));
  if (!email || !pwd || !btn) return 'the sign-in form is not on view';
  if (remember) {
    const box = all.find((n) => n.type === 'Switch' && /Remember me/i.test(n.label));
    if (box) { execFileSync('tools/mac-drive/macui', ['click', ...centre(box).map(String)]); await sleep(600); }
  }
  execFileSync('bash', ['tools/mac-drive/signin.sh', String(USER), ...centre(email), ...centre(pwd), ...centre(btn)].map(String));
  for (let i = 0; i < 30; i++) {
    if ((await nodes()).some((x) => x.type === 'Button' && /Toggle Sidebar/i.test(x.label || ''))) return '';
    await sleep(1000);
  }
  return 'still on Login 30 s after Sign in';
}

const results = [];
let exit = 0;
try {
  if (!existsSync(APP)) { console.log(`NOT-RUN no app at ${APP}`); process.exit(2); }
  try { execFileSync('curl', ['-sf', '-m', '5', `${URL}/status`]); } catch { console.log(`NOT-RUN Appium does not answer at ${URL}`); process.exit(2); }
  await ensureTestLibrary(APP); // BRD-213: a test library only, never the owner's
  s = await openSession(URL, { bundleId: BUNDLE, appPath: APP, extra: { 'appium:noReset': true, 'appium:skipAppKill': true, 'appium:arguments': ['--library', testLibraryName()] } });
  await sleep(6000);
  const L0 = firstLevel();
  console.log(`app ${APP}; first-open level on this screen ${L0}; after two Cmd+= ${Math.round((L0 + 0.2) * 10) / 10}`);

  const report = (r) => { results.push(r); console.log(`${r.pass ? 'PASS' : 'FAIL'} ${r.screen} — ${r.texts} texts, smallest ${r.smallestPx} px at actual size, growth ${r.medianGrowth} (level grew ${r.expectedGrowth})${r.problems.length ? ' — ' + r.problems.join('; ') : ''}`); };
  const inShell = async () => (await nodes()).some((x) => x.type === 'Button' && /Toggle Sidebar/i.test(x.label || ''));
  const signedInScreens = async () => {
    const creator = ['Avatar Studio', 'Characters', 'Image Studio', 'Video Studio', 'Voice Studio', 'Prompt Studio', 'Gallery', 'Projects', 'Library', 'Account'];
    const admin = ['Hardware & Setup', 'RunPod & Ops', 'Model Sources', 'Model Library', 'Registry & Providers', 'ComfyUI Import', 'Content Policy'];
    if (!(await control('Avatar Studio'))) await click('Switch to Creator');
    for (const label of creator) {
      if (!(await click(label))) { console.log(`SKIP ${label} — no menu entry on view`); continue; }
      report(await measure(label.toLowerCase().replace(/[^a-z]+/g, '-'), L0));
      if (label === 'Gallery' && (await click('Compare'))) { report(await measure('comparison', L0)); await click('Gallery'); }
    }
    await click('Switch to Management');
    for (const label of admin) {
      if (!(await click(label))) { console.log(`SKIP ${label} — no menu entry on view`); continue; }
      report(await measure(label.toLowerCase().replace(/[^a-z]+/g, '-'), L0));
    }
  };
  const signedOutScreens = async () => {
    report(await measure('login', L0));
    if (await click('Create an account')) { report(await measure('register', L0)); await click('Sign in'); }
    if (await click('Forgot password')) { report(await measure('forgot-password', L0)); if (!(await click('Back to sign in'))) await click('Sign in'); }
    if (await click('See the setup gate')) { report(await measure('setup-required', L0)); if (!(await click('Back to sign in'))) await click('Sign in'); }
  };
  // The app is left signed in or out as it was found: a kept sign-in is kept again with Remember me.
  const wasSignedIn = await inShell();
  if (wasSignedIn) {
    await signedInScreens();
    await click('Sign out');
    await signedOutScreens();
    const why = await signIn(true);
    if (why) { console.log(`FAIL signing back in — ${why}`); exit = 1; }
  } else {
    await signedOutScreens();
    const why = await signIn(false);
    if (why) { console.log(`FAIL sign-in — ${why}`); exit = 1; } else { await signedInScreens(); await click('Sign out'); }
  }
} catch (e) {
  console.log(`NOT-RUN Appium: ${String(e.message).slice(0, 200)}`);
  exit = 2;
} finally {
  if (s) await s.close();
}
const failed = results.filter((r) => !r.pass).length;
if (failed && exit === 0) exit = 1;
const smallest = results.length ? Math.min(...results.map((r) => r.smallestPx)) : null;
writeFileSync('tests/.artifacts/verify/mac-text-zoom.json', JSON.stringify({ app: APP, when: new Date().toISOString(), smallestPx: smallest, results }, null, 1));
console.log(`screens ${results.length}: ${results.length - failed} passed, ${failed} failed; smallest text on any screen ${smallest} px at actual size; JSON tests/.artifacts/verify/mac-text-zoom.json`);
process.exit(exit);
