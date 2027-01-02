# TrStudio — Usage Guide

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Large |
| Date | 2026-11-20 |

How to run and test TrStudio, one desktop app with the engine inside. The first version is for Mac; Windows comes in a later version. The smoke and verify agents and the owner's acceptance testing use the same test users and the same walkthrough below. The end-user manual is the Product Guide (`*productguide TrStudio`); this is the internal run and test reference.

## Owner's test (MacBook and mini)

You test on the MacBook. TrStudio runs there; the mini does the heavy work. Older write-ups of this test: [TrStudio-Owner-Tests-Archive.md](TrStudio-Owner-Tests-Archive.md).

**The new app of 1 January has its own steps: [start here](#new-app-of-1-january-step-1-the-first-start-on-the-mini).**

### What works and what is stuck today

"Seen working" means a screenshot shows it, taken on the mini with a new, empty TrStudio. This table is about the version of 31 December.

| Part | State |
|---|---|
| Opening the new app and signing in (step 0) | Not yet tried |
| Adding the mini by its home address (step 1) | Seen working on the mini. From the MacBook: not yet tried |
| A picture made on the mini (step 2) | Seen working |
| Adding the mini with its helper (step 3) | Seen working |
| Adding Hugging Face and putting a model on the mini (step 4) | Seen working. The mini already had this file, so it finishes at once |
| A talking scene in Hindi (step 5) | Not yet tried since shots are made in ComfyUI on the Mac |
| The same scene in Bhojpuri (step 5, last part) | Not yet tried since that change |
| RunPod: connect, start, one picture, stop (step 6) | Seen working. It cost 0.19 USD |
| A one-minute film with real people (further down) | Not yet tried by you |
| RunPod: two video clips on the big card, one with a Hindi voice (steps 6b to 6d) | Seen working on the mini, by clicks, on 23 Dec 2026. It cost 1.68 USD |

Two words you will need: **your name** is the round button at the top right. Click it and choose **Switch to Management** (for set-up screens) or **Switch to Creator studio** (for making things).

### Step 0. Put in the new app and sign in

1. Quit TrStudio if it is open (TrStudio › Quit TrStudio).
2. Open Finder › **Downloads**. Drag **TrStudio** onto **Applications** in the Finder side bar. Click **Replace**.
3. Open Finder › **Applications** › **TrStudio**.
4. Email: `your sign-in address`. Password: your own. Tick **Remember me**. Click **Sign in**.
5. Quit TrStudio and open it again from Applications.

**You should see:** you are still signed in.
**If not:** if macOS says it cannot open TrStudio, right-click TrStudio › **Open** › **Open**. Anything else, send me a picture of the screen.

### Step 1. Add the mini by its home address

1. Click your name › **Switch to Management** › **Hardware & Setup**.
2. Under **ComfyUI servers** click **Add a server**.
3. Name: `Mini (home)`. ComfyUI address: `http://192.168.1.5:8188`. Leave the two helper boxes empty.
4. Click **Save and test**. If macOS asks to let TrStudio find devices on your local network, click **Allow**.

**You should see:** "Answers" beside Mini (home), "Connected" at the top of the box, and a line "Ready to pick in TrStudio" that names FLUX.2 klein.
**If not:** if the screen says macOS is blocking TrStudio, click **Open Local Network settings**, switch **TrStudio** on, come back and click **Test**. Anything else, send me a picture of the screen.

### Step 2. Make one picture on the mini

1. Click your name › **Switch to Creator studio** › **Image Studio**.
2. **ComfyUI server** should read **Mini (home)** and **Model** should read **FLUX.2 klein (Local)**.
3. In **Prompt** type `a steel kettle on a gas stove, evening light`.
4. Click **Generate** and wait about two minutes.

**You should see:** a picture of a kettle on the screen.
**If not:** send me a picture of the screen.

### Step 3. Add the mini with its helper

1. On the mini: Finder › Go › Go to Folder…, type `~/.trstudio-worker/settings.json`, press Return, open the file. Copy the long value after `"key":`, without the quotes.
2. On the MacBook: click your name › **Switch to Management** › **Hardware & Setup** › **Add a server**.
3. Name: `Mini`. ComfyUI address: `http://10.10.10.2:8188`. Helper address: `http://10.10.10.2:8192`. Helper key: paste.
4. Click **Save and test**, then **Make default** beside Mini.

**You should see:** "Helper" and "Answers" beside Mini, and "Apple M5 Pro · 64 GB" below.
**If not:** send me a picture of the screen.

### Step 4. Put a model on the mini

1. Open **Model Sources** › **Add source**.
2. Name: `Hugging Face`. The type and the address are already filled in. Click **Save and test**.
3. Open **Model Library**. Copy this and paste it into **Or paste a model's address**: `https://huggingface.co/Kim2091/UltraSharp/resolve/main/4x-UltraSharp.pth`
4. Click **Show its files**, then **Pick**.
5. Scroll down to **Destination**. ComfyUI server: **Mini**. Models folder: it fills in as **upscale_models**. Click **Install**.

**You should see:** after step 2, "Connected". After step 5, `4x-UltraSharp.pth` marked **completed** in the Install queue.
**If not:** send me a picture of the screen.

### Step 5. A talking scene, in Hindi, then in Bhojpuri (on the mini)

Every shot is now made on the Mac you are sitting at, so do this step on the mini.

1. Click your name › **Switch to Creator studio** › **Episodes**.
2. Click **Pick a file**, open **Downloads** and choose `Ghar-Lautal-Hindi-Bhojpuri-2shots.json`.
3. **Model**: pick the line that starts with **Local**.
4. Check these, which fill in by themselves: Picture model **FLUX.2 klein (Local)**, Voice **Local voice**, Talking shots **ComfyUI on this Mac: picture + voice line, its own lip movement**, Language **Hindi**.
5. Size of the shots: click **480 × 864**.
6. Read how long it will take, then click **Make episode** and wait. You can use other screens while it works.
7. When it is finished, change Language to **Bhojpuri** and click the same button, which now reads **Carry on**. If the screen was emptied because you went elsewhere, do steps 2 to 5 again first, with Bhojpuri.

**You should see:** a line with **made in ComfyUI on this Mac**, then the shots being made one by one, and at the end a video you can play on the screen.
**If not:** send me a picture of the screen.

### Step 6. RunPod: connect, start, one picture, stop

This rents a computer and costs about 0.20 USD.

1. On the mini: Finder › Go › Go to Folder…, type `~/Library/Application Support/RaviRunPod/settings.json`, press Return, open the file. Copy the value after `"ApiKey":`, without the quotes.
2. On the MacBook: click your name › **Switch to Management** › **RunPod & Ops** › **Connect RunPod**. Paste the key into **RunPod key** and click **Connect**.
3. In **Graphics card** pick **NVIDIA GeForce RTX 4090**. Click **Start**. If it says none of that card is free, pick another and click **Start**.
4. Wait about 4 minutes for **Running · ComfyUI answers**.
5. Open **Model Library**. Paste into **Or paste a model's address**: `https://huggingface.co/Comfy-Org/stable-diffusion-v1-5-archive/resolve/main/v1-5-pruned-emaonly-fp16.safetensors`
6. Click **Show its files**, then **Pick**. Under **Destination** pick the server that starts with **RunPod**. Click **Install** and wait about 2 minutes for **completed**.
7. Click your name › **Switch to Creator studio** › **Image Studio**. ComfyUI server: the one that starts with **RunPod**. Model: **v1 5 (Local)**. Prompt: `a steel kettle on a gas stove, evening light`. Click **Generate**.
8. Click your name › **Switch to Management** › **RunPod & Ops**. Click **Stop**.

**You should see:** after step 2, "Connected" and your balance. After step 7, a picture. After step 8, "no computer running" and a line with the time it ran and what it cost.
**If not:** click **Stop** first if a computer is running, then send me a picture of the screen.

### Step 6b. RunPod: start the big card and put the video models on it

Needs a TrStudio built on 23 December 2026 or later. Steps 6b to 6d took 37 minutes and cost 1.68 USD. RunPod not connected yet: do step 6, points 1 and 2 first.

1. Click your name › **Switch to Management** › **RunPod & Ops**.
2. **Graphics card**: pick **NVIDIA RTX PRO 6000 Blackwell Server Edition · 96 GB**. Click **Start**.
3. Wait about 4 minutes for **Running · ComfyUI answers**.
4. Click **Model Library**. **ComfyUI server** must start with **RunPod**. Click **Install video models**. Wait about 20 minutes.

**You should see:** all 11 files in the **Install queue** marked **completed**.
**If not:** click **Stop** on **RunPod & Ops**, then send me a picture of the screen.

### Step 6c. RunPod: a clip with a Hindi voice

1. Click your name › **Switch to Creator studio** › **Video Studio**.
2. **ComfyUI server** starts with **RunPod**. **Model**: **MiniMax H3 · 10 s with voice**. Not there: click **Check again**.
3. Paste into **Prompt**: `A potter in her forties, a real woman, sits at her wheel in a small workshop, morning light through the door; she lifts her glasses, looks at the wet bowl and smiles.`
4. Paste into **Spoken line**: `देखो, मिट्टी भी मुस्कुरा रही है।`
5. Read both boxes, click **Generate**, wait about 6 minutes, click **Export MP4**.

**You should see:** "is ready to play or export.", then "Saved clip… in the folder Exports."
**If not:** click **Stop** on **RunPod & Ops**, then send me a picture.

### Step 6d. RunPod: a silent 720p clip, then stop

1. Stay in **Video Studio**. **Model**: pick **Wan 2.2 14B · 4 steps · 720p · 5 s**. The prompt stays.
2. Click **Generate**. Wait about 2 minutes, then click **Export MP4**.
3. Click your name › **Switch to Management** › **RunPod & Ops**. Click **Stop**.
4. Click **Check account**.

**You should see:** after point 2, "Saved clip…" with the file name. After point 3, "no computer running" and what it cost. After point 4, "Pods: 0 · Volumes: 0".
**If not:** click **Stop** again, then send me a picture of the screen.

### Done for you before you start

- Your assistant puts the new TrStudio in the MacBook's Downloads folder, and the file `Ghar-Lautal-Hindi-Bhojpuri-2shots.json` in the mini's Downloads folder.
- ComfyUI and its helper are running on the mini.
- The Local voice is started on the mini. If the screen says it is not running, see the next part.

### New app of 1 January, step 1: the first start (on the mini)

TrStudio now makes pictures, films, voices and chat itself. No other program has to run.

1. Open **TrStudio**. The first time it copies your whole library before it opens; that can take some minutes.
2. Click **Characters** and open each character that speaks with a recorded voice.
3. If a card asks about the voice, press play and listen. Tick **This person agreed that I use their voice** only if it is the right person.

**Expected (you should see):** your library as before. Three of the five voices work without a question; two are asked about once.
**If not:** send me a picture of the screen. The copy of your library is named under **Account**.

### New app of 1 January, step 2: show TrStudio the models (once)

1. Click your name › **Switch to Management** › **Model Library**.
2. Under **Linked folders** click **Choose a folder**.
3. In the Mac's window press **⌘ ⇧ G**, paste `~/MyCode/TrStudio/data/local-models`, press **Return**, then **Open**.
4. Under **On this Mac** click **Check files** at **FLUX.2 klein 4B**, **LTX 2.5 Distilled**, **Indic Parler-TTS**, **Chatterbox** and **Whisper large v3**, one after the other.

**Expected (you should see):** the folder under **Linked folders**, and "Verified" at all five.
**If not:** at "the Mac does not let TrStudio read it yet" click **Allow reading**, then **Open**. Anything else, send me a picture.

### New app of 1 January, step 3: hear a Hindi line

Seen working in the signed app.

1. Click your name › **Switch to Creator studio** › **Voice Studio**.
2. Language: **Hindi**. Under **Selected voice** pick **Meera (Hindi, expressive)**.
3. Paste into **Text to speak**: `नमस्ते। चाय तैयार है।`
4. Click **Generate voice**.

**Expected (you should see):** a line that the voice is starting. After about half a minute the player shows **Pause** and you hear the line.
**If not:** "There is no model on this Mac to speak" means step 2 is still open.

### New app of 1 January, step 4: make a film

With real models it reached its first talking shot. No whole film or silent shot was made yet.

1. Click **Realistic people** › **Make realistic film**.
2. **Made on**: **This Mac**.
3. Click **Choose file** and pick your story file.
4. Read the lines under the four steps: a missing model is named there.
5. Click **Make film** and leave TrStudio open. A talking shot takes about a quarter of an hour or more.

**Expected (you should see):** **Story**, **Sheets**, **Shots** and **Film** fill in one after the other. At the end the film shows **Ready**.
**If not:** click **Make film** again: it goes on from the last finished scene. If it stops again, send me a picture.

### New app of 1 January, step 5: chat and compare

Both were tried with made-up models only.

1. Open **LM Studio** and switch its local server on. Or use your own: **Models** › **Use in Chat**.
2. Click **Chat**, choose the model, type a question and send it. **Stop** ends an answer.
3. Click **Compare versions**, pick **Version A** and **Version B**, and type the words.
4. Click **Check both**, read what differs, then click **Make … results, one at a time**.

**Expected (you should see):** in Chat the words come one after another, with the model's name. In Compare versions both results stand together.
**If not:** one line says why; nobody else answers for the chosen model. Send me a picture of it.

### New app of 1 January, step 6: a film from a chat

Tried with made-up models only.

1. Click **Chat** and open a chat that has an answer.
2. Under the answer click **Make a film**, then **Realistic people**.
3. Read the story in **Films**. Change it, or pick a model and click **Write scenes**.
4. Click **Models** in the menu, then **Back to the studio**.
5. Click **Make film**.

**Expected (you should see):** Films names the chat. After step 4 your story is still there. Nothing is made before step 5. The film is made on this Mac only.
**If not:** if no scenes come, click **Retry**; your story stays. If the story is gone, send me a picture.

### New app of 1 January, step 7: a picture from a chat

1. Under an answer in **Chat** click **Make a picture**. **Make a video** works the same way.
2. Read the description in **Image studio** and the name on the button.
3. Click the button.

**Expected (you should see):** the chat's name under the description. A button such as **Generate with Venice** means your words go there; for words from a chat that can only be the provider chosen in that chat.
**If not:** one line says why nothing is sent. Pick a model on this Mac, or click **Write my own description**.

### When a paid order gives nothing back

You see this only if Venice, HeyGen or RunPod failed after you ordered.

1. Read the yellow box. It says who may already have charged.
2. Click **Fetch the same order**. This costs nothing new.
3. Only if that does not help, click **Place a new paid order**. This is charged again; the price stands beside it.

**Expected (you should see):** the picture or clip after step 2. TrStudio never orders a second time by itself.
**If not:** without **Fetch the same order** the provider gave no number. Look at your account there before you order again.

### "No local voice server answered at http://localhost:8190"

This message belongs to the version of 31 December. The version of 1 January 2027 starts the Local voice itself and closes it with the app. If you still see the message, the old version is open: quit it and open **TrStudio** from **Applications**.

**Pick a clip…** beside the button takes a recording of 2 to 15 seconds and works without the Local voice.

### A one-minute film with real people (on the mini)

This is the older way, through ComfyUI. Without ComfyUI, see step 4 at the top. In the version of 1 January **Cartoon reels** is called **Films**, **Live action · real people** is called **Realistic people**, and the button says **Make film**. For this way pick **Made on: This Mac (ComfyUI)**. **Episodes** has the same choice.

A single realistic person: **Characters** › **New Character** › describe the person in words › **Realism: Photoreal**. The choice **A photo** makes a 3D cartoon, not a realistic person.

**Once only: add the talking node to ComfyUI.**

1. On the mini, open **ComfyUI**.
2. Click **Manager**, then **Install via Git URL**.
3. Paste `https://github.com/voidash/ComfyUI-talkinghead` and click **OK**.
4. Quit ComfyUI and open it again.

**You should see:** ComfyUI opens again as before.
**If not:** send me a picture of the screen.

**Once only: choose the model that writes the shots.**

1. On the mini, open **LM Studio** and switch its local server on.
2. Open **TrStudio**. Click your name › **Switch to Management** › **Registry & Providers**.
3. Click **Add provider**, then **Custom**.
4. Name: `LM Studio`. Address: `http://localhost:1234/v1`. Key: `lm-studio`. Click **Connect**.
5. Under **Add model**, Name: `Writing model`. In **The provider's id for the text model**, paste the model's full name from LM Studio, for example `qwen/qwen4-35b-a3b`. Click **Add model**.
6. Click **← Registry & Providers**. Under **Text model for scripts and captions**, pick **Writing model — LM Studio**.

**You should see:** after step 4, "Connected. The provider accepted the key." After step 6, "Text model saved".
**If not:** "Nothing answered at that address" means LM Studio's local server is off: switch it on and click **Connect** again. Anything else, send me a picture of the screen.

TrStudio now loads and frees this model by itself. Without this choice, load a text model in LM Studio yourself before each film, and use a story file with scenes.

**Make the film.**

1. Open **LM Studio** and check that its local server is on.
2. Open **ComfyUI** and wait until its page shows.
3. Open **TrStudio**. Click your name › **Switch to Creator studio** › **Cartoon reels**.
4. **Film look**: pick **Live action · real people**.
5. Click **Choose file** and pick your story file (a Lekhak file, or a story file with scenes).
6. Click **Make cartoon** and wait about 40 minutes for a one-minute film. Leave TrStudio open.

**You should see:** these lines in turn, with your own numbers: "Starting", "Speaking line 1 of 8", "Preparing the cast, places, props and shots", "Making scene 1 of 8" ("try 2" when it is made again), "Joining the scenes", "Making the tune". At the end the film shows **Ready**. If ComfyUI is busy with another job, the film waits up to 30 minutes by itself.
**If not:** if the Local voice is not running, tell me. For "Film steps need a model on this computer", pick **Writing model — LM Studio** as in step 6 of the part before. For anything else missing or not running, do what the line says. Then click **Make cartoon** again. If it still stops, send me a picture of the screen.

**Watch it and fix one scene.**

1. Click the play button on the film.
2. If a scene is wrong, pick its number under **Scene**.
3. Type what is wrong in **What is wrong in this scene?**, for example `The cup is in the wrong hand.`
4. Click **Make this scene again**.

**You should see:** the film plays with sound. Only that scene is made again, and the old video stays until the new one is ready.
**If not:** send me a picture of the screen.

**What a talking shot cannot do:** hands do not move, and the person speaking has to face the camera. A cartoon character works when its face is clear and turned to the camera.

## Test users

Identity comes from AppManager; TrStudio keeps only the AppManager `userId`, never a password. The owner registered users 1 and 2; users 3 and 4 were registered on 18 Nov 2026 by `node .tfcore/utils/tf-register-test-users.mjs` (`POST /AuthSvc/register`, application 5). Passwords live only in the git-ignored `tests/verify/testsettings.Local.json`. To switch roles in smoke runs, a Debug build signs in as `Desktop:DevRole` from the git-ignored `src/TrStudio/appsettings.json`; the test host serves `/dev/session`.

| # | User | Password source | AppManager role → TrStudio role | Exists |
|---|---|---|---|---|
| 1 | your sign-in address | `TestUsers:1:Password` in the git-ignored `tests/verify/testsettings.Local.json` | Admin → **Owner** (creator and management screens, all tiers); the owner walkthrough. Never create or overwrite it | yes |
| 2 | tflensdemo@techierathore.com | `TestUsers:2:Password` in the git-ignored `tests/verify/testsettings.Local.json` | Manager → **Operator** (management screens only); the second user, and the unattended-run user for the management screens | yes |
| 3 | creator@trstudio.test | `TestUsers:3:Password` in the git-ignored `tests/verify/testsettings.Local.json` | User → **Creator**; the creator for the isolation checks | yes (AppManager user 19, role User, 18 Nov 2026) |
| 4 | premium@trstudio.test | `TestUsers:4:Password` in the git-ignored `tests/verify/testsettings.Local.json` | User → **Creator** with a Premium licence (exercises REQ-FN-014) | yes (AppManager user 20, role User, 18 Nov 2026); no Premium licence yet — the owner assigns it in AppManager |

AppManager has three application roles and TrStudio maps them to its own (owner, 17 Nov 2026; REQ-FN-115): Admin is Owner, Manager is Operator, User is Creator. AppManager sends the role as `applicationRole` when a user signs in.

A verify test never creates, deletes or changes an AppManager account. Registering a new account is checked by hand once per release (dated in the checklist); the automated row checks only the form's validation and the email-in-use path with user 1.

**Who lands where** (BRD-84 role landing, BRD-85 first-run gate: setup is complete when at least one model source is enabled and at least one registry model is ready):

| Role | Lands on | While setup is incomplete |
|---|---|---|
| Owner (1) | Avatar studio `/avatar`; a sidebar-footer link switches to the management screens | Guided setup `/admin/setup` |
| Operator (2) | RunPod & ops `/admin/ops` | Hardware & readiness `/admin/setup/hardware`, then guided setup |
| Creators (3, 4) | Avatar studio `/avatar` | `/setup-required` ("ask your admin") |

Checked on the real Mac app on 18 Nov 2026: with no model source on, user 3 lands on Setup required and user 1 on Hardware & Setup; with one on, user 3 lands on Avatar studio with only creator screens, user 1 on Avatar studio with the switch. The source used, "Hugging Face (temporary check)", was turned off again.

## Execution guide

Prerequisites: full Xcode, the .NET 10 SDK and the MAUI workload; two git-ignored files made on each machine: `nuget.config` from `nuget.config.template` plus the feed token (else `NU1101: TechieRag`), and `src/TrStudio/appmanager.local.json` from `src/TrStudio/appmanager.template.json` plus AppManager's address, application id and key. No database server, no API process, no environment variable.

```
bash .tfcore/utils/tf-verify-boot.sh start --head maccatalyst --project src/TrStudio/TrStudio.csproj
```

It builds the Debug app under `tests/.artifacts/build` and opens it on the test library in `tests/verify/testsettings.json` (`Verify:Launch:Arguments`), never the owner's.

On first start the app creates `TrStudio.db` and `TrStudio.vectors.db` in the app data folder; jobs run inside the app. The owner's copy is `/Applications/TrStudio.app`. Without the AppManager settings, Login says the copy was built without its sign-in settings.

**Phase 2 (Venice):** sign in as user 1 or 3, open Registry & providers, add provider `Venice` with address `https://api.venice.ai/api/v1` and the Venice API key (kept in the local database, protected by the Mac Keychain for that user), press Test connection, then add one registry row per Venice model and task.

**Where keys are kept (REQ-UI-104):** in your TrStudio library on this computer, protected by the macOS Keychain for your user.

**Removing a key:** Registry & providers › the provider › **Remove key** › **Remove**. The key is deleted and the provider shows not configured at once (REQ-FN-116); the Keychain item that unlocks keys stays (decision 16).

## How to test, screen by screen

Screens degrade cleanly where a model, key or service is missing; those steps are marked "needs".

### Register (`/register`)
- **Sign in as:** nobody; then user 1 for the email-in-use path
- **Steps:** 1) open Register 2) submit a mismatched password 3) submit user 1's email
- **Expected:** field error on mismatch; "email already in use" alert; no account is created by the test
- **Covers:** REQ-UI-002, BRD-83

