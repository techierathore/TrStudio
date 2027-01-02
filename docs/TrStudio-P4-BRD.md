# TrStudio — Business Requirements — Phase 4: The owner's tests of 24 and 26 November

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Medium |
| Phase | 4 of 6 |
| Status | Draft |
| Date | 2026-11-27 |

## 1. Summary

Phase 4 holds what the owner asked for after testing the Mac app on 24 and 26 Nov 2026 (screenshots in `docs/screenshots/Nov-24-Run/` and `docs/screenshots/Nov-26-Run/`). Phase 3 was already at its size limit, so these items are a phase of their own. A character gets a real picture, and multi-shot uses it. Presets do what they say. Screens show no made-up figure. Avatar studio becomes three tabs. Drop-downs are drawn by the app, not by macOS. Two new screens compare pictures and video across models, blind. The owner's family-reel brief of 9 Dec 2026 adds people together in one shot, characters from photos, music, a second language and an episode made at night without the screen (BRD-301 to BRD-313). The server and RunPod requirements (BRD-314 to BRD-333) are in [phase 6](TrStudio-P6-BRD.md).

## 2. Screens and flow

Three new screens: Compare pictures, Compare video and (run of 29 Nov) Episodes. The others are phase 1 and phase 3 screens whose controls change. The brief of 4 Dec adds no screen: MiniMax H3 was a card on Hardware & Setup (removed 23 Dec 2026: every film shot is made in ComfyUI on this Mac), its choices are on Episodes, and the full look is on Character library. The brief of 9 Dec adds no screen: Make from photo and the voice sample are on Character library, music and languages on Episodes, and the talking video program, the music model and the voice for each language on Hardware & Setup; the nightly command has no screen of its own, and its runs show on Episodes.

| Screen | Route | Role | Mockup | Fields |
|---|---|---|---|---|
| Compare pictures | `/compare/pictures` | Creator | [mockup](mockups/compare-pictures.html) | prompt, 2 to 4 picture models, blind results A to D, ratings 1 to 5, reveal, saved comparisons |
| Compare video | `/compare/video` | Creator | [mockup](mockups/compare-video.html) | prompt, 2 to 4 video models, total price confirm, blind results, ratings, reveal, saved comparisons |
| Episodes | `/episodes` | Creator | [mockup](mockups/episodes.html) | Lekhak file or folder, model or Local, style preset, Horizontal or Vertical, 480p, 720p or 1080p with prices, captions tick box, provider balance, Make episode, progress per shot, price so far, Stop, table of calls with totals, player, Show in Finder |

Controls change on these earlier screens, each in its own mockup: Character library, Avatar studio, Library, Image studio, Video studio, Prompt studio, Gallery, Account & spend, Admin — Model sources, Admin — RunPod & ops, Admin — Hardware & guided setup, Admin — Model & Provider Registry and Admin — Provider.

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
  - *Acceptance:* When multi-shot runs on Avatar studio, then each shot shows moving progress before the joined video plays there with dimensions, duration and file size.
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
- **BRD-249** — Account shows how much disk the library uses. *Screen:* Account & spend · *Mockup:* [mockup](mockups/account.html)
  - *Acceptance:* When a creator opens Account & spend, then the screen shows the library's disk usage.
- **BRD-250** — Prompt studio attaches a picture from the Mac and sends it with the message to a model that takes pictures; with a text-only model the button is off and says why. *Screen:* Prompt studio · *Mockup:* [mockup](mockups/prompt-studio.html)
  - *Acceptance:* When a creator attaches a picture on Prompt studio, then chat shows and sends it. Text-only models disable attachment and explain why.
- **BRD-251** — Everywhere a tier is chosen there are two: Local (the ComfyUI on this Mac) and Paid (any connected paid service, with its models); no tier is tied to one company. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator chooses a tier on Avatar studio, then only Local and Paid appear, with all connected paid services' models under Paid.
- **BRD-252** — The provider tile has a Manage models button, Disconnect, the chosen models under "Connected models", and no idle sub-line. *Screen:* Admin — Model & Provider Registry · *Mockup:* [mockup](mockups/admin-registry.html)
  - *Acceptance:* When a creator looks at a connected provider's tile on Registry & Providers, then it shows Manage models, Disconnect and a "Connected models" list.
