#!/usr/bin/env bash
# BRD-343, BRD-347, BRD-348 (REQ-UI-201, REQ-UI-202, REQ-FN-182): finished films inside the built, sandboxed Mac app.
#
#   bash tests/verify/mac-play-film.sh [path.app]     a Release app built with -p:TrStudioTestLibraries=true (the default path), or a Debug app
#
# On a new TEST LIBRARY with films made up here: --add-cartoon adds one of 60 MB (the size the web view refused), Play on Cartoon reels
# opens the app's own player and the player's own clock moves, it seeks, goes to full screen and closes; the button Add a finished video
# adds one of 300 MB byte for byte; the same film plays from Gallery. Pictures of the app's window alone go to
# tests/.artifacts/verify/mac-play. The app is told what to press through the test library's drive folder (src/TrStudio/Dev/MacTestDriver.cs,
# not in the installed app), so it also works with the screen locked. Another TrStudio may stay open: it is not touched.
set -u
cd "$(dirname "$0")/../.." || exit 2
ROOT="$PWD"
APP="${1:-$ROOT/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app}"
RUN="$APP/Contents/MacOS/TrStudio"
[[ -x "$RUN" ]] || { echo "FAIL  no app at $APP"; exit 1; }
[[ "$(codesign -d --entitlements - --xml "$APP" 2>/dev/null)" == *"/MyCode/TrStudio/tests/.artifacts/test-libraries/"* ]] || { echo "FAIL  this app cannot open a test library; build it with -p:TrStudioTestLibraries=true"; exit 1; }
NAME="test-film-$(date +%H%M%S)"
LIBS="$ROOT/tests/.artifacts/test-libraries"
FILES="$LIBS/$NAME-files"
DRIVE="$LIBS/$NAME/drive"
SHOTS="$ROOT/tests/.artifacts/verify/mac-play"
LOG="$FILES/app.log"
mkdir -p "$DRIVE" "$FILES" "$SHOTS"
echo '{"UserId":"dev-creator"}' > "$LIBS/$NAME/library-owner.json"
LIB=(--library "$NAME" --library-root tests/.artifacts/test-libraries)
BAD=0
check() { if [[ "$2" == *"$3"* ]]; then echo "ok    $1: ${2:0:260}"; else echo "FAIL  $1: wanted \"$3\", got: ${2:0:400}"; BAD=1; fi; }

ffmpeg -y -v error -f lavfi -i testsrc2=s=768x1344:r=24:d=48 -f lavfi -i "sine=f=330:d=48" -c:v libx264 -preset fast -b:v 10M -minrate 10M -maxrate 10M -bufsize 10M -x264-params nal-hrd=cbr -pix_fmt yuv420p -c:a aac -shortest "$FILES/film.mp4"
ffmpeg -y -v error -f lavfi -i testsrc=s=384x672:r=24:d=45 -f lavfi -i "sine=f=220:d=45" -c:v libx264 -crf 30 -pix_fmt yuv420p -c:a aac -b:a 32k -shortest "$FILES/small.mp4"
cp "$FILES/small.mp4" "$SHOTS/outside.mp4"
echo "      film.mp4 is $(stat -f %z "$FILES/film.mp4") bytes, 768 x 1344, 48 s, with sound"

# expect <exit code> <words in the line> <arguments…>
expect() { local want="$1" words="$2"; shift 2; local out code; out="$("$RUN" "$@" "${LIB[@]}" 2>/dev/null)"; code=$?; check "Terminal (exit $want)" "exit=$code $out" "exit=$want"; check "Terminal says" "$out" "$words"; }
# same <file>: one film kept in the library is that file, byte for byte
same() { local kept; while IFS= read -r kept; do cmp -s "$kept" "$1" && { echo "ok    the kept film is the same as $(basename "$1"), byte for byte"; return; }; done < <(find "$LIBS/$NAME" -name '*.mp4'); echo "FAIL  no kept film is the same as $(basename "$1")"; BAD=1; }

