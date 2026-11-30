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
| REQ-FN-124 | Create character makes the character's picture from its prompt | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-124 NoPictureModelSaysWhatToConnectAndSendsNothing`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-124) |
| REQ-UI-135 | A character's name is the one the creator types | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-135 NameIsTypedAndPromptOnlySuggestsOne`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-135) |
| REQ-FN-125 | Multi-shot sends the character's picture as shot 1's reference and refuses without one | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-125 ShotOneCarriesTheCharacterPicture`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-125) |
| REQ-FN-126 | Character Bible notes can be added, changed and deleted, and Script-assist uses them | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-126 ScriptAssistSendsTheCharactersNotesToTheTextModel`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-126) |
| REQ-FN-127 | A script preset fills Avatar studio's script; a style preset is added to studio prompts with a removable chip | Needs re-verify | 75% | 2026-11-30 verify: checks pass, defect open — test `REQ-FN-127 StudioReadsPresetIdFromAddress`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup ⚠ UAT bug 2026-11-30: No difference to see between the picture with the style and the one without; nothing shows which style was used (evidence: owner report; kind: data-logic) | [view](#d-req-fn-127) |
| REQ-FN-128 | Avatar studio saves its script to the Library; Image and Video studio save a style | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-128 SavedStyleUsesStylePresetType`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-128) |
| REQ-UI-136 | Tags are explained and the Library search finds by tag | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-136 LibrarySearchFindsPresetByTag`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-136) |
| REQ-UI-137 | Library tiles are tidy and a list view has Use and Edit on each row | Verified | 100% | 2026-11-30 verify: not measured — no test named REQ-UI-137 ran; screen Library renders and looks right; Verified on 2026-11-27 stands, not re-measured | [view](#d-req-ui-137) |
| REQ-UI-138 | RunPod & Ops shows no made-up figure; with nothing connected it says so and offers Connect | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-138 The two test models are left out of the ops count`; Admin — RunPod & ops renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 4 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-138) |
| REQ-UI-139 | Switch to Management lands on Hardware & Setup | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-139 Switch to Management lands on Hardware and Setup`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-139) |
| REQ-FN-129 | ComfyUI has one true connected state everywhere, and Add provider pre-selects nothing | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-129 ComfyUI is Not connected on Registry and Provider`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-129) |
| REQ-FN-130 | Venice pictures come without a watermark | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-130 TextToImageRequestHidesWatermark`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-130) |
| REQ-UI-140 | Prompt Studio's chat shows the tokens of that chat; the top shows the month | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-140 ChatAndMonthTokenLabelsDiffer`; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-140) |
| REQ-UI-141 | Arriving in Image or Video studio with a new prompt clears the old result | Needs re-verify | 75% | 2026-11-30 verify: checks pass, defect open — test `REQ-UI-141 NewPromptArrivalClearsOldResult(aUri: "http://loc`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup ⚠ UAT bug 2026-11-30: A style preset opened Image Studio with the character's earlier picture on it (evidence: docs/screenshots/Nov-28-Run/Image-Studio-FromStylePreset.png; kind: data-logic) | [view](#d-req-ui-141) |
| REQ-FN-131 | Premium render calls HeyGen with the saved key; no tier returns a stand-in clip | Needs re-verify | 75% | 2026-11-30 verify: checks pass, defect open — test `REQ-FN-131 A configured closed-API key still returns no stan`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup ⚠ UAT bug 2026-11-30: Render said Talking-head clip rendered and the preview showed nothing; Export said Exported and wrote no file (evidence: docs/screenshots/Nov-28-Run/Avatar-Studio-Render-NotWorking.png; kind: render-empty) | [view](#d-req-fn-131) |
| REQ-UI-142 | Avatar studio has Script, Multi-shot and Digital twin as three tabs; each fits a 1920x1080 window | Verified | 100% | 2026-11-30 verify: not measured — no test named REQ-UI-142 ran; screen Avatar studio renders and looks right; Verified on 2026-11-27 stands, not re-measured | [view](#d-req-ui-142) |
| REQ-UI-143 | The tier choice filters the model list and shows only its own detail | Needs re-verify | 75% | 2026-11-30 verify: checks pass, defect open — test `REQ-UI-143 TierChangeChangesTheModelList`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup ⚠ UAT bug 2026-11-30: Render tier still reads Fast, High, Premium instead of Local and Paid (decided 27 Nov) (evidence: docs/screenshots/Nov-28-Run/Avatar-Studio-Frm-Preset.png; kind: data-logic) | [view](#d-req-ui-143) |
| REQ-UI-144 | Avatar studio's preview follows 9:16 or 16:9 | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-144 PreviewFollowsTheAspectChoice`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-144) |
| REQ-UI-145 | Prompt and Generate are at the top; Upscale and Restore under Export | Verified | 100% | 2026-11-30 verify: not measured — no test named REQ-UI-145 ran; screen Image studio renders and looks right; Verified on 2026-11-27 stands, not re-measured | [view](#d-req-ui-145) |
| REQ-UI-146 | Results show the seed beside the picture and offer Show in Finder | Verified | 100% | 2026-11-30 verify: not measured — no test named REQ-UI-146 ran; screen Image studio renders and looks right; Verified on 2026-11-27 stands, not re-measured | [view](#d-req-ui-146) |
| REQ-UI-147 | Venice models are chosen in a searchable tick-box drop-down; only chosen ones are listed | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-147 Venice models are chosen in a searchable tick-box`; Admin — Provider renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 2 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-147) |
| REQ-UI-148 | The text model card says what it is for and where its list comes from | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-148 the text model card says what it is for and which`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-148) |
| REQ-UI-149 | Prompt studio's text-only or image-attach label follows the chosen model | Needs re-verify | 75% | 2026-11-30 verify: checks pass, defect open — test `REQ-UI-149 ExistingVeniceTextRowGetsPictureFlagAfterFetch`; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/… ⚠ UAT bug 2026-11-30: Prompt Studio attach button does not work with Gemma 4 (takes pictures) (evidence: owner report; kind: data-logic) | [view](#d-req-ui-149) |
| REQ-UI-150 | Every drop-down is the library's own, its text the size of the rest of the screen | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-150 the Admin pages, Voice studio and Compare use the`; Video studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-150) |
| REQ-UI-151 | Switch and Sign out live in the user menu, not the side menu | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-151 Switch and Sign out live in the user menu, not th`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-151) |
| REQ-FN-132 | Compare pictures across two to four models, blind, rated, then revealed and kept | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-132 a failed result shows the provider's reason and i`; Compare pictures renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-132) |
| REQ-FN-133 | Compare video across models with the total price confirmed before sending | Verified | 100% | 2026-11-30 verify: not measured — mockup comparison of Compare video not measured: still loading after 50 s: the screen shows "Loading…" (--render-wait <ms> waits longer); Verified on 2026-11-27 stands, not re-measured | [view](#d-req-fn-133) |
| REQ-UI-152 | Render shows the clip it made on the screen, or says in plain words what is missing; no success message without a clip | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-152 a finished job with no video asset finds no clip,`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-152) |
| REQ-UI-153 | Export writes the clip to a file and shows where | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-153 a test library exports inside its own Exports fol`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-153) |
| REQ-UI-154 | Multi-shot shows progress per shot that the eye catches and plays the joined video on the same screen with its size, length and file size | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-154 the joiner's length is stored with the asset and `; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-154) |
| REQ-FN-134 | Multi-shot offers 480p, 720p or 1080p before starting, with the price of each | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-134 the quality list offers 480p, 720p and 1080p, eac`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-134) |
| REQ-UI-155 | Arriving in Image studio with a style preset shows no earlier picture | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-155 PresetArrivalShowsNoEarlierPicture(aUri: "http://`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-155) |
| REQ-FN-135 | The style words reach the model, and a result says which style it was made with | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-135 StyleWordsReachVeniceImageRequest`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-135) |
| REQ-UI-156 | A provider page opens at once from what is known and refreshes its model list behind | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-156 ProviderPageShowsStoredModelsBeforeSlowFetch`; Admin — Provider renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 2 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-156) |
| REQ-FN-136 | Characters, presets, Gallery items and saved comparisons can be deleted with one confirmation, files included | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-136 DeleteComparisonOfAnotherUserChangesNothing`; Gallery renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-136) |
| REQ-UI-157 | Account shows how much disk the library uses | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-157 LibraryUseLabelReadsInMegabytes`; Account & spend renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 6 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-157) |
| REQ-UI-158 | Prompt studio attaches a picture from the Mac and sends it with the message to a model that takes pictures; with a text-only model the button is off and says why | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-158 AttachMediaTypeAcceptsThreeKinds(aName: "a.JPG", `; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-158) |
| REQ-UI-159 | Everywhere a tier is chosen there are two: Local (the ComfyUI on this Mac) and Paid (any connected paid service, with its models); no tier is tied to one company | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-159 LocalWithNoComfyUiSaysPlainlyWhatToDo`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-159) |
| REQ-UI-160 | The provider tile has a Manage models button, Disconnect, the chosen models under "Connected models", and no idle sub-line | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-160 ConnectedTileShowsManageDisconnectAndConnectedMod`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-160) |
| REQ-FN-137 | A character tile carries Regenerate (with a model to pick), Bible and Delete; a click on the tile opens nothing by itself | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-137 PriceLineNamesTheModelAndThePrice`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-137) |
| REQ-UI-161 | New character's picture model is chosen by the creator, starting from the one used last | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-161 ChosenPictureModelIsRememberedForTheNextCharacter`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-161) |
| REQ-FN-138 | The Bible says what "Add a note" is for beside editing a note | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-138 NoteHelpSaysWhatANoteIsFor`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-138) |
| REQ-FN-139 | Edited and upscaled Venice pictures come without a watermark, or the app says what it does instead | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-139 EditAndUpscaleBodiesCarryNoWatermarkField`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-139) |
| REQ-FN-140 | The digital twin is walked end to end with one real clip and the consent step | Implemented | 75% | 2026-11-29 run: walked end to end on Venice with consent, a picture, a 3 s clip and an 8 s voice sample of the owner; one 2 s clip made in 119 s (test REQ-FN-140 LiveDigitalTwinOfTheOwner, paid, run once, never in a verify). | [view](#d-req-fn-140) |
| REQ-UI-162 | Model Sources, Model Library, ComfyUI models and RunPod each say what they are for and what they need | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-162 ComfyPageEmptyStateAndNeeds`; Admin — Model Sources renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-162) |
| REQ-FN-141 | Episodes reads one Lekhak episode file (JSON or text) or a folder of them | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-141 PartTextIsRead`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-141) |
| REQ-FN-142 | Make episode keeps each character the same: one reference picture per character from its look, made once and reused | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-142 CharacterPictureIsReusedAndSentAsReference`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-142) |
| REQ-UI-163 | Every shot is made at its Seconds with its Spoken line as the shot's speech, in the multi-shot form, so the video has voice | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-163 ShotsArePackedIntoFewestPaidSeconds`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-163) |
| REQ-FN-143 | Make episode offers Horizontal 1920 by 1080 (the default) or Vertical 1080 by 1920 | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-143 HorizontalIsTheDefault`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-143) |
| REQ-FN-144 | The shots are joined with the hook at the start and the closing line at the end into one MP4 with a title and description text file beside it; captions are a tick box, off by default | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-144 CaptionsOnlyWhenTicked`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-144) |
| REQ-UI-164 | While it works, each shot shows its progress, the price so far shows, and Stop stops it | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-164 ScreenWordsAndPrice`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-164) |
| REQ-FN-145 | A failed shot is tried once more, then skipped with a note; the episode still finishes | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-145 FailedCallIsTriedOnceMore`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-145) |
| REQ-FN-146 | A stopped run carries on from the last finished shot when Make episode is pressed again; no finished shot is made or paid for twice | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-146 CarryOnSendsOnlyUnfinishedCalls`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-146) |
| REQ-UI-165 | When done, the video plays on the screen with Show in Finder, its size, length and cost; a folder of parts is made one after another | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-165 EpisodeIsMadeJoinedAndWritten`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-165) |
| REQ-UI-166 | "Local" uses the ComfyUI on this Mac when one is running; otherwise the paid service chosen | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-166 LocalWithoutComfyUiSaysSo`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-166) |
| REQ-UI-167 | Every call to a model (picture, video, voice or chat; paid or Local) records the price shown before sending, the price paid (0 for Local), the moment the request was sent, the moment the answer came, and the time taken | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-167 ChatCallTimingGivesTimeTaken`; Projects renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-167) |
| REQ-UI-168 | Projects run details and Gallery details show those five, with the clip's length named "Clip length", not "Duration" | Needs re-verify | 75% | 2026-11-30 verify: ⚠ render — anchored control "card-18" is not on the page on Gallery @1280 (tests/.artifacts/verify/screens/gallery-1280.png); mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-168) |
| REQ-UI-169 | Episodes shows the five for every call while it works, and at the end a table of every call with the totals (money, time from the first request to the finished file, the longest call); the same table is written beside the MP4 as a .csv, and the file names carry the resolution | Needs re-verify | 75% | 2026-11-30 verify: ⚠ mockup-parity — icon on page-episodes > div[1] > div[1] @1280: app carries an icon the mockup does not (tests/.artifacts/verify/parity.json) | [view](#d-req-ui-169) |
| REQ-FN-147 | Where a provider gives its balance (Venice does), the balance is read before and after every paid call and kept in the call's record, with the difference beside the price paid | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-FN-147 PaidCallKeepsTheBalanceBeforeAndAfter`; Projects renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-147) |
| REQ-UI-170 | Registry & Providers shows the provider's current balance on its tile, or "not given by the provider", never a zero | Verified | 100% | 2026-11-30 verify: PASS — test `REQ-UI-170 VeniceBalanceIsAddedUpAndOthersAreNotGiven`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-170) |
| REQ-UI-171 | Every screen that shows a price before sending also shows the provider's current balance, and the Episodes table and .csv carry the balance | Needs re-verify | 75% | 2026-11-30 verify: ⚠ mockup-parity — icon on page-episodes > div[1] > div[1] @1280: app carries an icon the mockup does not (tests/.artifacts/verify/parity.json) | [view](#d-req-ui-171) |
| REQ-UI-172 | A call whose price is above the provider's balance is not sent; the screen says in plain words how much is missing; a long run pauses there and carries on when Make episode is pressed again | Needs re-verify | 75% | 2026-11-30 verify: ⚠ mockup-parity — icon on page-episodes > div[1] > div[1] @1280: app carries an icon the mockup does not (tests/.artifacts/verify/parity.json) | [view](#d-req-ui-172) |
| REQ-FN-148 | Make episode offers 480p, 720p or 1080p with the price of each, before starting | Needs re-verify | 75% | 2026-11-30 verify: ⚠ mockup-parity — icon on page-episodes > div[1] > div[1] @1280: app carries an icon the mockup does not (tests/.artifacts/verify/parity.json) | [view](#d-req-fn-148) |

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

<a id="d-req-fn-137"></a>
- **REQ-FN-137** — A character tile carries Regenerate (with a model to pick), Bible and Delete; a click on the tile opens nothing by itself. *BRD:* BRD-253 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator looks at a character tile on Character library, then Regenerate, Bible and Delete are buttons, and a click elsewhere on the tile opens nothing.

<a id="d-req-ui-161"></a>
- **REQ-UI-161** — New character's picture model is chosen by the creator, starting from the one used last. *BRD:* BRD-254 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator opens New character on Character library, then the picture model list starts on the model they used last.

<a id="d-req-fn-138"></a>
- **REQ-FN-138** — The Bible says what "Add a note" is for beside editing a note. *BRD:* BRD-255 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator opens a character's Bible on Character library, then a line says that each note is one fact Script-assist sends, added as a new note or changed in place.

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

<a id="d-req-ui-152"></a>
- **REQ-UI-152** — Render shows the clip it made on the screen, or says in plain words what is missing; no success message without a clip. *BRD:* BRD-241 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator presses Render on Avatar studio, then the made clip plays in the preview, or a plain message says what is missing and no success message shows.

<a id="d-req-ui-153"></a>
- **REQ-UI-153** — Export writes the clip to a file and shows where. *BRD:* BRD-242 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator presses Export MP4 on Avatar studio, then an MP4 file is written to the Movies folder and the message names it with Show in Finder.

<a id="d-req-ui-154"></a>
- **REQ-UI-154** — Multi-shot shows progress per shot that the eye catches and plays the joined video on the same screen with its size, length and file size. *BRD:* BRD-243 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator starts a multi-shot on Avatar studio, then each shot shows its own moving progress, and when done the joined video plays there with its pixels, length and file size.

<a id="d-req-fn-134"></a>
- **REQ-FN-134** — Multi-shot offers 480p, 720p or 1080p before starting, with the price of each. *BRD:* BRD-244 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator opens Quality in Multi-shot on Avatar studio, then 480p, 720p and 1080p are offered, each with its price.

<a id="d-req-ui-159"></a>
- **REQ-UI-159** — Everywhere a tier is chosen there are two: Local (the ComfyUI on this Mac) and Paid (any connected paid service, with its models); no tier is tied to one company. *BRD:* BRD-251 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator chooses a tier anywhere, then the choices are Local and Paid only, and Paid lists the models of every connected paid service.

<a id="d-req-fn-140"></a>
- **REQ-FN-140** — The digital twin is walked end to end with one real clip and the consent step. *BRD:* BRD-257 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator makes a digital twin from a clip with consent on Avatar studio, then a twin clip is made on Venice, or a plain message says what the clip lacks.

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

<a id="d-req-ui-160"></a>
- **REQ-UI-160** — The provider tile has a Manage models button, Disconnect, the chosen models under "Connected models", and no idle sub-line. *BRD:* BRD-252 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When a creator looks at a connected provider's tile on Registry & Providers, then it shows Manage models, Disconnect and a "Connected models" list.

<a id="d-req-ui-170"></a>
- **REQ-UI-170** — Registry & Providers shows the provider's current balance on its tile, or "not given by the provider", never a zero. *BRD:* BRD-273 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When a creator opens the provider tiles on Registry & Providers, then Venice shows its balance with its parts, and others say "not given by the provider".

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

<a id="d-req-ui-155"></a>
- **REQ-UI-155** — Arriving in Image studio with a style preset shows no earlier picture. *BRD:* BRD-245 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator uses a style preset that opens Image studio, then no earlier picture is shown.

<a id="d-req-fn-135"></a>
- **REQ-FN-135** — The style words reach the model, and a result says which style it was made with. *BRD:* BRD-246 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator makes a picture with a style on Image studio, then the prompt sent carries the style words and the result names the style.

<a id="d-req-fn-139"></a>
- **REQ-FN-139** — Edited and upscaled Venice pictures come without a watermark, or the app says what it does instead. *BRD:* BRD-256 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator edits or upscales a picture on Venice in Image studio, then the request asks for no watermark, and the guide states the result.

## Page: Prompt studio

<a id="d-req-ui-140"></a>
- **REQ-UI-140** — Prompt Studio's chat shows the tokens of that chat; the top shows the month. *BRD:* BRD-226 · *Mockup:* mockups/prompt-studio.html
  - *Acceptance:* When a creator chats on Prompt studio, then the chat counts its own tokens and the top bar shows the month's.

<a id="d-req-ui-149"></a>
- **REQ-UI-149** — Prompt studio's text-only or image-attach label follows the chosen model. *BRD:* BRD-236 · *Mockup:* mockups/prompt-studio.html
  - *Acceptance:* When a creator picks a model on Prompt studio, then the label beside it says whether that model takes a picture.

<a id="d-req-ui-158"></a>
- **REQ-UI-158** — Prompt studio attaches a picture from the Mac and sends it with the message to a model that takes pictures; with a text-only model the button is off and says why. *BRD:* BRD-250 · *Mockup:* mockups/prompt-studio.html
  - *Acceptance:* When a creator attaches a picture in Prompt studio with a picture-taking model, then the picture shows in the chat and is sent; with a text-only model the button is off with the reason.

## Page: Admin — Provider

<a id="d-req-ui-147"></a>
- **REQ-UI-147** — Venice models are chosen in a searchable tick-box drop-down; only chosen ones are listed. *BRD:* BRD-234 · *Mockup:* mockups/admin-provider.html
  - *Acceptance:* When an owner ticks models in the searchable drop-down on Admin — Provider, then only chosen models are listed below, each with Remove.

<a id="d-req-ui-156"></a>
- **REQ-UI-156** — A provider page opens at once from what is known and refreshes its model list behind. *BRD:* BRD-247 · *Mockup:* mockups/admin-provider.html
  - *Acceptance:* When a creator opens the Venice provider page, then it shows within a second from the saved list and refreshes the list without blocking.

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

## Page: Gallery

<a id="d-req-fn-136"></a>
- **REQ-FN-136** — Characters, presets, Gallery items and saved comparisons can be deleted with one confirmation, files included. *BRD:* BRD-248 · *Mockup:* mockups/gallery.html
  - *Acceptance:* When a creator presses Delete and confirms on a character, preset, Gallery item or saved comparison, then it and its files are gone from the disk.

<a id="d-req-ui-168"></a>
- **REQ-UI-168** — Projects run details and Gallery details show those five, with the clip's length named "Clip length", not "Duration". *BRD:* BRD-270 · *Mockup:* mockups/gallery.html
  - *Acceptance:* When a creator opens details on Gallery or Projects, then price shown, price paid, sent, received and time taken show, and the clip's length reads "Clip length".

## Page: Account

<a id="d-req-ui-157"></a>
- **REQ-UI-157** — Account shows how much disk the library uses. *BRD:* BRD-249 · *Mockup:* mockups/account.html
  - *Acceptance:* When a creator opens Account, then the size of their library on disk is shown.

## Page: Admin — Model sources

<a id="d-req-ui-162"></a>
- **REQ-UI-162** — Model Sources, Model Library, ComfyUI models and RunPod each say what they are for and what they need. *BRD:* BRD-258 · *Mockup:* mockups/admin-sources.html
  - *Acceptance:* When a creator opens Model Sources, Model Library, ComfyUI models or RunPod, then two lines say what the page is for and what it needs to work.

## Page: Episodes (`/episodes`)

<a id="d-req-fn-141"></a>
- **REQ-FN-141** — Episodes reads one Lekhak episode file (JSON or text) or a folder of them. *BRD:* BRD-259 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator picks a Lekhak file or folder on Episodes, then its parts, shots and characters are read and listed, with any fault in plain words.

<a id="d-req-fn-142"></a>
- **REQ-FN-142** — Make episode keeps each character the same: one reference picture per character from its look, made once and reused. *BRD:* BRD-260 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator presses Make episode on Episodes, then one picture per character is made once and sent with every shot that character is in.

<a id="d-req-ui-163"></a>
- **REQ-UI-163** — Every shot is made at its Seconds with its Spoken line as the shot's speech, in the multi-shot form, so the video has voice. *BRD:* BRD-261 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator presses Make episode on Episodes, then each shot's prompt carries its timing and its Spoken line as speech, and the clip comes back with sound.

<a id="d-req-fn-143"></a>
- **REQ-FN-143** — Make episode offers Horizontal 1920 by 1080 (the default) or Vertical 1080 by 1920. *BRD:* BRD-262 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator opens Episodes, then Horizontal is chosen, Vertical can be chosen, and the MP4 has that size.

<a id="d-req-fn-144"></a>
- **REQ-FN-144** — The shots are joined with the hook at the start and the closing line at the end into one MP4 with a title and description text file beside it; captions are a tick box, off by default. *BRD:* BRD-263 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode finishes on Episodes, then one MP4 and one text file are written to the Movies folder, with captions only when the box was ticked.

<a id="d-req-ui-164"></a>
- **REQ-UI-164** — While it works, each shot shows its progress, the price so far shows, and Stop stops it. *BRD:* BRD-264 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode is being made on Episodes, then each shot has a progress line, the price so far is shown, and Stop ends the run after the shot in flight.

<a id="d-req-fn-145"></a>
- **REQ-FN-145** — A failed shot is tried once more, then skipped with a note; the episode still finishes. *BRD:* BRD-265 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a shot fails twice on Episodes, then it is skipped with a note and the episode still joins.

<a id="d-req-fn-146"></a>
- **REQ-FN-146** — A stopped run carries on from the last finished shot when Make episode is pressed again; no finished shot is made or paid for twice. *BRD:* BRD-266 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator presses Make episode again after a stop, an error or the money limit on Episodes, then only the unfinished shots are sent.

<a id="d-req-ui-165"></a>
- **REQ-UI-165** — When done, the video plays on the screen with Show in Finder, its size, length and cost; a folder of parts is made one after another. *BRD:* BRD-267 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode finishes on Episodes, then it plays there with Show in Finder, pixels, length and cost, and the next part of a folder starts by itself.

<a id="d-req-ui-166"></a>
- **REQ-UI-166** — "Local" uses the ComfyUI on this Mac when one is running; otherwise the paid service chosen. *BRD:* BRD-268 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator picks Local on Episodes and no ComfyUI answers, then the screen says so and offers the paid models instead.

<a id="d-req-ui-169"></a>
- **REQ-UI-169** — Episodes shows the five for every call while it works, and at the end a table of every call with the totals (money, time from the first request to the finished file, the longest call); the same table is written beside the MP4 as a .csv, and the file names carry the resolution. *BRD:* BRD-271 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode finishes on Episodes, then a table of every call with totals shows, and a .csv of it sits beside the MP4; names carry the resolution.

<a id="d-req-ui-171"></a>
- **REQ-UI-171** — Every screen that shows a price before sending also shows the provider's current balance, and the Episodes table and .csv carry the balance. *BRD:* BRD-274 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator sees a price before sending on a studio, Compare, Character library or Episodes, then the provider's balance is shown beside it.

<a id="d-req-ui-172"></a>
- **REQ-UI-172** — A call whose price is above the provider's balance is not sent; the screen says in plain words how much is missing; a long run pauses there and carries on when Make episode is pressed again. *BRD:* BRD-275 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a call's price is above the balance on Episodes, then nothing is sent, the missing amount is shown, and the next press carries the run on.

<a id="d-req-fn-148"></a>
- **REQ-FN-148** — Make episode offers 480p, 720p or 1080p with the price of each, before starting. *BRD:* BRD-276 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator opens Episodes with a file read, then 480p, 720p and 1080p are offered, each with its price, and the clips are asked at the chosen one.

## Page: Projects

<a id="d-req-ui-167"></a>
- **REQ-UI-167** — Every call to a model (picture, video, voice or chat; paid or Local) records the price shown before sending, the price paid (0 for Local), the moment the request was sent, the moment the answer came, and the time taken. *BRD:* BRD-269 · *Mockup:* mockups/projects.html
  - *Acceptance:* When any call to a model ends on Projects, then its record holds price shown, price paid (0 for Local), sent and received moments and time taken.

<a id="d-req-fn-147"></a>
- **REQ-FN-147** — Where a provider gives its balance (Venice does), the balance is read before and after every paid call and kept in the call's record, with the difference beside the price paid. *BRD:* BRD-272 · *Mockup:* mockups/projects.html
  - *Acceptance:* When a paid call on Venice ends, then its record holds the balance before and after, and run details show the difference beside the price paid.

