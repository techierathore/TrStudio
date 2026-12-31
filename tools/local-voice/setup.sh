#!/usr/bin/env bash
# One-time install of the local voice server's Python and libraries, all under data/local-voice/ (git-ignored).
# Re-running is safe. The trial tools (Chatterbox, Whisper check) are optional: bash setup.sh trial
set -e
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$HERE/env.sh"
if [ ! -x "$LV_BASE_PY" ]; then
  D="$LV_ART/dl"; mkdir -p "$D"
  curl -L -o "$D/py.tar.gz" "https://github.com/astral-sh/python-build-standalone/releases/download/20261201/cpython-3.12.16%2B20261201-aarch64-apple-darwin-install_only.tar.gz"
  mkdir -p "$LV_ART/py-x" && tar xzf "$D/py.tar.gz" -C "$LV_ART/py-x" && mv "$LV_ART/py-x/python" "$LV_ART/python" && rmdir "$LV_ART/py-x"
fi
P="$(lv_py parler)"
[ -x "$P" ] || "$LV_BASE_PY" -m venv "$LV_ART/venv-parler"
$P -m pip install -q --upgrade pip
$P -m pip install -q torch torchaudio numpy soundfile scipy
# parler-tts from git without its pinned git dependency (audiotools is taken from PyPI instead)
SRC="$LV_ART/src-dl/parler-tts"
[ -d "$SRC" ] || { mkdir -p "$LV_ART/src-dl"; git clone --depth 1 https://github.com/huggingface/parler-tts.git "$SRC"; }
$P -m pip install -q --no-deps "$SRC"
$P -m pip install -q --prefer-binary --no-deps descript-audio-codec descript-audiotools
$P -m pip install -q --prefer-binary "transformers==4.46.1" "protobuf>=4" einops sentencepiece argbind \
   flatten_dict tensorboard torch-stoi pyloudnorm julius ffmpy markdown2 matplotlib librosa randomname rich importlib-resources numba
echo "Installed. The model (about 3.6 GB) downloads on the first start into data/local-voice/hf."
if [ "$1" = "trial" ]; then
  C="$(lv_py chatterbox)"; [ -x "$C" ] || "$LV_BASE_PY" -m venv "$LV_ART/venv-chatterbox"
  $C -m pip install -q --prefer-binary chatterbox-tts soundfile "setuptools<81"
  A="$(lv_py asr)"; [ -x "$A" ] || "$LV_BASE_PY" -m venv "$LV_ART/venv-asr"
  $A -m pip install -q --prefer-binary faster-whisper librosa numpy soundfile
fi