- **BRD-253** — A character tile carries Regenerate (with a model to pick), Bible and Delete; a click on the tile opens nothing by itself. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator looks at a character tile on Character library, then Regenerate, Bible and Delete are buttons, and a click elsewhere on the tile opens nothing.
- **BRD-254** — New character's picture model is chosen by the creator, starting from the one used last. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator opens New character on Character library, then the picture model list starts on the model they used last.
- **BRD-255** — The Bible says what "Add a note" is for beside editing a note. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator opens the Bible on Character library, then help explains adding or editing one fact per note for Script-assist.
- **BRD-256** — Edited and upscaled Venice pictures come without a watermark, or the app says what it does instead. *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator edits or upscales a picture on Venice in Image studio, then the request asks for no watermark, and the guide states the result.
- **BRD-257** — The digital twin is walked end to end with one real clip and the consent step. *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator submits a clip with consent on Avatar studio, then Venice returns a digital twin clip or the app explains what's missing.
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
  - *Acceptance:* When an episode runs on Episodes, then shot progress and cost appear. Stop ends the run after the current shot.
- **BRD-265** — A failed shot is skipped with a note and the episode still finishes. A shot made on this Mac is tried once more first. A paid shot is not ordered again by itself; the creator can press Fetch the same order or Place a new paid order (changed 1 Jan 2027). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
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

### Owner brief of 1 Dec 2026: Local, for real

