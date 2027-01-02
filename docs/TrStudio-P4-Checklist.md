# TrStudio — Checklist (phase 4)

| | |
|---|---|
| App | TrStudio |
| Size | Medium |
| Phase | 4 of 6 |

## Goal

Phase 4 delivers the owner's findings of 24 and 26 Nov 2026: a character with a real picture that multi-shot uses, presets that work, no made-up figures, a tabbed Avatar studio, app-drawn drop-downs, and blind comparison of pictures and video across models. Each detail entry names its code check. Source: [phase 4 BRD](TrStudio-P4-BRD.md).

## Requirements Status

| ID | Requirement | Status | % | Remarks | Details |
|----|-------------|--------|---|---------|---------|
| REQ-FN-124 | Create character makes the character's picture from its prompt | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-124 NoPictureModelSaysWhatToConnectAndSendsNothing`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-124) |
| REQ-UI-135 | A character's name is the one the creator types | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-135 NameIsTypedAndPromptOnlySuggestsOne`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-135) |
| REQ-FN-125 | Multi-shot sends the character's picture as shot 1's reference and refuses without one | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-125 ShotOneCarriesTheCharacterPicture`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-125) |
| REQ-FN-126 | Character Bible notes can be added, changed and deleted, and Script-assist uses them | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-126 ScriptAssistSendsTheCharactersNotesToTheTextModel`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-126) |
| REQ-FN-127 | A script preset fills Avatar studio's script; a style preset is added to studio prompts with a removable chip | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-127 StudioReadsPresetIdFromAddress`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-127) |
| REQ-FN-128 | Avatar studio saves its script to the Library; Image and Video studio save a style | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-128 SavedStyleUsesStylePresetType`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-128) |
| REQ-UI-136 | Tags are explained and the Library search finds by tag | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-136 LibrarySearchFindsPresetByTag`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-136) |
| REQ-UI-137 | Library tiles are tidy and a list view has Use and Edit on each row | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-137 the Library list view shows one row per preset wi`; Library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-137) |
| REQ-UI-138 | RunPod & Ops shows no made-up figure; with nothing connected it says so and offers Connect | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-138 The two test models are left out of the ops count`; Admin — RunPod & ops renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 4 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-138) |
| REQ-UI-139 | Switch to Management lands on Hardware & Setup | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-139 Switch to Management lands on Hardware and Setup`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-139) |
| REQ-FN-129 | ComfyUI has one true connected state everywhere, and Add provider pre-selects nothing | Needs re-verify | 75% | 2026-12-23 verify: checks pass, defect open — test `REQ-FN-129 ComfyUI is Not connected on Registry and Provider`; Admin — Model & Provider Registry renders and looks right @1280/390 in light… ⚠ UAT bug 2026-12-11: The cable server answered and listed its models but the card still says Not connected, while Registry and Providers shows ComfyUI Connected with the home address… | [view](#d-req-fn-129) |
| REQ-FN-130 | Venice pictures come without a watermark | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-130 TextToImageRequestHidesWatermark`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-130) |
| REQ-UI-140 | Prompt Studio's chat shows the tokens of that chat; the top shows the month | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-140 ChatAndMonthTokenLabelsDiffer`; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-140) |
| REQ-UI-141 | Arriving in Image or Video studio with a new prompt clears the old result | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-141 NewPromptArrivalClearsOldResult(aUri: "http://loc`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-141) |
| REQ-FN-131 | Premium render calls HeyGen with the saved key; no tier returns a stand-in clip | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-131 A configured closed-API key still returns no stan`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-131) |
| REQ-UI-142 | Avatar studio has Script, Multi-shot and Digital twin as three tabs; each fits a 1920x1080 window | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-142 each Avatar studio tab fits a 1920 by 1080 window`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-142) |
| REQ-UI-143 | The tier choice filters the model list and shows only its own detail | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-143 PriceIsAskedOnlyWhenTheButtonCallsTheQuote`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-143) |
| REQ-UI-144 | Avatar studio's preview follows 9:16 or 16:9 | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-144 PreviewFollowsTheAspectChoice`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-144) |
| REQ-UI-145 | Prompt and Generate are at the top; Upscale and Restore under Export | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-145 Image studio has the prompt at the top with Gener`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-145) |
| REQ-UI-146 | Results show the seed beside the picture and offer Show in Finder | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-146 an Image studio result shows its seed beside the `; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-146) |
| REQ-UI-147 | Venice models are chosen in a searchable tick-box drop-down; only chosen ones are listed | Verified | 100% | 2026-12-10 verify: not measured — test passed but screen Admin — Provider was not driven: its route /admin/registry/provider/{provider} needs --route-value provider=<id>; Verified on 2026-11-30 stands, not re-measured; mockup-parity: 2 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-147) |
| REQ-UI-148 | The text model card says what it is for and where its list comes from | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-148 the text model card says what it is for and which`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-148) |
| REQ-UI-149 | Prompt studio's text-only or image-attach label follows the chosen model | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-149 ExistingVeniceTextRowGetsPictureFlagAfterFetch`; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-149) |
| REQ-UI-150 | Every drop-down is the library's own, its text the size of the rest of the screen | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-150 the Admin pages, Voice studio and Compare use the`; Video studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-150) |
| REQ-UI-151 | Switch and Sign out live in the user menu, not the side menu | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-151 Switch and Sign out live in the user menu, not th`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-151) |
| REQ-FN-132 | Compare pictures across two to four models, blind, rated, then revealed and kept | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-132 a failed result shows the provider's reason and i`; Compare pictures renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-132) |
| REQ-FN-133 | Compare video across models with the total price confirmed before sending | Verified | 100% | 2026-12-10 verify: not measured — mockup comparison of Compare video not measured: still loading after 10 s: the screen shows "Loading…" (--render-wait <ms> waits longer); Verified on 2026-12-05 stands, not re-measured | [view](#d-req-fn-133) |
| REQ-UI-152 | Render shows the clip it made on the screen, or says in plain words what is missing; no success message without a clip | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-152 a finished job with no video asset finds no clip,`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-152) |
| REQ-UI-153 | Export writes the clip to a file and shows where | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-153 a test library exports inside its own Exports fol`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-153) |
| REQ-UI-154 | Multi-shot shows progress per shot that the eye catches and plays the joined video on the same screen with its size, length and file size | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-154 the joiner's length is stored with the asset and `; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-154) |
| REQ-FN-134 | Multi-shot offers 480p, 720p or 1080p before starting, with the price of each | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-134 the quality list offers 480p, 720p and 1080p, eac`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-134) |
| REQ-UI-155 | Arriving in Image studio with a style preset shows no earlier picture | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-155 PresetArrivalShowsNoEarlierPicture(aUri: "http://`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-155) |
| REQ-FN-135 | The style words reach the model, and a result says which style it was made with | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-135 StyleWordsReachVeniceImageRequest`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-135) |
| REQ-UI-156 | A provider page opens at once from what is known and refreshes its model list behind | Verified | 100% | 2026-12-10 verify: not measured — test passed but screen Admin — Provider was not driven: its route /admin/registry/provider/{provider} needs --route-value provider=<id>; Verified on 2026-11-30 stands, not re-measured; mockup-parity: 2 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-156) |
| REQ-FN-136 | Characters, presets, Gallery items and saved comparisons can be deleted with one confirmation, files included | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-136 DeleteComparisonOfAnotherUserChangesNothing`; Gallery renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-136) |
| REQ-UI-157 | Account shows how much disk the library uses | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-157 LibraryUseLabelReadsInMegabytes`; Account & spend renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 6 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-157) |
| REQ-UI-158 | Prompt studio attaches a picture from the Mac and sends it with the message to a model that takes pictures; with a text-only model the button is off and says why | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-158 PictureIsSentAsImageUrlPart`; Prompt studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-158) |
| REQ-UI-159 | Everywhere a tier is chosen there are two: Local (the ComfyUI on this Mac) and Paid (any connected paid service, with its models); no tier is tied to one company | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-159 LocalWithNoComfyUiSaysPlainlyWhatToDo`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-159) |
| REQ-UI-160 | The provider tile has a Manage models button, Disconnect, the chosen models under "Connected models", and no idle sub-line | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-160 ConnectedTileShowsManageDisconnectAndConnectedMod`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-160) |
| REQ-FN-137 | A character tile carries Regenerate (with a model to pick), Bible and Delete; a click on the tile opens nothing by itself | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-137 PriceLineNamesTheModelAndThePrice`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-137) |
| REQ-UI-161 | New character's picture model is chosen by the creator, starting from the one used last | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-161 ChosenPictureModelIsRememberedForTheNextCharacter`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-161) |
| REQ-FN-138 | The Bible says what "Add a note" is for beside editing a note | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-138 NoteHelpSaysWhatANoteIsFor`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-138) |
| REQ-FN-139 | Edited and upscaled Venice pictures come without a watermark, or the app says what it does instead | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-139 EditAndUpscaleBodiesCarryNoWatermarkField`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-139) |
| REQ-FN-140 | The digital twin is walked end to end with one real clip and the consent step | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-140 Digital twin refuses without twins on and says wh`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-140) |
| REQ-UI-162 | Model Sources, Model Library, ComfyUI models and RunPod each say what they are for and what they need | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-162 ComfyPageEmptyStateAndNeeds`; Admin — Model Sources renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-162) |
| REQ-FN-141 | Episodes reads one Lekhak episode file (JSON or text) or a folder of them | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-141 PartTextIsRead`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-141) |
| REQ-FN-142 | Make episode keeps each character the same: one reference picture per character from its look, made once and reused | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-142 CharacterPictureIsReusedAndSentAsReference`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-142) |
| REQ-UI-163 | Every shot is made at its Seconds with its Spoken line as the shot's speech, in the multi-shot form, so the video has voice | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-163 ShotsArePackedIntoFewestPaidSeconds`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-163) |
| REQ-FN-143 | Make episode offers Horizontal 1920 by 1080 (the default) or Vertical 1080 by 1920 | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-143 HorizontalIsTheDefault`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-143) |
| REQ-FN-144 | The shots are joined with the hook at the start and the closing line at the end into one MP4 with a title and description text file beside it; captions are a tick box, off by default | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-144 CaptionsOnlyWhenTicked`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-144) |
| REQ-UI-164 | While it works, each shot shows its progress, the price so far shows, and Stop stops it | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-164 ScreenWordsAndPrice`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-164) |
| REQ-FN-145 | A failed shot is skipped with a note and the episode still finishes. A shot made on this Mac is tried once more first. A paid shot is not ordered again by itself; the creator can press Fetch the same order or Place a new paid order (changed 1 Jan 2027) | Needs re-verify | 75% | 1 Jan 2027: a paid shot is no longer ordered twice by itself (BRD-265 amended); built, and clicked at 1280 and 390 with a pretended Venice | [view](#d-req-fn-145) |
| REQ-FN-146 | A stopped run carries on from the last finished shot when Make episode is pressed again; no finished shot is made or paid for twice | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-146 CarryOnSendsOnlyUnfinishedCalls`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-146) |
| REQ-UI-165 | When done, the video plays on the screen with Show in Finder, its size, length and cost; a folder of parts is made one after another | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-165 EpisodeIsMadeJoinedAndWritten`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-165) |
| REQ-UI-166 | "Local" uses the ComfyUI on this Mac when one is running; otherwise the paid service chosen | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-166 LocalWithoutComfyUiSaysSo`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-166) |
| REQ-UI-167 | Every call to a model (picture, video, voice or chat; paid or Local) records the price shown before sending, the price paid (0 for Local), the moment the request was sent, the moment the answer came, and the time taken | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-167 ChatCallTimingGivesTimeTaken`; Projects renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-167) |
| REQ-UI-168 | Projects run details and Gallery details show those five, with the clip's length named "Clip length", not "Duration" | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-168 DetailsShowTheRecordAndClipLength`; Gallery renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-168) |
| REQ-UI-169 | Episodes shows the five for every call while it works, and at the end a table of every call with the totals (money, time from the first request to the finished file, the longest call); the same table is written beside the MP4 as a .csv, and the file names carry the resolution | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-169 CsvOfEveryCallIsWrittenBesideTheMp4`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-169) |
| REQ-FN-147 | Where a provider gives its balance (Venice does), the balance is read before and after every paid call and kept in the call's record, with the difference beside the price paid | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-147 PaidCallKeepsTheBalanceBeforeAndAfter`; Projects renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-147) |
| REQ-UI-170 | Registry & Providers shows the provider's current balance on its tile, or "not given by the provider", never a zero | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-170 VeniceBalanceIsAddedUpAndOthersAreNotGiven`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-170) |
| REQ-UI-171 | Every screen that shows a price before sending also shows the provider's current balance, and the Episodes table and .csv carry the balance | Needs re-verify | 100% | ⚠ DevGuide 2026-12-25: Compare pictures and Compare video show the balance of only the first ticked model's provider, while the price covers every ticked model (CompareModels.razor:77, objChosen.FirstOrDefault()); with models from two providers, one balance is missing. 2026-12-10 verify: PASS — test `REQ-UI-171 MonthlyLimitSetInTheAppIsTheCapThisMonth`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-171) |
| REQ-UI-172 | A call whose price is above the provider's balance is not sent; the screen says in plain words how much is missing; a long run pauses there and carries on when Make episode is pressed again | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-172 CallAboveTheBalanceIsNotSentAndTheEpisodePauses`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-172) |
| REQ-FN-148 | Make episode offers 480p, 720p or 1080p with the price of each, before starting | Verified | 100% | ⚠ DevGuide 2026-12-25: the price of each resolution is 0 for any paid video model that is not Venice (EpisodeService.cs:311-313); today only Venice video models are paid, so nothing wrong shows yet. 2026-12-10 verify: PASS — test `REQ-FN-148 FinishedResolutionDoesNotMakeTheOthersFree`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-148) |
| REQ-FN-153 | Hardware & Setup connects a ComfyUI that runs on this Mac, and a workflow run on it brings its picture or clip back into TrStudio; a ComfyUI error is shown in plain words naming the step that failed | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-153 a workflow run on the connected local ComfyUI bri`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-153) |
| REQ-FN-149 | ComfyUI Import takes a workflow from the connected ComfyUI (one of its templates or a saved workflow, in ComfyUI's own format), lets the Operator change a model file or sampler to one this ComfyUI holds (naming the ones known to fail on a Mac: the fp8 umt5 text encoder, the uni_pc sampler), and saves it as a character-picture model, a keep-the-face picture model or the Local video model | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-149 ComfyUI Import reads a workflow from the connecte`; Admin — ComfyUI import & debug renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-149) |
| REQ-UI-174 | Nothing is sent to ComfyUI while another call is working; a waiting call says so | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-174 LocalOptionsShowTheModelsAndTheVoice`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-174) |
| REQ-FN-150 | With Local chosen, Make episode makes each character's picture once on a Local picture model, then each shot's picture from that character's picture so the face holds, then the shot's clip from the shot's picture. With a saved ComfyUI video model chosen, the character pictures come from the picture model chosen on the screen; film shots use the sheets of the film steps (BRD-351) (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-150 LocalEpisodeMakesPicturesAndClipsWithNoVoiceTrack`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-150) |
| REQ-FN-151 | On Local, clips are asked at 1280 x 704; a shot longer than one call is made as several calls and joined; the finished file is 1920 x 1080 as for paid runs | Verified | 100% | ⚠ DevGuide 2026-12-25: the Local size line is fixed text (Episodes.razor:272, :1053), wrong for Vertical (704 x 1280, finish 1080 x 1920). 2026-12-10 verify: PASS — test `REQ-FN-151 FramesAndPartsFollowTheRule(aSeconds: 4, aFrames:`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-151) |
| REQ-UI-175 | Every Local call fills the same record as a paid call: price 0, sent, received, time taken, and the memory in use at its worst moment; the Episodes table and .csv carry the memory | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-175 ListShowsRunsWithWholeAndFractionalSeconds`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-175) |
| REQ-FN-152 | Carry-on after a stop works on Local as for paid runs: finished pictures and clips are kept and not made again | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-152 CarryOnAfterAStopRemakesNothing`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-152) |
| REQ-FN-154 | Each shot's spoken line becomes speech from an open voice model on this Mac (Local voice), one voice per character, the same through the story; Hardware & Setup connects the local voice | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-154 HindiProofScriptIsRead`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-154) |
| REQ-NFR-027 | The Debug app can keep its test library in a folder inside the project named by the launch arguments (TechieFlow guards of 30 Nov), so a check never writes under the owner's Library folder | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-NFR-027 ATestLibraryRootStaysInsideTheProjectArtifacts` | [view](#d-req-nfr-027) |
| REQ-UI-176 | Hardware & Setup keeps the MiniMax H3 (Mac) paths the owner enters in TrStudio's settings, with no environment variable or fixed user name. Test runs `--info` and shows what it found. | N/A | 0 | removed 2026-12-23: the outside video program's card and paths are gone from Hardware & Setup (BRD-286) | [view](#d-req-ui-176) |
| REQ-FN-155 | A talking shot is one ComfyUI job on this Mac: FLUX.2 klein draws the shot's first picture from the sheets, and that picture and the line recorded by the Local voice go to the talkinghead node, which moves the lips and head with the words, 25 frames a second; the hands stay still. One line is spoken at a time: several speakers are cut one after the other, each in their own picture, and a voice from outside the picture is laid under a silent movement. The speaker must face the camera; a cartoon character works when its face is clear and turned to the camera (changed 23 Dec 2026: the outside video program no longer makes the shot) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-155 OneSpeakersSeveralLinesAreOneClipAndAVoiceOverIsN`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-155) |
| REQ-FN-156 | Episodes on Local offers 768 x 1344, 480 x 864 (both vertical) and 640 x 640 for film shots, and one shot may be picked at 768 x 1344; the choice sets the shape of the film. A shot is drawn and kept at 720 x 1280 (vertical) or 960 x 960 (square) and takes the same time whatever is picked; a finished vertical episode is 1080 x 1920, the size Shorts and Reels want (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-156 OnlyTheThreeSizesAndTheirShapes`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-156) |
| REQ-FN-157 | A spoken line longer than one shot (about 14 seconds of speech) is split into shots at its sentence breaks, each with its own voice line; a shot is never shorter than 4 seconds | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-157 LongLineIsSplitAtSentencesWithNoWordLost`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-157) |
| REQ-UI-177 | Before Make episode starts on film shots, the screen shows how long it will take: about 36 seconds of work for each second of film until it has been measured (Mac mini M5 Pro, 64 GB; a one-minute film takes about 40 minutes), then from the measured rate; any size choice takes the same time; while it runs, it shows which shot it is on (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-UI-177 EstimateUsesTheMeasuredRate`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-177) |
| REQ-UI-178 | An episode starts on its first shot, never on black: the hook's words are drawn over the start of the first shot and the closing line over the end of the last, with no black card before or after | Needs re-verify | 75% | ⚠ miss 2026-12-31: two titles lay over each other in a five-second film. Repaired 31 Dec: 0 of 150 and 0 of 180 pictures carry two titles, with FFmpeg and with the Mac app's own joiner (test `TitleOverlapTests`). No verify pass ran after it. | [view](#d-req-ui-178) |
| REQ-UI-179 | A character's look comes from the story, and the creator is never asked for it: when a character is made, TrStudio works the look out from where and when the story is set and from the character's age and work, and writes it in full (region, complexion, face, hair, build, age, clothes); all of it goes into every picture and shot prompt; it can be changed on the character's screen, and nothing waits for it | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-179 RavisLookComesFromTheStory`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-179) |
| REQ-FN-158 | Every shot with a spoken line is planned as a close-up or medium close-up of the speaker facing the camera, with the face large in the frame, and a wide shot never carries lip-synced speech. Each place opens with a wide shot of everyone there, moving slowly with no speech, and a talk between people there is cut one speaker after the other, each drawn alone in their own picture (BRD-303) (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-158 AWideShotNeverCarriesLipSyncedSpeech`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-158) |
| REQ-FN-159 | When one person speaks to another, the speaker is drawn alone, close, facing the camera and looking a little off camera towards the person they speak to; never one behind the other. In a talk the speakers are cut one after the other (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-159 WhoSpeaksToSomeoneIsFramedAloneLookingTowardsThem`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-159) |
| REQ-FN-160 | Every character a shot names goes, as its own picture, to FLUX.2 klein, which draws the shot's first picture from them in order, and the words say which picture is which person ("Picture 1 is Meera, Picture 2 is Sunil"); in a speaker's own picture, picture 1 is that speaker and picture 2 is the setting, and the words say so (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-160 EveryNamedCharacterIsItsOwnPictureInOrder`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-160) |
| REQ-FN-161 | A shot's description names the things its line speaks of (milk in the vessel, crushed ginger, the flame on the burner), and the planner keeps one hard action per shot. This direction, with the speaker close, goes to the writer before anything is drawn (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-161 TheDescriptionNamesWhatTheLineSpeaksOfWithOneActi`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-161) |
| REQ-UI-180 | Each voice line is checked by speech-to-text against the script before video is made from it; a wrong line is made again, up to three tries, then shown as failed on the run card with what was heard; the same check runs on the finished shot's sound, and its result shows for each shot (what happens when a finished clip says wrong words: BRD-305, 9 Dec 2026). Speech-to-text is a local service (faster-whisper large-v3, started with the Local voice), reached at the address saved for it, or through the chosen server's TrStudio helper (changed 9 Dec 2026: no fixed address, BRD-315); Hardware & Setup's Local voice card shows whether the speech check answers | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-180 HardwareCardSaysWhetherTheSpeechCheckAnswers`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-180) |
| REQ-UI-181 | Make one shot again: on the episode's run card the creator picks any shot, writes what was wrong, and makes only that shot again (the note leads that shot's pictures); the episode file is put together again without re-making the other shots (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-UI-181 NoteReplacesTheEarlierOneAndEmptyNoteIsRefused`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-181) |
| REQ-UI-182 | Draft, then final: an episode with film shots is first made with 480 x 864 picked; "Make final" makes every shot again with 768 x 1344 picked and the same pictures, voices and descriptions, shows the time estimate from the measured rate before it starts, and can be stopped and continued; the finished file is 1080 x 1920 either way. Both choices draw the shot at the same size and take the same time (BRD-288) (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-UI-182 FinalEstimateComesFromTheMeasuredRate`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-182) |
| REQ-NFR-028 | The Local voice and ComfyUI answer inside the sandboxed `/Applications/TrStudio.app`, with its own data and network client access (BRD-319) (changed 23 Dec 2026: the outside video program and its read-only folder are removed) | Needs re-verify | 75% | 2026-12-23 amend-docs: the outside video program is removed; only the Local voice and ComfyUI are checked. Not verified since the change. | [view](#d-req-nfr-028) |
| REQ-UI-183 | Character library makes a character from a photo, on Local: the creator picks a picture on the Mac and presses Make from photo; a ComfyUI workflow that takes the photo as its reference (the keep-the-face picture model, BRD-278) makes a 3D cartoon picture that keeps the person's face, skin tone, age and hair; the character's written look, clothes included, is filled in and can be changed, and goes into every shot (BRD-292); the character is marked as made from a real person's photo, so the adult content mode never offers it (BRD-80) | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-183 MakeFromPhotoMarksTheCharacterAndSendsThePhotoToT`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-183) |
| REQ-UI-184 | Each character keeps a voice sample of 2 to 15 seconds, picked from the Mac or spoken by the Local voice, and it can be played on the character's screen; it is the voice the Local voice copies when it speaks that character's lines (changed 9 Dec 2026: it is no longer sent to the video program directly, BRD-303) | Verified | 100% | 2026-12-17 verify: PASS — test `REQ-UI-184 VoiceSampleLengthIsReadAndHeldTo2To15Seconds`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-184) |
| REQ-UI-185 | A shot with two or more speakers is made one line after the other in one ComfyUI job: each speaker is shown in their own picture and speaks that shot's own line, spoken by the Local voice in that character's voice; a character who only listens is not lip-moved; a voice from outside the picture is laid under a silent movement; the shot's limits are kept (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-UI-185 ATalkOfTwoPeopleIsOneCallWithBothPicturesAndBothC`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-185) |
| REQ-FN-162 | A spoken line is heard in the film as the Local voice recorded it: the line itself is the sound of its talking shot and drives the lips; a ComfyUI video model that cannot speak makes only shots without lines (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-FN-162 AShotHasNoRecordedVoiceTrackOnAComfyUiClip`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-162) |
| REQ-UI-186 | Every clip with a line is played to the speech check; when its words are wrong, the clip is made once more with another seed; when they are wrong again, the shot is left out of the episode and the run card says which shot and what was heard | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-186 AClipThatSaysWrongWordsIsMadeOnceMoreWithAnotherS`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-186) |
| REQ-UI-187 | The script file says, for each shot: the place; where each thing and each hand is ("Papa holds one open book in both hands; one tablet, on the sofa"); what each person does before speaking and whom they look at; and the lines with who says each. Episodes reads these from the Lekhak episode script file, and a file without them still opens. Before Make episode, Episodes lists every shot that lacks where the things and hands are | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-187 TheRequestCarriesTheStaging`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-187) |
| REQ-UI-188 | Music under the whole episode, made on Local: the ACE-Step model in ComfyUI makes one instrumental tune of the episode's length; it plays low under the whole episode and lower still while someone speaks, and fades in and out; Music is a tick box on Episodes; the tune is kept when a stopped run carries on; the ComfyUI card on Hardware & Setup says whether the ACE-Step model is there. The video program is still told to make no music of its own | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-188 NoMusicModelMeansNoTuneAndTheEpisodeStillFinishes`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-188) |
| REQ-FN-163 | A second language of the same episode from the same script: each line in the script file can carry its words in more than one language; Make episode in a second language (the first is Bhojpuri beside Hindi) reuses the same characters, pictures and staging, makes the clips with that language's lines, and writes its own MP4 and text file with the language in the name. That language's lines are spoken by the voice model (the language's speech model named on Hardware & Setup, else the Local voice) and the video program is given those clips, so the lips follow them; it is proved on a Bhojpuri scene checked by the speech check with Hindi as the nearest language (changed 9 Dec 2026). A language whose lines are missing is refused with the shots that lack them | Needs re-verify | 75% | 2026-12-23 verify: checks pass, defect open — test `REQ-FN-163 TheSecondLanguageKeepsCharactersAndStaging`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup ⚠ UAT bug 2026-12-10: A stray { shows under Captions on Episodes: the Language block lost its @if and its brace prints as text (evidence: tests/.artifacts/verify/mac/release-episodes.png; kind: render-empty) | [view](#d-req-fn-163) |
| REQ-UI-189 | The voice for a language can come from another speech model: Hardware & Setup names, for each language, which speech model speaks that language's lines (the Local voice by default, or another speech model, such as a Bhojpuri one, at the address saved for it), and the video program is given those spoken clips so the lips follow them; the speech check uses the nearest language it knows (Hindi for Bhojpuri) and the run card says so (changed 9 Dec 2026: the model speaks the lines; it no longer only supplies voice samples) | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-189 EachLanguageNamesWhereItsVoiceComesFrom`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-189) |
| REQ-UI-190 | An episode made without the screen: one command (the installed app with an argument naming a folder of scripts) makes the next script in that folder not yet made, in name order, for a nightly job; a stopped run carries on as on the screen (finished pictures, voices and clips are kept); it refuses to start while another episode is being made; it ends with one log line and an exit code a nightly job can read; its run shows on Episodes like any other | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-UI-190 TheLaunchArgumentNamesTheFolderAndTheChoices`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-190) |
| REQ-FN-164 | An episode made by the command puts its MP4 and its text file (title and description) in Movies/TrStudio; after it succeeds, its working files (tries, voice pieces and join files) are removed, and the clips of the final cut are kept so Make this shot again (BRD-298) still works | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-164 WorkingFilesAreRemovedAndTheFinalCutsClipsStay`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-164) |
| REQ-UI-191 | The talking video program is a setting: Hardware & Setup chooses which Local program makes talking clips (today MiniMax H3), and its limits (seconds, frame counts, sizes, how many pictures and voices it takes) come from that setting, not from Episodes, so another program can take its place later | N/A | 0 | removed 2026-12-23: there is no talking video program to choose (BRD-312) | [view](#d-req-ui-191) |
| REQ-NFR-029 | A character made from a photo, its photo and its voice sample are sent only to Local providers on this Mac; a paid model is refused for it with a plain message | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-NFR-029 RunPodCountsAsNotLocal`; Episodes renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-nfr-029) |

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
  - *Acceptance:* When a creator opens the Bible on Character library, then help explains adding or editing one fact per note for Script-assist.

<a id="d-req-ui-179"></a>
- **REQ-UI-179** — A character's look comes from the story, and the creator is never asked for it: when a character is made, TrStudio works the look out from where and when the story is set and from the character's age and work, and writes it in full (region, complexion, face, hair, build, age, clothes); all of it goes into every picture and shot prompt; it can be changed on the character's screen, and nothing waits for it. *BRD:* BRD-292 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When an episode set in Pune makes Meera, then Character library shows her full Maharashtrian look, editable, and every prompt carries it.

<a id="d-req-ui-183"></a>
- **REQ-UI-183** — Character library makes a character from a photo, on Local: the creator picks a picture on the Mac and presses Make from photo; a ComfyUI workflow that takes the photo as its reference (the keep-the-face picture model, BRD-278) makes a 3D cartoon picture that keeps the person's face, skin tone, age and hair; the character's written look, clothes included, is filled in and can be changed, and goes into every shot (BRD-292); the character is marked as made from a real person's photo, so the adult content mode never offers it (BRD-80). *BRD:* BRD-301 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator presses Make from photo on Character library, then a cartoon keeping the face, skin tone and age returns, marked "from a real person's photo".

<a id="d-req-ui-184"></a>
- **REQ-UI-184** — Each character keeps a voice sample of 2 to 15 seconds, picked from the Mac or spoken by the Local voice, and it can be played on the character's screen; it is the voice the Local voice copies when it speaks that character's lines (changed 9 Dec 2026: it is no longer sent to the video program directly, BRD-303). *BRD:* BRD-302 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator picks a 6 second voice clip for Avik on Character library, then it plays there, and Avik's lines are spoken by the Local voice in that voice.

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
  - *Acceptance:* When multi-shot runs on Avatar studio, then each shot shows moving progress before the joined video plays there with dimensions, duration and file size.

<a id="d-req-fn-134"></a>
- **REQ-FN-134** — Multi-shot offers 480p, 720p or 1080p before starting, with the price of each. *BRD:* BRD-244 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator opens Quality in Multi-shot on Avatar studio, then 480p, 720p and 1080p are offered, each with its price.

<a id="d-req-ui-159"></a>
- **REQ-UI-159** — Everywhere a tier is chosen there are two: Local (the ComfyUI on this Mac) and Paid (any connected paid service, with its models); no tier is tied to one company. *BRD:* BRD-251 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator chooses a tier on Avatar studio, then only Local and Paid appear, with all connected paid services' models under Paid.

<a id="d-req-fn-140"></a>
- **REQ-FN-140** — The digital twin is walked end to end with one real clip and the consent step. *BRD:* BRD-257 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator submits a clip with consent on Avatar studio, then Venice returns a digital twin clip or the app explains what's missing.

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

<a id="d-req-fn-153"></a>
- **REQ-FN-153** — Hardware & Setup connects a ComfyUI that runs on this Mac, and a workflow run on it brings its picture or clip back into TrStudio; a ComfyUI error is shown in plain words naming the step that failed. *BRD:* BRD-277 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When an operator runs a workflow on local ComfyUI on Admin — Hardware & guided setup, then its picture or clip returns, and an error names the failed step.

<a id="d-req-ui-176"></a>
- **REQ-UI-176** — Hardware & Setup has a Local provider "MiniMax H3 (Mac)" beside ComfyUI and Local voice. It keeps the paths the owner enters in TrStudio's settings, with no environment variable or fixed user name. For blank paths see REQ-NFR-028. Test runs the program's `--info` and shows what it found. *BRD:* BRD-286 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When an operator types the program and model folder on Hardware & Setup and presses Test, then both are kept and what the program found shows.

<a id="d-req-ui-189"></a>
- **REQ-UI-189** — The voice for a language can come from another speech model: Hardware & Setup names, for each language, which speech model speaks that language's lines (the Local voice by default, or another speech model, such as a Bhojpuri one, at the address saved for it), and the video program is given those spoken clips so the lips follow them; the speech check uses the nearest language it knows (Hindi for Bhojpuri) and the run card says so (changed 9 Dec 2026: the model speaks the lines; it no longer only supplies voice samples). *BRD:* BRD-309 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When an operator sets Bhojpuri's voice to another speech model on Hardware & Setup, then a Bhojpuri episode's lines are spoken by that model.

<a id="d-req-ui-191"></a>
- **REQ-UI-191** — The talking video program is a setting: Hardware & Setup chooses which Local program makes talking clips (today MiniMax H3), and its limits (seconds, frame counts, sizes, how many pictures and voices it takes) come from that setting, not from Episodes, so another program can take its place later. *BRD:* BRD-312 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When an operator opens Hardware & Setup, then a Talking video program choice shows MiniMax H3 with its limits, and Episodes plans shots from those limits.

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
  - *Acceptance:* When a creator attaches a picture on Prompt studio, then chat shows and sends it. Text-only models disable attachment and explain why.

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

## Page: Account & spend

<a id="d-req-ui-157"></a>
- **REQ-UI-157** — Account shows how much disk the library uses. *BRD:* BRD-249 · *Mockup:* mockups/account.html
  - *Acceptance:* When a creator opens Account & spend, then the screen shows the library's disk usage.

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
  - *Acceptance:* When an episode runs on Episodes, then shot progress and cost appear. Stop ends the run after the current shot.

<a id="d-req-fn-145"></a>
- **REQ-FN-145** — A failed shot is skipped with a note and the episode still finishes. A shot made on this Mac is tried once more first. A paid shot is not ordered again by itself; the creator can press Fetch the same order or Place a new paid order (changed 1 Jan 2027). *BRD:* BRD-265 · *Mockup:* mockups/episodes.html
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

<a id="d-req-ui-174"></a>
- **REQ-UI-174** — Nothing is sent to ComfyUI while another call is working; a waiting call says so. *BRD:* BRD-279 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a second call is ready while ComfyUI is working on Episodes, then it is not sent and the screen says it is waiting for ComfyUI.

<a id="d-req-fn-150"></a>
- **REQ-FN-150** — With Local chosen, Make episode makes each character's picture once on a Local picture model, then each shot's picture from that character's picture so the face holds, then the shot's clip from the shot's picture. With a saved ComfyUI video model chosen, the character pictures come from the picture model chosen on the screen; film shots use the sheets of the film steps (BRD-351) (changed 23 Dec 2026). *BRD:* BRD-280 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator presses Make episode with Local chosen on Episodes, then each character's picture is made once, then each shot's picture from it, then its clip.

<a id="d-req-fn-151"></a>
- **REQ-FN-151** — On Local, clips are asked at 1280 x 704; a shot longer than one call is made as several calls and joined; the finished file is 1920 x 1080 as for paid runs. *BRD:* BRD-281 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode is made on Local on Episodes, then clips are asked at 1280 x 704, long shots are joined, and the file is 1920 x 1080.

<a id="d-req-ui-175"></a>
- **REQ-UI-175** — Every Local call fills the same record as a paid call: price 0, sent, received, time taken, and the memory in use at its worst moment; the Episodes table and .csv carry the memory. *BRD:* BRD-282 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a Local call ends on Episodes, then its record holds price 0, times and worst-moment memory, and the table and .csv show the memory.

<a id="d-req-fn-152"></a>
- **REQ-FN-152** — Carry-on after a stop works on Local as for paid runs: finished pictures and clips are kept and not made again. *BRD:* BRD-283 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator presses Make episode again after a stop on Local on Episodes, then finished pictures and clips are kept and only the unfinished ones are made.

<a id="d-req-fn-155"></a>
- **REQ-FN-155** — A talking shot is one ComfyUI job on this Mac: FLUX.2 klein draws the shot's first picture from the sheets, and that picture and the line recorded by the Local voice go to the talkinghead node, which moves the lips and head with the words, 25 frames a second; the hands stay still. One line is spoken at a time: several speakers are cut one after the other, each in their own picture, and a voice from outside the picture is laid under a silent movement. The speaker must face the camera; a cartoon character works when its face is clear and turned to the camera (changed 23 Dec 2026: the outside video program no longer makes the shot). *BRD:* BRD-287 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode with lines is made on Episodes, then each speaker's lips and head move with the line, made in ComfyUI on this Mac.

<a id="d-req-fn-156"></a>
- **REQ-FN-156** — Episodes on Local offers 768 x 1344, 480 x 864 (both vertical) and 640 x 640 for film shots, and one shot may be picked at 768 x 1344; the choice sets the shape of the film. A shot is drawn and kept at 720 x 1280 (vertical) or 960 x 960 (square) and takes the same time whatever is picked; a finished vertical episode is 1080 x 1920, the size Shorts and Reels want (changed 23 Dec 2026). *BRD:* BRD-288 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator picks 480 x 864 on Episodes, then the finished file is vertical, 1080 x 1920.

<a id="d-req-fn-157"></a>
- **REQ-FN-157** — A spoken line longer than one shot (about 14 seconds of speech) is split into shots at its sentence breaks, each with its own voice line; a shot is never shorter than 4 seconds. *BRD:* BRD-289 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a shot's spoken line takes longer than 14 seconds on Episodes, then it is made as two or more shots, each under 15 seconds, and no words are lost.

<a id="d-req-ui-177"></a>
- **REQ-UI-177** — Before Make episode starts on film shots, the screen shows how long it will take: about 36 seconds of work for each second of film until it has been measured (Mac mini M5 Pro, 64 GB; a one-minute film takes about 40 minutes), then from the measured rate; any size choice takes the same time; while it runs, it shows which shot it is on (changed 23 Dec 2026). *BRD:* BRD-290 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator reads an episode for film shots on Episodes, then the time it will take shows, and "Shot n of m" while it runs.

<a id="d-req-ui-178"></a>
- **REQ-UI-178** — An episode starts on its first shot, never on black: the hook's words are drawn over the start of the first shot and the closing line over the end of the last, with no black card before or after. *BRD:* BRD-291 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode finishes on Episodes, then its first frame and its last frame are pictures from the shots, not black.

<a id="d-req-fn-158"></a>
- **REQ-FN-158** — Every shot with a spoken line is planned as a close-up or medium close-up of the speaker facing the camera, with the face large in the frame, and a wide shot never carries lip-synced speech. Each place opens with a wide shot of everyone there, moving slowly with no speech, and a talk between people there is cut one speaker after the other, each drawn alone in their own picture (BRD-303) (changed 23 Dec 2026). *BRD:* BRD-293 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode is planned on Episodes, then each place opens silent and wide, and in a talk each speaker is shown close, one after the other.

<a id="d-req-fn-159"></a>
- **REQ-FN-159** — When one person speaks to another, the speaker is drawn alone, close, facing the camera and looking a little off camera towards the person they speak to; never one behind the other. In a talk the speakers are cut one after the other (changed 23 Dec 2026). *BRD:* BRD-294 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When one character speaks to another on Episodes, then the shot shows the speaker alone and close, facing the camera and looking a little off it towards the other.

<a id="d-req-fn-160"></a>
- **REQ-FN-160** — Every character a shot names goes, as its own picture, to FLUX.2 klein, which draws the shot's first picture from them in order, and the words say which picture is which person ("Picture 1 is Meera, Picture 2 is Sunil"); in a speaker's own picture, picture 1 is that speaker and picture 2 is the setting, and the words say so (changed 23 Dec 2026). *BRD:* BRD-295 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a shot naming Meera and Sunil is made on Episodes, then both pictures are used in order to draw it and the words name who each picture is.

<a id="d-req-fn-161"></a>
- **REQ-FN-161** — A shot's description names the things its line speaks of (milk in the vessel, crushed ginger, the flame on the burner), and the planner keeps one hard action per shot. This direction, with the speaker close, goes to the writer before anything is drawn (changed 23 Dec 2026). *BRD:* BRD-296 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a shot's line speaks of milk and ginger on Episodes, then its description shows them, with one action in the shot.

<a id="d-req-ui-181"></a>
- **REQ-UI-181** — Make one shot again: on the episode's run card the creator picks any shot, writes what was wrong, and makes only that shot again (the note leads that shot's pictures); the episode file is put together again without re-making the other shots (changed 23 Dec 2026). *BRD:* BRD-298 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator writes what was wrong in shot 8 and presses Make this shot again on Episodes, then only shot 8 is remade and joined.

<a id="d-req-ui-182"></a>
- **REQ-UI-182** — Draft, then final: an episode with film shots is first made with 480 x 864 picked; "Make final" makes every shot again with 768 x 1344 picked and the same pictures, voices and descriptions, shows the time estimate from the measured rate before it starts, and can be stopped and continued; the finished file is 1080 x 1920 either way. Both choices draw the shot at the same size and take the same time (BRD-288) (changed 23 Dec 2026). *BRD:* BRD-299 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator presses Make final on a draft on Episodes, then the estimate shows and every shot is made again into 1080 x 1920.

<a id="d-req-ui-185"></a>
- **REQ-UI-185** — A shot with two or more speakers is made one line after the other in one ComfyUI job: each speaker is shown in their own picture and speaks that shot's own line, spoken by the Local voice in that character's voice; a character who only listens is not lip-moved; a voice from outside the picture is laid under a silent movement; the shot's limits are kept (changed 23 Dec 2026). *BRD:* BRD-303 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator makes a shot of Avik and Papa, each with a line, on Episodes, then one clip shows Avik speaking his line and then Papa speaking his.

<a id="d-req-fn-162"></a>
- **REQ-FN-162** — A spoken line is heard in the film as the Local voice recorded it: the line itself is the sound of its talking shot and drives the lips; a ComfyUI video model that cannot speak makes only shots without lines (changed 23 Dec 2026). *BRD:* BRD-304 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When an episode with spoken lines is made on Local on Episodes, then every line is heard as it was recorded, in step with the speaker's lips.

<a id="d-req-ui-186"></a>
- **REQ-UI-186** — Every clip with a line is played to the speech check; when its words are wrong, the clip is made once more with another seed; when they are wrong again, the shot is left out of the episode and the run card says which shot and what was heard. *BRD:* BRD-305 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a clip says wrong words twice on Episodes, then the episode is joined without it and the run card names the shot and what was heard.

<a id="d-req-ui-187"></a>
- **REQ-UI-187** — The script file says, for each shot: the place; where each thing and each hand is ("Papa holds one open book in both hands; one tablet, on the sofa"); what each person does before speaking and whom they look at; and the lines with who says each. Episodes reads these from the Lekhak episode script file, and a file without them still opens. Before Make episode, Episodes lists every shot that lacks where the things and hands are. *BRD:* BRD-306 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator reads a script whose shots give staging and actions on Episodes, then each shot's request carries them, and a shot without staging is listed before Make episode.

<a id="d-req-ui-188"></a>
- **REQ-UI-188** — Music under the whole episode, made on Local: the ACE-Step model in ComfyUI makes one instrumental tune of the episode's length; it plays low under the whole episode and lower still while someone speaks, and fades in and out; Music is a tick box on Episodes; the tune is kept when a stopped run carries on; the ComfyUI card on Hardware & Setup says whether the ACE-Step model is there. The video program is still told to make no music of its own. *BRD:* BRD-307 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator ticks Music and makes an episode on Episodes, then a tune plays under the whole file, quieter while someone speaks, and the words stay clear.

<a id="d-req-fn-163"></a>
- **REQ-FN-163** — A second language of the same episode from the same script: each line in the script file can carry its words in more than one language; Make episode in a second language (the first is Bhojpuri beside Hindi) reuses the same characters, pictures and staging, makes the clips with that language's lines, and writes its own MP4 and text file with the language in the name. That language's lines are spoken by the voice model (the language's speech model named on Hardware & Setup, else the Local voice) and the video program is given those clips, so the lips follow them; it is proved on a Bhojpuri scene checked by the speech check with Hindi as the nearest language (changed 9 Dec 2026). A language whose lines are missing is refused with the shots that lack them. *BRD:* BRD-308 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator picks Bhojpuri for a Hindi-and-Bhojpuri script on Episodes, then a second file speaks the Bhojpuri lines, with no character made again.

<a id="d-req-ui-190"></a>
- **REQ-UI-190** — An episode made without the screen: one command (the installed app with an argument naming a folder of scripts) makes the next script in that folder not yet made, in name order, for a nightly job; a stopped run carries on as on the screen (finished pictures, voices and clips are kept); it refuses to start while another episode is being made; it ends with one log line and an exit code a nightly job can read; its run shows on Episodes like any other. *BRD:* BRD-310 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When the owner runs the command twice on a folder of two scripts, then both episodes are made, one per run, and both runs show on Episodes.

<a id="d-req-fn-164"></a>
- **REQ-FN-164** — An episode made by the command puts its MP4 and its text file (title and description) in Movies/TrStudio; after it succeeds, its working files (tries, voice pieces and join files) are removed, and the clips of the final cut are kept so Make this shot again (BRD-298) still works. *BRD:* BRD-311 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When the owner opens a run the command finished on Episodes, then Movies/TrStudio holds its MP4 and text file, and its tries are gone.

## Page: Projects

<a id="d-req-ui-167"></a>
- **REQ-UI-167** — Every call to a model (picture, video, voice or chat; paid or Local) records the price shown before sending, the price paid (0 for Local), the moment the request was sent, the moment the answer came, and the time taken. *BRD:* BRD-269 · *Mockup:* mockups/projects.html
  - *Acceptance:* When any call to a model ends on Projects, then its record holds price shown, price paid (0 for Local), sent and received moments and time taken.

<a id="d-req-fn-147"></a>
- **REQ-FN-147** — Where a provider gives its balance (Venice does), the balance is read before and after every paid call and kept in the call's record, with the difference beside the price paid. *BRD:* BRD-272 · *Mockup:* mockups/projects.html
  - *Acceptance:* When a paid call on Venice ends, then its record holds the balance before and after, and run details show the difference beside the price paid.

## Page: Admin — ComfyUI import & debug

<a id="d-req-fn-149"></a>
- **REQ-FN-149** — ComfyUI Import takes a workflow from the connected ComfyUI (one of its templates or a saved workflow, in ComfyUI's own format), lets the Operator change a model file or sampler to one this ComfyUI holds (naming the ones known to fail on a Mac: the fp8 umt5 text encoder, the uni_pc sampler), and saves it as a character-picture model, a keep-the-face picture model or the Local video model. *BRD:* BRD-278 · *Mockup:* mockups/admin-comfy.html
  - *Acceptance:* When an operator picks a ComfyUI workflow, swaps a model or sampler and picks Use as on Admin — ComfyUI import & debug, then it is saved as that model.

## Page: Other

<a id="d-req-fn-154"></a>
- **REQ-FN-154** — Each shot's spoken line becomes speech from an open voice model on this Mac (Local voice), one voice per character, the same through the story; Hardware & Setup connects the local voice. *BRD:* BRD-284 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a creator picks Local voice on Episodes, then each shot's line is spoken in its character's voice, the same through the story.

<a id="d-req-ui-180"></a>
- **REQ-UI-180** — Each voice line is checked by speech-to-text against the script before video is made from it; a wrong line is made again, up to three tries, then shown as failed on the run card with what was heard; the same check runs on the finished shot's sound, and its result shows for each shot (what happens when a finished clip says wrong words: BRD-305, 9 Dec 2026). Speech-to-text is a local service (faster-whisper large-v3, started with the Local voice), reached at the address saved for it, or through the chosen server's TrStudio helper (changed 9 Dec 2026: no fixed address, BRD-315); Hardware & Setup's Local voice card shows whether the speech check answers. *BRD:* BRD-297 · *Mockup:* mockups/episodes.html
  - *Acceptance:* When a voice line has wrong words on Episodes, then it is made again up to three times, then shown failed with what was heard.

## Non-functional

<a id="d-req-nfr-027"></a>
- **REQ-NFR-027** — The Debug app can keep its test library in a folder inside the project named by the launch arguments (TechieFlow guards of 30 Nov), so a check never writes under the owner's Library folder. *BRD:* BRD-285
  - *Acceptance:* When the Debug app is started with the test-library launch argument, then its library is a folder inside the project and nothing is written under the owner's Library folder.

<a id="d-req-nfr-028"></a>
- **REQ-NFR-028** — The Local voice and ComfyUI answer inside the sandboxed `/Applications/TrStudio.app`, with its own data and network client access (BRD-319) (changed 23 Dec 2026: the outside video program and its read-only folder are removed). *BRD:* BRD-300
  - *Acceptance:* When the owner presses Test on Hardware & Setup, then the Local voice and ComfyUI answer from the installed app.
  - *Changed 23 Dec 2026:* the dated note and the checks below about H3 paths are history; the outside program and its paths are removed.
  - *Small change, 20 Dec 2026:* Both Mac signatures grant read-only access to `~/AI-Tools/h3.c/`. Each library corrects only the old prefix of `H3:ProgramPath` and `H3:ModelFolder` in `TrStudio.db` → `AppSetting` before jobs start. Custom and blank settings stay as entered. The Mac app resolves blank paths from the signed folder if the program and model folder are there.
  - *Path check:* `--self-check --h3-paths-only` opens `h3` and lists `MiniMax-H3` without starting H3 or any service. `--start-h3-paths` checks the settings read back from the library. A second start writes neither setting.
  - *Evidence, native Mac:* `bash tools/mac-install.sh --h3-paths-only` — PASS  build on macos via dotnet (rung 1) — 322 warning line(s); log `tests/.artifacts/build/20261220T070236Z-build-44751.log`. `/Applications/TrStudio.app` passed signature verification. Read-only exception `/AI-Tools/h3.c/`; `h3-paths` returned `pass: true`, `sandboxed: true` for the program and model folder. No window or workers started.
  - *Settings:* The owner's `~/Library/Containers/com.techierathore.trstudio/Data/Library/TrStudio/TrStudio.db` returned blank paths; both were discovered. Named test libraries use `tests/.artifacts/test-libraries/<name>/TrStudio.db` with the project launch arguments. Two `tests/.artifacts/testhost-data/<run>/TrStudio.db` libraries corrected both paths; each reported zero corrections on its next start.
  - *Unit tests:* `SandboxH3EntitlementsTests`, `LaunchSelfCheckTests`, H3 planning, SQLite startup and Mac network permission: 30 passed. Broader run: 992 passed, 16 skipped, 0 failed; 67 media or live-service cases excluded for this run. Log: `tests/.artifacts/build/20261220T070144Z-test-43070.log`.

<a id="d-req-nfr-029"></a>
- **REQ-NFR-029** — A character made from a photo, its photo and its voice sample are sent only to Local providers on this Mac; a paid model is refused for it with a plain message. *BRD:* BRD-313
  - *Acceptance:* When a creator picks a paid model for a photo-made character on Episodes, then nothing is sent and the screen says why.
