# TrStudio — Business Requirements — Phase 4: The owner's tests of 24 and 26 November

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Medium |
| Phase | 4 of 4 |
| Status | Draft |
| Date | 2026-11-27 |

## 1. Summary

Phase 4 holds what the owner asked for after testing the Mac app on 24 and 26 Nov 2026 (screenshots in `docs/screenshots/Nov-24-Run/` and `docs/screenshots/Nov-26-Run/`). Phase 3 was already at its size limit, so these items are a phase of their own. A character gets a real picture, and multi-shot uses it. Presets do what they say. Screens show no made-up figure. Avatar studio becomes three tabs. Drop-downs are drawn by the app, not by macOS. Two new screens compare pictures and video across models, blind.

## 2. Screens and flow

Three new screens: Compare pictures, Compare video and (run of 29 Nov) Episodes. The others are phase 1 and phase 3 screens whose controls change.

| Screen | Route | Role | Mockup | Fields |
|---|---|---|---|---|
| Compare pictures | `/compare/pictures` | Creator | [mockup](mockups/compare-pictures.html) | prompt, 2 to 4 picture models, blind results A to D, ratings 1 to 5, reveal, saved comparisons |
| Compare video | `/compare/video` | Creator | [mockup](mockups/compare-video.html) | prompt, 2 to 4 video models, total price confirm, blind results, ratings, reveal, saved comparisons |
| Episodes | `/episodes` | Creator | [mockup](mockups/episodes.html) | Lekhak file or folder, model or Local, style preset, Horizontal or Vertical, 480p, 720p or 1080p with prices, captions tick box, provider balance, Make episode, progress per shot, price so far, Stop, table of calls with totals, player, Show in Finder |

Controls change on these earlier screens, each in its own mockup: Character library, Avatar studio, Library, Image studio, Video studio, Prompt studio, Gallery, Account, Admin — Model sources, Admin — RunPod & ops, Admin — Hardware & guided setup, Admin — Model & Provider Registry and Admin — Provider.

## 3. Requirements

### Owner tests of 24 and 26 Nov 2026

- **BRD-214** — Create character makes the character's picture from its prompt. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator presses Create character on Character library, then the picture model's price shows first and the made picture becomes the character's reference.
- **BRD-215** — A character's name is the one the creator types. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator creates a character on Character library, then the name is a field they type; the prompt only suggests it.
- **BRD-216** — Multi-shot sends the character's picture as shot 1's reference and refuses without one. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator starts a multi-shot on Avatar studio, then shot 1 sends the character's picture, and a character without one is refused in plain words.
- **BRD-217** — Character Bible notes can be added, changed and deleted, and Script-assist uses them. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator adds a note in a character's Bible on Character library, then it can be edited or deleted, and Script-assist sends it.
- **BRD-218** — A script preset fills Avatar studio's script; a style preset is added to studio prompts with a removable chip. *Screen:* Library · *Mockup:* [mockup](mockups/library.html)
  - *Acceptance:* When a creator uses a Script or Style preset on Library, then the script box fills, or the style shows as a removable chip and joins the prompt.
- **BRD-219** — Avatar studio saves its script to the Library; Image and Video studio save a style. *Screen:* Library · *Mockup:* [mockup](mockups/library.html)
  - *Acceptance:* When a creator presses Save to Library on Avatar studio or Save style on Image studio, then the preset appears on Library.
- **BRD-220** — Tags are explained and the Library search finds by tag. *Screen:* Library · *Mockup:* [mockup](mockups/library.html)
  - *Acceptance:* When a creator adds a preset on Library, then the Tags box says what tags are for, and search finds the preset by a tag.
- **BRD-221** — Library tiles are tidy and a list view has Use and Edit on each row. *Screen:* Library · *Mockup:* [mockup](mockups/library.html)
  - *Acceptance:* When a creator opens Library, then no tile text overlaps, and the list view shows one row per preset with Use and Edit.