### Login (`/login`)
- **Sign in as:** users 1 to 4
- **Steps:** 1) open the app signed out 2) sign in with "Remember me" ticked, note the landing screen 3) quit and reopen 4) sign out, reopen 5) sign in unticked, quit and reopen
- **Expected:** the card holds only the sign-in fields, Remember me, Sign in, Forgot password and Create an account; an Owner lands on Hardware & Setup while nothing is connected, else on Creator studio; step 3 opens signed in; steps 4 and 5 ask for sign-in; a refused or expired kept sign-in shows "Please sign in again"
- **Covers:** REQ-UI-001, REQ-UI-124, REQ-FN-120, REQ-UI-105, REQ-UI-106, REQ-FN-012, REQ-FN-016, REQ-FN-100, REQ-FN-101, BRD-57, BRD-84

### Forgot password (`/forgot-password`)
- **Sign in as:** nobody
- **Steps:** 1) open Forgot password 2) submit an email
- **Expected:** the same confirmation for any email (no hint whether it exists); the reset itself is AppManager's
- **Covers:** REQ-UI-003, BRD-57

### Setup required (`/setup-required`)
- **Sign in as:** user 2 before setup, then user 1
- **Steps:** 1) sign in as user 2 2) sign in as user 1, enable a source and install a model 3) sign in as user 2 again
- **Expected:** user 2 first sees only Setup required; after setup lands on `/avatar`
- **Covers:** REQ-UI-004, REQ-FN-017, BRD-85

