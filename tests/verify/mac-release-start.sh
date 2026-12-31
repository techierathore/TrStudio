#!/usr/bin/env bash
# The Release Mac app must START (owner, 10 Dec 2026: a Release build was called installed and working
# without ever being started; it stopped at launch, because Dapper could not generate code in it).
#
#   bash tests/verify/mac-release-start.sh                     build the Release app, then start it
#   bash tests/verify/mac-release-start.sh --app <path.app>    start an app already built or installed
#
# The app is opened the way a user opens it (macOS `open`), with one extra argument, --log-to-output,
# that copies its log to its output: the log file itself is inside the app's sandbox, which Terminal
# may not read. After 45 seconds the test FAILS when the process is gone, when the log or output holds
# an unhandled exception, or when the log never says the engine started (an empty log proves nothing).
# The app it started is quit again, by its process number. A Release app opens the user's own library.
set -u
cd "$(dirname "$0")/../.." || exit 2
ROOT="$(pwd)"
WAIT_SECONDS=45
APP=""
if [[ "${1:-}" == "--app" ]]; then APP="${2:?--app needs the path of a TrStudio.app}"; shift 2; fi

fail() { echo "FAIL  Release start: $*"; exit 1; }

[[ "$(uname -s)" == "Darwin" ]] || { echo "NOT-RUN Release start: this test needs a Mac"; exit 2; }
if pgrep -f '/TrStudio\.app/Contents/MacOS/TrStudio' >/dev/null; then
  echo "NOT-RUN Release start: TrStudio is already running. Quit it and run this again."; exit 2
fi

if [[ -z "$APP" ]]; then
  # Always from clean: a Release build over the files of an earlier one with other settings crashed while
  # loading its compiled code (10 Dec 2026).
  rm -rf "$ROOT"/tests/.artifacts/build/obj/TrStudio/release_net10.0-maccatalyst* "$ROOT"/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst*
  bash .tfcore/utils/tf-build.sh build src/TrStudio/TrStudio.csproj -- -c Release || fail "the Release build failed"
  APP="$ROOT/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app"
fi
[[ -x "$APP/Contents/MacOS/TrStudio" ]] || fail "no app at $APP"
# Launch Services reports the physical executable path even when the build folder is a symlink.
APP="$(cd "$APP" && pwd -P)"

OUT="$ROOT/tests/.artifacts/verify/mac-release-start"
mkdir -p "$OUT"
LOG="$OUT/output-$(date -u +%Y%m%dT%H%M%SZ).log"
: > "$LOG"

echo "starting $APP"
open -n --stdout "$LOG" --stderr "$LOG" "$APP" --args --log-to-output || fail "macOS could not open the app"

PID=""
for _ in 1 2 3 4 5 6 7 8 9 10; do
  PID="$(pgrep -f "^$APP/Contents/MacOS/TrStudio" | head -1)"
  [[ -n "$PID" ]] && break
  sleep 0.5
done
[[ -n "$PID" ]] && echo "process $PID; waiting $WAIT_SECONDS s"
sleep "$WAIT_SECONDS"

ALIVE=0
if [[ -n "$PID" ]] && kill -0 "$PID" 2>/dev/null; then ALIVE=1; fi
if [[ $ALIVE -eq 1 ]]; then
  kill "$PID" 2>/dev/null
  for _ in $(seq 1 20); do kill -0 "$PID" 2>/dev/null || break; sleep 0.5; done
  kill -0 "$PID" 2>/dev/null && kill -9 "$PID" 2>/dev/null
fi

PROBLEMS='unhandled (managed )?exception|PlatformNotSupported|Terminating app due to uncaught exception|\[FTL\]|Got a SIG(SEGV|ABRT)'
if grep -qiE "$PROBLEMS" "$LOG"; then
  echo "--- first lines of the problem ($LOG)"
  grep -m5 -iE "$PROBLEMS" "$LOG" | cut -c1-300
  fail "the log or output holds an unhandled exception"
fi
[[ $ALIVE -eq 1 ]] || fail "the process was gone before $WAIT_SECONDS s were up (output: $LOG)"
grep -q "In-app job runner started" "$LOG" || fail "the log never says the engine started (output: $LOG)"
echo "PASS  Release start: running after $WAIT_SECONDS s, engine started, no unhandled exception (output: $LOG)"
