// The real Mac app is checked on a TEST LIBRARY only, never on the owner's own (owner run of 22 Nov 2026,
// BRD-213, REQ-NFR-026). A Debug TrStudio.app started with `--library test-<name>` opens
// TrStudio-test-libraries/<name> beside its own data folder; any other name opens nothing.
//
// Every real-app script calls ensureTestLibrary(app) before it talks to the app:
//  - the test library's name comes from tests/verify/testsettings.json (Verify.Mac.TestLibrary), never from
//    an environment variable, and must be test- followed by small letters, digits or dashes;
//  - when the app is not running, it is started on that test library;
//  - when it is running on anything else (the owner's own library), the script REFUSES and touches nothing.
import { execFileSync } from 'node:child_process';
import { testSettings } from '../../.tfcore/utils/tf-testsettings.mjs';

const NAME_RULE = /^test-[a-z0-9-]{1,40}$/;

export function testLibraryName() {
  const name = testSettings()?.Verify?.Mac?.TestLibrary;
  if (typeof name !== 'string' || !NAME_RULE.test(name)) {
    throw new Error('REFUSED: Verify.Mac.TestLibrary in tests/verify/testsettings.json must be test- followed by small letters, digits or dashes; the owner\'s own library is never opened by a check.');
  }
  return name;
}

/**
 * The launch arguments, one source: Verify.Launch.Arguments in tests/verify/testsettings.json (e.g.
 * "--library test-owner-run --library-root tests/.artifacts/test-libraries --episodes-to-movies").
 * Refuses when it does not name the same library as Verify.Mac.TestLibrary.
 */
export function launchArguments() {
  const text = testSettings()?.Verify?.Launch?.Arguments;
  if (typeof text !== 'string' || !text.trim()) {
    throw new Error('REFUSED: Verify.Launch.Arguments in tests/verify/testsettings.json is empty; a check never starts the app on its own library.');
  }
  const args = text.trim().split(/\s+/);
  const at = args.indexOf('--library');
  if (at < 0 || args[at + 1] !== testLibraryName()) {
    throw new Error('REFUSED: Verify.Launch.Arguments must name --library <Verify.Mac.TestLibrary>.');
  }
  return args;
}

function appProcess(app) {
  // pgrep never lists itself, so this cannot match its own command line.
  let pids = [];
  try { pids = execFileSync('pgrep', ['-f', `${app}/Contents/MacOS/`]).toString().trim().split('\n').filter(Boolean); } catch { return null; }
  for (const pid of pids) {
    const args = execFileSync('ps', ['-o', 'args=', '-p', pid]).toString().trim();
    if (args.includes('/Contents/MacOS/')) return { pid, args };
  }
  return null;
}

/** Throws unless the running app is on the named test library. */
export function assertTestLibrary(app) {
  const name = testLibraryName();
  const proc = appProcess(app);
  if (!proc) throw new Error('REFUSED: TrStudio is not running on a test library.');
  if (!proc.args.split(/\s+/).includes(name) || !proc.args.includes('--library')) {
    throw new Error('REFUSED: TrStudio is running on its own library (the owner\'s). Quit it first; a check never touches that library.');
  }
  return name;
}

/** Starts the app on the test library when it is not running; refuses when it runs on any other library. */
export async function ensureTestLibrary(app) {
  const name = testLibraryName();
  if (!appProcess(app)) {
    // --episodes-to-movies (owner brief of 30 Nov 2026) and --library-root are in Verify.Launch.Arguments.
    execFileSync('open', ['-n', '-a', app, '--args', ...launchArguments()]);
    const until = Date.now() + 30000;
    while (Date.now() < until && !appProcess(app)) await new Promise((ok) => setTimeout(ok, 500));
  }
  return assertTestLibrary(app);
}