### Admin — Hardware & setup (`/admin/setup`)
- **Sign in as:** user 1
- **Steps:** 1) open Hardware & Setup 2) read the cards and the steps 3) click your first name
- **Expected:** live GPU, memory, MPS and disk; a disk warning only under 20 GB, saying it is too little for a large local model, with no link to cloud pods; no step with nothing behind it; the bar reads "Environment › Hardware & Setup"; the menu opens inside the window
- **Covers:** REQ-UI-070, REQ-UI-126, REQ-UI-125, REQ-UI-127, REQ-FN-008 to REQ-FN-010, BRD-8 to BRD-10

### Admin — Model Sources (`/admin/sources`)
- **Sign in as:** user 1
- **Steps:** 1) Add source, pick the type, press Save and test 2) press Delete, then Cancel
- **Expected:** Hugging Face and Civitai fill their own address; the table shows the test result at once; Delete asks first; tokens are stored encrypted and never shown again
- **Covers:** REQ-UI-074, REQ-UI-198, BRD-82, BRD-332

### Admin — Model Library (`/admin/models`)
- **Sign in as:** user 1
- **Steps:** 1) search a source by name 2) paste a model's address, press Show its files, then Pick 3) choose the server and press Install
- **Expected:** the found files are listed; the models folder fills in; the install queue moves by itself and ends "completed"
- **Covers:** REQ-UI-076, REQ-UI-199, REQ-FN-011, BRD-11, BRD-333

