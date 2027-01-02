#!/usr/bin/env bash
# Builds the Release Mac app and puts it in /Applications. The app must start and stay up for 45 s, both as
# built and from /Applications, each time on a test workspace of its own and never on the owner's library
# (tests/verify/mac-release-start.sh). A build that fails its checks replaces nothing. The app that was
# there is kept, and it is put back when the new one does not start from /Applications.
#
#   bash tools/mac-install.sh                    quit TrStudio first
#   bash tools/mac-install.sh --built            the same, with the Release app that is already built here
#   bash tools/mac-install.sh --restore <app>    puts a kept app back
#   bash tools/mac-install.sh --restore <app> --library-copy <name|last>
#                                                the same, and first the app that is installed now puts that copy of
#                                                the library in the library's place (Account says where the copies are)
#   bash tools/mac-install.sh --which-techierag [app]   says which TechieRag a built app holds; installs nothing
#   bash tools/mac-install.sh --no-test-build [app]    says whether a built app is free of the test driver; installs nothing
#   --backup-to <folder>                         where the app that was there is kept (--where-kept says the default). Never
#                                                inside the build: a copy of the project made for one build is thrown away
#
# Before it installs it says which TechieRag is in the app (ADR-079, BRD-373): published, or local from ../TechieRag.
set -euo pipefail
cd "$(dirname "$0")/.."
BUILT="$PWD/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app"
PLACE="/Applications/TrStudio.app"
# The project itself, also when this is a copy of it made for one build (out/<name>/TrStudio): the topmost folder with the solution.
TREE="$(pwd -P)"; HOME_TREE="$TREE"; UP="$TREE"
while [[ "$UP" != "/" ]]; do if [[ -f "$UP/TrStudio.slnx" ]]; then HOME_TREE="$UP"; fi; UP="$(dirname "$UP")"; done
BACKUPS="$HOME_TREE/tests/.artifacts/app-backups"
which_techierag() {
  local f="$1/Contents/MonoBundle/techierag-version.txt"
  if [[ -f "$f" ]]; then echo "TechieRag in this app: $(sed -n 's/^TechieRag //p' "$f" | head -1)"
  else echo "TechieRag in this app: not stated (no $f)"; fi
}
# The build for the screen checks holds a driver that runs scripts in the app; it is never installed. The app's own library is in a hidden folder
# of the bundle (.xamarin/<processor>), once for each processor. Found nowhere, nothing is known of the build, and that is a no as well.
no_test_build() {
  local dll n=0
  while IFS= read -r dll; do
    n=$((n + 1))
    if grep -qa "MacTestDriver" "$dll"; then echo "FAIL this is a test build (it holds the test driver). Nothing was replaced."; return 1; fi
  done < <(find "$1/Contents/MonoBundle" -name TrStudio.dll -type f 2>/dev/null)
  if [[ $n -eq 0 ]]; then echo "FAIL no TrStudio.dll was found in $1, so it cannot be told whether this is a test build. Nothing was replaced."; return 1; fi
  echo "No test driver in this app ($n of $n parts looked at)."
}
if [[ "${1:-}" == "--no-test-build" ]]; then no_test_build "${2:-$BUILT}"; exit $?; fi
if [[ "${1:-}" == "--where-kept" ]]; then echo "$BACKUPS"; exit 0; fi
if [[ "${1:-}" == "--which-techierag" ]]; then
  which_techierag "${2:-$BUILT}"; exit 0
fi
USE_BUILT=0; RESTORE=""; LIBRARY_COPY=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --built) USE_BUILT=1; shift ;;
    --restore) RESTORE="${2:?--restore needs the path of a kept TrStudio.app}"; shift 2 ;;
    --library-copy) LIBRARY_COPY="${2:?--library-copy needs the name of a copy, or last}"; shift 2 ;;
    --backup-to) BACKUPS="${2:?--backup-to needs a folder}"; shift 2 ;;
    *) echo "Usage: bash tools/mac-install.sh [--built | --restore <app> [--library-copy <name|last>]] [--backup-to <folder>] | --which-techierag [app]"; exit 2 ;;
  esac
