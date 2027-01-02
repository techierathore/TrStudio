#!/usr/bin/env bash
# The Release Mac app must START (owner, 10 Dec 2026: a Release build was called installed and working
# without ever being started; it stopped at launch, because Dapper could not generate code in it).
#
#   bash tests/verify/mac-release-start.sh                     build the Release app, then start it
#   bash tests/verify/mac-release-start.sh --app <path.app>    start an app already built or installed
#
# It never opens the owner's library (REQ-NFR-026, 1 Jan 2027; before that it did). The app is given a new
# test workspace of its own inside its sandbox, and an app that does not know test workspaces is not started
# at all. Before the start the app must refuse three wrong requests; while it runs it must refuse a second copy,
# a second start on the same library and putting a copy back; it is killed once and must open the library again; at the end the workspace is removed by the app itself.
#
# The app is opened the way a user opens it (macOS `open`), with one extra argument, --log-to-output,
# that copies its log to its output: the log file itself is inside the app's sandbox, which Terminal
# may not read. After 45 seconds the test FAILS when the process is gone, when the log or output holds
# an unhandled exception, or when the log never says the engine started (an empty log proves nothing).
# The app it started is quit again, and no helper of it may be left. However this check ends, also when it fails
# or is stopped half way, it first ends every process it started itself (found by this check's own workspace name)
# and lets the app remove the workspace: otherwise the app from before could not be put back. It ends no other process.
# The second start must say where the whole copy of the library is that was made before it opened (REQ-NFR-026); then
# that copy is put back by the app and opened once more.
# Exit 0 PASS, 1 FAIL, 2 NOT-RUN (nothing was started).
set -u
cd "$(dirname "$0")/../.." || exit 2
ROOT="$(pwd)"
WAIT_SECONDS=45
APP=""
if [[ "${1:-}" == "--app" ]]; then APP="${2:?--app needs the path of a TrStudio.app}"; shift 2; fi

fail() { echo "FAIL  Release start: $*"; exit 1; }
knows_workspaces() {
  [[ "$(/usr/libexec/PlistBuddy -c 'Print :TrStudioTestWorkspace' "$1/Contents/Info.plist" 2>/dev/null)" == "true" ]] || {
    echo "NOT-RUN Release start: $1 does not know test workspaces, so it would open the owner's library. It was not started."; exit 2; }
}

[[ "$(uname -s)" == "Darwin" ]] || { echo "NOT-RUN Release start: this test needs a Mac"; exit 2; }
[[ -z "$APP" ]] || knows_workspaces "$APP"
if pgrep -f '/TrStudio\.app/Contents/MacOS/TrStudio' >/dev/null; then
  echo "NOT-RUN Release start: TrStudio is already running. Quit it and run this again."; exit 2
fi

if [[ -z "$APP" ]]; then
  # Always from clean: a Release build over the files of an earlier one with other settings crashed while
  # loading its compiled code (10 Dec 2026).
  rm -rf "$ROOT"/tests/.artifacts/build/obj/TrStudio/release_net10.0-maccatalyst* "$ROOT"/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst*
  bash .tfcore/utils/tf-build.sh build src/TrStudio/TrStudio.csproj -- -c Release || fail "the Release build failed"
  APP="$ROOT/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app"
  knows_workspaces "$APP"
fi
[[ -x "$APP/Contents/MacOS/TrStudio" ]] || fail "no app at $APP"
# Launch Services reports the physical executable path even when the build folder is a symlink.
APP="$(cd "$APP" && pwd -P)"
EXE="$APP/Contents/MacOS/TrStudio"

OUT="$ROOT/tests/.artifacts/verify/mac-release-start"
mkdir -p "$OUT"
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
WORKSPACE="test-start-$(echo "$STAMP" | tr 'A-Z' 'a-z')"