### Admin — Model & Provider Registry (`/admin/registry`)
- **Sign in as:** user 1
- **Steps:** 1) open Registry & Providers 2) read "On your computers" 3) press Add provider
- **Expected:** only online services that need a key can be added. Each ComfyUI server and RunPod computer is listed under "On your computers" with the models it holds, the same "Connected" word as on Hardware & Setup, and no way to add a model there
- **Covers:** REQ-UI-071, REQ-UI-128, REQ-UI-193, REQ-UI-194, BRD-327, BRD-328

### Admin — Provider (`/admin/registry/provider/new`, `/admin/registry/provider/{provider}`)
- **Sign in as:** user 1
- **Steps:** 1) Registry & Providers › Add provider 2) read the list 3) open a connected provider, tick and untick a model, click Disconnect, then Cancel
- **Expected:** ComfyUI and RunPod are not in the list. Connect switches a provider on only when its test passes; Cancel leaves it connected
- **Covers:** REQ-UI-129, REQ-FN-122, REQ-UI-131, REQ-UI-132, REQ-FN-116

### Admin — ComfyUI import & debug (`/admin/comfy/import`)
- **Sign in as:** user 3
- **Steps:** 1) import API-format workflow JSON (invalid gives 400) 2) map inputs and save as a model 3) try to enable it before a passing smoke
- **Expected:** the graph is hidden; the sandbox gate gives 409, then 200 after the smoke; versions pin; a live run needs `ComfyUI:BaseUrl`
- **Covers:** REQ-UI-072, BRD-34 to BRD-41
- **Good to know:** ComfyUI Import turns a ComfyUI workflow into a model you can pick. Importing and mapping work without ComfyUI. A test run needs a running ComfyUI. To get one, install it from https://github.com/comfyanonymous/ComfyUI and start it. It listens on the address you start it with (`--listen`). Then add it under ComfyUI servers on Hardware & Setup.

### Admin — RunPod & ops (`/admin/ops`)
- **Sign in as:** user 1
- **Steps:** 1) press Connect RunPod, paste the key, press Connect 2) pick a card, press Start 3) press Stop
- **Expected:** spend tracked across RunPod and closed APIs; over cap gives 402 and a near-cap alert; a non-admin gets 403; a cold start needs a RunPod key
- **Covers:** REQ-UI-073, REQ-FN-028, BRD-12, BRD-13, BRD-15, BRD-75