- **BRD-222** — RunPod & Ops shows no made-up figure; with nothing connected it says so and offers Connect. *Screen:* Admin — RunPod & ops · *Mockup:* [mockup](mockups/admin-ops.html)
  - *Acceptance:* When an owner with nothing connected opens RunPod & Ops, then no figure, worker state or log row shows, and each card offers Connect.
- **BRD-223** — Switch to Management lands on Hardware & Setup. *Screen:* Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When a user chooses Switch to Management on any Creator screen, then Hardware & Setup opens.
- **BRD-224** — ComfyUI has one true connected state everywhere, and Add provider pre-selects nothing. *Screen:* Admin — Model & Provider Registry · *Mockup:* [mockup](mockups/admin-registry.html)
  - *Acceptance:* When ComfyUI does not answer and an owner opens Registry & Providers, then it says Not connected as Hardware & Setup does.
- **BRD-225** — Venice pictures come without a watermark. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator makes a picture through Venice on Image studio, then the request asks for no watermark and the picture has none.
- **BRD-226** — Prompt Studio's chat shows the tokens of that chat; the top shows the month. *Screen:* Prompt studio · *Mockup:* [mockup](mockups/prompt-studio.html)
  - *Acceptance:* When a creator chats on Prompt studio, then the chat counts its own tokens and the top bar shows the month's.
- **BRD-227** — Arriving in Image or Video studio with a new prompt clears the old result. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator sends a prompt from Prompt studio to Image studio, then it opens with that prompt and no earlier result on view.
- **BRD-228** — Premium render calls HeyGen with the saved key; no tier returns a stand-in clip. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator renders on Avatar studio, then Premium uses HeyGen with the saved key, and a tier with nothing connected names what to connect.
- **BRD-229** — Avatar studio has Script, Multi-shot and Digital twin as three tabs; each fits a 1920x1080 window. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator opens each of the three tabs on Avatar studio at 1920 by 1080, then the page does not scroll.
- **BRD-230** — The tier choice filters the model list and shows only its own detail. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator picks a tier on Avatar studio, then the model list offers that tier's connected models and only that tier's detail shows.
- **BRD-231** — Avatar studio's preview follows 9:16 or 16:9. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator picks 16:9 on Avatar studio, then the preview is landscape; with 9:16 it is portrait.
- **BRD-232** — Prompt and Generate are at the top; Upscale and Restore under Export. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator opens Image studio, then the prompt is at the top with Generate under it, and Upscale and Restore are under Export.
- **BRD-233** — Results show the seed beside the picture and offer Show in Finder. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator looks at a result on Image studio, then the seed is beside the picture, no unexplained batch word shows, and Show in Finder works.
- **BRD-234** — Venice models are chosen in a searchable tick-box drop-down; only chosen ones are listed. *Screen:* Admin — Provider · *Mockup:* [mockup](mockups/admin-provider.html)
  - *Acceptance:* When an owner ticks models in the searchable drop-down on Admin — Provider, then only chosen models are listed below, each with Remove.
- **BRD-235** — The text model card says what it is for and where its list comes from. *Screen:* Admin — Model & Provider Registry · *Mockup:* [mockup](mockups/admin-registry.html)
  - *Acceptance:* When an owner reads the text model card on Registry & Providers, then one line says its use and source, or which provider to connect.
- **BRD-236** — Prompt studio's text-only or image-attach label follows the chosen model. *Screen:* Prompt studio · *Mockup:* [mockup](mockups/prompt-studio.html)
  - *Acceptance:* When a creator picks a model on Prompt studio, then the label beside it says whether that model takes a picture.
- **BRD-237** — Every drop-down is the library's own, its text the size of the rest of the screen. *Screen:* Video studio · *Mockup:* [mockup](mockups/video-studio.html)
  - *Acceptance:* When a user opens a drop-down on Video studio or any screen, then it is the app's own list with no text under 13 px.
