# TrStudio — Usage Guide

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Large |
| Date | 2026-11-20 |

How to run and test TrStudio, one desktop app with the engine inside. The first version is for Mac; Windows comes in a later version. The smoke and verify agents and the owner's acceptance testing use the same test users and the same walkthrough below. The end-user manual is the Product Guide (`*productguide TrStudio`); this is the internal run and test reference.

## Test users

Identity comes from AppManager; TrStudio stores only the AppManager `userId`, never a password. Users 1 and 2 were registered by the owner; users 3 and 4 were registered on 18 Nov 2026 through AppManager's public register call (`POST /AuthSvc/register`, application 5) by `node .tfcore/utils/tf-register-test-users.mjs`, which made their passwords. Each password lives in the git-ignored `tests/verify/testsettings.Local.json`, laid over the committed `tests/verify/testsettings.json`; it is never written here. For switching roles in smoke runs, a Debug build of the app opens signed in as `Desktop:DevRole` from the git-ignored `src/TrStudio/appsettings.json`, and the test host serves the developer sign-in page `/dev/session`.

| # | User | Password source | AppManager role → TrStudio role | Exists |
|---|---|---|---|---|
| 1 | techierathore@gmail.com | `TestUsers:1:Password` in the git-ignored `tests/verify/testsettings.Local.json` | Admin → **Owner** (creator and management screens, all tiers); the owner walkthrough. Never create or overwrite it | yes |
| 2 | tflensdemo@techierathore.com | `TestUsers:2:Password` in the git-ignored `tests/verify/testsettings.Local.json` | Manager → **Operator** (management screens only); the second user, and the unattended-run user for the management screens | yes |
| 3 | creator@trstudio.test | `TestUsers:3:Password` in the git-ignored `tests/verify/testsettings.Local.json` | User → **Creator**; the creator for the isolation checks | yes (AppManager user 19, role User, 18 Nov 2026) |
| 4 | premium@trstudio.test | `TestUsers:4:Password` in the git-ignored `tests/verify/testsettings.Local.json` | User → **Creator** with a Premium licence (exercises REQ-FN-014) | yes (AppManager user 20, role User, 18 Nov 2026); no Premium licence yet — the owner assigns it in AppManager |

AppManager has three application roles and TrStudio maps them to its own (owner, 17 Nov 2026; REQ-FN-115): Admin is Owner, Manager is Operator, User is Creator. AppManager sends the role as `applicationRole` when a user signs in.

A verify test never creates, deletes or changes an account on a shared AppManager; the register-creates-an-account path is verified by hand once per release and recorded in the checklist with the date, and the automated row checks only the form's validation and the email-already-in-use path using test user 1. The Register test signs in as test user 1 before it submits anything; the test users are registered only by the owner, with `node .tfcore/utils/tf-register-test-users.mjs`.

**Who lands where** (BRD-84 role landing, BRD-85 first-run gate: setup is complete when at least one model source is enabled and at least one registry model is ready):

| Role | Lands on | While setup is incomplete |
|---|---|---|
| Owner (1) | Avatar studio `/avatar`; a sidebar-footer link switches to the management screens | Guided setup `/admin/setup` |
| Operator (2) | RunPod & ops `/admin/ops` | Hardware & readiness `/admin/setup/hardware`, then guided setup |
| Creators (3, 4) | Avatar studio `/avatar` | `/setup-required` ("ask your admin") |

Checked on the real Mac app on 18 Nov 2026 with user 3: on this install, which has no enabled model source, user 3 lands on Setup required and user 1 on Hardware & Setup; with a model source turned on for the check, user 3 lands on Avatar studio with only the creator screens, and user 1 on Avatar studio with the switch to the management screens. The source used for the check, "Hugging Face (temporary check)", was turned off again (the app has no way to delete a source).

## Execution guide

