#!/usr/bin/env bash
# Sets up the TrStudio helper on this machine (BRD-317). Run it on the machine that holds ComfyUI and the voice:
#   bash tools/trstudio-worker/install.sh            first set-up, or change the answers later (it asks again, showing the kept ones)
#   bash tools/trstudio-worker/install.sh --show     prints the settings and the key
#   bash tools/trstudio-worker/install.sh --remove   stops the helper and removes its login item (the settings file is kept)
# Every answer goes into the helper's settings file (~/.trstudio-worker/settings.json). Nothing is built in: each question
# shows a suggestion read from this machine, and Enter takes it.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
DIR="$HOME/.trstudio-worker"
SETTINGS="$DIR/settings.json"
LABEL="com.trstudio.worker"
PLIST="$HOME/Library/LaunchAgents/$LABEL.plist"
PY="$(command -v python3)"

if [ "${1:-}" = "--show" ]; then cat "$SETTINGS"; exit 0; fi
if [ "${1:-}" = "--remove" ]; then
  launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
  rm -f "$PLIST"; echo "Helper stopped and its login item removed. Settings kept in $SETTINGS."; exit 0
fi

mkdir -p "$DIR"
"$PY" "$HERE/configure.py" "$SETTINGS" "$REPO"

mkdir -p "$HOME/Library/LaunchAgents" "$DIR/logs"
cat > "$PLIST" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key><array><string>$PY</string><string>$HERE/worker.py</string><string>--settings</string><string>$SETTINGS</string></array>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>StandardErrorPath</key><string>$DIR/logs/helper.log</string>
  <key>StandardOutPath</key><string>$DIR/logs/helper.log</string>
</dict></plist>
EOF
launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
launchctl bootstrap "gui/$(id -u)" "$PLIST"
sleep 1
echo
echo "The helper is running and starts at every login. Its log: $DIR/logs/helper.log"
echo "In TrStudio, on the server's entry, type the helper address (this machine's address and port above) and this key:"
"$PY" -c "import json;print('  ' + json.load(open('$SETTINGS'))['key'])"
