# TrStudio — Owner's tests, archive

The owner's test write-ups that used to be in the Usage guide, kept as they were, for the record. The test to follow today is the short one in [`TrStudio-UsageGuide.md`](TrStudio-UsageGuide.md#owners-test-macbook-and-mini). Moved here 10 Dec 2026.

## Owner's test (MacBook and mini), long version of 9 and 10 Dec 2026

Written 9 Dec 2026 (BRD-314 to BRD-320, BRD-325; REQ-NFR-033). TrStudio runs on the MacBook; ComfyUI, the models, MiniMax H3, the Local voice and the speech check stay on the mini. Nothing in the app names an address: you type each one. The values below are the ones of this house: the mini is `10.10.10.2` on the cable and has its own address on the home network (on the mini: System Settings › Network › Wi-Fi › Details › IP address; on 9 Dec it was `192.168.1.5`). About 30 min, plus about 15 min for the talking scene.

**Who can reach what.** ComfyUI itself has **no password**: every machine that can reach an address it listens on can use it. After step A3 that is every machine on the cable and on the home network. The TrStudio helper is guarded: it answers only the networks you list, and only a call that carries its key.

### A1. On the mini: is h3 free?

1. In Terminal on the mini: `pgrep -x h3`. If it prints a number, a reel is being made: wait until it prints nothing.

- **Expected:** `pgrep -x h3` prints nothing.

### A2. On the mini: set up the helper

1. `cd ~/MyCode/TrStudio && bash tools/trstudio-worker/install.sh`. Enter takes the suggestion in [ ]:
   - Addresses it listens on: `10.10.10.2, 192.168.1.5`
   - Port: `8192`
   - Networks it answers: `10.10.10.0/24, 192.168.1.0/24`
   - ComfyUI's models folder: Enter (`/Users/techierathore/ComfyUI-Shared/models`)
   - h3 program: `/Users/techierathore/MyCode/_tools/h3.c/h3`; model folder: `/Users/techierathore/MyCode/_tools/h3.c/MiniMax-H3`
   - Local voice and speech check: Enter (`http://localhost:8190`, `http://localhost:8191`)
   - Addresses ComfyUI listens on: Enter
   - Folders of ffmpeg and ffprobe: Enter (`/opt/homebrew/bin`)

- **Expected:** it ends with the key (about 43 letters and digits), kept in `~/.trstudio-worker/settings.json`; `install.sh --show` prints it again.

### A3. On the mini: restart ComfyUI, start the voice, check the helper

1. Quit **Comfy Desktop** (Comfy Desktop › Quit) and open it again, so ComfyUI listens on the addresses above.
2. `bash tools/local-voice/start.sh`; leave the window open.
3. `curl -s -H "X-TrStudio-Key: <the key>" http://10.10.10.2:8192/health`

- **Expected:** the mini's chip, memory, `"h3": {"ready": true …}` and the model folders. Without the key it prints `the helper's key is missing or wrong`.

### B1. On the MacBook: install the app

1. In Terminal (scp asks for the mini's login password): `scp -r techierathore@10.10.10.2:MyCode/TrStudio/tests/.artifacts/build/bin/TrStudio/release_net10.0-maccatalyst/TrStudio.app ~/Downloads/ && rm -rf /Applications/TrStudio.app && ditto ~/Downloads/TrStudio.app /Applications/TrStudio.app`
2. Open **TrStudio** and sign in as yourself.

- **Expected:** at its first network call macOS asks "Allow TrStudio to find devices on local networks?": press **Allow**. (Pressed Don't Allow? System Settings › Privacy & Security › Local Network › TrStudio on.)

### B2. On the MacBook: add the mini

1. **Hardware & Setup** › **ComfyUI servers** › **Add a server**: Server name `Mini`, ComfyUI address `http://10.10.10.2:8188`, Helper address `http://10.10.10.2:8192`, Helper key: the key from A2. Press **Save and test**, then **Make default**.
2. **Add a server** again: `Mini (home)`, ComfyUI address `http://192.168.1.5:8188`, no helper. **Save and test**.
3. The Local voice and Speech check addresses may stay empty: with Mini picked, both go through Mini's helper.

- **Expected:** Mini shows ComfyUI 0.47.1, Apple M5 Pro, 64 GB, a count per models folder, the queue (0 running, 0 waiting), "its helper answers" and today's time; Mini (home) shows the same models and "no helper".

### C. A picture on the mini's ComfyUI

1. **Image studio**: in **ComfyUI server** pick **Mini (home)**. Prompt `a steel kettle on a gas stove, evening light`, model **FLUX.2 klein (Local)**, **Generate**.

- **Expected:** Comfy Desktop's queue on the mini shows the job; the run card names **Mini (home)**; the picture is in the Gallery on the MacBook.

### D1. A model downloaded onto the mini

1. On the mini, remove the copy the 10 Dec proof run left: `rm ~/ComfyUI-Shared/models/upscale_models/4x-UltraSharp.pth`.
2. **Model Sources**: if there is no Hugging Face source, **Add source**, Name `Hugging Face`, Base URL `https://huggingface.co`, Save.
3. **Model Library** › **Install**: Model `https://huggingface.co/Kim2091/UltraSharp/resolve/main/4x-UltraSharp.pth`, Source **Hugging Face**, Server **Mini**, Models folder `upscale_models`, **Install**.