Prerequisites: a Mac with full Xcode, the .NET 10 SDK and the .NET MAUI workload; two git-ignored files recreated on every machine: `nuget.config` from `nuget.config.template` plus the private feed token (without it: `NU1101: TechieRag`), and `src/TrStudio/appmanager.local.json` from `src/TrStudio/appmanager.template.json` plus the AppManager address, application id and API key (put into the build). No database server and no API process; no setting is read from an environment variable.

```
dotnet restore TrStudio.slnx
dotnet build src/TrStudio/TrStudio.csproj -f net10.0-maccatalyst
open src/TrStudio/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/TrStudio.app
```

On first start the app creates and migrates `TrStudio.db` (plus `TrStudio.vectors.db`) in the user's app data folder; jobs run inside the app. The owner's copy is installed at `/Applications/TrStudio.app` (Debug, signed, 27 Nov 2026). Sign in as user 1. Without the AppManager settings the app still opens and Login says the copy was built without its sign-in settings.

**Phase 2 (Venice):** sign in as user 1 or 3, open Registry & providers, add provider `Venice` with address `https://api.venice.ai/api/v1` and the Venice API key (kept in the local database, protected by the Mac Keychain for that user), press Test connection, then add one registry row per Venice model and task.

**Where keys are kept (REQ-UI-104):** keys stay on this computer, in your TrStudio library, protected by this computer's own protection for your user (the macOS Keychain). Registry & Providers no longer says this on the screen; it is said here.

**Removing a key:** on Registry & providers, a configured provider shows **Remove key**; press it, then **Remove** (or **Keep**). The key's encrypted row is deleted and the provider shows as not configured at once, with no restart (REQ-FN-116, 18 Nov 2026). The one Keychain item that unlocks the stored keys stays (decision 16).

## How to test, screen by screen

Screens degrade cleanly where a model, key or service is missing; those steps are marked "needs".

### Owner's test, 23 Nov 2026 — 1. Open and read
- **Sign in as:** nobody yet
- **Steps:** 1) Finder › Applications › TrStudio, double-click 2) click once inside the window 3) press Cmd and = twice, then Cmd and − twice
- **Expected:** the Login card holds only Email, Password with "Forgot password?", "Remember me on this computer for 30 days", Sign in, one line, and "New to TrStudio? Create an account". The words grow with the boxes on Cmd+= and go back on Cmd+−. Free. All eight parts: about 40 minutes, about 0.15 USD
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

### My test of 28 Nov

About 30 minutes and about 0.45 USD on your Venice key (0.01 for the picture of Arjun, 0.39 for the three shots, 0.02 for the comparison, under 0.01 for one chat). Every click from Finder on; every model to pick and every line to paste is given.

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

### Register (`/register`)
- **Sign in as:** nobody; then user 1 for the email-in-use path
- **Steps:** 1) open Register 2) submit a mismatched password 3) submit user 1's email
- **Expected:** field error on mismatch; "email already in use" alert; no account is created by the test
- **Covers:** REQ-UI-002, BRD-83

### Login (`/login`)
- **Sign in as:** users 1 to 4
- **Steps:** 1) open the app signed out 2) sign in with "Remember me on this computer for 30 days" ticked, note the landing screen 3) quit and reopen 4) sign out, reopen 5) sign in unticked, quit and reopen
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
- **Sign in as:** user 3
- **Steps:** 1) add a Hugging Face, a Civitai and a custom source 2) press Test connection 3) reload
- **Expected:** tokens stored encrypted and never shown again; the model library lists from enabled sources
- **Covers:** REQ-UI-074, BRD-82

### Admin — Model Library (`/admin/models`)
- **Sign in as:** user 3
- **Steps:** 1) search 2) install a model 3) pause, resume, cancel
- **Expected:** size, memory and licence shown; the install queue follows each action; needs a reachable model to download
- **Covers:** REQ-UI-076, REQ-FN-011, BRD-11

