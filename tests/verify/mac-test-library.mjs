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
    // --episodes-to-movies (Verify.Mac.EpisodesToMovies, owner brief of 30 Nov 2026): the trial's MP4s go to Movies/TrStudio.
    const extra = testSettings()?.Verify?.Mac?.EpisodesToMovies === true ? ['--episodes-to-movies'] : [];
    execFileSync('open', ['-n', '-a', app, '--args', '--library', name, ...extra]);
    const until = Date.now() + 30000;
    while (Date.now() < until && !appProcess(app)) await new Promise((ok) => setTimeout(ok, 500));
  }
  return assertTestLibrary(app);
}
