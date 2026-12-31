# TrStudio — Business Requirements — Phase 6: ComfyUI servers and RunPod

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Medium |
| Phase | 6 of 6 |
| Status | Draft |
| Date | 2026-12-20 |

## 1. Summary

TrStudio can use another computer for ComfyUI, voice and speech checks. An operator adds the server and tests it. Creators pick where each job runs. These requirements moved from phase 4 on 20 Dec 2026 with their original numbers and test results.

> **Parked, 24 Dec 2026, by the owner's decision.** The rented-card (RunPod computer) way, BRD-321 onward, is not worked on further; its code stays as it is, nothing is deleted. The next work is talking shots and pictures through TechieRag on the Mac mini. How the code works and where it is weak: `docs/TrStudio-Debugging-RunPod-Video.md`.

## 2. Screens and flow

This phase changes controls on existing screens. Their designs remain in [phase 1](TrStudio-UIDesign.md) and [phase 4](TrStudio-P4-UIDesign.md).

| Screen | Route | Role | Mockup | Fields |
|---|---|---|---|---|
| Admin — Hardware & setup (phase 1) | `/admin/setup` | Operator | [mockup](mockups/admin-hardware.html) | server name, address, helper, key, default, test result |
| Admin — Model Sources (phase 1) | `/admin/sources` | Operator | [mockup](mockups/admin-sources.html) | source, address, connection result |
| Admin — Model Library (phase 1) | `/admin/models` | Operator | [mockup](mockups/admin-models.html) | search, model address, file, destination server, Install video models, progress |
| Admin — Model & Provider Registry (phase 1) | `/admin/registry` | Operator | [mockup](mockups/admin-registry.html) | online services, installed models per server |
| Admin — RunPod & ops (phase 1) | `/admin/ops` | Operator | [mockup](mockups/admin-ops.html) | key, account check, balance, card, cost, idle stop, monthly cap |
| Image studio (phase 1) | `/image` | Creator | [mockup](mockups/image-studio.html) | server, model, run card |
| Video studio (phase 1) | `/video` | Creator | [mockup](mockups/video-studio.html) | server, model, prompt, spoken line, run card |
| Admin — ComfyUI import & debug (phase 1) | `/admin/comfy/import` | Operator | [mockup](mockups/admin-comfy.html) | server, workflow |
| Episodes (phase 4) | `/episodes` | Creator | [mockup](mockups/episodes.html) | server, talking video model, voice |

## 3. Requirements

### Owner brief of 9 Dec 2026, later: TrStudio on one Mac, ComfyUI and the talking-video program on another machine; RunPod for real

Source: the owner's words of 9 Dec 2026. "I should be able to manage any ComfyUI server from TrStudio... any ComfyUI in the network: if I have access to that ComfyUI, if I am able to connect to it, I should be able to manage it." TrStudio is installed on the MacBook and connects to the ComfyUI on the Mac mini; a model to download goes to the connected ComfyUI on the mini. "I don't want anything to be hardcoded": a server is "ComfyUI at the address the owner typed", for example 10.10.10.2. "Hold off the RunPod changes until I provide you the key": BRD-321 to BRD-324 wait for the key. Rules for the helper, the installed app, addresses in code and the usage guide are in section 4 (BRD-317, BRD-319, BRD-320, BRD-325).