### Admin — Content policy (NSFW) (`/admin/policy`)
- **Sign in as:** user 1 in personal mode
- **Steps:** 1) switch Unrestricted on 2) click Cancel 3) switch it on again and confirm 4) submit a minor or public-figure prompt
- **Expected:** Cancel is a real button that closes the dialog and leaves the switch off; the switch moves only after confirmation; the floors still block with 403
- **Covers:** REQ-UI-075, REQ-UI-134, BRD-79, BRD-80

### Avatar studio (`/avatar`)
- **Sign in as:** user 1
- **Steps:** 1) pick a character and a voice 2) write a script, optionally Script-assist 3) pick Fast, High or Premium and Render
- **Expected:** the cost estimate shows first; one control routes to three providers (Premium shows a HeyGen badge); captions give valid SRT; preview is a placeholder until lip-sync models or a HeyGen key are supplied
- **Covers:** REQ-UI-010, REQ-FN-037, REQ-FN-039, BRD-27 to BRD-33, BRD-53, BRD-63

### Character library (`/avatar/characters`)
- **Sign in as:** user 1
- **Steps:** 1) New Character 2) fill the prompt, choose Photoreal or Stylized, Create character 3) open the card's Character Bible
- **Expected:** the card appears only on success and persists for this user; the bible loads its entries; the realism flag feeds the safety floor
- **Covers:** REQ-UI-011, REQ-RAG-004, BRD-27, BRD-55

### Character library: does this voice need an agreement
- **Sign in as:** user 1
- **Steps:** 1) open a character's Bible, Voice sample 2) choose Adult or Under 18 3) tick the sentence below it, then Save
- **Expected:** the card and the check before a film use this one rule:
  - A voice TrStudio made needs no agreement, also for a real person. A recording, or a sample of unknown origin, needs one.
  - Every character starts at "Not chosen yet": the card takes no agreement and no film uses the recording.
  - Adult: the person agrees. Under 18: the parent or guardian agrees.
  - A changed choice ends an earlier agreement; the card asks again.
  - The face is a separate agreement.
- **Covers:** REQ-UI-212, BRD-370

### Character library: taking a voice agreement back
- **Sign in as:** user 1
- **Steps:** 1) open a character's Bible, Voice sample 2) Withdraw 3) close TrStudio and open the card again
- **Expected:** the card asks for the agreement again, and a film with this voice is refused. The card, the film check and Voice studio's Create clone read one history:
  - An agreement given on this card counts for this character and this recording, in films. A file name or a name gives none.
  - One taken back ends every older voice agreement of this character, for clones too. A newer one counts for its own recording only.
- **Covers:** REQ-UI-212, BRD-370

### Image studio (`/image`)
- **Sign in as:** user 2
- **Steps:** 1) pick a model and type a prompt 2) Generate 3) generate again with the same seed
- **Expected:** parameters render from the registry schema; tiles carry a seed badge; the same seed reproduces a byte-identical result; real pixels need an installed ONNX model. Venice rows (phase 2) carry a "Cloud · Venice" badge
- **Covers:** REQ-UI-020, REQ-FN-019 to REQ-FN-023, BRD-16 to BRD-21

### Voice studio (`/voice`)
- **Sign in as:** user 2
- **Steps:** 1) pick language and voice, type text, Generate voice 2) Clone a voice: add a sample, choose whose voice it is, tick the agreement, Create clone
- **Expected:** English and Hindi behind one control; the real-person clone is blocked (403) until consent is recorded for this person and this recording, and again after it was taken back on the character's card. A character at "Not chosen yet" cannot be cloned; under 18 the parent or guardian agrees. Another recording clears the person and both ticks; while a clone is sent, nothing can be changed; real audio needs a voice model
- **Covers:** REQ-UI-030, REQ-FN-031 to REQ-FN-034, BRD-22 to BRD-26, BRD-62

### Video studio (`/video`)
- **Sign in as:** user 2
- **Steps:** 1) choose Image to Video (first and last frames) or Text to Video 2) set duration, motion, aspect and tier 3) Generate, then trim, join and export
- **Expected:** a foreign asset as a frame gives 400; a placeholder clip appears; generation needs a video model or key, export needs ffmpeg
- **Covers:** REQ-UI-040, REQ-FN-053, BRD-42 to BRD-46
- **Good to know (tiers):** Everywhere a tier is chosen there are two. Local is the ComfyUI server you pick (Hardware & Setup › ComfyUI servers). Paid is any paid service you connected, and each model is labelled with its service. HeyGen is not a tier. It is one more service you can connect.

### Prompt studio (`/prompt-studio`)
- **Sign in as:** user 1
- **Steps:** 1) New chat, pick a model (seed: GPT-4o with vision, Llama-3 text only) 2) Send a message 3) Copy, Save to Library, Send to Studio
- **Expected:** sessions persist per user (another user gets 404); a picture on a text-only model gives 400; without a configured model the reply is labelled synthetic
- **Covers:** REQ-UI-081, REQ-UI-082, REQ-RAG-005, BRD-88 to BRD-92
- **Good to know (attach):** With a model that takes pictures, such as Google Gemma 4 26B A4B Instruct, the attach button opens a picture from your Mac, shows it in the chat and sends it. With a text-only model the button is off and says why.

### Episodes: a Lekhak script to a finished video, what goes in (`/episodes`)
- **Sign in as:** user 1, with a video model connected
- **Steps:** 1) open Episodes 2) Pick a file (one or more files) or Pick a folder of parts 3) choose Model or Local, a Picture model for the characters, a Look 4) Shape: Horizontal 1920 × 1080 (the default) or Vertical 1080 × 1920 5) Captions tick box
- **Expected:** a part or a whole series, as JSON or text, is read: title, characters, and per part the shots, length, spoken lines and calls to the model. Captions is off at first. Text from the script is always drawn; Captions adds the spoken lines. The price shows before anything is sent
- **Covers:** REQ-FN-141, REQ-UI-163, BRD-259 to BRD-262

### Episodes: what it does by itself, and while it works
- **Sign in as:** user 1
- **Steps:** 1) press Make episode 2) watch the bars 3) press Stop once
- **Expected:** one picture per character is made once per series and reused. Shots are packed into calls of up to 15 seconds. Each shot is a timed section; its spoken line is its voice. A hook card opens it, a closing line card ends it. One MP4 and a title-and-description .txt land in Movies/TrStudio. Each call has a bar; the price so far shows; Stop stops. A failed call is tried once more, then left out with a note, and the episode still finishes
- **Covers:** REQ-FN-142, REQ-FN-143, REQ-UI-164, BRD-263 to BRD-265

### Episodes: carrying on, and Local
- **Sign in as:** user 1
- **Steps:** 1) stop an episode, or hit an error, the money limit, or close the app 2) open Episodes and press Make episode again 3) pick Local
- **Expected:** it carries on from the first unfinished call. Finished calls are never made or paid for twice. The button reads "Carry on — $x". Local uses a ComfyUI running on this Mac when one answers and has a video model. If not, the line under the Local choice names what is missing: add it, or pick a paid model.
- **Covers:** REQ-FN-144 to REQ-FN-146, REQ-UI-165, REQ-UI-166, BRD-266 to BRD-268