### Admin — Model & Provider Registry (`/admin/registry`)
- **Sign in as:** user 1
- **Steps:** 1) open Registry & Providers 2) click a connected provider's name 3) back, pick a model in "Text model for scripts and captions"
- **Expected:** only connected providers show, each with the models you added, and one button, Add provider; no switch, no key column, no model of an unconnected provider; the text model list holds only chat models of connected providers
- **Covers:** REQ-UI-071, REQ-UI-128, REQ-UI-133, REQ-FN-123, REQ-UI-116, REQ-UI-104

### Admin — Provider (`/admin/registry/provider/new`, `/admin/registry/provider/{provider}`)
- **Sign in as:** user 1
- **Steps:** 1) Registry & Providers › Add provider 2) click RunPod, then ComfyUI, then Custom, reading their fields 3) open a connected provider, tick and untick a model, click Disconnect, then Cancel
- **Expected:** RunPod asks for its endpoint id and key, ComfyUI for its address, Custom for a name, an address and a key; every other provider for its key only. Connect switches a provider on only when its test passes; Cancel leaves it connected
- **Covers:** REQ-UI-129, REQ-FN-122, REQ-UI-131, REQ-UI-132, REQ-FN-116

### Admin — ComfyUI import & debug (`/admin/comfy/import`)
- **Sign in as:** user 3
- **Steps:** 1) import API-format workflow JSON (invalid gives 400) 2) map inputs and save as a model 3) try to enable it before a passing smoke
- **Expected:** the graph is hidden; the sandbox gate gives 409, then 200 after the smoke; versions pin; a live run needs `ComfyUI:BaseUrl`
- **Covers:** REQ-UI-072, BRD-34 to BRD-41

### Admin — RunPod & ops (`/admin/ops`)
- **Sign in as:** user 3
- **Steps:** 1) register a RunPod endpoint 2) set a monthly cap 3) submit a job over the cap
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

### Image studio (`/image`)
- **Sign in as:** user 2
- **Steps:** 1) pick a model and type a prompt 2) Generate 3) generate again with the same seed
- **Expected:** parameters render from the registry schema; tiles carry a seed badge; the same seed reproduces a byte-identical result; real pixels need an installed ONNX model. Venice rows (phase 2) carry a "Cloud · Venice" badge
- **Covers:** REQ-UI-020, REQ-FN-019 to REQ-FN-023, BRD-16 to BRD-21

### Voice studio (`/voice`)
- **Sign in as:** user 2
- **Steps:** 1) pick language and voice, type text, Generate voice 2) Clone a voice with a sample, without ticking "synthetic"
- **Expected:** English and Hindi behind one control; the real-person clone is blocked (403) until consent is recorded; real audio needs a voice model
- **Covers:** REQ-UI-030, REQ-FN-031 to REQ-FN-034, BRD-22 to BRD-26, BRD-62

### Video studio (`/video`)
- **Sign in as:** user 2
- **Steps:** 1) choose Image to Video (first and last frames) or Text to Video 2) set duration, motion, aspect and tier 3) Generate, then trim, join and export
- **Expected:** a foreign asset as a frame gives 400; a placeholder clip appears; generation needs a video model or key, export needs ffmpeg
- **Covers:** REQ-UI-040, REQ-FN-053, BRD-42 to BRD-46

### Prompt studio (`/prompt-studio`)
- **Sign in as:** user 1
- **Steps:** 1) New chat, pick a model (seed: GPT-4o with vision, Llama-3 text only) 2) Send a message 3) Copy, Save to Library, Send to Studio
- **Expected:** sessions persist per user (another user gets 404); a picture on a text-only model gives 400; without a configured model the reply is labelled synthetic
- **Covers:** REQ-UI-081, REQ-UI-082, REQ-RAG-005, BRD-88 to BRD-92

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

## Automated tests