- **BRD-314** — Hardware & Setup keeps a list of ComfyUI servers, with Add, Edit, Remove and Make default; each has a name, the address the owner types, and, if it has one, a TrStudio helper address and key. Test reads the server's own report and shows its ComfyUI version, the machine's chip and memory, how many models are in each folder (checkpoints, loras, vae, upscale_models and the rest), the queue (running and waiting) and when it was last tested. The single address kept today becomes the first entry and the default. *Screen:* Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When an operator presses Test on a ComfyUI server on Hardware & Setup, then its version, chip, memory, models per folder and queue show.
- **BRD-315** — Each ComfyUI job has a "ComfyUI server" pick, with the default chosen at first, on Image studio, Video studio, ComfyUI import and Episodes; the job goes to that server and its run card names it; Episodes says "Local (ComfyUI on <server name>)"; the app's self-check and Hardware & Setup ask the saved addresses, never a fixed one. The film shots of Cartoon reels and Episodes are the exception: they are made in the ComfyUI on this Mac whatever server is picked (changed 23 Dec 2026). *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator picks the server named Mini on Image studio and presses Generate, then the job runs on Mini and the run card names it.
- **BRD-316** — Installing a model asks which server: that server's TrStudio helper downloads the file straight into that server's ComfyUI models folder (the folder chosen), and a broken download carries on where it stopped; the install queue shows progress, speed and the server's name; at the end the app asks ComfyUI for that folder's list and confirms the file is there. A server with no helper, or a helper that does not answer: nothing is downloaded, never onto the app's own Mac, and the screen says "<server> has no TrStudio helper; nothing was downloaded. Install the helper (Usage guide) or put the file yourself into <models folder>/<folder>." *Screen:* Admin — Model Library · *Mockup:* [mockup](mockups/admin-models.html)
  - *Acceptance:* When an operator installs a model to a server on Model Library, then that server's helper downloads it into its ComfyUI folder, and ComfyUI lists it.
- **BRD-318** — A talking episode started with a server that has a helper chosen reaches the Local voice and the speech check through that helper; the film shots are made in the ComfyUI on this Mac, and the finished MP4 and its text file are in Movies/TrStudio (changed 23 Dec 2026: the helper no longer makes video). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator makes a talking episode with a helper server chosen on Episodes, then its lines are spoken and checked on that server and the MP4 lands in Movies/TrStudio.
- **BRD-321** — A RunPod computer started from TrStudio (owner, 10 Dec 2026): the RunPod provider on RunPod & Ops (its key kept sealed by the macOS Keychain like every provider key) shows the account's balance and the graphics cards RunPod offers for a computer, each with its price per hour and how available it is, all read from RunPod; Start runs RunPod's official ComfyUI image on the card picked, with no storage that outlives the computer. The card shows the computer's state (starting, running, stopped), its price per hour, how long it has run and what it has cost so far, and Stop, which removes the computer so nothing keeps billing. Where the RunPod key may not read RunPod's lists, the cards to try, the image and the port address come from the app's settings file (changed 11 Dec 2026, BRD-329); no price is written in the app. Changed 23 Dec 2026: Check account reads the balance, the pods, the volumes and the spend rate from RunPod again; when RunPod does not confirm the removal, the card says so and Stop can be pressed again. A card in the settings file may carry its memory ("id|GB"), and the list includes the RTX PRO 6000 with 96 GB; that card gets a temporary disk of at least 200 GB, room for both video sets, and no volume. *Screen:* Admin — RunPod & ops · *Mockup:* [mockup](mockups/admin-ops.html)
  - *Acceptance:* When an operator presses Start, Check account or Stop on RunPod & Ops, then the state and cost, the account's balance, pods and volumes, or the confirmed removal show.
- **BRD-322** — The RunPod computer is one more ComfyUI server: once its ComfyUI answers, it appears in the ComfyUI server list as "RunPod · <card>", is tested like any other server, and can be picked in Image studio, Video studio and ComfyUI import; a stopped computer shows as Stopped, not as an error. One picture and one short video are made on it through TrStudio. Changed 23 Dec 2026: the wait for a job there has no fixed length. It lasts as long as the computer's ComfyUI still names the job; 2 minutes with no confirmation end it, and the screen says so. *Screen:* Admin — Hardware & setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When an operator presses Test on the RunPod server on Hardware & Setup, then its card and models show, and a job there is waited for while ComfyUI names it.
- **BRD-323** — Money guards for the RunPod computer: one left idle (no job and no use) is stopped by TrStudio after the minutes set on RunPod & Ops (15 at first), and RunPod itself stops it at that time when TrStudio is closed; its running cost counts toward the monthly cap, and nothing starts while the cap is reached; before Start the screen shows the price per hour and the balance; closing TrStudio with a computer running warns. *Screen:* Admin — RunPod & ops · *Mockup:* [mockup](mockups/admin-ops.html)
  - *Acceptance:* When a RunPod computer stays idle for the set minutes on RunPod & Ops, then it is stopped and the card says why.