expect 0 "added Terminal film: film kept as it is ($(stat -f %z "$FILES/film.mp4") bytes, 48.0 s)" --add-cartoon "Terminal film" "$FILES/film.mp4"
expect 3 "Nothing was changed" --add-cartoon "terminal FILM" "$FILES/small.mp4"
expect 4 "may not read" --add-cartoon "Outside" "$SHOTS/outside.mp4"
same "$FILES/film.mp4"

: > "$LOG"
open -n --stdout "$LOG" --stderr "$LOG" "$APP" --args "${LIB[@]}" --log-to-output || { echo "FAIL  macOS could not open the app"; exit 1; }
PID=""; for _ in $(seq 1 40); do PID="$(pgrep -f "^$APP/Contents/MacOS/TrStudio --library $NAME" | head -1)"; [[ -n "$PID" ]] && break; sleep 0.5; done
[[ -n "$PID" ]] || { echo "FAIL  the app did not start"; exit 1; }
trap 'kill "$PID" 2>/dev/null' EXIT

# in the app's web view, or (text that begins with player:) in its own player
tell() { printf 'x' > "$DRIVE/out.txt"; printf '%s' "$1" > "$DRIVE/in.tmp"; mv "$DRIVE/in.tmp" "$DRIVE/in.js"; for _ in $(seq 1 80); do sleep 0.25; [[ "$(cat "$DRIVE/out.txt")" != x ]] && break; done; cat "$DRIVE/out.txt"; }
wait_for() { for _ in $(seq 1 "${3:-40}"); do [[ "$(tell "$1")" == *"$2"* ]] && return 0; sleep 0.5; done; echo "FAIL  never came: $2"; BAD=1; return 1; }
shot() { if node --input-type=module -e "import { windowShot } from './.tfcore/utils/tf-appium.mjs'; process.exit(windowShot($PID, '$SHOTS/$1.png') ? 0 : 1)"; then echo "      picture: tests/.artifacts/verify/mac-play/$1.png"; else echo "FAIL  no picture $1"; BAD=1; fi; }
clock() { sed -E 's/^time=([0-9.]+).*/\1/' <<<"$1"; }
press_play() { tell "var b=document.querySelector('$1 [data-testid=btn-play-clip]'); b ? (b.click(), 'pressed') : 'no play button'"; }
# the player is open and its own clock moves
plays() {
  local what="$1" a b
  sleep 3; a="$(tell 'player: state')"; sleep 4; b="$(tell 'player: state')"
  check "$what" "$b" "rate=1 status=ReadyToPlay muted=False volume=1 sound-tracks=1"
  if awk -v a="$(clock "$a")" -v b="$(clock "$b")" 'BEGIN { exit !(b - a > 2) }'; then echo "ok    $what: the player's clock went from $(clock "$a") to $(clock "$b") s"; else echo "FAIL  $what: the player's clock did not move: $a / $b"; BAD=1; fi
}
closes() { check "Close" "$(tell 'player: press Close')" "pressed Close"; sleep 2; check "after Close" "$(tell 'player: state')" "no player is open"; }