```
bash .tfcore/utils/tf-build.sh test
dotnet test tests/integration/TrStudio.Tests.Integration --filter Category=Live
bash .tfcore/utils/tf-verify-boot.sh start --head web --project tests/TrStudio.TestHost/TrStudio.TestHost.csproj --port 5099
npx playwright test
```
The first line runs the unit tests (497 pass, 18 skipped on 15 Nov 2026) and the integration tests. The paid Venice live tests (`Category=Live`) are left out by default; the second line runs only them, and each is skipped without a Venice key. `tests/TrStudio.TestHost` is a test-only web host (never shipped) serving the same screens and engine on a temporary SQLite folder; the third line boots it, and the Playwright specs in `tests/verify/` run against http://localhost:5099 (phase 3 checks: 10 pass, 1 skipped, the real AppManager sign-in, which needs AppManager values). Test settings come only from JSON files beside the tests: `tests/verify/testsettings.json` overlaid by the git-ignored `tests/verify/testsettings.Local.json` (AppManager values for the real sign-in check, test users), and `tests/integration/TrStudio.Tests.Integration/testsettings.json` overlaid by the git-ignored `testsettings.Local.json` (`Venice:ApiKey`); never environment variables.

## Known limitations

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

**Signing the Mac app (decision 15):** every Debug build is signed with the owner's free Personal Team: certificate "Apple Development: S Ravi Kumar" and the profile "Mac Catalyst Team Provisioning Profile: com.techierathore.trstudio". The signature carries the Keychain permission the app needs. The profile ends on 17 Nov 2027 and the certificate on **4 Oct 2027**, so signing ends on 4 Oct 2027. On that day a new build stops at the signing step with an expired or missing certificate, and from then (at the latest from 17 Nov 2027) the built app may refuse to open ("TrStudio quit unexpectedly" or "can't be opened"). Your library is not touched. To make a new certificate and profile, run on this Mac:

```
bash tools/mac-signing/renew-mac-profile.sh
```

Then build as usual; it prints the new end dates. If it says the Apple ID needs signing in, sign in under Xcode › Settings › Accounts and run it again. To see the app's Keychain items (names and dates only, never a value): `bash tools/mac-signing/keychain-list.sh`.

**Windows (later version):** the Windows head stays in the project; on a Windows machine, `dotnet build src/TrStudio/TrStudio.csproj -f net10.0-windows10.0.19041.0`. No step of the first version needs Windows.

**Each user's own library (23 Nov 2026):** every user who signs in has a library of their own under the app's data folder (`users/<AppManager id>/`); the library that existed before stays with the first Owner who signs in (`library-owner.json`). A Debug build started with `--library test-<name>` opens a test library beside it, never the owner's; the real-app scripts always start it that way (`Verify.Mac.TestLibrary` in `tests/verify/testsettings.json`) and refuse to run on the owner's library.

**Checking the real Mac app with the framework's driver:** Appium's mac2 driver needs macOS Automation Mode on without a password prompt (`sudo automationmodetool enable-automationmode-without-authentication`, done on this Mac by 18 Nov 2026). `tf-verify-boot.sh start --head maccatalyst --project src/TrStudio/TrStudio.csproj` starts Appium and the app; `node tests/verify/mac-real-app.mjs <step>` signs in, signs out, quits, opens, clicks (`scrollclick` scrolls a control into view first) and takes window screenshots.

**Troubleshooting:** The Mac app quits the moment it starts, with a crash in `load_aot_module` → old build output; delete `src/TrStudio/bin` and `src/TrStudio/obj` and build again. `NU1101: TechieRag` or `NU1301` → `nuget.config` missing or token invalid. `requires Xcode X.Y` → `sudo dotnet workload update`. Login says the copy was built without its sign-in settings → fill in `src/TrStudio/appmanager.local.json` and rebuild. Login shows "Please sign in again" → the kept sign-in ran past 30 days or AppManager refused it; sign in again. A screen errors at start → read the log under the app data folder's `TrStudio/logs`.
