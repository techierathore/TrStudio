# Sourced by the other scripts: points every cache inside the project's data folder.
# Only bash knows where this file is; from another shell the folders would be made in the wrong place, so it stops here.
if [ -z "${BASH_VERSION:-}" ] || [ -z "${BASH_SOURCE[0]:-}" ]; then
  echo "tools/local-voice/env.sh works from bash only. Run: bash tools/local-voice/start.sh" >&2
  return 1 2>/dev/null || exit 1
fi
LV_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
if [ ! -f "$LV_ROOT/tools/local-voice/env.sh" ]; then
  echo "tools/local-voice/env.sh could not find the project folder (got $LV_ROOT)." >&2
  return 1 2>/dev/null || exit 1
fi
export LV_DATA="$LV_ROOT/data/local-voice"
export HF_HOME="$LV_DATA/hf"
export TORCH_HOME="$LV_DATA/torch"
export LV_ART="$LV_DATA/.artifacts"
export PIP_CACHE_DIR="$LV_ART/pip-cache"
export XDG_CACHE_HOME="$LV_DATA/cache"
export HOME="$LV_DATA/home"
export TMPDIR="$LV_ROOT/tests/.artifacts/tmp"
export PYTORCH_ENABLE_MPS_FALLBACK=1
export TOKENIZERS_PARALLELISM=false
export PATH="/opt/homebrew/bin:$PATH"
LV_BASE_PY="$LV_ART/python/bin/python3"
# one venv per tool (their pinned libraries conflict): venv-parler, venv-chatterbox, venv-asr
lv_py() { echo "$LV_ART/venv-$1/bin/python"; }
mkdir -p "$HF_HOME" "$TORCH_HOME" "$PIP_CACHE_DIR" "$XDG_CACHE_HOME" "$TMPDIR"
