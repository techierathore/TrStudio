# TrStudio — Checklist (phase 4)

| | |
|---|---|
| App | TrStudio |
| Size | Medium |
| Phase | 4 of 4 |

## Goal

Phase 4 delivers the owner's findings of 24 and 26 Nov 2026: a character with a real picture that multi-shot uses, presets that work, no made-up figures, a tabbed Avatar studio, app-drawn drop-downs, and blind comparison of pictures and video across models. Each detail entry names its code check. Source: [phase 4 BRD](TrStudio-P4-BRD.md).

## Requirements Status

| ID | Requirement | Status | % | Remarks | Details |
|----|-------------|--------|---|---------|---------|
| REQ-FN-124 | Create character makes the character's picture from its prompt | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-124 NoPictureModelSaysWhatToConnectAndSendsNothing`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-124) |
| REQ-UI-135 | A character's name is the one the creator types | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-135 NameIsTypedAndPromptOnlySuggestsOne`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-135) |
| REQ-FN-125 | Multi-shot sends the character's picture as shot 1's reference and refuses without one | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-125 ShotOneCarriesTheCharacterPicture`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-125) |
| REQ-FN-126 | Character Bible notes can be added, changed and deleted, and Script-assist uses them | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-126 ScriptAssistSendsTheCharactersNotesToTheTextModel`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-126) |
| REQ-FN-127 | A script preset fills Avatar studio's script; a style preset is added to studio prompts with a removable chip | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-127 StudioReadsPresetIdFromAddress`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-127) |
| REQ-FN-128 | Avatar studio saves its script to the Library; Image and Video studio save a style | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-128 SavedStyleUsesStylePresetType`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-128) |
| REQ-UI-136 | Tags are explained and the Library search finds by tag | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-136 LibrarySearchFindsPresetByTag`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-136) |
| REQ-UI-137 | Library tiles are tidy and a list view has Use and Edit on each row | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-137 the Library list view shows one row per preset wi`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-137) |
| REQ-UI-138 | RunPod & Ops shows no made-up figure; with nothing connected it says so and offers Connect | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-138 The two test models are left out of the ops count`; Admin — RunPod & ops renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 4 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-138) |
| REQ-UI-139 | Switch to Management lands on Hardware & Setup | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-139 Switch to Management lands on Hardware and Setup`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-139) |
| REQ-FN-129 | ComfyUI has one true connected state everywhere, and Add provider pre-selects nothing | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-129 ComfyUI is Not connected on Registry and Provider`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-129) |
| REQ-FN-130 | Venice pictures come without a watermark | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-130 TextToImageRequestHidesWatermark`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-130) |
| REQ-UI-140 | Prompt Studio's chat shows the tokens of that chat; the top shows the month | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-140 ChatAndMonthTokenLabelsDiffer`; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-140) |
| REQ-UI-141 | Arriving in Image or Video studio with a new prompt clears the old result | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-141 NewPromptArrivalClearsOldResult(aUri: "http://loc`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-141) |
| REQ-FN-131 | Premium render calls HeyGen with the saved key; no tier returns a stand-in clip | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-131 A configured closed-API key still returns no stan`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-131) |
| REQ-UI-142 | Avatar studio has Script, Multi-shot and Digital twin as three tabs; each fits a 1920x1080 window | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-142 each Avatar studio tab fits a 1920 by 1080 window`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-142) |
| REQ-UI-143 | The tier choice filters the model list and shows only its own detail | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-143 TierChangeChangesTheModelList`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-143) |
| REQ-UI-144 | Avatar studio's preview follows 9:16 or 16:9 | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-144 PreviewFollowsTheAspectChoice`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-144) |
| REQ-UI-145 | Prompt and Generate are at the top; Upscale and Restore under Export | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-145 Image studio has the prompt at the top with Gener`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-145) |
| REQ-UI-146 | Results show the seed beside the picture and offer Show in Finder | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-146 an Image studio result shows its seed beside the `; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-146) |
| REQ-UI-147 | Venice models are chosen in a searchable tick-box drop-down; only chosen ones are listed | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-147 Venice models are chosen in a searchable tick-box`; Admin — Provider renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 2 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-147) |
| REQ-UI-148 | The text model card says what it is for and where its list comes from | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-148 the text model card says what it is for and which`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-148) |
| REQ-UI-149 | Prompt studio's text-only or image-attach label follows the chosen model | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-149 ExistingVeniceTextRowGetsPictureFlagAfterFetch`; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-149) |
| REQ-UI-150 | Every drop-down is the library's own, its text the size of the rest of the screen | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-150 the Admin pages, Voice studio and Compare use the`; Video studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-150) |
| REQ-UI-151 | Switch and Sign out live in the user menu, not the side menu | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-UI-151 Switch and Sign out live in the user menu, not th`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-151) |
| REQ-FN-132 | Compare pictures across two to four models, blind, rated, then revealed and kept | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-132 a failed result shows the provider's reason and i`; Compare pictures renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-132) |
| REQ-FN-133 | Compare video across models with the total price confirmed before sending | Verified | 100% | 2026-11-27 verify: PASS — test `REQ-FN-133 video sends nothing before the total is confirmed`; Compare video renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-133) |

