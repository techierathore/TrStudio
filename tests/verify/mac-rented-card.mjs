// Real clicks in the real Mac app for the rented card (owner, 23 Dec 2026: "using TrStudio only"). Test library only.
//   node tests/verify/mac-rented-card.mjs <record name> <step> [<step> ...]
// Steps, run in one Appium session (tf-verify-boot.sh start --head maccatalyst made the app and the hold on the screen):
//   click:<label>  clickx:<exact label>  type:<field label>=<text>  pick:<box label>=<option>  shot:<name>  see:<words>[@seconds]
//   file:<full path> (in an open file window)  gone:<words>[@seconds]  dump  size:<w>x<h>  secret:<field label>=<json file>#<key>
// Each step prints one line. Clicks and pictures are added to tests/.artifacts/rented-card-by-clicks/<record name>.jsonl.
// secret: typed through Appium, which must run with --log-level error; the value is never printed, logged or put on the clipboard.
import { appendFileSync, mkdirSync, readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { execFileSync } from 'node:child_process';
import { openSession, parseSource, appPid, resizeWindow, windowShot, bootRecord } from '../../.tfcore/utils/tf-appium.mjs';
import { ensureTestLibrary, launchArguments } from './mac-test-library.mjs';

const BOOT = bootRecord('tests/.artifacts/verify/boot-4723.json');
const given = process.argv.slice(2);
// where the pictures and the list of clicks go: another folder is given first, as dir:<folder>
const ROOT = given[0]?.startsWith('dir:') ? given.shift().slice(4) : 'tests/.artifacts/rented-card-by-clicks';
const [record, ...steps] = given;
mkdirSync(`${ROOT}/shots`, { recursive: true });
await ensureTestLibrary(BOOT.app_path); // BRD-213: a test library only, never the owner's
const sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
const q = (t) => t.replace(/\\/g, '\\\\').replace(/'/g, "\\'");
const s = await openSession(BOOT.url || 'http://localhost:4723', { bundleId: BOOT.bundle_id, appPath: BOOT.app_path, extra: { 'appium:noReset': true, 'appium:skipAppKill': true, 'appium:arguments': launchArguments() } });
const note = (o) => appendFileSync(`${ROOT}/${record}.jsonl`, JSON.stringify({ at: new Date().toISOString(), ...o }) + '\n');
const words = (n) => `${n.label || ''} ${n.value || ''} ${n.title || ''}`;
const nodes = async () => parseSource(await s.source());
const win = () => s.find('-ios predicate string', 'elementType == 4');
const CLICKABLE = '9, 10, 12, 14, 16, 39, 40, 42, 54, 75, 48';

async function find(text, types, exact) {
  const w = await win();
  for (const op of exact ? ['==[c]'] : ['==[c]', 'BEGINSWITH[c]', 'CONTAINS[c]']) {
    const t = q(text);
    const els = await s.findAll('-ios predicate string', `elementType IN {${types}} AND (label ${op} '${t}' OR title ${op} '${t}' OR placeholderValue ${op} '${t}')`, w).catch(() => []);
    if (els.length) return els[0];
  }
  return null;
}

// Scrolls the page, as a person would, until the control is inside the window.
async function onView(get) {
  let el = await get();
  for (let i = 0; el && i < 25; i++) {
    const w = await s.call('GET', `/element/${await win()}/rect`);
    const r = await s.call('GET', `/element/${el}/rect`);
    if (r.height > 0 && r.y > w.y + 70 && r.y + Math.min(r.height, 60) < w.y + w.height - 30) return el;
    const down = r.y > w.y + 70;
    await s.call('POST', '/execute/sync', { script: 'macos: scroll', args: [{ x: r.x + Math.min(r.width / 2, 100), y: w.y + w.height / 2, deltaX: 0, deltaY: down ? -220 : 220 }] });
    await sleep(350);
    el = await get();
  }
  return el;
}

let bad = 0;
const say = (ok, line) => { if (!ok) bad++; console.log(`${ok ? 'ok  ' : 'FAIL'} ${line}`); };

async function waitWords(text, secs, want) {
  const until = Date.now() + secs * 1000;
  for (;;) {
    const hit = (await nodes()).find((n) => words(n).toLowerCase().includes(text.toLowerCase()));
    if (!!hit === want) return hit || true;
    if (Date.now() > until) return null;
    await sleep(1500);
  }
}

try {
  for (const step of steps) {
    const at = step.indexOf(':'), kind = at < 0 ? step : step.slice(0, at), arg = at < 0 ? '' : step.slice(at + 1);
    const cut = arg.indexOf('='), left = cut < 0 ? arg : arg.slice(0, cut), right = cut < 0 ? '' : arg.slice(cut + 1);
    if (kind === 'click' || kind === 'clickx') {
      const el = await onView(() => find(arg, CLICKABLE, kind === 'clickx')) || await onView(() => find(arg, '1, 3, 48', true)); // a drop-down box is a plain group
      if (!el) { say(false, `click "${arg}": no such control`); break; }
      await s.click(el); await sleep(1200); note({ click: arg }); say(true, `clicked "${arg}"`);
    } else if (kind === 'type' || kind === 'secret') {
      let text = right;
      if (kind === 'secret') {
        // <json file>#<key>, or a plain one-line file (such as ~/.cache/huggingface/token) when no #key is given
        const [file, key] = right.split('#'); const raw = readFileSync(file.replace(/^~/, homedir()), 'utf8');
        text = key ? JSON.parse(raw)[key] : raw.trim();
      }
      const el = await onView(() => find(left, '49, 50, 52'));
      if (!el || typeof text !== 'string' || !text) { say(false, `type into "${left}": no such field or no text`); break; }
      await s.click(el);
      if (kind === 'type') await s.call('POST', `/element/${el}/clear`, {}).catch(() => {});
      let now = false;
      if (kind === 'secret') { now = await s.type(el, text); await sleep(500); } else {
        // one pass of real keys, then up to 8 s for the box to show them; never typed twice
        await s.call('POST', '/actions', { actions: [{ type: 'key', id: 'keyboard', actions: [...text].flatMap((c) => [{ type: 'keyDown', value: c }, { type: 'keyUp', value: c }]) }] });
        await s.call('DELETE', '/actions').catch(() => {});
        let value = '';
        for (let i = 0; i < 16 && !now; i++) { await sleep(500); value = await s.call('GET', `/element/${el}/attribute/value`).catch(() => ''); now = value === text; }
        if (!now) console.log(`     the box holds ${String(value).length} of ${text.length} letters: ${String(value).slice(0, 220)}`);
      }
      note({ type: left, text: kind === 'secret' ? '(the key, not shown)' : text });
      say(now, `typed into "${left}"${now ? '' : ' but the field does not hold it'}`); if (!now) break;
    } else if (kind === 'clickat') {
      // a real mouse click on the middle of the place where these words are drawn (a drop-down box or its option)
      const hit = (await nodes()).filter((n) => n.type !== 'Window' && n.w > 0 && n.h > 0 && n.h < 90 && n.y > 60 && words(n).includes(arg)).sort((x, y) => x.w * x.h - y.w * y.h)[0];
      if (!hit) { say(false, `click "${arg}": the words are not on the screen`); break; }
      await s.call('POST', '/execute/sync', { script: 'macos: click', args: [{ x: hit.x + hit.w / 2, y: hit.y + hit.h / 2 }] });
      await sleep(1200); note({ click: arg }); say(true, `clicked the words "${arg}"`);
    } else if (kind === 'paste') {
      // as a person does from the guide: click the box, select all, paste; the clipboard is put back afterwards
      const el = await onView(() => find(left, '49, 50, 52'));
      if (!el) { say(false, `paste into "${left}": no such field`); break; }
      const env = { ...process.env, LANG: 'en_US.UTF-8' }, before = execFileSync('pbpaste', { env });
      const cmd = (key) => s.call('POST', '/execute/sync', { script: 'macos: keys', args: [{ keys: [{ key, modifierFlags: 1 << 4 }] }] });
      let value = '';
      try {
        execFileSync('pbcopy', { input: right, env });
        await s.click(el); await sleep(300); await cmd('a'); await sleep(200); await cmd('v');
        for (let i = 0; i < 10 && value !== right; i++) { await sleep(400); value = await s.call('GET', `/element/${el}/attribute/value`).catch(() => ''); }
      } finally { execFileSync('pbcopy', { input: before, env }); }
      note({ type: left, text: right }); say(value === right, `pasted into "${left}"${value === right ? '' : `, but it holds: ${String(value).slice(0, 200)}`}`); if (value !== right) break;
    } else if (kind === 'file') {
      // in the Mac's own file window: Go to Folder (Command Shift G), the file's full path, Return, Return
      const keys = (list) => s.call('POST', '/execute/sync', { script: 'macos: keys', args: [{ keys: list }] });
      await sleep(1500); await keys([{ key: 'g', modifierFlags: (1 << 4) | (1 << 1) }]); await sleep(1500);
      await keys([...arg]); await sleep(1200); await keys(['XCUIKeyboardKeyReturn']); await sleep(1500); await keys(['XCUIKeyboardKeyReturn']); await sleep(2000);
      note({ file: arg }); say(true, `chose the file ${arg}`);
    } else if (kind === 'pick') {
      const box = await onView(() => find(left, CLICKABLE)) || await onView(() => find(left, '1, 3, 48', true));
      if (!box) { say(false, `pick in "${left}": no such box`); break; }
      await s.click(box); await sleep(900);
      const opt = await find(right, '9, 12, 14, 48, 54, 75, 39, 42') || await find(right, '1, 3');
      if (!opt) { say(false, `pick "${right}" in "${left}": not offered`); break; }
      await s.click(opt); await sleep(1200); note({ pick: left, option: right }); say(true, `picked "${right}" in "${left}"`);
    } else if (kind === 'see' || kind === 'gone') {
      const m = arg.match(/^(.*?)(?:@(\d+))?$/), hit = await waitWords(m[1], Number(m[2] || 15), kind === 'see');
      say(!!hit, `${kind} "${m[1]}"${hit && hit !== true ? `: ${words(hit).trim().slice(0, 300)}` : ''}`); if (!hit) break;
      note({ [kind]: m[1], words: hit === true ? '' : words(hit).trim().slice(0, 400) });
    } else if (kind === 'shot') {
      const ok = windowShot(appPid(BOOT.app_path), `${ROOT}/shots/${arg}.png`); note({ shot: `${arg}.png` }); say(ok, `picture ${ROOT}/shots/${arg}.png`);
    } else if (kind === 'size') {
      const [w, h] = arg.split('x').map(Number); say(true, `window ${JSON.stringify(resizeWindow(appPid(BOOT.app_path), w, h))}`); await sleep(800);
    } else if (kind === 'dump') {
      for (const n of await nodes()) if (words(n).trim() && n.w > 0) console.log(`${n.type}\t${words(n).trim().slice(0, 150)}\t@${n.x},${n.y} ${n.w}x${n.h}`);
    } else { say(false, `unknown step ${kind}`); break; }
  }
} catch (e) { say(false, `Appium: ${String(e.message).slice(0, 240)}`); } finally { await s.close(); }
process.exit(bad ? 1 : 0);