### Episodes on Local: pictures, voice, clips (`/episodes`)
- **Sign in as:** user 1
- **Steps:** 1) Start ComfyUI 2) open Episodes, pick `tests/verify/fixtures/the-tea-stall-part-1-hindi.json` 3) Model: Local 4) Picture model for the characters: one of the two Local picture models 5) Voice: Local voice 6) press Make episode 7) Stop it after a clip, then press Make episode again
- **Expected:** Local costs $0.00. The screen names the keep-the-face model and the video model it will use, and says "1280 x 704, finished at 1920 x 1080" in place of the 480p/720p/1080p choice. TrStudio starts its own voice by itself; when its model is missing, one line says which. Each character's picture is made once; each shot gets a picture from the speaking character's picture; each shot's clip is one call up to 5 seconds, a longer shot is several calls joined; each spoken line becomes speech, one voice per character, and the shot runs at least as long as its speech. Calls go one after another; a call that waits for ComfyUI says "Waiting for ComfyUI". The table of calls and the .csv list every call with price 0, sent, received, time taken and "Memory (worst moment)". After the Stop, Make episode makes only what is not finished; nothing is made twice
- **Covers:** REQ-UI-174, REQ-FN-150 to REQ-FN-152, REQ-UI-175, REQ-FN-154, BRD-279 to BRD-284

### Episodes: resolution and the balance
- **Sign in as:** user 1, with Venice connected
- **Steps:** 1) pick a file 2) under Resolution, choose 480p, 720p or 1080p (each shows its price) 3) read the Venice balance under the price 4) press Make episode
- **Expected:** the file name ends with the resolution, e.g. "The Tea Stall - Part 1 - 720p.mp4"
- **When the balance is short:** a call priced above it is not sent. The screen says how much is missing and the run stops with "Paused before a call"; the next press of Make episode carries on from that call, and finished calls are kept
- **Covers:** REQ-UI-169, REQ-FN-148, BRD-271

### Episodes: the record of every call
- **Sign in as:** user 1, with Venice connected
- **Steps:** 1) make an episode 2) scroll its card down to the table of calls
- **Expected:** every call (each character's picture, every try of a shot group) is one row: what it made, price shown and paid, balance change and what is left, sent, received, time taken, result. While a call works, the last ones fill in when the answer comes
- **At the end:** totals under the table: calls and failures, money shown and paid, balance before and after, whole time, longest call. Beside the MP4 in Movies/TrStudio are the .txt and a .csv of the table
- **Covers:** REQ-UI-171, REQ-UI-172, BRD-274 to BRD-276

### Any clip: play it
- **Sign in as:** user 1
- **Steps:** 1) press the play button on a clip, on any screen
- **Expected:** in the Mac app it opens in the app's own player over the window, whatever its size, with sound, a seek bar, full screen and Close
- **Good to know:** the browser test host has no such player: a clip plays on the card, and one over 64 MB says to use Show in Finder
- **Covers:** BRD-343

### Films through ComfyUI: a story in, the cartoon out (`/cartoon-reels`)
- **Sign in as:** user 1, with ComfyUI (film files and talking node) and LM Studio running
- **Steps:** 1) add each person in Characters 2) open Films, Made on: This Mac (ComfyUI) 3) paste a story, or Choose file 4) press Make film
- **Expected:** nothing more is asked. Lines are spoken and checked, then scenes are made one by one, and Ready shows when all are in. A missing person, file or node is named before anything is made
- **Covers:** BRD-334 to BRD-342, BRD-346, BRD-349, BRD-355

### Cartoon reels: shots made on the rented computer (`/cartoon-reels`)
- **Sign in as:** user 1, with ComfyUI (picture model), LM Studio and the Local voice running on the Mac
- **Steps:** 1) RunPod & Ops: card **RTX PRO 6000 · 96 GB**, Start, wait for "· ComfyUI answers" 2) Model Library: Install video models 3) Cartoon reels: Film look **Cartoon**, Shots made on **Rented computer**, Choose file, Make cartoon
- **Expected:** the Mac draws each first picture; H3 makes the clip with voice. Without a computer, a line says to press Start on RunPod & Ops
- **Good to know:** voices are H3's own. Not yet made end to end: on 23 Dec the H3 files came at 0.1 MB/s
- **Covers:** BRD-356 to BRD-358

### Cartoon reels on the rented computer: stop it after
- **Sign in as:** user 1, with the rented computer running
- **Steps:** 1) Switch to Management › RunPod & Ops › Stop 2) Check account
- **Expected:** "no computer running" with what it cost, then "Pods: 0 · Volumes: 0"
- **Good to know:** the card costs about 2.69 USD an hour and stops by itself after 15 idle minutes
- **Covers:** BRD-357

### Characters: add a finished picture as it is (`/avatar/characters`)
- **Sign in as:** user 1
- **Steps:** 1) New Character 2) Make from: A picture as it is 3) Pick a picture; type the name and the look (clothes, hair, age) 4) Pick a clip for the voice 5) Add character
- **Expected:** the card shows that picture, kept byte for byte: no picture model, no price. A name already there changes nothing, and a line says so. Cartoon reels can use the character at once
- **Good to know:** PNG, JPG or WEBP up to 30 MB; WAV or MP3 of 2 to 15 seconds. The clip can be added later in Bible. Tick the real-person box only for a photo
- **Covers:** BRD-337

### Characters: add one from Terminal (`--add-character`)
- **Sign in as:** user 1, once, in the app
- **Steps:** 1) quit TrStudio 2) in Terminal run `/Applications/TrStudio.app/Contents/MacOS/TrStudio --add-character "Gopi" --look "a boy of about six, short black hair, a blue shirt" --picture ~/FamilyCartoon/gopi.png --voice ~/FamilyCartoon/gopi.wav`
- **Expected:** one line with `exit=0 added Gopi`
- **Good to know:** exit 0 added, 1 not kept, 2 TrStudio is open, 3 the name is there already, 4 a word or file is wrong. `--voice` may be left out. For a real person's photo add `--photo-of-a-real-person`. Files must lie in `~/FamilyCartoon/` or `~/Movies/`
- **Covers:** BRD-337

### Cartoon reels: add a finished video (`/cartoon-reels`)
- **Sign in as:** user 1
- **Steps:** 1) under Your cartoons, type the title 2) press Add a finished video and pick the MP4 3) press the play button on the picture
- **Expected:** the film shows as Ready with its picture, and plays with sound. The file is copied into the library byte for byte; the one you picked is not changed. A title already there changes nothing, and a line says so
- **Good to know:** MP4 only, up to 8 GB. Without a title the file's name is used. It has no scenes, so Make this scene again does not show
- **Covers:** BRD-347, BRD-343

### Cartoon reels: add a finished video from Terminal (`--add-cartoon`)
- **Sign in as:** user 1, once, in the app
- **Steps:** 1) quit TrStudio 2) in Terminal run `/Applications/TrStudio.app/Contents/MacOS/TrStudio --add-cartoon "The Lost Kite" ~/FamilyCartoon/kite.mp4`
- **Expected:** one line with `exit=0 added The Lost Kite`
- **Good to know:** exit 0 added, 1 not kept, 2 TrStudio is open, 3 the title is there already, 4 a word or file is wrong. The file must lie in `~/FamilyCartoon/` or `~/Movies/`
- **Covers:** BRD-348