- **BRD-238** — Switch and Sign out live in the user menu, not the side menu. *Screen:* Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When a user opens the menu under their name on Hardware & Setup, then Switch is above Account and Sign out; the side menu has neither.
- **BRD-239** — Compare pictures across two to four models, blind, rated, then revealed and kept. *Screen:* Compare pictures · *Mockup:* [mockup](mockups/compare-pictures.html)
  - *Acceptance:* When a creator rates every blind result A to D on Compare pictures, then model names, prices and times show and the comparison is kept.
- **BRD-240** — Compare video across models with the total price confirmed before sending. *Screen:* Compare video · *Mockup:* [mockup](mockups/compare-video.html)
  - *Acceptance:* When a creator starts a comparison on Compare video, then the total price is confirmed before anything is sent, and results are blind until rated.

### Owner test of 28 Nov 2026 (run of 29 Nov)

Source: `docs/Owner-Fix-Run-2026-11-29.md` and `docs/screenshots/Nov-28-Run/RunIssues.txt`; the owner's four changes to point 14 of 29 Nov (horizontal by default, voice in, resume, proof) are folded in.

- **BRD-241** — Render shows the clip it made on the screen, or says in plain words what is missing; no success message without a clip. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator presses Render on Avatar studio, then the made clip plays in the preview, or a plain message says what is missing and no success message shows.
- **BRD-242** — Export writes the clip to a file and shows where. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator presses Export MP4 on Avatar studio, then an MP4 file is written to the Movies folder and the message names it with Show in Finder.
- **BRD-243** — Multi-shot shows progress per shot that the eye catches and plays the joined video on the same screen with its size, length and file size. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator starts a multi-shot on Avatar studio, then each shot shows its own moving progress, and when done the joined video plays there with its pixels, length and file size.
- **BRD-244** — Multi-shot offers 480p, 720p or 1080p before starting, with the price of each. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator opens Quality in Multi-shot on Avatar studio, then 480p, 720p and 1080p are offered, each with its price.
- **BRD-245** — Arriving in Image studio with a style preset shows no earlier picture. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator uses a style preset that opens Image studio, then no earlier picture is shown.
- **BRD-246** — The style words reach the model, and a result says which style it was made with. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator makes a picture with a style on Image studio, then the prompt sent carries the style words and the result names the style.
- **BRD-247** — A provider page opens at once from what is known and refreshes its model list behind. *Screen:* Admin — Provider · *Mockup:* [mockup](mockups/admin-provider.html)
  - *Acceptance:* When a creator opens the Venice provider page, then it shows within a second from the saved list and refreshes the list without blocking.
- **BRD-248** — Characters, presets, Gallery items and saved comparisons can be deleted with one confirmation, files included. *Screen:* Gallery · *Mockup:* [mockup](mockups/gallery.html)
  - *Acceptance:* When a creator presses Delete and confirms on a character, preset, Gallery item or saved comparison, then it and its files are gone from the disk.
- **BRD-249** — Account shows how much disk the library uses. *Screen:* Account · *Mockup:* [mockup](mockups/account.html)
  - *Acceptance:* When a creator opens Account, then the size of their library on disk is shown.
- **BRD-250** — Prompt studio attaches a picture from the Mac and sends it with the message to a model that takes pictures; with a text-only model the button is off and says why. *Screen:* Prompt studio · *Mockup:* [mockup](mockups/prompt-studio.html)
  - *Acceptance:* When a creator attaches a picture in Prompt studio with a picture-taking model, then the picture shows in the chat and is sent; with a text-only model the button is off with the reason.
- **BRD-251** — Everywhere a tier is chosen there are two: Local (the ComfyUI on this Mac) and Paid (any connected paid service, with its models); no tier is tied to one company. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator chooses a tier anywhere, then the choices are Local and Paid only, and Paid lists the models of every connected paid service.
- **BRD-252** — The provider tile has a Manage models button, Disconnect, the chosen models under "Connected models", and no idle sub-line. *Screen:* Admin — Model & Provider Registry · *Mockup:* [mockup](mockups/admin-registry.html)
  - *Acceptance:* When a creator looks at a connected provider's tile on Registry & Providers, then it shows Manage models, Disconnect and a "Connected models" list.
