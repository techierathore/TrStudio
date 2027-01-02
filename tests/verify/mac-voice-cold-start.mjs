// REQ-FN-193, REQ-NFR-039: the first Hindi line in the signed Mac app, from cold, and its playback. For the integration window, once the voice
// component is inside the app and a speaking model stands Verified in the test library. It uses the screen, so it is not part of a background run.
//
//   1. bash .tfcore/utils/tf-verify-boot.sh --head maccatalyst      (the signed Release app, on the test library)
//   2. node tests/verify/mac-real-app.mjs signin 1
//   3. node tests/verify/mac-voice-cold-start.mjs
//
// It makes one line, plays it, and quits the app. Each step prints one line; the first FAIL ends it with exit 1.
// What only a person can say is asked for at the end: that the Hindi was heard and is right, and that Talk asked for the microphone.
import { execFileSync, spawnSync } from 'node:child_process';
import { openSession, parseSource, appPid } from '../../.tfcore/utils/tf-appium.mjs';
import { ensureTestLibrary, launchArguments } from './mac-test-library.mjs';
import { boot } from './mac-port.mjs';

const BOOT = boot();
const APP = BOOT.app_path;
const VOICE = `${APP}/Contents/Resources/voice`;
const LINE = 'नमस्ते, यह पहली आवाज़ है।';
const sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
const run = (...command) => spawnSync(command[0], command.slice(1), { encoding: 'utf8' });
const helpers = () => run('pgrep', '-f', `${VOICE}/python/bin/`).stdout.split('\n').filter(Boolean).map(Number);

function say(step, good, why = '') {
  console.log(`STEP ${step} ${good ? 'PASS' : 'FAIL'} ${why}`);
  if (!good) process.exit(1);
}

/** Drives the app with the steps every other Mac check uses. */
function act(...words) {
  const out = execFileSync('node', ['tests/verify/mac-real-app.mjs', ...words], { encoding: 'utf8' }).trim();
  say(words[0], / PASS /.test(out), out.split('\n').pop());
}

const checked = run('python3', '-B', 'tools/local-voice/package/voice_package.py', 'check', VOICE, '--signed', '--app', APP);
say('component', checked.status === 0, checked.stdout.trim().split('\n').slice(0, 5).join(' / '));
say('cold', helpers().length === 0, 'no helper runs before the first use');

await ensureTestLibrary(APP);
const s = await openSession(BOOT.url, { bundleId: BOOT.bundle_id, appPath: APP, extra: { 'appium:noReset': true, 'appium:skipAppKill': true, 'appium:arguments': launchArguments() } });
const words = async () => parseSource(await s.source()).map((x) => `${x.label || ''} ${x.value || ''}`).join('\n');
const clock = (text) => (text.match(/(\d+):(\d\d) \/ (\d+):(\d\d)/) || []).slice(1).map(Number);

act('click', 'Voice Studio');
act('type', 'Type the narration', LINE);
const vClicked = Date.now();
act('click', 'Generate voice');
let vSaidStarting = false, vText = '', vMost = 0;
while (Date.now() - vClicked < 6 * 60 * 1000) {
  vText = await words();
  vSaidStarting ||= vText.includes('Starting Local voice…');
  vMost = Math.max(vMost, helpers().length);
  if (/Narration ready/.test(vText) || (clock(vText).length === 4 && !/Synthesizing…|Starting Local voice…/.test(vText))) break;
  await sleep(250);
}
const [, , vMinutes, vSeconds] = clock(vText);
say('one click', clock(vText).length === 4 && vMinutes * 60 + vSeconds >= 1, `a line of ${vMinutes}:${vSeconds} after ${Math.round((Date.now() - vClicked) / 1000)} s, "Starting Local voice…" ${vSaidStarting ? 'was seen' : 'was not seen (the start was quicker than the look)'}`);
say('one helper', vMost === 1 && helpers().length === 1, `${vMost} at most`);

const vHelper = helpers()[0];
const vParent = Number(run('ps', '-o', 'ppid=', '-p', String(vHelper)).stdout.trim());
say('private', vParent === appPid(APP) && run('lsof', '-a', '-p', String(vHelper), '-i').stdout.trim() === '', 'the app started it, and it has no network connection or port');

act('click', 'Play');
await sleep(1500);
const [vAt, vAtSeconds] = clock(await words());
say('playback', vAt * 60 + vAtSeconds >= 1, `the player stands at ${vAt}:${vAtSeconds}; it moves only when the sound itself is played`);

act('quit');
for (let i = 0; i < 20 && helpers().length > 0; i++) await sleep(500);
say('nothing left', helpers().length === 0, 'no helper 10 s after the app was quit');
console.log('LISTEN: was the Hindi line heard, and was it right? Then open the app again, press Talk on Voice Studio, allow the microphone, say a line, press Stop listening: the words stand in the box and the orange microphone dot is gone.');