- **Expected:** the Install queue row names Mini and shows bytes, speed and progress; 67 MB takes under a minute and ends saying the file is in Mini's `upscale_models`. On the mini `ls ~/ComfyUI-Shared/models/upscale_models/` lists it; **Test** on Mini counts one more.

### D2. A server that cannot download

1. **Model Library** › **Install**, the same model, Server **Mini (home)** (no helper), **Install**.

- **Expected:** nothing is downloaded, and the screen says "Mini (home) has no TrStudio helper; nothing was downloaded. Install the helper (Usage guide) or put the file yourself into <models folder>/upscale_models."

### E1. A talking scene made on the mini, in Hindi

1. Step A1 again. Copy the script to the MacBook: `scp techierathore@10.10.10.2:MyCode/TrStudio/docs/reference/Ghar-Lautal-Hindi-Bhojpuri-2shots.json ~/Downloads/`
2. **Episodes**: **Pick a file**, that file. Model **Local (ComfyUI on Mini)**, Picture model **FLUX.2 klein (Local)**, Voice **Local voice**, Talking shots **MiniMax H3 (Mac)**, Size **480 × 864**, Language **Hindi**. **Make episode**.

- **Expected:** shot 1 is wide and silent; shot 2 is one MiniMax H3 call with Meera and Ravi, each speaking their own line from the Local voice; "Speech check: words right" for each line and the clip; the MP4 and .txt land on the MacBook in Movies › TrStudio, and the mini keeps no copy.

### E2. The same scene in Bhojpuri

1. Same file, Language **Bhojpuri**, **Make episode**.

- **Expected:** Meera and Ravi are not made again; the run card says "Bhojpuri lines are checked as Hindi, the nearest language the speech check knows"; the second file has Bhojpuri in its name, and Meera says "बाबूजी, हम घरे आ गइनी।".

### F1. RunPod: enter the key (MacBook)

Written 10 Dec 2026 (BRD-321 to BRD-326). Only TrStudio starts a computer on this account, and its ComfyUI refuses any call without TrStudio's password. It bills while it runs; TrStudio stops it after the idle minutes. About 15 min, under 0.50 USD.

1. **Registry & Providers** › **Add provider** › **RunPod**: Address `https://api.runpod.io/v2`, API key: the key from `~/Library/Application Support/RaviRunPod/settings.json` (field `ApiKey`). **Connect**.