- **BRD-253** — A character tile carries Regenerate (with a model to pick), Bible and Delete; a click on the tile opens nothing by itself. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator looks at a character tile on Character library, then Regenerate, Bible and Delete are buttons, and a click elsewhere on the tile opens nothing.
- **BRD-254** — New character's picture model is chosen by the creator, starting from the one used last. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator opens New character on Character library, then the picture model list starts on the model they used last.
- **BRD-255** — The Bible says what "Add a note" is for beside editing a note. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator opens a character's Bible on Character library, then a line says that each note is one fact Script-assist sends, added as a new note or changed in place.
- **BRD-256** — Edited and upscaled Venice pictures come without a watermark, or the app says what it does instead. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator edits or upscales a picture on Venice in Image studio, then the request asks for no watermark, and the guide states the result.
- **BRD-257** — The digital twin is walked end to end with one real clip and the consent step. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator makes a digital twin from a clip with consent on Avatar studio, then a twin clip is made on Venice, or a plain message says what the clip lacks.
- **BRD-258** — Model Sources, Model Library, ComfyUI models and RunPod each say what they are for and what they need. *Screen:* Admin — Model sources · *Mockup:* [mockup](mockups/admin-sources.html)
  - *Acceptance:* When a creator opens Model Sources, Model Library, ComfyUI models or RunPod, then two lines say what the page is for and what it needs to work.
- **BRD-259** — Episodes reads one Lekhak episode file (JSON or text) or a folder of them. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator picks a Lekhak file or folder on Episodes, then its parts, shots and characters are read and listed, with any fault in plain words.
- **BRD-260** — Make episode keeps each character the same: one reference picture per character from its look, made once and reused. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator presses Make episode on Episodes, then one picture per character is made once and sent with every shot that character is in.
- **BRD-261** — Every shot is made at its Seconds with its Spoken line as the shot's speech, in the multi-shot form, so the video has voice. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator presses Make episode on Episodes, then each shot's prompt carries its timing and its Spoken line as speech, and the clip comes back with sound.
- **BRD-262** — Make episode offers Horizontal 1920 by 1080 (the default) or Vertical 1080 by 1920. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator opens Episodes, then Horizontal is chosen, Vertical can be chosen, and the MP4 has that size.
- **BRD-263** — The shots are joined with the hook at the start and the closing line at the end into one MP4 with a title and description text file beside it; captions are a tick box, off by default. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode finishes on Episodes, then one MP4 and one text file are written to the Movies folder, with captions only when the box was ticked.
- **BRD-264** — While it works, each shot shows its progress, the price so far shows, and Stop stops it. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode is being made on Episodes, then each shot has a progress line, the price so far is shown, and Stop ends the run after the shot in flight.
- **BRD-265** — A failed shot is tried once more, then skipped with a note; the episode still finishes. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a shot fails twice on Episodes, then it is skipped with a note and the episode still joins.
- **BRD-266** — A stopped run carries on from the last finished shot when Make episode is pressed again; no finished shot is made or paid for twice. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator presses Make episode again after a stop, an error or the money limit on Episodes, then only the unfinished shots are sent.
- **BRD-267** — When done, the video plays on the screen with Show in Finder, its size, length and cost; a folder of parts is made one after another. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode finishes on Episodes, then it plays there with Show in Finder, pixels, length and cost, and the next part of a folder starts by itself.
- **BRD-268** — "Local" uses the ComfyUI on this Mac when one is running; otherwise the paid service chosen. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator picks Local on Episodes and no ComfyUI answers, then the screen says so and offers the paid models instead.

### Owner brief of 30 Nov 2026: the record of every call, and the provider's balance

- **BRD-269** — Every call to a model (picture, video, voice or chat; paid or Local) records the price shown before sending, the price paid (0 for Local), the moment the request was sent, the moment the answer came, and the time taken. *Screen:* Projects · *Mockup:* [mockup](mockups/projects.html)
  - *Acceptance:* When any call to a model ends on Projects, then its record holds price shown, price paid (0 for Local), sent and received moments and time taken.