done
if [[ -n "$LIBRARY_COPY" && -z "$RESTORE" ]]; then echo "NOT-RUN --library-copy goes with --restore. Nothing was replaced."; exit 2; fi
# The folder as it really is, also when it is not there yet.
case "$BACKUPS" in /*) ;; *) BACKUPS="$PWD/$BACKUPS" ;; esac
NEAR="$BACKUPS"; REST=""
while [[ ! -d "$NEAR" ]]; do REST="/$(basename "$NEAR")$REST"; NEAR="$(dirname "$NEAR")"; done
BACKUPS="$(cd "$NEAR" && pwd -P)$REST"
case "$BACKUPS/" in "$HOME_TREE"/tests/.artifacts/build/*) INSIDE=1 ;; "$TREE"/*) if [[ "$TREE" == "$HOME_TREE" ]]; then INSIDE=0; else INSIDE=1; fi ;; *) INSIDE=0 ;; esac
if [[ "$BACKUPS/" == *"/../"* || $INSIDE -eq 1 ]]; then echo "NOT-RUN the app from before must be kept outside the folder that is built and thrown away: $BACKUPS. Nothing was replaced."; exit 2; fi
not_running() {
  if pgrep -f '/TrStudio\.app/Contents/MacOS/TrStudio' >/dev/null; then echo "NOT-RUN TrStudio is already running. Nothing was replaced."; exit 2; fi
}
# copy <from> <to>: a whole, correctly signed copy, or nothing.
copy() {
  [[ ! -L "$1" && -d "$1" ]] || { echo "FAIL $1 is not an app folder"; return 1; }
  [[ ! -e "$2" && ! -L "$2" ]] || { echo "FAIL $2 is there already"; return 1; }
  mkdir -p "$(dirname "$2")"; ditto "$1" "$2"
  codesign --verify --deep --strict "$2" && diff -rq "$1" "$2" >/dev/null || { echo "FAIL the copy of $1 is not whole"; rm -rf "$2"; return 1; }
}
# put <app>: copies beside the place first, so the place is empty only for a rename.
put() {
  local new="/Applications/.TrStudio-new-$$.app" old="/Applications/.TrStudio-old-$$.app"
  copy "$1" "$new"
  if pgrep -f '/TrStudio\.app/Contents/MacOS/TrStudio' >/dev/null; then rm -rf "$new"; not_running; fi
  if [[ -e "$PLACE" ]]; then mv "$PLACE" "$old"; fi
  if ! mv "$new" "$PLACE"; then [[ ! -e "$old" ]] || mv "$old" "$PLACE"; return 1; fi
  rm -rf "$old"
}
# Stopped half way: the place is never left empty, and nothing of this run is left beside it.
tidy() {
  local code=$? new="/Applications/.TrStudio-new-$$.app" old="/Applications/.TrStudio-old-$$.app"
  if [[ -e "$old" && ! -e "$PLACE" ]]; then mv "$old" "$PLACE"; fi
  rm -rf "$new" "$old"; exit "$code"
}
trap tidy EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
not_running
if [[ -n "$RESTORE" ]]; then
  # A kept app that lost files is found here, before anything is put back, the library included.
  if [[ -L "$RESTORE" ]] || ! codesign --verify --deep --strict "$RESTORE" 2>/dev/null; then echo "NOT-RUN the kept app $RESTORE is not whole or not there. Nothing was replaced."; exit 2; fi
  if [[ -n "$LIBRARY_COPY" ]]; then
    # Only the app may touch the library. An app that does not know copies is not started: it would open the library.
    if [[ "$(/usr/libexec/PlistBuddy -c 'Print :TrStudioLibraryCopies' "$PLACE/Contents/Info.plist" 2>/dev/null)" != "true" ]]; then
      echo "NOT-RUN the installed app does not know copies of the library. Nothing was replaced."; exit 2
    fi
    SAID="$("$PLACE/Contents/MacOS/TrStudio" --put-library-back "$LIBRARY_COPY" 2>&1 | tail -1)"
    echo "$SAID"
    [[ "$SAID" == "The library is back as it was:"* ]] || { echo "NOT-RUN the library was not put back, so the app was not either."; exit 2; }
  fi
  put "$RESTORE"; echo "RESTORED $PLACE from $RESTORE. $(which_techierag "$PLACE")"; exit 0
fi
if [[ $USE_BUILT -eq 1 ]]; then bash tests/verify/mac-release-start.sh --app "$BUILT"; else bash tests/verify/mac-release-start.sh; fi
which_techierag "$BUILT"
no_test_build "$BUILT" || exit 1
codesign --verify --deep --strict "$BUILT"
bash tests/verify/techierag-in-app.sh "$BUILT"
not_running
KEPT=""
if [[ -d "$PLACE" ]]; then
  KEPT="$BACKUPS/$(date -u +%Y%m%dT%H%M%SZ)/TrStudio.app"
  # The copy keeps its files' old dates, and the clean-up of old run files goes by dates. It leaves a folder with this mark alone.
  mkdir -p "$(dirname "$KEPT")"; echo "Kept by tools/mac-install.sh: the app from before. The clean-up of old files leaves this folder alone." > "$(dirname "$KEPT")/.tf-keep"
  copy "$PLACE" "$KEPT"; echo "The app that was there is kept: $KEPT"
fi
put "$BUILT"
if bash tests/verify/techierag-in-app.sh "$PLACE" && bash tests/verify/mac-release-start.sh --app "$PLACE"; then
  echo "INSTALLED $PLACE: it starts. $(which_techierag "$PLACE")"; exit 0
fi
if [[ -n "$KEPT" ]]; then put "$KEPT"; echo "FAIL the new app did not pass from /Applications. The one before it is back: $KEPT"
else rm -rf "$PLACE"; echo "FAIL the new app did not pass from /Applications, and there was none before it"; fi
exit 1