# ours: the processes of this very app that carry this check's own workspace name, or the one a refusal is waited for.
REFUSING=""; HELPERS=""; REMOVED=0
ours() {
  ps -axo pid=,command= | CHECK_EXE="$EXE" CHECK_NAME="$WORKSPACE" CHECK_PID="${REFUSING:-0}" awk '
    { pid = $1; line = $0; sub(/^ *[0-9]+ +/, "", line)
      if (pid == ENVIRON["CHECK_PID"] || (index(line, ENVIRON["CHECK_EXE"] " ") == 1 && index(line, " --library " ENVIRON["CHECK_NAME"]))) print pid }'
}
# below <pid...>: everything started by these, and by those.
below() { local p c; for p in "$@"; do for c in $(pgrep -P "$p"); do echo "$c"; below "$c"; done; done; }
alive() { local p; for p in "$@"; do if kill -0 "$p" 2>/dev/null; then echo "$p"; fi; done; }
# is_helper <pid>: still a program from inside this app, and not another one that was given the same number.
is_helper() { [[ "$(ps -o command= -p "$1" 2>/dev/null)" == "$APP/Contents/"* ]]; }
end_ours() {
  local p left; HELPERS="$HELPERS $(below $(ours) | tr '\n' ' ')"
  for p in $(ours); do kill "$p" 2>/dev/null; done
  for _ in $(seq 1 20); do left="$(ours)"; [[ -z "$left" ]] && break; sleep 0.5; done
  for p in $(ours); do kill -9 "$p" 2>/dev/null; done
  for _ in $(seq 1 10); do left="$(alive $HELPERS)"; [[ -z "$left" ]] && break; sleep 0.5; done
  for p in $(alive $HELPERS); do if is_helper "$p"; then kill -9 "$p" 2>/dev/null; fi; done
}
cleanup() {
  local code=$? n=0 pid
  trap - EXIT; trap '' INT TERM
  end_ours
  if [[ $REMOVED -eq 0 && -z "$(ours)" ]]; then
    "$EXE" --library "$WORKSPACE" --remove-library >/dev/null 2>&1 & pid=$!
    while kill -0 "$pid" 2>/dev/null && (( n++ < 40 )); do sleep 0.5; done
    kill -9 "$pid" 2>/dev/null
  fi
  [[ -z "$(ours)" ]] || echo "WARN  a process of this check could not be ended: $(ours | tr '\n' ' ')"
  exit "$code"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

# refuses <what it shows> <arguments...>: the app must end by itself with exit code 3 and say REFUSED.
refuses() {
  local what="$1" said="$OUT/refused-$STAMP.txt" code; shift
  "$EXE" "$@" >"$said" 2>&1 &
  local pid=$! n=0
  REFUSING="$pid"
  while kill -0 "$pid" 2>/dev/null && (( n++ < 60 )); do sleep 0.5; done
  if kill -0 "$pid" 2>/dev/null; then fail "the app did not refuse $what; it kept running"; fi
  wait "$pid"; code=$?; REFUSING=""
  [[ $code -eq 3 ]] && grep -q '^REFUSED ' "$said" || fail "the app did not refuse $what (exit $code): $(tail -2 "$said" | cut -c1-300)"
  echo "  ok   refused $what"
}
refuses "a library that is not a test one" --library TrStudio
refuses "a library without a name" --library
refuses "a folder outside its sandbox" --library "$WORKSPACE" --library-root tests/.artifacts/x

PID=""; LOG=""
# start <seconds>: opens the app on the workspace and checks that it stays up and says what it opened.
start() {
  LOG="$OUT/output-$STAMP-$1.log"; : > "$LOG"
  echo "starting $APP on the test workspace $WORKSPACE"
  open -n --stdout "$LOG" --stderr "$LOG" "$APP" --args --log-to-output --library "$WORKSPACE" || fail "macOS could not open the app"
  PID=""
  for _ in 1 2 3 4 5 6 7 8 9 10; do
    PID="$(ours | head -1)"
    [[ -n "$PID" ]] && break
    sleep 0.5
  done
  [[ -n "$PID" ]] && echo "process $PID; waiting $1 s"
  sleep "$1"
  ALIVE=0
  if [[ -n "$PID" ]] && kill -0 "$PID" 2>/dev/null; then ALIVE=1; fi
}
crash() { stop -9; }
stop() {
  [[ $ALIVE -eq 1 ]] || return 0
  HELPERS="$HELPERS $(below "$PID" | tr '\n' ' ')"
  kill "${1:--TERM}" "$PID" 2>/dev/null
  for _ in $(seq 1 20); do kill -0 "$PID" 2>/dev/null || break; sleep 0.5; done
  kill -0 "$PID" 2>/dev/null && kill -9 "$PID" 2>/dev/null
  for _ in $(seq 1 20); do pgrep -f "$APP/Contents/Resources/voice/" >/dev/null || return 0; sleep 0.5; done
  fail "a helper of the app was left behind"
}
judge() {
  local PROBLEMS='unhandled (managed )?exception|PlatformNotSupported|Terminating app due to uncaught exception|\[FTL\]|Got a SIG(SEGV|ABRT)'
  if grep -qiE "$PROBLEMS" "$LOG"; then
    echo "--- first lines of the problem ($LOG)"
    grep -m5 -iE "$PROBLEMS" "$LOG" | cut -c1-300
    fail "the log or output holds an unhandled exception"
  fi
  [[ $ALIVE -eq 1 ]] || fail "the process was gone before $1 s were up (output: $LOG)"
  grep -q "Test workspace ready:\"\{0,1\} \"\{0,1\}$WORKSPACE" "$LOG" || fail "the log never says that the test workspace is open (output: $LOG)"
  grep -q "In-app job runner started" "$LOG" || fail "the log never says the engine started (output: $LOG)"
}

start "$WAIT_SECONDS"
if [[ $ALIVE -eq 1 ]]; then
  refuses "a second copy beside an open one" --library "$WORKSPACE-two"
  refuses "a second start on the same library" --library "$WORKSPACE"
  refuses "putting a copy back while the library is open" --library "$WORKSPACE" --put-library-back last
fi
stop; judge "$WAIT_SECONDS"
FIRST="$LOG"
# Killed, not quit: what the app leaves behind then must not keep anybody out of the library.
start 10; crash; judge 10
echo "  ok   the app was killed; the library is opened again below"
# The way back: the copy made before this start is put in the library's place by the app itself, and the app opens it.
COPY="$(sed -n 's/.*A whole copy of the library was made before this version opened it:"\{0,1\} "\{0,1\}\([^"]*[^" ]\)"\{0,1\} *$/\1/p' "$LOG" | tail -1)"
[[ -n "$COPY" ]] || fail "the log never says where the whole copy of the library is (output: $LOG)"
echo "  ok   a whole copy of the library was made before it was opened again: $(basename "$COPY")"
SAID="$("$EXE" --library "$WORKSPACE" --put-library-back last 2>&1 | tail -1)"
[[ "$SAID" == "The library is back as it was: $(basename "$COPY")."* ]] || fail "the copy of the library was not put back: $SAID"
echo "  ok   the copy was put back"
start 11; stop; judge 11
SAID="$("$EXE" --library "$WORKSPACE" --remove-library 2>&1 | tail -1)"
[[ "$SAID" == "Test workspace removed: $WORKSPACE" ]] || fail "the test workspace was not removed: $SAID"
REMOVED=1
echo "PASS  Release start: running after $WAIT_SECONDS s on a test workspace of its own, engine started, opened again, library copied, put back and opened, no unhandled exception, no helper left, workspace removed (output: $FIRST)"
