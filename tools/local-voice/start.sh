#!/usr/bin/env bash
# Starts the local voice server in the foreground on http://localhost:8190 (Ctrl-C stops it), and the speech check
# (faster-whisper large-v3, http://localhost:8191) beside it when its venv is installed (BRD-297).
set -e
ASR_PID=""
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$HERE/env.sh"
PY="$(lv_py parler)"
[ -x "$PY" ] || { echo "Not installed yet. Run: bash tools/local-voice/setup.sh"; exit 1; }
ASR="$(lv_py asr)"
if [ -x "$ASR" ]; then
  if curl -s -m 2 http://localhost:8191/health >/dev/null 2>&1; then
    echo "speech check already answers on http://localhost:8191"
  else
    "$ASR" "$HERE/asr_server.py" &
    ASR_PID=$!
    trap 'kill "$ASR_PID" 2>/dev/null || true' EXIT INT TERM
  fi
else
  echo "Speech check not installed (run: bash tools/local-voice/setup.sh trial); voice lines will not be checked."
fi
CLONE="$(lv_py chatterbox)"
CLONE_PORT="${LV_CLONE_PORT:-8193}"
if [ -x "$CLONE" ]; then
  if curl -s -m 2 "http://localhost:$CLONE_PORT/health" >/dev/null 2>&1; then
    echo "voice copier already answers on http://localhost:$CLONE_PORT"
  else
    # Cartoon reels (BRD-338): speaks a line in a character's kept voice sample. It loads its model on the first line only.
    "$CLONE" "$HERE/clone_server.py" &
    CLONE_PID=$!
    trap 'kill $ASR_PID $CLONE_PID 2>/dev/null || true' EXIT INT TERM
  fi
else
  echo "Voice copier not installed (run: bash tools/local-voice/setup.sh trial); Cartoon reels cannot speak in a character's sample."
fi
"$PY" "$HERE/server.py"