- **BRD-324** — A model is put onto the RunPod computer from inside TrStudio: Install on Model Library with the RunPod server picked downloads the file straight into the computer's ComfyUI models folder through RunPod's own run-a-command call (no TrStudio helper runs there), with progress, and ComfyUI's list confirms it. Changed 23 Dec 2026: with the RunPod computer under Destination, one button, Install video models, installs the public files of MiniMax H3, Wan 2.2 14B (with its four-step LoRAs) and the start-picture model, one at a time, with no model source needed; a download that stops moving is noticed and started again by itself where it stopped. A character made from a photo is never sent to RunPod (BRD-313). Talking shots are made in ComfyUI on this Mac, with one exception: invented people typed as text may talk on the RunPod computer from Video studio (BRD-327). *Screen:* Admin — Model Library · *Mockup:* [mockup](mockups/admin-models.html)
  - *Acceptance:* When an operator presses Install video models on Model Library with the RunPod computer picked, then every file downloads onto it and its ComfyUI lists it.

Later (owner, 10 Dec 2026): a self-starting RunPod endpoint built from GitHub (the worker in this repository, topic D of 9 Dec) needs the owner's steps on GitHub, so it is not built now.

### Owner test of 11 Dec 2026: services you rent a key for, and computers that bring their own models

Source: the owner's test of the installed app on the MacBook (screenshots in `docs/screenshots/11-Dec-Owner-Test/`). The owner's words: "Registry and providers should only be used for services like HeyGen or Venice or fal.ai, the API giving services. For infrastructure based services like RunPod or ComfyUI, it should automatically take all the models which are available on those places... It should be shown there just to see what all models are installed, but it shouldn't have the option for adding a model there."

- **BRD-327** — A ComfyUI server saved on Hardware & Setup, and a running RunPod computer, bring their own models into every model picker with no hand step: pictures, video, voice and music. TrStudio reads the file list each time the server is tested, when the app starts and after a download. A file TrStudio knows how to run becomes a model in the pickers; the others are only listed as installed. A model leaves when no saved server holds it. A helper brings no video model (changed 23 Dec 2026). Changed 23 Dec 2026: on Video studio, Image → Video with a RunPod computer picked lists only the sets that are complete on that computer: MiniMax H3 (10 s with voice) and Wan 2.2 14B (4 steps, 720p, 5 s). The creator types a Prompt and, for H3, a Spoken line. The computer makes the first frame from the prompt, so no picture of the creator's is sent. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator picks a server on Video studio, Image studio or Episodes, then its models show with no other step, and a RunPod computer films the typed prompt.
- **BRD-328** — Registry & Providers is only for online services that give a key (Venice, HeyGen, fal.ai and Custom). ComfyUI and RunPod cannot be added there. Under the services it shows, to look at only, the models installed on each ComfyUI server and RunPod computer, with no Add, tick or Disconnect. *Screen:* Admin — Model & Provider Registry · *Mockup:* [mockup](mockups/admin-registry.html)
  - *Acceptance:* When an operator opens Registry & Providers, then each saved server's installed models are listed with nothing to add or remove, and Add provider offers no ComfyUI and no RunPod.
- **BRD-329** — The RunPod key is pasted on RunPod & Ops, on that screen, and Connect there saves and tests it. The screen fills the rest itself: the port address, the cards to try and the ComfyUI image come from the app's settings file and are not asked for. A card is already listed; Start works with nothing typed. *Screen:* Admin — RunPod & ops · *Mockup:* [mockup](mockups/admin-ops.html)
  - *Acceptance:* When an operator pastes the RunPod key on RunPod & Ops and presses Connect, then the balance shows and Start needs nothing else typed.
- **BRD-330** — When macOS keeps TrStudio off the home network, a server's Test says so in plain words, with one button that opens the macOS setting where it is allowed. A first Test made while macOS is still asking is tried again for a short while. *Screen:* Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When macOS refuses TrStudio the local network and an operator presses Test on Hardware & Setup, then the screen says macOS is blocking it and offers Open Local Network settings.
- **BRD-331** — ComfyUI's state is one thing, shown the same everywhere: Connected when any saved server answered its last test, and every server's own row says whether it answered. A server that answers becomes the default when the default never answered. *Screen:* Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When an operator opens Hardware & Setup and one saved server answers, then it reads Connected and each row says whether it answered.
- **BRD-332** — Model Sources has one button, Save and test; the row shows the test's result at once; a source can be deleted after a confirm; picking Hugging Face or Civitai fills in its address. A status dot never touches its word. *Screen:* Admin — Model sources · *Mockup:* [mockup](mockups/admin-sources.html)
  - *Acceptance:* When an operator picks Hugging Face on Model Sources and presses Save and test, then the filled address saves and the row reads Connected.