- **BRD-270** — Projects run details and Gallery details show those five, with the clip's length named "Clip length", not "Duration". *Screen:* Gallery · *Mockup:* [mockup](mockups/gallery.html)
  - *Acceptance:* When a creator opens details on Gallery or Projects, then price shown, price paid, sent, received and time taken show, and the clip's length reads "Clip length".
- **BRD-271** — Episodes shows the five for every call while it works, and at the end a table of every call with the totals (money, time from the first request to the finished file, the longest call); the same table is written beside the MP4 as a .csv, and the file names carry the resolution. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode finishes on Episodes, then a table of every call with totals shows, and a .csv of it sits beside the MP4; names carry the resolution.
- **BRD-272** — Where a provider gives its balance (Venice does), the balance is read before and after every paid call and kept in the call's record, with the difference beside the price paid. *Screen:* Projects · *Mockup:* [mockup](mockups/projects.html)
  - *Acceptance:* When a paid call on Venice ends, then its record holds the balance before and after, and run details show the difference beside the price paid.
- **BRD-273** — Registry & Providers shows the provider's current balance on its tile, or "not given by the provider", never a zero. *Screen:* Admin — Model & Provider Registry · *Mockup:* [mockup](mockups/admin-registry.html)
  - *Acceptance:* When a creator opens the provider tiles on Registry & Providers, then Venice shows its balance with its parts, and others say "not given by the provider".
- **BRD-274** — Every screen that shows a price before sending also shows the provider's current balance, and the Episodes table and .csv carry the balance. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator sees a price before sending on a studio, Compare, Character library or Episodes, then the provider's balance is shown beside it.
- **BRD-275** — A call whose price is above the provider's balance is not sent; the screen says in plain words how much is missing; a long run pauses there and carries on when Make episode is pressed again. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a call's price is above the balance on Episodes, then nothing is sent, the missing amount is shown, and the next press carries the run on.
- **BRD-276** — Make episode offers 480p, 720p or 1080p with the price of each, before starting. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator opens Episodes with a file read, then 480p, 720p and 1080p are offered, each with its price, and the clips are asked at the chosen one.

## 4. Non-functional requirements

None new; phase 3's apply.

## 5. Development status

Written by the status gate after every build, verify and handoff; not by hand.

**Snapshot as of 2026-11-30.** Live per-requirement status: `PROJECT-STATUS.md` and the Requirements Status table in `docs/TrStudio-P4-Checklist.md`.

| Screen | Requirements | Verified | Open | Status |
|---|---|---|---|---|
| Character library | 6 | 6 | 0 | Done |
| Avatar studio | 11 | 8 | 3 | Partial |
| Library | 4 | 3 | 1 | Partial |
| Admin — RunPod & ops | 1 | 1 | 0 | Done |
| Admin — Hardware & guided setup | 2 | 2 | 0 | Done |
| Admin — Model & Provider Registry | 3 | 3 | 0 | Done |
| Image studio | 7 | 6 | 1 | Partial |
| Prompt studio | 3 | 2 | 1 | Partial |
| Admin — Provider | 2 | 2 | 0 | Done |
| Video studio | 1 | 1 | 0 | Done |
| Compare pictures | 1 | 1 | 0 | Done |
| Compare video | 1 | 1 | 0 | Done |
| Gallery | 1 | 1 | 0 | Done |
| Account | 1 | 1 | 0 | Done |
| Admin — Model sources | 1 | 1 | 0 | Done |
| Episodes | 10 | 10 | 0 | Done |

## 6. Where the rest lives

Phase 1: [BRD](TrStudio-BRD.md). Phase 2: [BRD](TrStudio-P2-BRD.md). Phase 3: [BRD](TrStudio-P3-BRD.md). Architecture: [TrStudio-Architecture.md](TrStudio-Architecture.md).