- **BRD-277** — Hardware & Setup connects a ComfyUI that runs on this Mac, and a workflow run on it brings its picture or clip back into TrStudio; a ComfyUI error is shown in plain words naming the step that failed. *Screen:* Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When an operator runs a workflow on local ComfyUI on Admin — Hardware & guided setup, then its picture or clip returns, and an error names the failed step.
- **BRD-278** — ComfyUI Import takes a workflow from the connected ComfyUI (one of its templates or a saved workflow, in ComfyUI's own format), lets the Operator change a model file or sampler to one this ComfyUI holds (naming the ones known to fail on a Mac: the fp8 umt5 text encoder, the uni_pc sampler), and saves it as a character-picture model, a keep-the-face picture model or the Local video model. *Screen:* Admin — ComfyUI import & debug · *Mockup:* [mockup](mockups/admin-comfy.html)
  - *Acceptance:* When an operator picks a ComfyUI workflow, swaps a model or sampler and picks Use as on Admin — ComfyUI import & debug, then it is saved as that model.
- **BRD-279** — Nothing is sent to ComfyUI while another call is working; a waiting call says so. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a second call is ready while ComfyUI is working on Episodes, then it is not sent and the screen says it is waiting for ComfyUI.
- **BRD-280** — With Local chosen, Make episode makes each character's picture once on a Local picture model, then each shot's picture from that character's picture so the face holds, then the shot's clip from the shot's picture. With a saved ComfyUI video model chosen, the character pictures come from the picture model chosen on the screen; film shots use the sheets of the film steps (BRD-351) (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator presses Make episode with Local chosen on Episodes, then each character's picture is made once, then each shot's picture from it, then its clip.
- **BRD-281** — On Local, clips are asked at 1280 x 704; a shot longer than one call is made as several calls and joined; the finished file is 1920 x 1080 as for paid runs. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode is made on Local on Episodes, then clips are asked at 1280 x 704, long shots are joined, and the file is 1920 x 1080.
- **BRD-282** — Every Local call fills the same record as a paid call: price 0, sent, received, time taken, and the memory in use at its worst moment; the Episodes table and .csv carry the memory. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a Local call ends on Episodes, then its record holds price 0, times and worst-moment memory, and the table and .csv show the memory.
- **BRD-283** — Carry-on after a stop works on Local as for paid runs: finished pictures and clips are kept and not made again. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator presses Make episode again after a stop on Local on Episodes, then finished pictures and clips are kept and only the unfinished ones are made.
- **BRD-284** — Each shot's spoken line becomes speech from an open voice model on this Mac (Local voice), one voice per character, the same through the story; Hardware & Setup connects the local voice. *Screens:* Episodes and Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/episodes.html), [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When a creator picks Local voice on Episodes, then each shot's line is spoken in its character's voice, the same through the story.

### Owner brief of 4 Dec 2026: talking shots with MiniMax H3 on this Mac

Changed 23 Dec 2026: TrStudio no longer starts MiniMax H3 as its own program. Every film shot is one ComfyUI job on this Mac. What follows about that program is the record of 4 Dec.

Source: the owner's brief of 4 Dec 2026. On 3 Dec MiniMax H3 made a talking shot of Meera on this Mac through antirez's native program `h3` (not ComfyUI): 5.9 s at 640 x 640 and at 480 x 864, 20 steps, about 13½ minutes each, 23 GB at the worst moment (`docs/TrStudio-Local-Models.md`). The program's own limits: 4 to 15 seconds a clip, 24 frames a second, frame counts of 5 + 17n, width and height multiples of 32 with at most 768 x 1344 pixels, a voice clip of 2 to 15 seconds.

- ~~BRD-286~~ (removed 2026-12-23: the outside video program is gone; film shots are made in ComfyUI on this Mac (BRD-287, ADR-072))
- **BRD-287** — A talking shot is one ComfyUI job on this Mac: FLUX.2 klein draws the shot's first picture from the sheets, and that picture and the line recorded by the Local voice go to the talkinghead node, which moves the lips and head with the words, 25 frames a second; the hands stay still. One line is spoken at a time: several speakers are cut one after the other, each in their own picture, and a voice from outside the picture is laid under a silent movement. The speaker must face the camera; a cartoon character works when its face is clear and turned to the camera (changed 23 Dec 2026: the outside video program no longer makes the shot). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode with lines is made on Episodes, then each speaker's lips and head move with the line, made in ComfyUI on this Mac.
- **BRD-288** — Episodes on Local offers 768 x 1344, 480 x 864 (both vertical) and 640 x 640 for film shots, and one shot may be picked at 768 x 1344; the choice sets the shape of the film. A shot is drawn and kept at 720 x 1280 (vertical) or 960 x 960 (square) and takes the same time whatever is picked; a finished vertical episode is 1080 x 1920, the size Shorts and Reels want (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator picks 480 x 864 on Episodes, then the finished file is vertical, 1080 x 1920.
- **BRD-289** — A spoken line longer than one shot (about 14 seconds of speech) is split into shots at its sentence breaks, each with its own voice line; a shot is never shorter than 4 seconds. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a shot's spoken line takes longer than 14 seconds on Episodes, then it is made as two or more shots, each under 15 seconds, and no words are lost.
- **BRD-290** — Before Make episode starts on film shots, the screen shows how long it will take: about 36 seconds of work for each second of film until it has been measured (Mac mini M5 Pro, 64 GB; a one-minute film takes about 40 minutes), then from the measured rate; any size choice takes the same time; while it runs, it shows which shot it is on (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator reads an episode for film shots on Episodes, then the time it will take shows, and "Shot n of m" while it runs.
- **BRD-291** — An episode starts on its first shot, never on black: the hook's words are drawn over the start of the first shot and the closing line over the end of the last, with no black card before or after. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode finishes on Episodes, then its first frame and its last frame are pictures from the shots, not black.
- **BRD-292** — A character's look comes from the story, and the creator is never asked for it: when a character is made, TrStudio works the look out from where and when the story is set and from the character's age and work, and writes it in full (region, complexion, face, hair, build, age, clothes); all of it goes into every picture and shot prompt; it can be changed on the character's screen, and nothing waits for it. *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When an episode set in Pune makes Meera, then Character library shows her full Maharashtrian look, editable, and every prompt carries it.

### Owner brief of 4 Dec 2026, evening: what the one-minute episode showed

Source: the owner watched the proof episode of 4 Dec. Lips looked wrong when the speaker was far from the camera; one person stood behind another while talking; a face changed when it had no picture of its own; the things a line spoke of were not in the picture; the Local voice said wrong words that H3 copied; and a single bad shot could only be fixed by making the whole episode again.

- **BRD-293** — Every shot with a spoken line is planned as a close-up or medium close-up of the speaker facing the camera, with the face large in the frame, and a wide shot never carries lip-synced speech. Each place opens with a wide shot of everyone there, moving slowly with no speech, and a talk between people there is cut one speaker after the other, each drawn alone in their own picture (BRD-303) (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode is planned on Episodes, then each place opens silent and wide, and in a talk each speaker is shown close, one after the other.
- **BRD-294** — When one person speaks to another, the speaker is drawn alone, close, facing the camera and looking a little off camera towards the person they speak to; never one behind the other. In a talk the speakers are cut one after the other (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When one character speaks to another on Episodes, then the shot shows the speaker alone and close, facing the camera and looking a little off it towards the other.
- **BRD-295** — Every character a shot names goes, as its own picture, to FLUX.2 klein, which draws the shot's first picture from them in order, and the words say which picture is which person ("Picture 1 is Meera, Picture 2 is Sunil"); in a speaker's own picture, picture 1 is that speaker and picture 2 is the setting, and the words say so (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a shot naming Meera and Sunil is made on Episodes, then both pictures are used in order to draw it and the words name who each picture is.
- **BRD-296** — A shot's description names the things its line speaks of (milk in the vessel, crushed ginger, the flame on the burner), and the planner keeps one hard action per shot. This direction, with the speaker close, goes to the writer before anything is drawn (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a shot's line speaks of milk and ginger on Episodes, then its description shows them, with one action in the shot.
- **BRD-297** — Each voice line is checked by speech-to-text against the script before video is made from it; a wrong line is made again, up to three tries, then shown as failed on the run card with what was heard; the same check runs on the finished shot's sound, and its result shows for each shot (what happens when a finished clip says wrong words: BRD-305, 9 Dec 2026). Speech-to-text is a local service (faster-whisper large-v3, started with the Local voice), reached at the address saved for it, or through the chosen server's TrStudio helper (changed 9 Dec 2026: no fixed address, BRD-315); Hardware & Setup's Local voice card shows whether the speech check answers. *Screens:* Episodes and Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/episodes.html), [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When a voice line has wrong words on Episodes, then it is made again up to three times, then shown failed with what was heard.
- **BRD-298** — Make one shot again: on the episode's run card the creator picks any shot, writes what was wrong, and makes only that shot again (the note leads that shot's pictures); the episode file is put together again without re-making the other shots (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator writes what was wrong in shot 8 and presses Make this shot again on Episodes, then only shot 8 is remade and joined.
- **BRD-299** — Draft, then final: an episode with film shots is first made with 480 x 864 picked; "Make final" makes every shot again with 768 x 1344 picked and the same pictures, voices and descriptions, shows the time estimate from the measured rate before it starts, and can be stopped and continued; the finished file is 1080 x 1920 either way. Both choices draw the shot at the same size and take the same time (BRD-288) (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator presses Make final on a draft on Episodes, then the estimate shows and every shot is made again into 1080 x 1920.

### Owner brief of 9 Dec 2026: family reels on Local

Source: the owner's brief of 9 Dec 2026. Outside TrStudio, the owner made a one-minute family cartoon reel on the Mac mini to find a method that works. The method is written up in `~/MyCode/MyAiChats/1-Projects/Family-Cartoon/How-a-reel-is-made.md` and proved by the scripts in `~/FamilyCartoon/tools` (`reel-from-story.py`, `characters.py`, `music.py`, `add-music.sh`); the story file is `~/FamilyCartoon/reel-01/story.json`. The family's photos, voices and clips stay in `~/FamilyCartoon` and are never copied into this repository. Measured on 9 Dec: two faces and two lines held in one 8.7 second MiniMax H3 clip at 480 x 864.

- **BRD-301** — Character library makes a character from a photo, on Local: the creator picks a picture on the Mac and presses Make from photo; a ComfyUI workflow that takes the photo as its reference (the keep-the-face picture model, BRD-278) makes a 3D cartoon picture that keeps the person's face, skin tone, age and hair; the character's written look, clothes included, is filled in and can be changed, and goes into every shot (BRD-292); the character is marked as made from a real person's photo, so the adult content mode never offers it (BRD-80). *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator presses Make from photo on Character library, then a cartoon keeping the face, skin tone and age returns, marked "from a real person's photo".
- **BRD-302** — Each character keeps a voice sample of 2 to 15 seconds, picked from the Mac or spoken by the Local voice, and it can be played on the character's screen; it is the voice the Local voice copies when it speaks that character's lines (changed 9 Dec 2026: it is no longer sent to the video program directly, BRD-303). *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator picks a 6 second voice clip for Avik on Character library, then it plays there, and Avik's lines are spoken by the Local voice in that voice.
- **BRD-303** — A shot with two or more speakers is made one line after the other in one ComfyUI job: each speaker is shown in their own picture and speaks that shot's own line, spoken by the Local voice in that character's voice; a character who only listens is not lip-moved; a voice from outside the picture is laid under a silent movement; the shot's limits are kept (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator makes a shot of Avik and Papa, each with a line, on Episodes, then one clip shows Avik speaking his line and then Papa speaking his.
- **BRD-304** — A spoken line is heard in the film as the Local voice recorded it: the line itself is the sound of its talking shot and drives the lips; a ComfyUI video model that cannot speak makes only shots without lines (changed 23 Dec 2026). *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When an episode with spoken lines is made on Local on Episodes, then every line is heard as it was recorded, in step with the speaker's lips.
- **BRD-305** — Every clip with a line is played to the speech check; when its words are wrong, the clip is made once more with another seed; when they are wrong again, the shot is left out of the episode and the run card says which shot and what was heard. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a clip says wrong words twice on Episodes, then the episode is joined without it and the run card names the shot and what was heard.
- **BRD-306** — The script file says, for each shot: the place; where each thing and each hand is ("Papa holds one open book in both hands; one tablet, on the sofa"); what each person does before speaking and whom they look at; and the lines with who says each. Episodes reads these from the Lekhak episode script file, and a file without them still opens. Before Make episode, Episodes lists every shot that lacks where the things and hands are. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator reads a script whose shots give staging and actions on Episodes, then each shot's request carries them, and a shot without staging is listed before Make episode.
- **BRD-307** — Music under the whole episode, made on Local: the ACE-Step model in ComfyUI makes one instrumental tune of the episode's length; it plays low under the whole episode and lower still while someone speaks, and fades in and out; Music is a tick box on Episodes; the tune is kept when a stopped run carries on; the ComfyUI card on Hardware & Setup says whether the ACE-Step model is there. The video program is still told to make no music of its own. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator ticks Music and makes an episode on Episodes, then a tune plays under the whole file, quieter while someone speaks, and the words stay clear.
- **BRD-308** — A second language of the same episode from the same script: each line in the script file can carry its words in more than one language; Make episode in a second language (the first is Bhojpuri beside Hindi) reuses the same characters, pictures and staging, makes the clips with that language's lines, and writes its own MP4 and text file with the language in the name. That language's lines are spoken by the voice model (the language's speech model named on Hardware & Setup, else the Local voice) and the video program is given those clips, so the lips follow them; it is proved on a Bhojpuri scene checked by the speech check with Hindi as the nearest language (changed 9 Dec 2026). A language whose lines are missing is refused with the shots that lack them. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When a creator picks Bhojpuri for a Hindi-and-Bhojpuri script on Episodes, then a second file speaks the Bhojpuri lines, with no character made again.
- **BRD-309** — The voice for a language can come from another speech model: Hardware & Setup names, for each language, which speech model speaks that language's lines (the Local voice by default, or another speech model, such as a Bhojpuri one, at the address saved for it), and the video program is given those spoken clips so the lips follow them; the speech check uses the nearest language it knows (Hindi for Bhojpuri) and the run card says so (changed 9 Dec 2026: the model speaks the lines; it no longer only supplies voice samples). *Screen:* Admin — Hardware & guided setup · *Mockup:* [mockup](mockups/admin-hardware.html)
  - *Acceptance:* When an operator sets Bhojpuri's voice to another speech model on Hardware & Setup, then a Bhojpuri episode's lines are spoken by that model.
- **BRD-310** — An episode made without the screen: one command (the installed app with an argument naming a folder of scripts) makes the next script in that folder not yet made, in name order, for a nightly job; a stopped run carries on as on the screen (finished pictures, voices and clips are kept); it refuses to start while another episode is being made; it ends with one log line and an exit code a nightly job can read; its run shows on Episodes like any other. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When the owner runs the command twice on a folder of two scripts, then both episodes are made, one per run, and both runs show on Episodes.
- **BRD-311** — An episode made by the command puts its MP4 and its text file (title and description) in Movies/TrStudio; after it succeeds, its working files (tries, voice pieces and join files) are removed, and the clips of the final cut are kept so Make this shot again (BRD-298) still works. *Screen:* Episodes · *Mockup:* [mockup](mockups/episodes.html)
  - *Acceptance:* When the owner opens a run the command finished on Episodes, then Movies/TrStudio holds its MP4 and text file, and its tries are gone.
- ~~BRD-312~~ (removed 2026-12-23: there is no talking video program to choose; every film shot is made in ComfyUI on this Mac (ADR-072))

## 4. Non-functional requirements

Phase 3's still apply, and this is added.

| Id | Area | Requirement | Measure |
|---|---|---|---|
| BRD-285 | Safety of the owner's data | The Debug app can keep its test library in a folder inside the project named by the launch arguments (TechieFlow guards of 30 Nov), so a check never writes under the owner's Library folder | When the Debug app is started with the test-library launch argument, then its library is a folder inside the project and nothing is written under the owner's Library folder. |
| BRD-300 | The installed Mac app | The Local voice and ComfyUI answer inside the sandboxed `/Applications/TrStudio.app`, with its own data and network client access (BRD-319) (changed 23 Dec 2026: the outside video program and its read-only folder are removed). | When the owner presses Test on Hardware & Setup, then the Local voice and ComfyUI answer from the installed app. |
| BRD-313 | The family's photos and voices stay on the Mac | A character made from a photo, its photo and its voice sample are sent only to Local providers on this Mac; a paid model is refused for it with a plain message | When a creator picks a paid model for a photo-made character on Episodes, then nothing is sent and the screen says why. |

## 5. Development status

Written by the status gate after every build, verify and handoff; not by hand.

**Snapshot as of 2027-01-01.** Live per-requirement status: `PROJECT-STATUS.md` and the Requirements Status table in `docs/TrStudio-P4-Checklist.md`.

| Screen | Requirements | Verified | Open | Status |
|---|---|---|---|---|
| Character library | 9 | 9 | 0 | Done |
| Avatar studio | 11 | 11 | 0 | Done |
| Library | 4 | 4 | 0 | Done |
| Admin — RunPod & ops | 1 | 1 | 0 | Done |
| Admin — Hardware & guided setup | 4 | 4 | 0 | Done |
| Admin — Model & Provider Registry | 4 | 3 | 1 | Partial |
| Image studio | 7 | 7 | 0 | Done |
| Prompt studio | 3 | 3 | 0 | Done |
| Admin — Provider | 2 | 2 | 0 | Done |
| Video studio | 1 | 1 | 0 | Done |
| Compare pictures | 1 | 1 | 0 | Done |
| Compare video | 1 | 1 | 0 | Done |
| Gallery | 2 | 2 | 0 | Done |
| Account & spend | 1 | 1 | 0 | Done |
| Admin — Model sources | 1 | 1 | 0 | Done |
| Episodes | 38 | 34 | 4 | Partial |
| Projects | 2 | 2 | 0 | Done |
| Admin — ComfyUI import & debug | 1 | 1 | 0 | Done |
| Other | 2 | 2 | 0 | Done |
| Non-functional | 3 | 2 | 1 | Partial |

## 6. Where the rest lives

Phase 1: [BRD](TrStudio-BRD.md). Phase 2: [BRD](TrStudio-P2-BRD.md). Phase 3: [BRD](TrStudio-P3-BRD.md). Architecture: [TrStudio-Architecture.md](TrStudio-Architecture.md).