### Cartoon reels: play it, change one scene, go on (`/cartoon-reels`)
- **Sign in as:** user 1, with a finished cartoon
- **Steps:** 1) play the video, or press Show in Finder 2) choose a scene, say what is wrong, press Make this scene again 3) close the app while a cartoon is made, open it, press Make cartoon
- **Expected:** only that scene is made again, and the old video stays until the new one is ready. After closing, it goes on from the last finished scene
- **Covers:** BRD-343 to BRD-345

### The record of a call, and the provider's balance
- **Where:** Projects › a run › run details, and Gallery › an item › details
- **Expected:** price shown (before sending; "none shown" when the screen showed none), price paid (0 for Local) with how much the balance went down, request sent, answer received, time taken, and the balance before → after. "Clip length" is the clip's length; it is not the time the call took
- **Which balance:** TrStudio reads Venice's `rate_limits` with your key: USD, DIEM and bundled credits, each one US dollar a unit. It adds them up (126.14 USD on 30 Nov 2026 = USD 5.00 + bundled credits 121.14 + DIEM 0). Earned credits are only on Venice's admin balance call, which an ordinary key may not read, so they are not counted. A provider that gives no balance shows "not given by the provider", never a zero. The Registry tile shows the balance with its parts
- **Covers:** REQ-UI-167, REQ-UI-168, REQ-FN-147, REQ-UI-170, BRD-269, BRD-270, BRD-272, BRD-273

### Gallery (`/gallery`)
- **Sign in as:** user 2, then user 4
- **Steps:** 1) filter the grid 2) open an asset's details and Reproduce 3) as user 4, open user 2's asset address
- **Expected:** only the signed-in user's assets; reproduce reuses every parameter; user 4 gets 404
- **Covers:** REQ-UI-050, BRD-47, BRD-51, BRD-81

### Projects (`/projects`)
- **Sign in as:** user 2
- **Steps:** 1) open a project 2) select a run in the history 3) Reproduce with these params
- **Expected:** run parameters show prompt, model, tier, seed and cost; the run reproduces in one click
- **Covers:** REQ-UI-051, BRD-48

### Realistic people (`/realistic-people`)
- **Sign in as:** user 1
- **Steps:** 1) open Realistic people 2) New character: Words, or A photo 3) tick who is in the film 4) Make realistic film
- **Expected:** only realistic characters show; cartoon characters stay in Characters. A photo needs Adult and that person's consent for this very photo; without them only the cartoon look is offered. Films opens with Realistic people and the chosen cast
- **Covers:** REQ-UI-213, REQ-FN-192, BRD-375, BRD-379

### Films on This Mac (`/cartoon-reels`)
- **Sign in as:** user 1, with the models verified in Model Library
- **Steps:** 1) Film look 2) Made on: This Mac 3) paste a story with scenes, or Choose file 4) Make film 5) close TrStudio in the middle, open it, Make film again
- **Expected:** the four steps show before and while making. Missing models are named and nothing starts. No other program is used. It goes on from the last finished scene. One scene can be made again; the old film stays until the new one is ready
- **Covers:** REQ-UI-214, REQ-FN-195, BRD-376, BRD-384

### Model Library: On this Mac and Available (`/admin/models`)
- **Sign in as:** user 1
- **Steps:** 1) Choose a folder and press Open 2) Check files 3) Try it 4) Get, Cancel, Get again 5) Remove, read what goes, confirm, Undo
- **Expected:** each exact version is its own row with its state. Opening the page sends nothing out; only Look and Get do. Get goes on from the last byte. A linked folder is only read. Remove takes only files TrStudio fetched itself
- **Covers:** REQ-UI-215, REQ-FN-196, REQ-UI-218, BRD-377, BRD-385

### Chat (`/chat`)
- **Sign in as:** user 1
- **Steps:** 1) choose who answers 2) ask, Stop, Retry 3) change the model in the same chat 4) keep a line in the memory, then Forget 5) import a ChatGPT, Claude or Gemini file
- **Expected:** the words come one after another and name the model. A model that cannot answer gives one line with Retry, and nobody else answers. Chats stay after a restart. A forgotten line is gone from every later answer. Orders inside an imported file are not followed
- **Covers:** REQ-UI-216, REQ-UI-219, REQ-FN-200 to REQ-FN-202, BRD-381, BRD-390 to BRD-393

### Compare versions (`/compare/versions`)
- **Sign in as:** user 1
- **Steps:** 1) Pictures or Video 2) Version A and Version B 3) Check both 4) start 5) make one side again 6) Use saved results
- **Expected:** both get the same words, picture, seed, size and settings; what differs shows before the start. Pictures zoom together, clips play together with one sound. What was not measured says "Not measured", never 0
- **Covers:** REQ-UI-217, BRD-383

### Comparison (`/compare`)
- **Sign in as:** user 2
- **Steps:** 1) open two assets from Gallery's Compare 2) switch side-by-side and overlay
- **Expected:** a parameter table highlights the differing values ("N differ")
- **Covers:** REQ-UI-052, BRD-49

### Library (`/library`)
- **Sign in as:** user 2
- **Steps:** 1) save a prompt, style and voice preset 2) reload 3) Use in Studio
- **Expected:** all four preset types save (201) and persist; Use in Studio opens the right studio pre-filled
- **Covers:** REQ-UI-053, BRD-50

### Account & spend (`/account`)
- **Sign in as:** user 4
- **Steps:** 1) open Account 2) compare the spend cards with recent jobs
- **Expected:** spend by channel against the cap; licence state from AppManager
- **Covers:** REQ-UI-060, BRD-52, BRD-58
- **Good to know (monthly limit):** an Owner sets this month's money limit under Total vs cap: type it in US dollars and press Save limit. It holds for this month only; next month the app's default (100 USD) comes back. A paid call that would pass the limit is not sent.
- **Good to know (Delete):** Characters, presets, Gallery items and saved comparisons each have a Delete button with one confirmation. The files leave the disk too. Account shows how much disk your library uses.

### Registry & Providers: the provider tile, and why Venice was slow
- **Sign in as:** user 1
- **Steps:** 1) open Registry & Providers 2) look at a connected tile 3) press Manage models, then Disconnect
- **Expected:** the line under the name says how many models are connected. Manage models opens that provider's model list. The models you chose are under "Connected models". Disconnect removes the key from this Mac. The Venice page used to ask Venice for five model lists before it drew. Now it opens at once from the saved list and refreshes behind it ("Refreshing list…")

### RunPod & Ops: without a RunPod key
- **Sign in as:** user 1
- **Steps:** 1) open RunPod & Ops 2) press Connect RunPod
- **Expected:** it stays on this screen and puts the cursor in the RunPod key box. Get a key in your RunPod account under Settings › API Keys, paste it and press Connect. Nothing else is typed

### Characters: the tile, Regenerate and Bible
- **Sign in as:** user 1
- **Steps:** 1) use Delete, Regenerate and Bible on a tile 2) click elsewhere on the tile 3) open Bible, press Add a note, then edit one note
- **Expected:** a click elsewhere opens nothing. Regenerate lets you pick a picture model, shows the price, then makes a new picture. New character starts on the picture model you used last (before, Flux 2 Pro was chosen). Script-assist sends up to 20 notes, newest first, with every script, so a note you keep is always sent. If it contradicts an older one, edit or delete the old one