wait_for "typeof Blazor" object 80
tell "Blazor.navigateTo('/dev/desktop'); 'go'" >/dev/null; wait_for "''+!!document.querySelector('[data-testid=dev-creator]')" true
tell "document.querySelector('[data-testid=dev-creator]').click(); 'go'" >/dev/null; sleep 4
tell "Blazor.navigateTo('/cartoon-reels'); 'go'" >/dev/null; wait_for "''+!!document.querySelector('[data-testid=card-cartoon-ready] video[poster]')" true
check "Cartoon reels" "$(tell "document.querySelector('[data-testid=card-cartoon-ready]').innerText.replace(/\\n+/g,' / ')")" "Terminal film / Ready"
check "no scene part for a film" "$(tell "'scene parts: '+document.querySelectorAll('[data-testid=cartoon-redo],[data-testid=cartoon-wrong-scene]').length")" "scene parts: 0"
shot film-1-ready
check "Play on Cartoon reels" "$(press_play '[data-testid=cartoon-player]')" pressed
plays "60 MB film on Cartoon reels"
shot film-2-playing
check "seek" "$(tell 'player: seek 30')" "time="; sleep 2; LATER="$(tell 'player: state')"
if awk -v t="$(clock "$LATER")" 'BEGIN { exit !(t >= 30 && t < 42) }'; then echo "ok    seek: the clock went on from 30 s ($(clock "$LATER") s)"; else echo "FAIL  seek: $LATER"; BAD=1; fi
check "full screen" "$(tell 'player: press Fullscreen Button')" "pressed"; sleep 3
check "in full screen" "$(tell 'player: state')" "rate=1"
shot film-3-full-screen
# The way back (Escape, or a click) is macOS's own window, which nothing can press while the screen is locked; Close ends it here.
closes
shot film-4-closed

# Add a finished video. The picked file is made in the page (a small film, then 300 MB of the padding an MP4 may carry), as the Open panel would hand it over.
python3 -I - "$FILES/small.mp4" "$FILES/window.mp4" <<'P'
import sys, struct
film = open(sys.argv[1], 'rb').read()
with open(sys.argv[2], 'wb') as out:
    out.write(film + struct.pack('>I', 300 << 20) + b'free'); out.truncate(len(film) + (300 << 20))
P
tell "var t=document.querySelector('[data-testid=cartoon-add-title]'); t=t.matches('input')?t:t.querySelector('input'); t.value='Window film'; t.dispatchEvent(new Event('input',{bubbles:true})); t.dispatchEvent(new Event('change',{bubbles:true})); 'typed'" >/dev/null
sleep 1
BEGAN=$(date +%s)
check "pick a 300 MB file" "$(tell "var s=atob('$(base64 -i "$FILES/small.mp4" | tr -d '\n')'),u=new Uint8Array(s.length); for(var i=0;i<s.length;i++)u[i]=s.charCodeAt(i); var h=new Uint8Array([0x12,0xC0,0,0,102,114,101,101]); var d=new DataTransfer(); d.items.add(new File([u,h,new Uint8Array((300<<20)-8)],'window.mp4',{type:'video/mp4'})); var f=document.querySelector('[data-testid=cartoon-add-file] input'); f.files=d.files; f.dispatchEvent(new Event('change',{bubbles:true})); 'picked '+d.files[0].size")" picked
wait_for "(document.querySelector('[data-testid=card-cartoon-ready] strong')||{}).innerText||''" "Window film" 240 && echo "ok    Add a finished video: 300 MB were in the library after about $(($(date +%s) - BEGAN)) s"
same "$FILES/window.mp4"
check "the button is ready again" "$(tell "document.querySelector('[data-testid=cartoon-add-file]').innerText")" "Add a finished video"
check "Play the added film" "$(press_play '[data-testid=cartoon-player]')" pressed
plays "300 MB film added in the window"
shot film-5-window-film
closes

tell "Blazor.navigateTo('/gallery'); 'go'" >/dev/null; wait_for "''+!!document.querySelector('.asset-thumb')" true
tell "document.querySelector('.asset-thumb').click(); 'go'" >/dev/null; sleep 3
check "Play in Gallery" "$(press_play '.asset-detail-media')" pressed
plays "the film in Gallery"
shot film-6-gallery
closes
grep -qiE 'unhandled|\[FTL\]' "$LOG" && { echo "FAIL  the log holds a fault:"; grep -m3 -iE 'unhandled|\[FTL\]' "$LOG" | cut -c1-300; BAD=1; }
[[ $BAD -eq 0 ]] && echo "PASS  films in $APP" || { echo "FAIL  films in $APP"; exit 1; }