- **Expected:** "Connected. RunPod accepted the key; the balance is $14.85" (or today's balance).

### F2. RunPod: settings (MacBook)

1. **RunPod & Ops** › **RunPod computer**. Port address `https://{pod}-{port}.proxy.runpod.net`, Stop after idle minutes `15`.
2. If the card says the key may not read RunPod's card and template lists (your key of 10 Dec lacks catalog:read): Cards to try `NVIDIA RTX A5000, NVIDIA RTX A4500, NVIDIA GeForce RTX 3090, NVIDIA GeForce RTX 4090, NVIDIA RTX A6000`; ComfyUI image `runpod/comfyui:4.0.0-comfyuiv0.45.0-cuda12.8`. **Save**.

- **Expected:** the balance, "month $… of $100.00" and a list of cards. With catalog:read each card shows its price an hour; without it, "price shown once started".

### F3. RunPod: start and test (MacBook)

1. Pick **NVIDIA GeForce RTX 4090** (or the first card), **Start**. If RunPod has none free it says so: pick the next.
2. Wait about 4 min for **Running** and "ComfyUI answers".
3. **Hardware & Setup** › **ComfyUI servers** › **RunPod · NVIDIA GeForce RTX 4090** › **Test**.

- **Expected:** before Start, the price an hour and the balance. The row's badge reads **RunPod · Running**; Test shows ComfyUI 0.45.0, the card and the model counts.

### F4. RunPod: a model and a picture (MacBook)

1. **Model Library** › **Install**: Model `https://huggingface.co/Comfy-Org/stable-diffusion-v1-5-archive/resolve/main/v1-5-pruned-emaonly-fp16.safetensors`, Server **RunPod · NVIDIA GeForce RTX 4090**, Models folder `checkpoints`, **Install**.
2. **Image studio**: that server, prompt `a steel kettle on a gas stove, evening light`, a ComfyUI picture model, **Generate**.

- **Expected:** the install takes about 30 s and ends "confirmed in ComfyUI's list"; the picture lands in the Gallery.

### F5. RunPod: stop (MacBook)

1. Quit TrStudio while it runs, to see the warning; open TrStudio again.
2. **RunPod & Ops** › **Stop**.

- **Expected:** macOS shows "TrStudio: RunPod computer still running". After Stop the row reads **RunPod · Stopped**, not an error; Image studio no longer offers it; the time ran and the cost show (about 0.10 USD for 6 min of a 4090). RunPod console: no pod, no volume.

### F6. RunPod: a photo character stays on the Mac

1. **Episodes** with a character made from a photo, on ComfyUI on the RunPod computer.

- **Expected:** "… was made from a real person's photo … RunPod is not Local … nothing was sent." Talking shots stay on **MiniMax H3 (Mac)**.

## Owner's test (Mac): a talking episode on Local

Rewritten 4 Dec 2026, evening (BRD-286 to BRD-300). Three shots of The Tea Stall, Part 1, made in the installed TrStudio app on this Mac: the characters' pictures by ComfyUI, the voices by the Local voice, each voice line checked by the speech check, the talking shots by MiniMax H3 at 480 × 864. It takes about 1 h 30 min: about 10 min of set-up, then about 75 min after the button. Every click and value is below.

### Before you start

1. Quit TrStudio, then build and install the newest copy, once, in Terminal (about 4 minutes):
   `cd ~/MyCode/TrStudio && bash tools/mac-install.sh`
   It is installed only when the last line reads `INSTALLED`: the app was started and watched for 45 seconds.
2. Open **Comfy Desktop** and wait for its canvas (on its own machine it answers at `http://localhost:8188`).
3. In Terminal: `cd ~/MyCode/TrStudio && bash tools/local-voice/start.sh`. Leave the window open. It starts the Local voice (`http://localhost:8190`) and the speech check (`http://localhost:8191`), both private to this Mac.
4. Optional: `open -n -W --stdout ~/Desktop/selfcheck.txt /Applications/TrStudio.app --args --self-check` writes four lines, each with `"pass":true`.

### Set up, in the app

1. Open **TrStudio** from Applications (Finder › Applications › TrStudio). Sign in as yourself, your sign-in address.
2. **Hardware & Setup** (left menu, Environment):
   - **ComfyUI servers**: **Add a server**, Server name `This Mac`, ComfyUI address `http://localhost:8188` (or the address of the server you use, for example `http://10.10.10.2:8188`), **Save**, **Test**. It shows ComfyUI 0.47.1, the chip, the memory, the model folders and the queue.
   - Local voice card: type `http://localhost:8190`, press **Connect**; Speech check address `http://localhost:8191`. It says "Connected" and "Speech check: answers (faster-whisper large-v3)". With a server that has a TrStudio helper picked, both go through the helper instead.
   - **MiniMax H3 (Mac)** card: in Program type `/Users/techierathore/MyCode/_tools/h3.c/h3`; in Model folder type `/Users/techierathore/MyCode/_tools/h3.c/MiniMax-H3`; press **Test**. The badge reads **Ready**; under it are h3-metal 0.1.0-dev, Apple M5 Pro and the model files. A path outside `~/MyCode/_tools/h3.c/` is refused with a message naming that folder, because the app may only read that folder.
3. **ComfyUI Import** (left menu, Models): in the From ComfyUI card press **Show what ComfyUI has**, pick **FLUX3 Klein bf16 Mac - text to image**, press **Import from ComfyUI**. In Use as pick **Character picture**, press **Run** (about a minute, badge Known good). In Model name type `FLUX.2 klein (Local)`, press **Save as model**.
4. **Characters**: nothing to do. The episode puts Ravi, Sunil and Meera here with a look worked out from the story. To change one, press **Bible** on its card, edit the **Look** card, press **Save look**. Your looks:
   - Meera: `28-year-old Maharashtrian woman, fair wheatish complexion, oval face, large dark eyes, straight nose, shoulder-length black hair, slim, mustard cotton kurta, small silver earrings, a warm natural smile`
   - Ravi: `62-year-old Maharashtrian man, wheatish complexion, lean kind face, short grey beard, round glasses, brown wool shawl`

### Make the three shots

1. **Episodes** (left menu, Studios): press **Pick a file**, go to MyCode › TrStudio › docs › reference and choose `The-Tea-Stall-Part-1-3shots.json`. These are shots 1, 2 and 8 of Part 1, with the words unchanged, numbered 1 to 3. The box reads "Part 1: 3 shots, 0:22 long, 3 with a spoken line".
2. Set the choices: Model **Local (ComfyUI on This Mac)** (the server's name as you typed it); Picture model for the characters **FLUX.2 klein (Local)**; Voice **Local voice (an open voice model on this Mac)**; Talking shots **MiniMax H3 (Mac): picture + voice line, its own lip movement**; Size of the shots **480 × 864 (vertical, a quick draft)**; One shot at 768 × 1344 **None**.
3. The screen reads "Shots at 480 × 864 (MiniMax H3), finished at 1080 × 1920" and "About 53 min: 3 shot(s), 23 s of video at 480 × 864, 2⅓ min a second (measured)". Expect nearer 70 min: on 4 Dec this Mac measured about 2.9 min a second. Press **Make episode**.
4. The run card shows each step: the three pictures (about 2 min each), then each voice line with its speech check ("Speech check: words right (100%)" on the call's row), then "Shot n of 3 (MiniMax H3, 480 × 864)" with a moving bar.
5. **Expected stop at shot 2.** In the proof of 4 Dec the Local voice could not say "दूध" and "अदरक" in Sunil's line ("जी बाबा, दूध आ गया है, अदरक भी कूट दी है।"); the speech check heard "दूद … अदरग" three times, so the run stopped with "Shot 2 voice: failed after 3 tries" in red. That is the check working. Pressing **Make episode** again (same file, same choices) tries three new voices.
6. To see finished video without shot 2, pick `The-Tea-Stall-Part-1-shots-1-and-8.json` from the same folder instead (2 shots, about 45 min).
7. When it finishes, the file is in Finder under **Movies › TrStudio** as "The Tea Stall - Part 1 - 480x864.mp4" (1080 × 1920 inside), with a .txt and a .csv. The hook "दस साल बाद, वो लौटी है।" is written over the start of the first shot and the closing line over the end of the last; there is no black at the start.

### After the draft

- **Make this shot again**: on the run card, beside a finished shot, press it, write what was wrong in the box (for example "Ravi should face the stove"), and press **Make shot n again**. Only that shot is made again; the file is put together again from the kept shots.
- **Make final (768 × 1344)**: on a finished draft. It shows its estimate first (about 13 min a second on this Mac) and can be stopped and carried on with Make episode.


## Owner's tests from the screen-by-screen part

### Owner's test, 23 Nov 2026 — 1. Open and read
- **Sign in as:** nobody yet
- **Steps:** 1) Finder › Applications › TrStudio, double-click 2) click once inside the window 3) press Cmd and = twice, then Cmd and − twice
- **Expected:** the Login card holds only Email, Password with "Forgot password?", "Remember me", Sign in, one line, and "New to TrStudio? Create an account". The words grow with the boxes on Cmd+= and go back on Cmd+−. Free. All eight parts: about 40 minutes, about 0.15 USD
- **Covers:** REQ-UI-124, REQ-UI-109, REQ-UI-110, REQ-UI-111