**Status values:** `Not Started` · `In Progress` · `Implemented` · `Verified` · `Done (pre-existing)` · `Needs re-verify` · `PARTIAL` · `FAIL` · `Blocked` · `Owner-UAT` · `N/A`.

## Page: Character library

<a id="d-req-fn-124"></a>
- **REQ-FN-124** — Create character makes the character's picture from its prompt. *BRD:* BRD-214 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator presses Create character on Character library, then the picture model's price shows first and the made picture becomes the character's reference.

<a id="d-req-ui-135"></a>
- **REQ-UI-135** — A character's name is the one the creator types. *BRD:* BRD-215 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator creates a character on Character library, then the name is a field they type; the prompt only suggests it.

<a id="d-req-fn-126"></a>
- **REQ-FN-126** — Character Bible notes can be added, changed and deleted, and Script-assist uses them. *BRD:* BRD-217 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator adds a note in a character's Bible on Character library, then it can be edited or deleted, and Script-assist sends it.

## Page: Avatar studio

<a id="d-req-fn-125"></a>
- **REQ-FN-125** — Multi-shot sends the character's picture as shot 1's reference and refuses without one. *BRD:* BRD-216 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator starts a multi-shot on Avatar studio, then shot 1 sends the character's picture, and a character without one is refused in plain words.

<a id="d-req-fn-131"></a>
- **REQ-FN-131** — Premium render calls HeyGen with the saved key; no tier returns a stand-in clip. *BRD:* BRD-228 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator renders on Avatar studio, then Premium uses HeyGen with the saved key, and a tier with nothing connected names what to connect.

<a id="d-req-ui-142"></a>
- **REQ-UI-142** — Avatar studio has Script, Multi-shot and Digital twin as three tabs; each fits a 1920x1080 window. *BRD:* BRD-229 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator opens each of the three tabs on Avatar studio at 1920 by 1080, then the page does not scroll.

<a id="d-req-ui-143"></a>
- **REQ-UI-143** — The tier choice filters the model list and shows only its own detail. *BRD:* BRD-230 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator picks a tier on Avatar studio, then the model list offers that tier's connected models and only that tier's detail shows.

<a id="d-req-ui-144"></a>
- **REQ-UI-144** — Avatar studio's preview follows 9:16 or 16:9. *BRD:* BRD-231 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator picks 16:9 on Avatar studio, then the preview is landscape; with 9:16 it is portrait.

## Page: Library

<a id="d-req-fn-127"></a>
- **REQ-FN-127** — A script preset fills Avatar studio's script; a style preset is added to studio prompts with a removable chip. *BRD:* BRD-218 · *Mockup:* mockups/library.html
  - *Acceptance:* When a creator uses a Script or Style preset on Library, then the script box fills, or the style shows as a removable chip and joins the prompt.

<a id="d-req-fn-128"></a>
- **REQ-FN-128** — Avatar studio saves its script to the Library; Image and Video studio save a style. *BRD:* BRD-219 · *Mockup:* mockups/library.html
  - *Acceptance:* When a creator presses Save to Library on Avatar studio or Save style on Image studio, then the preset appears on Library.

<a id="d-req-ui-136"></a>
- **REQ-UI-136** — Tags are explained and the Library search finds by tag. *BRD:* BRD-220 · *Mockup:* mockups/library.html
  - *Acceptance:* When a creator adds a preset on Library, then the Tags box says what tags are for, and search finds the preset by a tag.

<a id="d-req-ui-137"></a>
- **REQ-UI-137** — Library tiles are tidy and a list view has Use and Edit on each row. *BRD:* BRD-221 · *Mockup:* mockups/library.html
  - *Acceptance:* When a creator opens Library, then no tile text overlaps, and the list view shows one row per preset with Use and Edit.

## Page: Admin — RunPod & ops

