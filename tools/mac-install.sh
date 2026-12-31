#!/usr/bin/env bash
# Builds the Release Mac app and puts it in /Applications. By default the app must start and stay up for
# 45 s, both as built and from /Applications. A build that fails its start check replaces nothing.
#
#   bash tools/mac-install.sh        quit TrStudio first
set -euo pipefail
cd "$(dirname "$0")/.."
BUILT="$PWD/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app"
if [[ $# -gt 0 ]]; then
  echo "Usage: bash tools/mac-install.sh"; exit 2
fi
bash tests/verify/mac-release-start.sh
if pgrep -x TrStudio >/dev/null; then
  echo "NOT-RUN TrStudio is already running."; exit 2
fi
rm -rf /Applications/TrStudio.app
ditto "$BUILT" /Applications/TrStudio.app
bash tests/verify/mac-release-start.sh --app /Applications/TrStudio.app
echo "INSTALLED /Applications/TrStudio.app: it starts"