### Owner's test, 23 Nov 2026 — 2. Sign in, the top bar, your menu
- **Sign in as:** user 1
- **Steps:** 1) type user 1's email and password, leave "Remember me" unticked, click Sign in 2) read the top bar and the page 3) click your first name at the top right 4) press Esc
- **Expected:** with no provider connected you land on Hardware & Setup with one line, "Nothing is connected yet. Add a provider on Registry & Providers…". The bar reads "Environment › Hardware & Setup". No disk warning (it shows only under 20 GB free) and no "Network volume mount" step. Account and Sign out open fully inside the window; the page never scrolls sideways. Free
- **Covers:** REQ-FN-120, REQ-UI-125, REQ-UI-126, REQ-UI-127, REQ-UI-113

### Owner's test, 23 Nov 2026 — 3. Registry & Providers, Add provider
- **Sign in as:** user 1
- **Steps:** 1) Registry & Providers 2) click Add provider 3) click Venice
- **Expected:** Registry & Providers says nothing is connected yet and has one button, Add provider, and the "Text model for scripts and captions" card. Add provider lists Venice, HeyGen, fal.ai, RunPod, ComfyUI and, last, Custom. Venice asks only for its key, never an address. Free
- **Covers:** REQ-UI-128, REQ-UI-129, REQ-UI-133

### Owner's test, 23 Nov 2026 — 4. Venice key and three models
- **Sign in as:** user 1
- **Steps:** 1) on Venice, paste your key, click Connect 2) type `sd35` in "Find a model…", tick Venice SD35 3) type `wan-3-0-text`, tick Wan 3.0 4) type `gemma-4`, tick Google Gemma 4 26B A4B Instruct 5) click "← Registry & Providers" 6) "Text model for scripts and captions" shows that Gemma model (picked for you when it is the only one)
- **Expected:** the list shrinks as you type. "Connected. Venice accepted the key." A wrong key: "Venice refused this key…", Venice stays Not connected, the key shows as Saved. Venice then lists exactly the three models. Free
- **Covers:** REQ-FN-122, REQ-UI-131, REQ-UI-132, REQ-FN-123, REQ-UI-083, REQ-UI-084

### Owner's test, 23 Nov 2026 — 5. A picture
- **Sign in as:** user 1
- **Steps:** 1) Switch to Creator studio › Image Studio, Model "Venice SD35 — Cloud · Venice" (already chosen when it is your only picture model) 2) Prompt `a red apple on a wooden table, soft morning light`, scroll until Generate is fully on view, click Generate 3) wait about 10 seconds 4) Gallery, click the new IMAGE 1:1 card
- **Expected:** the studio shows "Generating…", then the apple picture is in the result tile (the "batch · 4" badge is only a label; one picture is made). The Gallery card shows the picture and Asset details show "Venice price $0.01". About 0.01 USD
- **Covers:** REQ-UI-086, REQ-UI-119, REQ-UI-020, REQ-UI-050, REQ-UI-120

### Owner's test, 23 Nov 2026 — 6. A 2-second clip
- **Sign in as:** user 1
- **Steps:** 1) Video Studio › Text → Video, Model "Wan 3.0 — Cloud · Venice" 2) lists: Duration 2s, Resolution 480p, Aspect ratio 16:9 3) clear the sample in Prompt, type `a paper boat drifting on a calm pond, gentle ripples`, click Generate from prompt 4) when done, click play on the preview once
- **Expected:** "Venice: processing · n%", then one press plays the 2-second clip; its Gallery details show "Venice price $0.13". The Quality tier card still names RunPod; the Model list decides. About 0.13 USD
- **Covers:** REQ-UI-040, REQ-UI-089, REQ-FN-081, REQ-UI-121, REQ-UI-122

