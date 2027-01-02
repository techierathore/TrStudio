# TrStudio's own voice

TrStudio speaks, listens and copies a voice by itself. There is nothing to start, no Terminal, no Python to install, no login item and no
address to fill in. The first time a voice is needed the screen says "Starting Local voice…" and the click is then finished; when TrStudio is
closed, or ends in any other way, the voice ends with it.

## What is here

| Folder | What it is |
|---|---|
| `component/` | The helper that ships inside the app: `worker.py` talks with TrStudio, `engines.py` speaks (Indic Parler-TTS), copies a voice (Chatterbox) and listens (faster-whisper). It opens no port, uses no network, and ends at once without TrStudio. |
| `package/` | For the build of the app: `packaging.json` says what goes in and where, `voice_package.py` puts it together, signs it and checks it, `helper.entitlements` is what each program in it may do. |
| `trial/` | The scripts of the Hindi comparison of December 2026; the results are in `tests/.artifacts/voice-trial/results.md`. |
| `server.py`, `asr_server.py`, `clone_server.py` | The earlier stand-alone servers. TrStudio does not ship, start or stop them. They stay only as the description of what a Local voice that somebody runs on another computer answers (its address can still be given on Hardware & Setup). |

## How it works

* The app starts one helper for each kind of work, when it is first needed, and talks to it over its input and output.
* Before a start the app compares the program, the worker, FFmpeg and FFprobe with `voice-component.json`. A changed file is not started.
* The weights are not in the app. The model library gives the folder of the chosen version. Weights are loaded in the turn of the one queue
  for heavy models, and given back when another model needs the memory.
* A start is tried at most twice, 20 seconds each. A helper that hangs is ended.
* A program that already answers at the Local voice address is only asked how it stands. It is never stopped or changed.

## Checks

    node --test tests/verify/voice-sound.check.mjs
    python3 -B tests/verify/voice-package.check.py

The rest is in `tests/unit/TrStudio.Tests.Unit/LocalVoice` and `tests/unit/TrStudio.Tests.Unit/Voice`. All use made-up engines and sounds.
