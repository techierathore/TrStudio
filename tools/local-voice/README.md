# Local voice server

Turns a spoken line into speech on this Mac with Indic Parler-TTS (Apache 2.0), one stable voice per character.
Address: http://<this machine>:8190 . It handles one request at a time; others wait.

## Set up (once)
    bash tools/local-voice/setup.sh
Everything goes under `data/local-voice/` (git-ignored): Python 3.12, the libraries (`.artifacts/`), the model (`hf/`, about 3.6 GB,
downloaded on the first start). Add `trial` (`bash tools/local-voice/setup.sh trial`) to also install Chatterbox and the speech-to-text check.

## Start (runs in the foreground; Ctrl-C stops it)
    bash tools/local-voice/start.sh
Ready when `curl http://<this machine>:8190/health` says `"ready": true` (about 20 s after start, longer the very first time).
`start.sh` also starts the speech check beside it (see below) when it is installed, and stops it with the voice server.

## Speech check (faster-whisper large-v3, http://<this machine>:8191)
`asr_server.py`, run by `data/local-voice/.artifacts/venv-asr/bin/python` (installed by `setup.sh trial`), on the CPU with int8.
`GET /health` -> `{"model","ready","device","error"}`. `POST /check` with `{"audioBase64" or "path","text","language"}` -> `{"heard","match","same"}`
(`match` in per cent of the line's words heard; `same` at 85 or more). Make episode checks each voice line with it (a wrong line is made
again, three tries in all) and each finished H3 shot's sound; Hardware & Setup's Local voice card shows whether it answers.

`"pieces": true` in the body also answers `times` (each word with its start and end), and `heardPieces` and `timesPieces` (the sound heard
in pieces, so a line said twice is not missed). Cartoon reels uses these to find a wrong word, a missing word and a repeat.

## Copying a kept voice sample (Chatterbox, http://<this machine>:8193)
`clone_server.py`, run by the Chatterbox python that `setup.sh trial` installs. `start.sh` starts it beside the voice server and stops it
with it. It loads its model on the first line (about half a minute) and gives the memory back when asked.
`GET /health` says whether it is up. `POST /speak` with `{"text","language","sampleBase64","seed"}` answers a WAV in the sample's voice.
`POST /free` gives the memory back. Programs ask port 8190: `/speak` there with a `sampleBase64` is passed on, `{"free": true}` gives the
memory back, and `/health` there says `"copiesSamples": true` when this program is up. Cartoon reels needs it.

## Use
    curl -s -H 'Content-Type: application/json' \
      -d '{"text":"मैं वापस आ गई।","language":"hi","voice":"meera"}' \
      http://<this machine>:8190/speak -o line.wav
Answer: WAV bytes; headers `X-Audio-Seconds`, `X-Generation-Seconds`, `X-Voice-Speaker`, `X-Seed`.
`voice` is a stable key per character: the same key always gives the same voice. The first use of a key makes its settings
(model speaker name, description, seed) and keeps them in `data/local-voice/voices/<key>.json`; edit that file to change the voice.
A key may be a short description ("a 62-year-old Indian man"): woman/man and the age pick the speaker (Divya, Rani, Aman, Rohit).
`meera` and `ravi` are set up as the woman of 28 and the man of 62. `seed` is optional and overrides the kept one for that call.
The language is detected from the text (Hindi and 20 more Indic languages and English).

## Notes
* The original model repo ai4bharat/indic-parler-tts is gated (needs a Hugging Face login). The server uses the ungated
  Apache-2.0 copy RXD03/indic-parler-tts; set `LV_PARLER_REPO` to change it.
* `trial/` holds the scripts of the Hindi comparison against Chatterbox; results are in `tests/.artifacts/voice-trial/results.md`.