### Owner's test, 23 Nov 2026 — 7. A chat reply
- **Sign in as:** user 1
- **Steps:** 1) Prompt Studio, Model: Google Gemma 4 26B A4B Instruct, click New chat 2) type `Write one short image prompt for a Diwali poster with a rangoli.` and send
- **Expected:** a real reply within about 10 seconds; the Model list offers only the text models you ticked. Under 0.01 USD
- **Covers:** REQ-UI-081, REQ-UI-082

### Owner's test, 23 Nov 2026 — 8. Cancel, look only, sign out
- **Sign in as:** user 1
- **Steps:** 1) Switch to Management › Content Policy, click the Unrestricted (NSFW) switch, click Cancel 2) Hardware & Setup, RunPod & Ops, Model Sources, Model Library, ComfyUI Import 3) Switch to Creator studio: Avatar Studio, Characters, Voice Studio, Gallery, Projects, Library, Account 4) click your first name › Sign out, then TrStudio › Quit
- **Expected:** Cancel is a real button beside "Enable NSFW mode"; it closes the dialog and the switch stays off. Each screen opens without an error and reads at the same size. Free
- **Covers:** REQ-UI-075, REQ-UI-134, REQ-UI-010, REQ-UI-011, REQ-UI-030, REQ-UI-053, REQ-UI-060, REQ-UI-073 to REQ-UI-076

### Owner's test: an episode on Local

Free: nothing is paid; everything runs on this Mac. About 2 h 30 min, most of it waiting while Wan makes the clips; you can leave the Mac and come back. Every value to type is given. The times are what TrStudio measured on 2 Dec 2026 on this Mac mini (M5 Pro, 64 GB).

**0. Before you start (once)**
1. ComfyUI Desktop is open, with its models in `~/ComfyUI-Shared/models` (FLUX.2 klein 4B, FLUX 3 Image Klein bf16, Wan 2.2 5B, umt5_xxl_fp16).
2. Terminal: `cd ~/MyCode/TrStudio`, then `bash tools/local-voice/start.sh`. Leave the window open. After about 20 s, `curl http://localhost:8190/health` shows `"ready": true`. (The first install was made on 2 Dec: `bash tools/local-voice/setup.sh`, about 13 GB in `data/local-voice`.)
3. Open the Debug app built on 2 Dec: Finder › `~/MyCode/TrStudio/tests/.artifacts/build/bin/TrStudio/debug_net10.0-maccatalyst/TrStudio.app`, double-click. Sign in as user 1.

**1. Connect ComfyUI and the local voice (Hardware & Setup)**
1. Your name › **Switch to Management**. Hardware & Setup opens.
2. **ComfyUI servers**: add the server with the address you type (for example `http://10.10.10.2:8188`), press **Test**. It names ComfyUI 0.47.0.
3. Card **Local voice**: type `http://localhost:8190`, click **Connect**. It reads **Connected** (indic-parler-tts).

**2. Bring in the four workflows (ComfyUI Import)**
For each line below: side menu › **ComfyUI Import**; card **From ComfyUI**, click **Show what ComfyUI has** ("718 workflows"); in the search box type the words; open **Pick a workflow** and pick the entry; click **Import this workflow**; in **Save / version** pick the purpose; type the model name; where a picture is asked, click the file box and pick `~/MyCode/TrStudio/tests/verify/fixtures/meera-test-picture.png`; click **▶ Run**; wait for "It worked"; click **Save as model**.

| Search words | Entry | Purpose | Model name | Run took (2 Dec) |
|---|---|---|---|---|
| `klein 4B text` | Image · FLUX.2 [Klein] 4B: Text to Image | Character picture (text to image) | `FLUX.2 klein 4B (Local)` | 1 min 34 s, 43 GB |
| `FLUX3 Klein bf16 Mac` | Saved in ComfyUI · FLUX3 Klein bf16 Mac - text to image | Character picture (text to image) | `FLUX 3 Image Klein bf16 (Local)` | 5 min 36 s, 56 GB |
| `klein 4B image edit` | Image · FLUX.2 [Klein] 4B: Image Edit | Keep-the-face picture (image edit with a reference) | `FLUX.2 klein 4B keep the face (Local)` | 3 min 26 s, 49 GB |
| `Wan 2.2 5B Video Generation` | Video · Wan 2.2 5B Video Generation | Local video (image to video) | `Wan 2.2 5B (Local)` | 1 h 24 min, 60 GB (a 5 s clip) |

Expected: the card **Models and samplers** says what it changed for a Mac before you run: on the image edit `flux-2-klein-base-4b-fp8 fails on a Mac; flux-2-klein-base-4b is installed` and `full_encoder_small_decoder fails on a Mac; flux2-vae is installed`; on Wan `umt5_xxl_fp8_e4m3fn_scaled fails on a Mac; umt5_xxl_fp16 is installed` and `uni_pc fails on a Mac; euler works`. Every node shows ✓ done, the picture or clip shows on the card, with the time and "most memory used". The badge reads **known-good** and the model is ready at once. To shorten Wan's test, in **Match inputs** set the Default of the row whose param key is `length` to `25` before **▶ Run** (about 1 s of clip; not timed on 2 Dec).

