#!/usr/bin/env bash
# Builds the Release Mac app and puts it in /Applications. By default the app must start and stay up for
# 45 s, both as built and from /Applications. A build that fails its start check replaces nothing.
#
#   bash tools/mac-install.sh        quit TrStudio first
#   bash tools/mac-install.sh --which-techierag [app]   says which TechieRag a built app holds; installs nothing
#
# Before it installs it says which TechieRag is in the app (ADR-079, BRD-373): published, or local from ../TechieRag.
set -euo pipefail
cd "$(dirname "$0")/.."
BUILT="$PWD/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app"
which_techierag() {
  local f="$1/Contents/MonoBundle/techierag-version.txt"
  if [[ -f "$f" ]]; then echo "TechieRag in this app: $(sed -n 's/^TechieRag //p' "$f" | head -1)"
  else echo "TechieRag in this app: not stated (no $f)"; fi
}
if [[ "${1:-}" == "--which-techierag" ]]; then
  which_techierag "${2:-$BUILT}"; exit 0
fi
if [[ $# -gt 0 ]]; then
  echo "Usage: bash tools/mac-install.sh [--which-techierag [app]]"; exit 2
fi
bash tests/verify/mac-release-start.sh
which_techierag "$BUILT"
if pgrep -x TrStudio >/dev/null; then
  echo "NOT-RUN TrStudio is already running."; exit 2
fi
rm -rf /Applications/TrStudio.app
ditto "$BUILT" /Applications/TrStudio.app
bash tests/verify/mac-release-start.sh --app /Applications/TrStudio.app
echo "INSTALLED /Applications/TrStudio.app: it starts. $(which_techierag /Applications/TrStudio.app)"
