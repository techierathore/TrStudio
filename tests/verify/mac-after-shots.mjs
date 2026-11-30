// Owner run of 21 Nov 2026, point 6: one window screenshot each of Login, Hardware & Setup and Registry &
// Providers from the installed app at its first-open level, into docs/screenshots/Nov-21-Run/after.
// Signs in as test user 1 through tools/mac-drive/signin.sh (values read by that script, never printed),
// signs out again and quits, so the app is left as it was found.
//   node tests/verify/mac-after-shots.mjs
import { appiumPort } from './mac-port.mjs';
import { mkdirSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { openSession, parseSource, appPid, windowShot } from '../../.tfcore/utils/tf-appium.mjs';
import { ensureTestLibrary, testLibraryName } from './mac-test-library.mjs';

const APP = '/Applications/TrStudio.app';
const BUNDLE = 'com.techierathore.trstudio';
const OUT = 'docs/screenshots/Nov-21-Run/after';
mkdirSync(OUT, { recursive: true });
const sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
const q = (t) => t.replace(/'/g, "\\'");

await ensureTestLibrary(APP); // BRD-213: a test library only, never the owner's

const s = await openSession(`http://localhost:${appiumPort()}`, { bundleId: BUNDLE, appPath: APP, extra: { 'appium:noReset': true, 'appium:skipAppKill': true, 'appium:arguments': ['--library', testLibraryName()] } });
const nodes = async () => parseSource(await s.source());
const inShell = async () => (await nodes()).some((x) => x.type === 'Button' && /Toggle Sidebar/i.test(x.label || ''));
async function click(label) {
  for (const v of [`elementType IN {9, 10, 12, 14, 42, 54, 75} AND label ==[c] '${q(label)}'`, `elementType IN {9, 10, 12, 14, 42, 54, 75} AND label CONTAINS[c] '${q(label)}'`]) {
    const el = await s.find('-ios predicate string', v).catch(() => null);
    if (el) { await s.click(el); await sleep(2500); return true; }
  }
  return false;
}
const shot = (name) => { const pid = appPid(APP); windowShot(pid, `${OUT}/${name}.png`); console.log(`SHOT ${OUT}/${name}.png`); };
try {
  execFileSync('osascript', ['-e', `tell application id "${BUNDLE}" to activate`]);
  await sleep(10000);
  if (await inShell()) { await click('Sign out'); }
  shot('Login');
  const all = await nodes();
  const c = (n) => [Math.round(n.x + n.w / 2), Math.round(n.y + n.h / 2)];
  const email = all.find((n) => n.type === 'TextField' && /Email/i.test(n.label));
  const pwd = all.find((n) => n.type === 'SecureTextField' && /Password/i.test(n.label));
  const btn = all.find((n) => n.type === 'Button' && /^Sign in$/i.test(n.label));
  // on a freshly opened window the first click only focuses the window: click once before typing
  execFileSync('tools/mac-drive/macui', ['click', ...c(email).map(String)]); await sleep(700);
  execFileSync('bash', ['tools/mac-drive/signin.sh', '1', ...c(email), ...c(pwd), ...c(btn)].map(String));
  for (let i = 0; i < 30 && !(await inShell()); i++) await sleep(1000);
  if (!(await inShell())) { windowShot(appPid(APP), 'tests/.artifacts/verify/mac/after-shots-signin-failed.png'); throw new Error('sign-in did not finish (window: tests/.artifacts/verify/mac/after-shots-signin-failed.png)'); }
  if (!(await click('Hardware & Setup'))) { await click('Switch to Management'); await click('Hardware & Setup'); }
  await sleep(2000); shot('HardWare-N-Setup');
  await click('Registry & Providers'); await sleep(2000); shot('Registry-Providers');
  await click('Sign out');
} finally {
  await s.close();
  execFileSync('osascript', ['-e', `tell application id "${BUNDLE}" to quit`]);
  console.log('quit the app');
}