**3. The episode (Episodes)**
1. Your name › **Switch to Creator studio**; side menu › **Episodes**.
2. Click **Pick a file**, press Cmd+Shift+G, paste `/Users/techierathore/MyCode/TrStudio/tests/verify/fixtures/the-tea-stall-part-1-hindi.json`, press Return twice. "The Tea Stall · Characters: Meera, Ravi · Part 1: 4 shots, 0:10 long, 4 with a spoken line".
3. **Model**: Local (ComfyUI on <the server picked>). The lines name the keep-the-face model and Wan, and say "Local costs $0.00".
4. **Picture model for the characters**: FLUX.2 klein 4B (Local). **Voice**: Local voice. The size reads "1280 x 704, finished at 1920 x 1080". The price line: "$0.00 · 14 call(s) to make · 2 character picture(s)". Click **Make episode — $0.00**.
5. After shot 1's clip shows Done (about 40 minutes), click **Stop**. The button reads **Carry on — $0.00** and "4 finished call(s) are kept and not made again". Quit TrStudio, open it again, open Episodes, pick the same file and the same choices, click **Carry on — $0.00**.
6. About 1 h 35 min later: **Done**. The video plays: 1920 x 1080, 0:17 with the two cards. Meera and Ravi speak Hindi: "बाबा? मैं हूँ।", "मीरा।", "मैं वापस आ गई।", "कुछ चीज़ें इंतज़ार करती हैं।".
7. **Show in Finder**: Movies/TrStudio holds `The Tea Stall - Part 1 - 1280x704.mp4` with its `.txt` and `.csv`. The table of calls and the .csv list every call with price 0, sent, received, time taken and "Memory (worst moment)".