- **BRD-333** — Model Library searches the picked source by name and lists what it finds with each model's files; a box takes a model's address instead. Either one fills Install. *Screen:* Admin — Model Library · *Mockup:* [mockup](mockups/admin-models.html)
  - *Acceptance:* When an operator searches a source on Model Library, or pastes a model's address there, then its files are listed and Install downloads the picked one to the chosen server.

## 4. Non-functional requirements

| Id | Area | Requirement | Measure |
|---|---|---|---|
| BRD-317 | The TrStudio helper on a server machine | The helper (`tools/trstudio-worker`) is one plain-Python program. The addresses it listens on, its port and the networks it answers are values in the helper's own settings file, asked at install with a suggestion and changeable later, never an environment variable; the same file says how ComfyUI is told to listen. A key is required on every call. It starts at login and restarts if it stops (launchd) | When a machine whose network is not in the settings file, or a call without the key, reaches the helper, then it is refused. |
| BRD-319 | The installed Mac app reaches servers on the network | The installed Mac app carries the local-network usage line, so macOS asks once and then allows reaching servers on the network; the installed app copied to another Mac opens and works there | When the owner presses Test on a server for the first time on the MacBook, then macOS asks to allow local network, and after Allow, Test answers. |
| BRD-320 | No address in the code | No address is written into the code; defaults are empty, and examples sit only in settings examples, placeholders and documents | When the source is searched for a literal IP address, then none is found outside settings examples and test fixtures. |
| BRD-325 | The usage guide's two-machine test | The usage guide has one owner's test "TrStudio on the MacBook, the mini as its server" with every value written out: the address typed (for example 10.10.10.2:8188), the helper port, where the key is kept, 4x-UltraSharp into upscale_models, a Bhojpuri scene, and a RunPod part (10 Dec 2026). Every fixed loopback address in the guide becomes "the chosen server's address" | When the owner follows the guide's MacBook-and-mini test, then every value to type is written out and no step names a fixed address. |
| BRD-326 | Only TrStudio uses the RunPod account | Owner, 10 Dec 2026: "this should be running through TrStudio only, not through any other application outside it." The RunPod computer's ComfyUI answers only with a password TrStudio makes for it and keeps sealed; only ComfyUI's port is opened (no file browser, no SSH); the RunPod key lives only in TrStudio's Keychain-sealed store, never in a file, a log, a test or an environment variable; tests reach RunPod only through TrStudio's own code, and after every test run the account shows no computer and nothing billing | When a call reaches the RunPod computer without TrStudio's password, then it is refused, and after a test run RunPod & Ops shows no computer. |

## 5. Development status

Written by the status gate after every build, verify and handoff; not by hand.

**Snapshot as of 2026-12-24.** Live per-requirement status: `PROJECT-STATUS.md` and the Requirements Status table in `docs/TrStudio-P6-Checklist.md`.

| Screen | Requirements | Verified | Open | Status |
|---|---|---|---|---|
| Admin — Hardware & guided setup | 4 | 3 | 1 | Partial |
| Image studio | 1 | 1 | 0 | Done |
| Admin — Model Library | 3 | 2 | 1 | Partial |
| Episodes | 2 | 2 | 0 | Done |
| Admin — RunPod & ops | 3 | 3 | 0 | Done |
| Non-functional | 5 | 5 | 0 | Done |
| Admin — Model & Provider Registry | 1 | 1 | 0 | Done |
| Admin — Model sources | 1 | 1 | 0 | Done |

## 6. Where the rest lives

[Shared requirements](TrStudio-BRD.md) · [Phase 4](TrStudio-P4-BRD.md) · [Architecture](TrStudio-Architecture.md) · [Usage guide](TrStudio-UsageGuide.md).