<a id="d-req-ui-138"></a>
- **REQ-UI-138** — RunPod & Ops shows no made-up figure; with nothing connected it says so and offers Connect. *BRD:* BRD-222 · *Mockup:* mockups/admin-ops.html
  - *Acceptance:* When an owner with nothing connected opens RunPod & Ops, then no figure, worker state or log row shows, and each card offers Connect.

## Page: Admin — Hardware & guided setup

<a id="d-req-ui-139"></a>
- **REQ-UI-139** — Switch to Management lands on Hardware & Setup. *BRD:* BRD-223 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When a user chooses Switch to Management on any Creator screen, then Hardware & Setup opens.

<a id="d-req-ui-151"></a>
- **REQ-UI-151** — Switch and Sign out live in the user menu, not the side menu. *BRD:* BRD-238 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When a user opens the menu under their name on Hardware & Setup, then Switch is above Account and Sign out; the side menu has neither.

## Page: Admin — Model & Provider Registry

<a id="d-req-fn-129"></a>
- **REQ-FN-129** — ComfyUI has one true connected state everywhere, and Add provider pre-selects nothing. *BRD:* BRD-224 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When ComfyUI does not answer and an owner opens Registry & Providers, then it says Not connected as Hardware & Setup does.

<a id="d-req-ui-148"></a>
- **REQ-UI-148** — The text model card says what it is for and where its list comes from. *BRD:* BRD-235 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an owner reads the text model card on Registry & Providers, then one line says its use and source, or which provider to connect.

## Page: Image studio

<a id="d-req-fn-130"></a>
- **REQ-FN-130** — Venice pictures come without a watermark. *BRD:* BRD-225 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator makes a picture through Venice on Image studio, then the request asks for no watermark and the picture has none.

<a id="d-req-ui-141"></a>
- **REQ-UI-141** — Arriving in Image or Video studio with a new prompt clears the old result. *BRD:* BRD-227 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator sends a prompt from Prompt studio to Image studio, then it opens with that prompt and no earlier result on view.

<a id="d-req-ui-145"></a>
- **REQ-UI-145** — Prompt and Generate are at the top; Upscale and Restore under Export. *BRD:* BRD-232 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator opens Image studio, then the prompt is at the top with Generate under it, and Upscale and Restore are under Export.

<a id="d-req-ui-146"></a>
- **REQ-UI-146** — Results show the seed beside the picture and offer Show in Finder. *BRD:* BRD-233 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator looks at a result on Image studio, then the seed is beside the picture, no unexplained batch word shows, and Show in Finder works.

## Page: Prompt studio

<a id="d-req-ui-140"></a>
- **REQ-UI-140** — Prompt Studio's chat shows the tokens of that chat; the top shows the month. *BRD:* BRD-226 · *Mockup:* mockups/prompt-studio.html
  - *Acceptance:* When a creator chats on Prompt studio, then the chat counts its own tokens and the top bar shows the month's.

<a id="d-req-ui-149"></a>
- **REQ-UI-149** — Prompt studio's text-only or image-attach label follows the chosen model. *BRD:* BRD-236 · *Mockup:* mockups/prompt-studio.html
  - *Acceptance:* When a creator picks a model on Prompt studio, then the label beside it says whether that model takes a picture.

## Page: Admin — Provider

<a id="d-req-ui-147"></a>
- **REQ-UI-147** — Venice models are chosen in a searchable tick-box drop-down; only chosen ones are listed. *BRD:* BRD-234 · *Mockup:* mockups/admin-provider.html
  - *Acceptance:* When an owner ticks models in the searchable drop-down on Admin — Provider, then only chosen models are listed below, each with Remove.

## Page: Video studio

<a id="d-req-ui-150"></a>
- **REQ-UI-150** — Every drop-down is the library's own, its text the size of the rest of the screen. *BRD:* BRD-237 · *Mockup:* mockups/video-studio.html
  - *Acceptance:* When a user opens a drop-down on Video studio or any screen, then it is the app's own list with no text under 13 px.

## Page: Compare pictures

<a id="d-req-fn-132"></a>
- **REQ-FN-132** — Compare pictures across two to four models, blind, rated, then revealed and kept. *BRD:* BRD-239 · *Mockup:* mockups/compare-pictures.html
  - *Acceptance:* When a creator rates every blind result A to D on Compare pictures, then model names, prices and times show and the comparison is kept.

## Page: Compare video

<a id="d-req-fn-133"></a>
- **REQ-FN-133** — Compare video across models with the total price confirmed before sending. *BRD:* BRD-240 · *Mockup:* mockups/compare-video.html
  - *Acceptance:* When a creator starts a comparison on Compare video, then the total price is confirmed before anything is sent, and results are blind until rated.