**What TrStudio measured on 2 Dec 2026** (test host, the same engine and screens; the Mac app's own run waits for your test):

| What | Value |
|---|---|
| A character's picture (FLUX.2 klein 4B, 1024 x 1024) | 94 s and 84 s |
| A shot's picture kept from the face (1280 x 704) | 186 to 212 s, about 3 min 20 s |
| A clip of 2 s (49 frames, Wan 2.2 5B, 1280 x 704) | 17 min 32 s |
| A clip of 3 s (73 frames) | 33 min 15 s to 33 min 43 s |
| A clip of 5 s (121 frames, the import test) | 1 h 24 min |
| A spoken line (Indic Parler-TTS) | 7 to 12 s |
| The whole part (4 shots, 10 s of story, 22 calls) | 2 h 14 min 37 s from the first request to the finished file |
| Memory at the worst moment | 61.2 GB of 64 GB (shot 4's clip) |
| An 8-minute story (480 s), from these numbers | about 85 to 100 hours: 160 shots of 3 s at about 37 min each (clip, picture, voice), or 240 shots of 2 s at about 21 min each |

**How it came out:** the Hindi is right: speech-to-text (Whisper large-v3) hears the finished file word for word against the script; line by line one word of "मैं वापस आ गई।" is misheard (mean error 0.07). Meera's voice is low for a young woman. Faces hold in the shots' pictures (each made from the character's picture); Wan lets them drift during a clip, so the last frames look less like the character. Shot 4's picture drew Ravi twice, because the shot says "slides it across to her" while only Ravi is listed in it; Wan then made the second Ravi an older woman.

**What stops a full story on Local today:** time (about four days without a break for 8 minutes); memory (61 of 64 GB at the worst: anything else open, such as the voice model loading, can push ComfyUI out; ComfyUI's server stopped once on 2 Dec at 01:01 with no message and had to be started again); the Mac must stay awake for days; and faces drift inside each Wan clip.

**FLUX 3 Image Klein and age:** with the same seed, a woman asked for at 30 came out about 35 to 40 with the prompt helper on and also with it off (three seeds); the helper keeps "30-year-old" word for word. The model ages her, not the helper. "A youthful 30-year-old … smooth skin and a young face" brings her a little closer. FLUX.2 klein 4B made Meera look her 28 years.

### My test of 30 Nov

About 30 minutes and about 2.10 USD on your Venice key (1.32 for one Episodes part, under 0.60 for one Avatar Studio render, 0.03 for three pictures, under 0.01 for one chat). Only what is new or changed since your test of 28 Nov.

**1. Registry & Providers: the Venice tile (free)**
1. Finder › Applications › TrStudio, double-click. Sign in if asked. The app opens where it left off.
2. Click your name › **Switch to Management**, then side menu › **Registry & Providers**. The Venice tile shows **Manage models** and **Disconnect** beside **Connected**, your models under **Connected models**, and under the name "N models connected · key saved on this Mac".
3. Click **Disconnect**, then **Cancel**: a question shows first and nothing is disconnected.
4. Click **Manage models**. The Venice page opens at once; "Refreshing list…" shows for a moment.
5. Side menu › **Model Sources**, **Model Library**, **ComfyUI Import**, **RunPod & Ops**: each says at its top, in two lines, what it is for and what it needs.

**2. Characters (about 0.01 USD)**
1. Click your name › **Switch to Creator studio**, side menu › **Characters**. Each tile has **Regenerate**, **Bible** and **Delete**; a click on the picture opens nothing.
2. On the failed character from an earlier run click **Delete**, then **Delete** in the question. It is gone.
3. On **Arjun Sharma** click **Regenerate**, pick **Z-Image Turbo**, read the price line (about 0.01 USD), click **Make picture**. The tile shows the new picture.
4. Click **New Character**: the picture model starts on Z-Image Turbo, the one you used last. Click **Cancel**.
5. On Arjun click **Bible**: beside **Add a note** a line says what a note is for and that Script-assist sends the notes. Close with ✕.

**3. A style you cannot miss (about 0.02 USD)**
1. Side menu › **Library**, click **New preset**. **Type** Style preset, **Name** `Pencil sketch`, **Content** `black and white pencil sketch, heavy cross-hatching, no colour`. Click **Save preset**. Every tile and list row now has **Delete**.
2. On Pencil sketch click **Use in Image Studio**. Image Studio opens with no earlier picture and the chip **Style on: Pencil sketch**.
3. Model **Venice SD35**, prompt `a tea stall at dawn`, click **Generate**. The picture is a grey pencil drawing; beside it "Style: Pencil sketch".
4. Click the x on the chip, click **Generate**: the same scene in colour.

**4. Avatar Studio: Render and Export (price shown first, under 0.60 USD)**
1. Side menu › **Avatar Studio**. On the right, **Where it runs** has two choices only: **Local** and **Paid**. Click **Local**: the line says no ComfyUI answers on this Mac. Click **Paid**: Model lists your Venice video models, each with "(Venice)".
2. Script: `Hello, this is TrStudio.` Click **Show price**, then **Render**. When done, the clip plays in the preview; no success message shows without a clip.
3. Click **Export MP4**: the message names the file in Movies/TrStudio; click **Show in Finder**: Finder shows it.
4. Click the **Multi-shot** tab, open **Quality**: 480p, 720p and 1080p, each with its price once you press **Show Venice's price**. Start nothing.

**5. Delete in Gallery and Compare, the disk line (free)**
1. Side menu › **Gallery**: every tile has **Delete**. Delete one you do not need: one question, then it is gone.
2. Side menu › **Compare pictures**: each saved comparison has **Delete**.
3. Side menu › **Account**: a line says how much disk your library uses.

**6. Prompt Studio: a picture in the chat (under 0.01 USD)**
1. Side menu › **Prompt Studio**, model **Google Gemma 4 26B A4B Instruct** ("Takes a picture").
2. Click the attach button (the paper clip): the Mac's Open panel shows. Pick any photo, for example the picture you just exported. It shows in the chat.
3. Type `Write one image prompt that recreates this picture.` and send. The answer describes your picture.
4. Pick **Llama 3.3 70B**: the attach button is off; its tip says the model reads text only.

**7. Episodes: a Lekhak part to a finished video with voice (about 1.32 USD, about 4 minutes)**
1. Side menu › **Episodes**. Model shows **Wan 3.0 reference to video (Venice) · keeps characters the same**; Shape **Horizontal 1920 × 1080**; **Captions** unticked.
2. Click **Pick a file**, press Cmd+Shift+G, paste `/Volumes/MacD/MyCode/TrStudio/tests/verify/fixtures/the-tea-stall-part-1.json`, press Return twice. "The Tea Stall · Characters: Meera, Ravi · Part 1: 4 shots, 0:10 long, 4 with a spoken line, 1 call(s) to the model".
3. **Picture model for the characters**: Venice SD35. The price line reads about $1.32 and the button **Make episode — $1.32**. Click it.
4. On the right: "Making the characters' pictures", then a moving bar on "Shots 1–4", the price so far, and **Stop**. Do not press Stop.
5. After about 4 minutes: **Done**, the video plays there; Size 1920×1080, Length 0:16, File about 15 MB, Cost $1.32. Play it: "She left ten years ago." on black, "Pune, 6 a.m." on the first shot, Meera and Ravi speak their lines, a narrator says "Some things wait.", then "Will he forgive her?".
6. Click **Show in Finder**: Movies/TrStudio holds `The Tea Stall - Part 1.mp4` and a `.txt` with its title and description.
7. Characters now lists **Meera (The Tea Stall)** and **Ravi (The Tea Stall)**. Episodes again: the button reads **Carry on — $0.00**; click it: "Every part is already made with these choices". Nothing is paid twice.

Expected: every step shows what its line says; the money spent is about 2.10 USD, all on Venice.

### My test of 28 Nov

About 30 minutes and 0.45 USD on Venice (0.01 picture, 0.39 three shots, 0.02 comparison, under 0.01 chat).

**1. Open, sign in, the menu under your name (free)**
1. Finder › Applications › TrStudio, double-click.
2. Type your email and password, click **Sign in**.
3. Click your name at the top right. The menu shows **Switch to Management** (or **Switch to Creator studio**), then **Account**, then **Sign out**. The side menu has no Switch and no Sign out any more.
4. Click **Switch to Management**. Hardware & Setup opens (not RunPod & Ops).
5. Click **RunPod & Ops** in the side menu. With RunPod, HeyGen and fal.ai not connected, each card says so and has a **Connect** button; no made-up figure, no "Healthy" worker, no generation log rows.

**2. Venice: two more models, chosen in the drop-down (free)**
1. Side menu › **Registry & Providers**. There is no sentence about keys and the Keychain any more. ComfyUI says **Not connected** here, as on Hardware & Setup, unless your ComfyUI is running.
2. The card **Text model for scripts and captions** says in one line what it is for and where its list comes from.
3. Click **Venice**. Under Models, click the drop-down, type `wan-3-0-image`, tick the **Wan 3.0** whose grey line reads `wan-3-0-image-to-video`.
4. In the same drop-down type `z-image`, tick **Z-Image Turbo** (`z-image-turbo`, about 0.01 USD a picture).
5. Close the drop-down. Below it only your chosen models are listed, each with **Remove**. Click Wan 3.0 again in the drop-down: nothing happens and no error shows.

**3. A character with its picture (about 0.01 USD)**
1. Click your name › **Switch to Creator studio**. Side menu › **Characters**, click **New Character**.
2. Paste into **Image-gen prompt**: `Arjun, a friendly Indian man in his thirties, short black hair, blue shirt, plain studio background, looking at the camera`
3. **Name** suggests "Arjun"; type `Arjun Sharma` over it.
4. Read the line above the buttons: "The picture is made on Venice SD35. Price: about $0.01 for one picture." Click **Create character**; wait about 10 seconds ("Making the picture…").
5. The card shows Arjun's picture, not initials, and the name you typed.
6. Click the card. In **Character Bible**, under **Add a note**, paste `Speaks simple Hindi and English, short sentences, friendly teacher tone.` and click **Add note**. Click **Edit** on it, add ` Says namaste at the start.`, click **Save**. Leave it; close with ✕.

**4. A script preset and a style preset, in use (free)**
1. Side menu › **Library**, click **New preset**. **Type** Script, **Name** `Agent vs Chatbot, opening`, **Content** `A chatbot answers. An agent acts. Ask a chatbot for a flight and it tells you the options. Ask an agent and it books the ticket.`, **Tags** `hindi, explainer` (the box says tags are words to find the preset by). Click **Save preset**.
2. **New preset** again: **Type** Style preset, **Name** `Blog hero look`, **Content** `cinematic night light, modern desk, left third an empty dark wall, no text`. Click **Save preset**.
3. Type `explainer` in the search box: the script preset is found by its tag. Clear the box. Click **List**: one row per preset, each with Use and Edit. Click **Tiles** again: no text overlaps.
4. On the script preset click **Use in Avatar Studio**. Avatar studio opens with the script in its Script box.
5. Side menu › **Library**, on the style preset click **Use in Image Studio**. Image studio shows the chip **Style on: Blog hero look** with an x near the prompt.

**5. One picture with the style, then without (about 0.02 USD)**
1. In Image studio the prompt and **Generate** are at the top; Upscale and Restore are on the right under Export. Model: **Venice SD35 — Cloud · Venice**.
2. Prompt: `a laptop on a desk at night` and click **Generate**. The result shows "Seed …" beside the picture (nothing written on it), and no Venice watermark.
3. Click **Show in Finder** on the result: Finder opens the folder with the picture.
4. Click the x on the style chip, click **Generate** again: this picture is made without the style words.

**6. Three shots of Arjun, joined into one video (about 0.39 USD)**
1. Side menu › **Avatar Studio**. Script, Multi-shot and Digital twin are three tabs; nothing needs scrolling. Click the **Multi-shot** tab.
2. **Who is in the video**: Arjun Sharma (character). Shot 1: `Arjun looks at the camera and holds up a phone that shows a chat bubble`. Shot 2: `Arjun turns to a laptop on the desk where a small robot arm is typing`. Click **+ Add a shot**, Shot 3: `Arjun smiles at the camera and gives a thumbs up`.
3. **Length of each shot** 2s, **Quality** 480p. Click **Show Venice's price**: "Venice's price for 3 shots: $0.39". Click **Start**.
4. Wait about 4 minutes. The status goes Shot 1, 2, 3, then Joining, then done; the joined 6-second clip is in Gallery. Shot 1 starts from Arjun's picture.
5. On the right, Render tier: **High** lists your Venice video models in **Model**; only the chosen tier's one line shows. Write two words in the Script tab and click **Show price**: the cost card appears only now. Pick **16:9** under Aspect ratio: the preview turns landscape.

**7. One picture comparison (about 0.02 USD)**
1. Side menu › **Compare pictures**. Prompt: `a red apple on a wooden table, soft morning light`.
2. Tick **Venice SD35** and **Z-Image Turbo**. The button reads "Make 2 pictures, about $0.02"; click it.
3. The results show as A and B, names hidden. Give each a rating from 1 to 5. Then each shows its model, price and time.
4. The comparison is listed under **Saved comparisons**; click **Open** to see it again.

**8. Prompt studio, then quit (under 0.01 USD)**
1. Side menu › **Prompt Studio**. Model: **Google Gemma 4 26B A4B Instruct**. The label beside it reads "Takes a picture" (this model takes one).
2. Click **New chat**, send `Write one short image prompt for a Diwali poster with a rangoli.` The chat shows "this chat: N tokens"; the top shows "N tokens this month".
3. Click **Send to Image Studio**: Image studio opens with that prompt and no earlier picture on view.
4. Click your name › **Sign out**, then TrStudio › Quit.

