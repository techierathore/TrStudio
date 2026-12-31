#!/usr/bin/env bash
# BRD-337 (REQ-FN-179): the built, sandboxed Mac app adds a character from the command line.
#
#   bash tests/verify/mac-add-character.sh                        a Release app built with -p:TrStudioTestLibraries=true:
#                                                                 adds made-up characters to a new TEST library, made here
#   bash tests/verify/mac-add-character.sh --folders <path.app>   any built app: only which folders its sandbox lets it read.
#                                                                 Each call names a file that cannot be used, so it ends before
#                                                                 any library is opened. Nothing is written anywhere.
# The made-up files lie in tests/.artifacts/test-libraries, outside the app's own folder. No window opens.
set -u
cd "$(dirname "$0")/../.." || exit 2
ROOT="$PWD"
APP="$ROOT/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app"
FOLDERS=0
if [[ "${1:-}" == "--folders" ]]; then FOLDERS=1; APP="${2:?--folders needs the path of a TrStudio.app}"; fi
RUN="$APP/Contents/MacOS/TrStudio"
[[ -x "$RUN" ]] || { echo "FAIL  no app at $APP"; exit 1; }
SIGNED="$(codesign -d --entitlements - --xml "$APP" 2>/dev/null)"
[[ "$SIGNED" == *com.apple.security.app-sandbox* ]] || { echo "FAIL  the app is not sandboxed"; exit 1; }
BAD=0

# expect <exit code> <words in the line> <arguments…>
expect() {
  local want="$1" words="$2"; shift 2
  local out code
  out="$("$RUN" "$@" 2>/dev/null)"; code=$?
  if [[ $code -eq $want && "$out" == *"$words"* && "$(wc -l <<<"$out" | tr -d ' ')" == 1 ]]; then echo "ok    $out"
  else echo "FAIL  wanted exit $want and \"$words\", got exit $code: $out"; BAD=1; fi
}

if [[ $FOLDERS -eq 1 ]]; then
  # In an allowed folder the sandbox lets the app look, so a missing file is "not found"; elsewhere it answers "may not".
  expect 4 "was not found" --add-character Nobody --look x --picture "$HOME/FamilyCartoon/no-such-file-$$.png"
  expect 4 "was not found" --add-character Nobody --look x --picture "$HOME/Movies/no-such-file-$$.png"
  expect 4 "may not read" --add-character Nobody --look x --picture "$ROOT/README.md"
else
  [[ "$SIGNED" == *"/MyCode/TrStudio/tests/.artifacts/test-libraries/"* ]] || { echo "FAIL  this app cannot open a test library; build it with -p:TrStudioTestLibraries=true"; exit 1; }
  NAME="test-add-$(date +%H%M%S)"
  LIBS="$ROOT/tests/.artifacts/test-libraries"
  FILES="$LIBS/$NAME-files"
  mkdir -p "$LIBS/$NAME" "$FILES"
  echo '{"UserId":"made-up-owner"}' > "$LIBS/$NAME/library-owner.json"
  ffmpeg -y -v error -f lavfi -i testsrc=s=300x400 -frames:v 1 "$FILES/gopi.png"
  ffmpeg -y -v error -f lavfi -i testsrc2=s=300x400 -frames:v 1 "$FILES/tara.jpg"
  ffmpeg -y -v error -f lavfi -i sine=f=220:d=5 "$FILES/gopi.wav"
  LIB=(--library "$NAME" --library-root tests/.artifacts/test-libraries)
  expect 0 "added Gopi: picture kept as it is" --add-character Gopi --look "a made-up boy, a blue shirt" --picture "$FILES/gopi.png" --voice "$FILES/gopi.wav" "${LIB[@]}"
  expect 0 "no voice clip was given" --add-character Tara --look "a made-up girl, a yellow frock" --picture "$FILES/tara.jpg" "${LIB[@]}"
  expect 3 "Nothing was changed" --add-character gopi --look "another look" --picture "$FILES/tara.jpg" "${LIB[@]}"
  expect 4 "PNG, JPG or WEBP" --add-character Meenu --look "x" --picture "$FILES/gopi.wav" "${LIB[@]}"
  DB="$LIBS/$NAME/TrStudio.db"
  rows="$(sqlite3 "$DB" 'SELECT group_concat(n) FROM (SELECT "Name" AS n FROM "Character" ORDER BY "Name")')"
  [[ "$rows" == "Gopi,Tara" ]] && echo "ok    the library holds Gopi and Tara" || { echo "FAIL  the library holds: $rows"; BAD=1; }
  [[ "$(sqlite3 "$DB" 'SELECT COUNT(*) FROM "GenerationJob"')" == 0 ]] && echo "ok    no picture job was made" || { echo "FAIL  a job was made"; BAD=1; }
  for pair in "Gopi gopi.png" "Tara tara.jpg"; do
    read -r who what <<<"$pair"
    kept="$(sqlite3 "$DB" "SELECT a.\"StoragePath\" FROM \"Character\" c JOIN \"GeneratedAsset\" a ON lower(a.\"GeneratedAssetId\") = lower(json_extract(c.\"ReferenceAssetsJson\", '\$[0]')) WHERE c.\"Name\" = '$who'")"
    cmp -s "$kept" "$FILES/$what" && echo "ok    $who's kept picture is the same file, byte for byte" || { echo "FAIL  $who's kept picture differs: $kept"; BAD=1; }
  done
fi
[[ $BAD -eq 0 ]] && echo "PASS  add-character on $APP" || { echo "FAIL  add-character on $APP"; exit 1; }
