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

Two new screens, Compare pictures and Compare video. The others are phase 1 and phase 3 screens whose controls change.

| Screen | Route | Role | Mockup | Fields |
|---|---|---|---|---|
| Compare pictures | `/compare/pictures` | Creator | [mockup](mockups/compare-pictures.html) | prompt, 2 to 4 picture models, blind results A to D, ratings 1 to 5, reveal, saved comparisons |
| Compare video | `/compare/video` | Creator | [mockup](mockups/compare-video.html) | prompt, 2 to 4 video models, total price confirm, blind results, ratings, reveal, saved comparisons |

Controls change on these earlier screens, each in its own mockup: Character library, Avatar studio, Library, Image studio, Video studio, Prompt studio, Admin — RunPod & ops, Admin — Hardware & guided setup, Admin — Model & Provider Registry and Admin — Provider.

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

## 4. Non-functional requirements

None new; phase 3's apply.

## 5. Development status

Written by the status gate after every build, verify and handoff; not by hand.

**Snapshot as of 2026-11-27.** Live per-requirement status: `PROJECT-STATUS.md` and the Requirements Status table in `docs/TrStudio-P4-Checklist.md`.

| Screen | Requirements | Verified | Open | Status |
|---|---|---|---|---|
| Character library | 3 | 3 | 0 | Done |
| Avatar studio | 5 | 5 | 0 | Done |
| Library | 4 | 4 | 0 | Done |
| Admin — RunPod & ops | 1 | 1 | 0 | Done |
| Admin — Hardware & guided setup | 2 | 2 | 0 | Done |
| Admin — Model & Provider Registry | 2 | 2 | 0 | Done |
| Image studio | 4 | 4 | 0 | Done |
| Prompt studio | 2 | 2 | 0 | Done |
| Admin — Provider | 1 | 1 | 0 | Done |
| Video studio | 1 | 1 | 0 | Done |
| Compare pictures | 1 | 1 | 0 | Done |
| Compare video | 1 | 1 | 0 | Done |

## 6. Where the rest lives

Phase 1: [BRD](TrStudio-BRD.md). Phase 2: [BRD](TrStudio-P2-BRD.md). Phase 3: [BRD](TrStudio-P3-BRD.md). Architecture: [TrStudio-Architecture.md](TrStudio-Architecture.md).