### Image studio: style presets and the Venice watermark
- **Sign in as:** user 2
- **Steps:** 1) in Library press Use in Image Studio on a style preset 2) Generate
- **Expected:** no earlier picture shows. The style words are added to the prompt sent to the model. The result shows "Style: <name>", and so do Gallery's details. For a clear difference use a strong style such as "black and white pencil sketch, heavy cross-hatching". New pictures come without the Venice watermark. Pictures you edit or enlarge keep it, because Venice offers no setting for that

### Avatar studio: Render, Export and Multi-shot
- **Sign in as:** user 1
- **Steps:** 1) press Render now 2) press Export MP4 3) open Multi-shot and Start
- **Expected:** Render plays the clip it made in the preview, and gives no success message without a clip. Export MP4 writes the file to Movies/TrStudio and offers Show in Finder. Each shot has its own moving bar. When done the joined video plays there with its size, length and file size. Quality offers 480p, 720p and 1080p, each with its price

## Automated tests

```
bash .tfcore/utils/tf-build.sh test
bash .tfcore/utils/tf-build.sh test tests/integration/TrStudio.Tests.Integration -- --filter Category=Live
bash .tfcore/utils/tf-verify-boot.sh start --head web --project tests/TrStudio.TestHost/TrStudio.TestHost.csproj --port 5099
npx playwright test
```
The first line runs the unit tests (497 pass, 18 skipped on 15 Nov 2026) and the integration tests. The paid Venice live tests (`Category=Live`) are left out by default; the second line runs only them, and each is skipped without a Venice key. `tests/TrStudio.TestHost` is a test-only web host (never shipped) serving the same screens and engine on a temporary SQLite folder; the third line boots it, and the Playwright specs in `tests/verify/` run against http://localhost:5099 (phase 3 checks: 10 pass, 1 skipped, the real AppManager sign-in, which needs AppManager values). Test settings come only from JSON files beside the tests: `tests/verify/testsettings.json` overlaid by the git-ignored `tests/verify/testsettings.Local.json` (AppManager values for the real sign-in check, test users), and `tests/integration/TrStudio.Tests.Integration/testsettings.json` overlaid by the git-ignored `testsettings.Local.json` (`Venice:ApiKey`); never environment variables.

## Known limitations

- Film shots (Cartoon reels and Episodes): in a talking shot the hands do not move and the speaker must face the camera. A cartoon character works when its face is clear and turned to the camera. About 36 seconds of work for each second of film on the Mac mini M5 Pro with 64 GB; a smaller size is not quicker.
- Lists that use the Mac's own menu (Image studio's Model, Avatar studio's Preset voice, the Export presets) are drawn by macOS at its own small size beside the field; page zoom cannot enlarge them. Lists drawn by the app follow the zoom.
- The paid Venice steps (a picture, a 2-second clip, a chat reply) were not run on 23 Nov 2026: no Venice key is in the test settings, and the owner's own key sits in the owner's library, which no check opens. Connect with a made-up key was run on the real app and refused in plain words.
- Needs a model or service this Mac does not have: ComfyUI runs (REQ-FN-045 to REQ-FN-047), RunPod (REQ-FN-028), local ONNX pictures, local voice, lip-sync and Whisper captions (later version: REQ-FN-031, REQ-FN-037, REQ-FN-038, REQ-RAG-002, REQ-FN-117).
- Premium tier gating (REQ-FN-014) needs a Premium licence on user 4.
- Data residency and retention (REQ-NFR-010) are deployment settings.
- Not built (could-haves): webhooks and the MCP server. The digital twin is off until the owner turns it on in Content policy and needs the recorded consent of the person shown.
- Libraries: TrBlazeUI 2.2.5 and TechieRag 1.1.5 from nuget.org. TrBlazeUI TR-015 to TR-018 are open and block nothing (TR-017: Cancel in a confirm dialog; TR-018: lists placed wrongly under zoom; both worked around in TrStudio). TechieRag TR-RAG-002 to TR-RAG-006 are open and none blocks.
- Each screen's sample data for the checks comes from `tests/verify/seed/<screen>.sh`, run against the test host; a fresh app shows its own, mostly empty, data instead.

## Platform notes

**macOS (Apple Silicon), first version:** use the command line, VS Code or Rider. The app needs full Xcode (`sudo xcode-select -s /Applications/Xcode.app/Contents/Developer`, licence accepted). The csproj sets `ValidateXcodeVersion=false` while the Mac Catalyst workload (26.5) trails Xcode (27.2); `sudo dotnet workload update` lets it be removed. Zoom with Cmd+ / Cmd− / Cmd0 (the page is laid out again at each size and stays centred, fixed 15 Nov 2026) after clicking inside the window; the level persists and scales up on high-density displays. A kept "Remember me" sign-in is encrypted with the Keychain-held key; AppManager may end it sooner than 30 days.

**Signing the Mac app (decision 15, changed 10 Dec 2026, ADR-060):** every Mac build, Debug and the Release app `tools/mac-install.sh` installs, is signed with the owner's free Personal Team (certificate "Apple Development: S Ravi Kumar", profile "Mac Catalyst Team Provisioning Profile: com.techierathore.trstudio"), which carries the Keychain permission; both carry the Keychain access group, so the installed app keeps provider keys and "Remember me". The profile lists the owner's two Macs; the app runs on those two. Signing ends on **4 Oct 2027** (profile: 17 Nov 2027): a build then stops at signing and the app may not open; the library is untouched. To renew, run on this Mac:

```
bash tools/mac-signing/renew-mac-profile.sh
```

It prints the new end dates; if the Apple ID needs signing in, do so in Xcode › Settings › Accounts and run it again. Keychain items (names and dates only): `bash tools/mac-signing/keychain-list.sh`.

**Windows (later version):** the Windows head stays in the project; on a Windows machine, `dotnet build src/TrStudio/TrStudio.csproj -f net10.0-windows10.0.19041.0`. No step of the first version needs Windows.

**Each user's own library (23 Nov 2026):** every user who signs in has a library of their own under the app's data folder (`users/<AppManager id>/`); the library that existed before stays with the first Owner who signs in (`library-owner.json`). A Debug build started with `--library test-<name>` opens a test library beside it, never the owner's; the real-app scripts always start it that way (`Verify.Mac.TestLibrary` in `tests/verify/testsettings.json`) and refuse to run on the owner's library.

**Checking the real Mac app with the framework's driver:** Appium's mac2 driver needs macOS Automation Mode on without a password prompt (`sudo automationmodetool enable-automationmode-without-authentication`, done on this Mac by 18 Nov 2026). `tf-verify-boot.sh start --head maccatalyst --project src/TrStudio/TrStudio.csproj` starts Appium and the app; `node tests/verify/mac-real-app.mjs <step>` signs in, signs out, quits, opens, clicks (`scrollclick` scrolls a control into view first) and takes window screenshots.

**Troubleshooting:** The Mac app quits the moment it starts, with a crash in `load_aot_module` → old build output; delete `src/TrStudio/bin` and `src/TrStudio/obj` and build again. `NU1101: TechieRag` or `NU1301` → `nuget.config` missing or token invalid. `requires Xcode X.Y` → `sudo dotnet workload update`. Login says the copy was built without its sign-in settings → fill in `src/TrStudio/appmanager.local.json` and rebuild. Login shows "Please sign in again" → the kept sign-in ran past 30 days or AppManager refused it; sign in again. A screen errors at start → read the log under the app data folder's `TrStudio/logs`.
