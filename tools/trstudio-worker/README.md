# TrStudio helper

A small program that runs on the machine holding ComfyUI, the Local voice and the speech check, so that
TrStudio installed on another Mac can use them (BRD-316, BRD-317, BRD-318). Plain Python 3, standard library only.

## Set it up (on the server machine)

```
bash tools/trstudio-worker/install.sh
```

It asks, each with a suggestion read from the machine (Enter takes it):

| Question | Kept as | Example answer |
|---|---|---|
| Addresses the helper listens on | `listen` | the addresses of this machine, as typed |
| Port | `port` | `8192` |
| Networks it answers | `allow` | the networks to answer, as typed |
| ComfyUI's models folder | `comfyModels` | `~/ComfyUI-Shared/models` |
| Where the Local voice and the speech check answer on this machine | `voice`, `speechCheck` | `http://localhost:8190`, `http://localhost:8191` |
| Addresses ComfyUI itself listens on | `comfyListen` | the addresses of this machine, as typed plus the machine's own |

The answers go to `~/.trstudio-worker/settings.json` (only you can read it). A key is made the first time and kept there.
Run the script again to change an answer; `--show` prints the settings and the key; `--remove` stops the helper.
It starts at every login and restarts if it stops (launchd, `com.trstudio.worker`). Log: `~/.trstudio-worker/logs/helper.log`.

**ComfyUI has no password.** Every machine that can reach an address in `comfyListen` can use that ComfyUI. The helper is guarded
(key + allowed networks); ComfyUI is not.

## Calls (all need the header `X-TrStudio-Key: <key>`; a caller outside `allow` gets 403, a wrong key 401)

| Call | What it does |
|---|---|
| `GET /health` | `machine` (name, chip, memoryGb, freeDiskGb), `voice`, `speechCheck` (their own /health), `comfyModels`, `modelFolders` (files per folder) |
| `POST /voice/speak` | passed as is to the Local voice's `/speak`; its answer comes back as is |
| `POST /speech/check` | passed to the speech check's `/check`; send `audioBase64` (a path is refused) |
| `GET /voice/health`, `GET /speech/health` | their own health |
| `POST /models/downloads` | JSON `url, folder, filename? , token?` → 202 `{id}`; saved into `comfyModels/<folder>/<filename>`, resumable; 409 when the file is already there |
| `GET /models/downloads/{id}` | `state` starting / downloading / done / failed / cancelled, `bytes`, `total`, `bytesPerSecond`, `message`, `path` |
| `DELETE /models/downloads/{id}` | stops it (the part is kept so it can resume) |
| `GET /models/{folder}` | the files in that models folder |

Tests: `python3 -I tests/verify/test_trstudio_worker.py`.
