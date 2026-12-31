# TrStudio — Misses

| | |
|---|---|
| App | TrStudio |
| Count | 419 logged: 49 open, 370 fixed, 0 will not fix |
| Source | `docs/metrics/misses.jsonl`, one row per miss record. Rewritten by `tf-misses-md.sh` on every new record. Never edit it: a wrong row is corrected by a new record. |
| Updated | 2026-12-30 |

**Whose gap** answers the four questions of the miss protocol: **the app's spec** did not say it, so the checklist line is fixed; **the framework never said it**, so one requirement line and a check are added; **the check was too weak** (a review, or a script that did not fire), so the check is fixed; **said and ignored**, so the rule becomes a hook or is deleted. **not sorted** means the record predates the sort or nobody has answered yet; `bash .tfcore/utils/tf-emit.sh --amend <miss> sort <spec|unsaid|weak-check|ignored>` completes it.

## Open (49)

| Miss | Found | Whose gap | What went wrong |
|---|---|---|---|
| MISS-TrStudio-20261230-20 (REQ-FN-189) | 2026-12-30 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261230-19 (REQ-UI-212) | 2026-12-30 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261230-18 (REQ-RAG-010) | 2026-12-30 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261230-17 (REQ-RAG-009) | 2026-12-30 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261230-15 (REQ-RAG-012) | 2026-12-30 by owner | the check was too weak | Codex re-check 31 Dec: a reopened clip took its shape from the database instead of the clip, and a cut-off WAV with a good header was measured as whole |
| MISS-TrStudio-20261230-14 (REQ-RAG-013) | 2026-12-30 by owner | the check was too weak | Codex re-check 31 Dec: cartoon voices were cloned before the consent check, the cast and the safety check found a person by name in two ways, the speech check forgave a wrong meaning word and a wrong line heard twice, a split scene shifted the kept voices to the wrong speaker, and a failed first mak |
| MISS-TrStudio-20261230-13 (REQ-RAG-014) | 2026-12-30 by owner | the check was too weak | Codex re-check 31 Dec: an uploaded recording or photo in Video studio went to TechieRag with no named person or recorded consent |
| MISS-TrStudio-20261230-12 (REQ-FN-183) | 2026-12-30 by owner | the check was too weak | Found beside the Codex repair, 30 Dec 2026, not repaired: the REQ-FN-183 unit test failed once when the suite ran in parallel and passed when run again; it depends on timing |
| MISS-TrStudio-20261230-11 (REQ-RAG-011) | 2026-12-30 by owner | the app's spec | Found beside the Codex repair, 30 Dec 2026, not repaired: New Character says nothing leaves this Mac for a TechieRag picture, but TechieRag first asks huggingface.co for the model's file list (TR-RAG-013; seen in the installed app: one connection to huggingface.co port 443 while the picture was made |
| MISS-TrStudio-20261230-10 (REQ-RAG-010) | 2026-12-30 by owner | the check was too weak | Found beside the Codex repair, 30 Dec 2026, not repaired: Image studio's picture model list shows only about 7 choices and does not scroll, so SD-Turbo · This Mac (TechieRag), last in the list, cannot be picked in the installed Mac app (wheel, arrow keys and a direct press all failed) |
| MISS-TrStudio-20261230-09 (REQ-RAG-013) | 2026-12-30 by self-smoke | the check was too weak | Found beside the Codex repair, 30 Dec 2026, not repaired (outside the nine findings): Episodes hides the whole Talking shots block, the This Mac (TechieRag) choice with it, when ComfyUI's talkinghead node is not installed (EpisodeService ClipsReady asks FilmClips.ReadyProblemAsync with moving shots) |
| MISS-TrStudio-20261224-04 (REQ-FN-185) | 2026-12-24 by agent-review | the check was too weak | Episodes never tells you which ComfyUI file or node is missing; the film choices just disappear. |
| MISS-TrStudio-20261224-03 (REQ-UI-208) | 2026-12-24 by owner | the check was too weak | Install video models queued all 11 files, about 117 GB, when one talking shot needs only the 4 H3 files, 61.7 GB; the screen did not say how many GB would come. |
| MISS-TrStudio-20261224-02 (REQ-UI-209) | 2026-12-24 by owner | the check was too weak | On a new rented computer with no files the screen said 'All files are in: 11 of 11' and never 'Ready to install': it showed the 23 Dec computer's file rows (same saved server entry). 4 paid minutes lost. |
| MISS-TrStudio-20261224-01 (REQ-UI-209) | 2026-12-24 by owner | the check was too weak | On a fresh rented computer with no video files, RunPod & Ops showed 'All files are in: 11 of 11' and never 'Ready to install'. The reused rented server row (made 22 Dec) kept its last test's file list from the 23 Dec computer; VideoFilesIn = CountOn(server) read that stale list until a new test at 1 |
| MISS-TrStudio-20261223-16 (REQ-UI-206) | 2026-12-23 by owner | the check was too weak | Cartoon reels with Shots made on Rented computer: the shot reached the rented computer and was refused at once, This model needs a picture (image) and none was given; the result values replaced the plan values, so the first picture's id was lost |
| MISS-TrStudio-20261223-15 (REQ-UI-208) | 2026-12-23 by owner | the check was too weak | The queue's cost line stayed at ran 0:01 · $0.052 for nine minutes while the computer cost money, and 0 active hid eleven failed files |
| MISS-TrStudio-20261223-14 (REQ-UI-207) | 2026-12-23 by owner | the check was too weak | With the Hugging Face key saved, RunPod answered 422 Request validation failed for all 11 files: the start sent the whole download script with the 870-letter key four times as one argument (6,110-6,690 letters); RunPod takes at most 4,096 an argument |
| MISS-TrStudio-20261223-10 (REQ-FN-171) | 2026-12-23 by owner | the check was too weak | On the rented computer a waiting video file showed an earlier install's 1.2 / 1.2 GB · 100% and the files came anonymous in one stream at 0.1 MB/s |
| MISS-TrStudio-20261223-02 (REQ-FN-184) | 2026-12-23 by owner | the check was too weak | A silent shot kept the face but not the asked action: the camera pushed in, the mouth opened and in a long movement a second person appeared |
| MISS-TrStudio-20261223-01 (REQ-UI-203) | 2026-12-23 by owner | the check was too weak | The film steps could not finish a film without the outside H3 program: talking and silent shots were made by it, against the owner's rule that models run only in ComfyUI |
| MISS-TrStudio-20261211-03 (REQ-UI-076) | 2026-12-11 by owner | the check was too weak | Model Library shows only six models and has no search of the source and no box for a model's address, so the model the guide names cannot be found or downloaded; the dot touches 1 sources enabled |
| MISS-TrStudio-20261211-02 (REQ-UI-074) | 2026-12-11 by owner | the check was too weak | Model Sources: Test before Save is refused, the row stays Not tested after a passed test until Save, no Delete, the address is not filled for Hugging Face or Civitai, the status dot touches its word |
| MISS-TrStudio-20261211-01 (REQ-FN-129) | 2026-12-11 by owner | the check was too weak | The cable server answered and listed its models but the card still says Not connected, while Registry and Providers shows ComfyUI Connected with the home address and a MuseTalk model never added |
| MISS-TrStudio-20261210-36 (REQ-FN-097) | 2026-12-10 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-34 (REQ-FN-097) | 2026-12-10 by owner | the app's spec | I tried to connect RunPod and got: The key could not be kept on this Mac (the system refused to protect it). Nothing was switched on. The installed Release app was signed ad hoc with no Keychain group |
| MISS-TrStudio-20261210-04 (REQ-UI-192) | 2026-12-10 by owner | the check was too weak | A stray { shows on Hardware & Setup above the server form: the form block lost its @if and its brace prints as text |
| MISS-TrStudio-20261210-03 (REQ-FN-163) | 2026-12-10 by owner | the check was too weak | A stray { shows under Captions on Episodes: the Language block lost its @if and its brace prints as text |
| MISS-TrStudio-20261209-54 (REQ-UI-192) | 2026-12-09 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-48 (REQ-FN-163) | 2026-12-09 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261129-06 (REQ-FN-042) | 2026-11-29 by owner | the check was too weak | Multi-shot: no visible progress beyond a line of text and no player for the joined video, though it is in Gallery |
| MISS-TrStudio-20261127-28 (REQ-UI-104) | 2026-11-27 by owner | the check was too weak | Owner asks to remove the sentence about keys and the macOS Keychain from Registry & Providers; it belongs in the usage guide |
| MISS-TrStudio-20261127-12 (REQ-UI-103) | 2026-11-27 by owner | the check was too weak | RunPod & Ops showed figures, a Healthy worker with 2 workers and a generation log with stub-echo although nothing was connected |
| MISS-TrStudio-20261127-07 (REQ-FN-066) | 2026-11-27 by owner | the check was too weak | A Script preset and a Style preset say 'applied' and nothing changes: no script in Avatar studio, no style in Image studio |
| MISS-TrStudio-20261127-02 (REQ-UI-123) | 2026-11-27 by owner | the check was too weak | The new character's card shows initials AA, not a picture: Create character never made one |
| MISS-TrStudio-20261127-01 (REQ-FN-042) | 2026-11-27 by owner | the check was too weak | Multi-shot failed on shot 1: Venice said 'At least one visual input is required'; the character had no picture to send |
| MISS-TrStudio-20261123-03 (REQ-FN-116) | 2026-11-23 by owner | the check was too weak | End of owner run on the real Mac app: after Disconnect on Venice, the Venice key was still stored in the library under the text model's own row (venice-chat-google-gemma-4-26b-a4b-it). Cause: Connect copies the key to each Venice text model; Disconnect deleted only the provider's own row. |
| MISS-TrStudio-20261123-02 (REQ-UI-122) | 2026-11-23 by owner | the check was too weak | Owner test part 6 on the real Mac app: the first press on the clip's play button only loaded the clip; it played only after a second press on the player's own Play. Cause: AssetMedia set the clip's source and never started it, and the Mac web view refused media started outside a press. |
| MISS-TrStudio-20261123-01 (REQ-UI-132) | 2026-11-23 by owner | the check was too weak | Owner test part 4 on the real Mac app: typing sd35 in Find a model left all of Venice's models on view, so the three models could not be found as the guide says. Cause: @bind-Value:event="oninput" on the TrBlazeUI Input component wires a callback named oninput instead of ValueChanged. |
| MISS-TrStudio-20261122-27 (REQ-UI-117) | 2026-11-22 by owner | the check was too weak | After saving the Venice key two models the user never added appeared: 'Wan 3.0 image to video (Venice)' and 'Wan 3.0 reference to video (Venice)'. Cause: they are rows the app adds for every user (script 1700_VeniceWan3Rows.sql, switched on), shown as soon as Venice is connected |
| MISS-TrStudio-20261117-38 (REQ-FN-053) | 2026-11-17 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-33 (REQ-FN-038) | 2026-11-17 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-29 (REQ-FN-031) | 2026-11-17 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-27 (REQ-FN-028) | 2026-11-17 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-22 (REQ-FN-021) | 2026-11-17 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-21 (REQ-FN-020) | 2026-11-17 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-20 (REQ-FN-019) | 2026-11-17 by gate | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261115-09 (REQ-FN-047) | 2026-11-15 by owner | the check was too weak | ComfyUI import: every model file a graph names is reported missing, because the dependency scan never asks ComfyUI what it holds; so a freshly imported real graph (one naming a checkpoint) never reads known-good and Save as model stays disabled. Needs a real ComfyUI to fix and prove. |
| MISS-TrStudio-20261115-08 (REQ-FN-046) | 2026-11-15 by owner | the check was too weak | ComfyUI import: Run drew a made-up per-node progression ('Completed 5 of 5 nodes · live WebSocket preview') when the debug service could not be reached; it now says the service was not reached and shows no results |

## Fixed (370)

| Miss | Found | Closed | Whose gap | What went wrong |
|---|---|---|---|---|
| MISS-TrStudio-20261230-16 (REQ-UI-212) | 2026-12-30 by self-smoke | 2026-12-30 by log-miss | the check was too weak | Owner run 31 Dec, installed app: Episodes hid TechieRag without the ComfyUI talking node, then the run itself stopped on that node, and a thinking writing model stopped the run with a raw JSON error |
| MISS-TrStudio-20261230-08 (REQ-FN-189) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 8: Hardware and Setup said Nothing is connected yet while TechieRag worked on this Mac. |
| MISS-TrStudio-20261230-07 (REQ-RAG-013) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 7: when both TechieRag tries of a scene failed the speech check, the better one was kept and the cartoon called Ready. |
| MISS-TrStudio-20261230-06 (REQ-RAG-013) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 6: a finished TechieRag cartoon was recorded as made by ComfyUI. |
| MISS-TrStudio-20261230-05 (REQ-UI-212) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 5: the direct call to TechieRag's shot maker skipped the length check for MP3 voice samples. |
| MISS-TrStudio-20261230-04 (REQ-RAG-012) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 4: Video studio opened again showed a 5 second TechieRag clip as 1 second with a wrong shape, because it read other field names than TechieRag writes. |
| MISS-TrStudio-20261230-03 (REQ-RAG-013) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 3: a cartoon scene too long for one shot was refused and the owner told to split it; BRD-369 says it is made in parts, in order. |
| MISS-TrStudio-20261230-02 (REQ-RAG-013) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 2: Episodes could show a ComfyUI run's result after the maker was changed to TechieRag, because both had the same run key. |
| MISS-TrStudio-20261230-01 (REQ-UI-212) | 2026-12-30 by agent-review | 2026-12-30 by log-miss | the check was too weak | Codex review 30 Dec 2026, finding 1: the TechieRag routes (Image studio, New Character, Video studio, Avatar studio, Cartoon reels, Episodes) went past the safety check and the recorded consent for a real person's face and voice. |
| MISS-TrStudio-20261229-04 (REQ-RAG-013) | 2026-12-29 by self-smoke | 2026-12-29 by log-miss | the check was too weak | Cartoon reels with This Mac (TechieRag): during each scene the reel's line read 'Making the shot: denoise enqueue 0 of 30' for the whole 20 to 50 minutes, while Video studio's line counted the steps; the line was saved only when the stage changed. |
| MISS-TrStudio-20261229-03 (REQ-RAG-011) | 2026-12-29 by self-smoke | 2026-12-29 by log-miss | the check was too weak | Video studio with MiniMax H3 · This Mac (TechieRag) picked at a 1400-point window: the TechieRag panel ran past the window's right edge and the name Avik ran into the heading Voice samples. |
| MISS-TrStudio-20261229-02 (REQ-FN-183) | 2026-12-29 by self-smoke | 2026-12-29 by log-miss | the app's spec | Cartoon reels could not get past writing for reel-06 (a story with no timings): the writer was never told a shot's length, so three local models gave 0 seconds for every shot and every plan was refused; next it was not told to name the location and props in each sequence, so the plan was refused aga |
| MISS-TrStudio-20261229-01 (REQ-FN-101) | 2026-12-29 by self-smoke | 2026-12-29 by log-miss | the app's spec | After a power cut the Mac restarted and macOS opened TrStudio before the network was up; the sign-in page asked once for the kept sign-in, got 'Sign-in service unreachable', and never tried again, so the kept sign-in was not used until the page was opened again. |
| MISS-TrStudio-20261223-13 (REQ-UI-204) | 2026-12-23 by gate | 2026-12-23 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261223-12 (REQ-UI-204) | 2026-12-23 by owner | 2026-12-23 by triage-and-fix | the check was too weak | After another ComfyUI server is made the default, Episodes offers no Wan 2.2 talking choice and the REQ-UI-204 test fails |
| MISS-TrStudio-20261223-11 (REQ-UI-202) | 2026-12-23 by owner | 2026-12-23 by triage-and-fix | the check was too weak | The test browser could not play the finished film: its sound went to the Mac speakers and its picture to the hardware decoder, which fail at random when headless |
| MISS-TrStudio-20261223-09 (REQ-UI-202) | 2026-12-23 by gate | 2026-12-23 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261223-08 (REQ-UI-202) | 2026-12-23 by gate | 2026-12-23 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261223-07 (REQ-UI-185) | 2026-12-23 by gate | 2026-12-23 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261223-06 (REQ-FN-159) | 2026-12-23 by gate | 2026-12-23 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261223-05 (REQ-FN-165) | 2026-12-23 by gate | 2026-12-23 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261223-04 (REQ-FN-185) | 2026-12-23 by gate | 2026-12-23 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261223-03 (REQ-FN-175) | 2026-12-23 by owner | 2026-12-23 by triage-and-fix | the check was too weak | With several speakers in one shot each line was padded to the whole shot, so played one after another the shot had long silences |
| MISS-TrStudio-20261222-05 (REQ-UI-193) | 2026-12-22 by gate | 2026-12-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261222-04 (REQ-FN-168) | 2026-12-22 by owner | 2026-12-22 by triage-and-fix | the check was too weak | The fallback disk cannot fit both video sets at once and Ops does not show an account check for retained computers or volumes |
| MISS-TrStudio-20261222-03 (REQ-UI-193) | 2026-12-22 by owner | 2026-12-22 by triage-and-fix | the check was too weak | Video Studio cannot select H3 or Wan 14B on the rented server or supply the scene, generated first frame and spoken line |
| MISS-TrStudio-20261222-02 (REQ-FN-169) | 2026-12-22 by owner | 2026-12-22 by triage-and-fix | the check was too weak | The wait for a rented video ends at 1501 seconds while the card still runs |
| MISS-TrStudio-20261222-01 (REQ-FN-171) | 2026-12-22 by owner | 2026-12-22 by triage-and-fix | the check was too weak | Model Library cannot install the complete H3 and Wan video sets, and a stalled transfer shows the same bytes forever |
| MISS-TrStudio-20261220-20 (REQ-UI-205) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261220-19 (REQ-FN-184) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261220-18 (REQ-FN-183) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261220-17 (REQ-UI-204) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261220-16 (REQ-UI-203) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261220-15 (REQ-FN-182) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-14 (REQ-UI-202) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-13 (REQ-NFR-035) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-12 (REQ-FN-178) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-11 (REQ-FN-177) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-10 (REQ-UI-201) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-09 (REQ-FN-181) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-08 (REQ-FN-176) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-07 (REQ-FN-175) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-06 (REQ-FN-174) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-05 (REQ-FN-180) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-04 (REQ-FN-179) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-03 (REQ-FN-173) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-02 (REQ-FN-172) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261220-01 (REQ-UI-200) | 2026-12-20 by gate | 2026-12-20 by fix-issues | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261217-02 (REQ-UI-201) | 2026-12-17 by owner | 2026-12-17 by triage-and-fix | the check was too weak | He cannot play a cartoon video inside the Mac app |
| MISS-TrStudio-20261217-01 (REQ-FN-179) | 2026-12-17 by owner | 2026-12-17 by triage-and-fix | the app's spec | New Character has no way to keep a finished picture as it is: only words, or a photo that a picture model draws again |
| MISS-TrStudio-20261216-13 (REQ-NFR-035) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-12 (REQ-FN-178) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-11 (REQ-FN-177) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-10 (REQ-UI-201) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-09 (REQ-FN-181) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-08 (REQ-FN-176) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-07 (REQ-FN-175) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-06 (REQ-FN-174) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-05 (REQ-FN-180) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-04 (REQ-FN-179) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-03 (REQ-FN-173) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-02 (REQ-FN-172) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261216-01 (REQ-UI-200) | 2026-12-16 by gate | 2026-12-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261211-05 (REQ-FN-168) | 2026-12-11 by owner | 2026-12-22 by triage-and-fix | the check was too weak | RunPod and Ops says not connected while it shows the balance; Pick a card lists nothing; it asks for a port address, cards to try and an image nobody can know; Connect RunPod sends me to Registry and Providers |
| MISS-TrStudio-20261211-04 (REQ-FN-165) | 2026-12-11 by owner | 2026-12-23 by triage-and-fix | the check was too weak | Episodes with either server says ComfyUI has no video model in TrStudio yet and lists no video model |
| MISS-TrStudio-20261210-35 (REQ-NFR-033) | 2026-12-10 by owner | 2026-12-10 by triage-and-fix | the check was too weak | The user's guide is complete rocket science, very tough to follow: what has been done, what not, what to do, what not to do |
| MISS-TrStudio-20261210-33 (REQ-FN-099) | 2026-12-10 by owner | 2026-12-10 by triage-and-fix | the check was too weak | On the login page it still says remember me for 30 days; it should be just Remember me |
| MISS-TrStudio-20261210-32 (REQ-FN-171) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-31 (REQ-FN-170) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-30 (REQ-FN-169) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-29 (REQ-FN-168) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-28 (REQ-UI-182) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-27 (REQ-UI-181) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-26 (REQ-FN-161) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-25 (REQ-FN-160) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-24 (REQ-FN-159) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-23 (REQ-UI-178) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-22 (REQ-UI-177) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-21 (REQ-FN-157) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-20 (REQ-FN-156) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-19 (REQ-UI-176) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-18 (REQ-FN-149) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261210-17 (REQ-UI-166) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-16 (REQ-UI-165) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-15 (REQ-FN-146) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-14 (REQ-FN-145) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-13 (REQ-UI-164) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-12 (REQ-FN-144) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-11 (REQ-FN-143) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-10 (REQ-UI-163) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-09 (REQ-FN-142) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-08 (REQ-FN-141) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-07 (REQ-UI-151) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-06 (REQ-UI-139) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261210-05 (REQ-UI-138) | 2026-12-10 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261210-02 (REQ-NFR-028) | 2026-12-10 by owner | 2026-12-10 by log-miss | the check was too weak | A build was called working without a start: the night's run reported the Release Mac app as installed and working, never started it, and it stopped at launch (Dapper cannot generate code in an ahead-of-time Release build). |
| MISS-TrStudio-20261210-01 (REQ-NFR-033) | 2026-12-10 by production | 2026-12-10 by log-miss | said and ignored | Agent ran the full unit suite (which includes live ComfyUI tests on the mini) without first checking pgrep -x h3; the owner's reel was running h3, and a live photo-character test queued a FLUX job on the mini's ComfyUI that competed with it until the agent interrupted that one job. |
| MISS-TrStudio-20261209-56 (REQ-FN-167) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-55 (REQ-FN-166) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-53 (REQ-NFR-029) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-52 (REQ-UI-191) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-51 (REQ-FN-164) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-50 (REQ-UI-190) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-49 (REQ-UI-189) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-47 (REQ-UI-188) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-46 (REQ-UI-187) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-45 (REQ-UI-186) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-44 (REQ-FN-162) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-43 (REQ-UI-185) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-42 (REQ-UI-182) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-41 (REQ-UI-181) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-40 (REQ-UI-180) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-39 (REQ-FN-161) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-38 (REQ-FN-160) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-37 (REQ-FN-159) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-36 (REQ-FN-158) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-35 (REQ-UI-178) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-34 (REQ-UI-177) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-33 (REQ-FN-157) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-32 (REQ-FN-156) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-31 (REQ-FN-155) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261209-30 (REQ-UI-176) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-29 (REQ-FN-154) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-28 (REQ-FN-152) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-27 (REQ-UI-175) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-26 (REQ-FN-151) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-25 (REQ-FN-150) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-24 (REQ-UI-174) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-23 (REQ-FN-153) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-22 (REQ-FN-148) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-21 (REQ-UI-172) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-20 (REQ-UI-171) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-19 (REQ-UI-169) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-18 (REQ-UI-166) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-17 (REQ-UI-165) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-16 (REQ-FN-146) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-15 (REQ-FN-145) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-14 (REQ-UI-164) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-13 (REQ-FN-144) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-12 (REQ-FN-143) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-11 (REQ-UI-163) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-10 (REQ-FN-142) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-09 (REQ-FN-141) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-08 (REQ-UI-151) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-07 (REQ-UI-139) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-06 (REQ-UI-137) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-05 (REQ-UI-136) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-04 (REQ-FN-128) | 2026-12-09 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261209-03 (REQ-UI-191) | 2026-12-09 by production | 2026-12-10 by amend-docs | the app's spec | The Hardware and Setup mockup does not fit a 390 px window: its Talking video program card lays its limits line out 624 px wide, so mockup parity at 390 px asks the app to wrap a line as a page wider than the phone would |
| MISS-TrStudio-20261209-02 (REQ-FN-165) | 2026-12-09 by production | 2026-12-10 by amend-docs | the app's spec | The Episodes mockup, amended 9 Dec 2026, marks Local (ComfyUI on Mini) as the selected model and draws the paid-only Resolution buttons beside the Local-only ComfyUI server pick, server note and Music tick, with no data-tf-state marking either group, so no screen can match its first view |
| MISS-TrStudio-20261209-01 (REQ-UI-180) | 2026-12-09 by owner | 2026-12-10 by triage-and-fix | the app's spec | The app assumed ComfyUI, the video program, the voice and the speech check run on the same Mac as the app; 127.0.0.1 was written into the code and the self-check. |
| MISS-TrStudio-20261204-03 (REQ-FN-147) | 2026-12-04 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261204-02 (REQ-UI-167) | 2026-12-04 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261204-01 (REQ-FN-144) | 2026-12-04 by owner | 2026-12-04 by log-miss | the check was too weak | A finished episode started with 2.5 seconds of plain black and ended with 3.5: the hook and closing cards were black because this Mac's ffmpeg cannot draw text, and no check looked at the frames. |
| MISS-TrStudio-20261202-08 (REQ-FN-154) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261202-07 (REQ-FN-152) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261202-06 (REQ-UI-175) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261202-05 (REQ-FN-151) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261202-04 (REQ-FN-150) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261202-03 (REQ-UI-174) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261202-02 (REQ-FN-149) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261202-01 (REQ-FN-153) | 2026-12-02 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261130-05 (REQ-FN-148) | 2026-11-30 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261130-04 (REQ-UI-172) | 2026-11-30 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261130-03 (REQ-UI-171) | 2026-11-30 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261130-02 (REQ-UI-169) | 2026-11-30 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261130-01 (REQ-UI-168) | 2026-11-30 by gate | 2026-12-10 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261129-05 (REQ-UI-149) | 2026-11-29 by owner | 2026-12-10 by triage-and-fix | the check was too weak | Prompt Studio attach button does not work with Gemma 4 (takes pictures) |
| MISS-TrStudio-20261129-04 (REQ-FN-127) | 2026-11-29 by owner | 2026-12-10 by triage-and-fix | the check was too weak | No difference to see between the picture with the style and the one without; nothing shows which style was used |
| MISS-TrStudio-20261129-03 (REQ-UI-141) | 2026-11-29 by owner | 2026-12-10 by triage-and-fix | the check was too weak | A style preset opened Image Studio with the character's earlier picture on it |
| MISS-TrStudio-20261129-02 (REQ-UI-143) | 2026-11-29 by owner | 2026-12-10 by triage-and-fix | the check was too weak | Render tier still reads Fast, High, Premium instead of Local and Paid (decided 27 Nov) |
| MISS-TrStudio-20261129-01 (REQ-FN-131) | 2026-11-29 by owner | 2026-12-10 by triage-and-fix | the check was too weak | Render said Talking-head clip rendered and the preview showed nothing; Export said Exported and wrote no file |
| MISS-TrStudio-20261127-32 (REQ-FN-133) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Compare video across models, with the total price confirmed before sending |
| MISS-TrStudio-20261127-31 (REQ-FN-132) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Compare pictures across two to four models, blind, rated 1 to 5, then revealed and kept |
| MISS-TrStudio-20261127-30 (REQ-UI-151) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Switch and Sign out live in the user menu, not the side menu |
| MISS-TrStudio-20261127-29 (REQ-UI-150) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Every drop-down is the library's own, its text the size of the rest of the screen |
| MISS-TrStudio-20261127-27 (REQ-UI-149) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Prompt studio's text-only or image-attach label follows the chosen model |
| MISS-TrStudio-20261127-26 (REQ-UI-148) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | The text model card says what it is for, where its list comes from, and which provider to connect |
| MISS-TrStudio-20261127-25 (REQ-UI-147) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Venice models are chosen in a searchable tick-box drop-down; only chosen models are listed below |
| MISS-TrStudio-20261127-24 (REQ-UI-146) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Image results explain or drop batch, show the seed beside the picture, and offer Show in Finder |
| MISS-TrStudio-20261127-23 (REQ-UI-145) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Prompt and Generate are at the top of Image and Video studio; Upscale and Restore under Export |
| MISS-TrStudio-20261127-22 (REQ-UI-144) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Avatar studio's preview follows 9:16 or 16:9 |
| MISS-TrStudio-20261127-21 (REQ-UI-143) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Tier choice filters the model list; only the chosen tier's detail shows; cost shows after a button press |
| MISS-TrStudio-20261127-20 (REQ-UI-142) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Avatar studio has Script, Multi-shot and Digital twin as three tabs; each fits a 1920x1080 window |
| MISS-TrStudio-20261127-19 (REQ-FN-131) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Premium render calls HeyGen with the key from Registry & Providers; no tier returns a stand-in clip |
| MISS-TrStudio-20261127-18 (REQ-UI-141) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Arriving in Image or Video studio with a new prompt clears the old result |
| MISS-TrStudio-20261127-17 (REQ-UI-140) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Prompt Studio's chat shows the tokens of that chat; the top shows the month |
| MISS-TrStudio-20261127-16 (REQ-FN-130) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Venice pictures come without a watermark |
| MISS-TrStudio-20261127-15 (REQ-FN-129) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | ComfyUI has one true connected state everywhere, and Add provider pre-selects nothing |
| MISS-TrStudio-20261127-14 (REQ-UI-139) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Switch to Management lands on Hardware & Setup |
| MISS-TrStudio-20261127-13 (REQ-UI-138) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | RunPod & Ops shows no made-up figure; with nothing connected it says so and offers Connect |
| MISS-TrStudio-20261127-11 (REQ-UI-137) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Library tiles are tidy and a list view has Use and Edit on each row |
| MISS-TrStudio-20261127-10 (REQ-UI-136) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Tags are explained and the Library search finds by tag |
| MISS-TrStudio-20261127-09 (REQ-FN-128) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Avatar studio saves its script to the Library; Image and Video studio save a style |
| MISS-TrStudio-20261127-08 (REQ-FN-127) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | A script preset fills Avatar studio's script; a style preset is added to Image and Video studio prompts with a removable chip |
| MISS-TrStudio-20261127-06 (REQ-FN-126) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Character Bible notes can be added, changed and deleted, and Script-assist uses them |
| MISS-TrStudio-20261127-05 (REQ-FN-125) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Multi-shot sends the character's picture as shot 1's reference and refuses without one |
| MISS-TrStudio-20261127-04 (REQ-UI-135) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | A character's name is the one the creator types |
| MISS-TrStudio-20261127-03 (REQ-FN-124) | 2026-11-27 by owner | 2026-11-27 by triage-and-fix | the app's spec | Create character makes the character's picture from its prompt |
| MISS-TrStudio-20261122-29 (REQ-UI-083) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | On the real app a made-up Venice key showed 'Connected. Venice accepted the key.' Cause: the connection test listed Venice's models, which Venice answers for any key; only /api_keys/rate_limits checks the key (found 23 Nov 2026 during the owner's-test run) |
| MISS-TrStudio-20261122-28 (REQ-UI-071) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Registry & Providers: a switch, a list of models that cannot be used, a key column where an address the app knows must be typed, an Add model panel with a Params schema table; the owner could not work out how to use a provider |
| MISS-TrStudio-20261122-26 (REQ-UI-075) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | In the 'Enable Unrestricted (NSFW) mode?' dialog, Cancel is plain text squeezed against the purple button and does not respond. Cause: TrBlazeUI's AlertDialogCancel renders bare text; the same panel fault (nested or text-only Cancel) was in Library, Prompt studio and Model Sources |
| MISS-TrStudio-20261122-25 (REQ-UI-113) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Clicking the name opens the Account and Sign out menu half off the screen; the page shifts sideways and gets a horizontal scroll bar |
| MISS-TrStudio-20261122-24 (REQ-UI-070) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | 'Disk space low: only 113 GB of 647 GB is free' links to RunPod & Ops; the Network volume mount step says 'no backing setup step yet' and its Start does nothing |
| MISS-TrStudio-20261122-23 (REQ-UI-005) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | The top bar reads 'TrStudio > Hardware & Setup'; the app's name is not a step of a path |
| MISS-TrStudio-20261122-22 (REQ-UI-001) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | The Login card shows an APPMANAGER block about identity, licence and userId, and 'Workspace not set up yet? See the setup gate'; the card must hold only the sign-in fields, Remember me, Sign in, Forgot password and Create an account |
| MISS-TrStudio-20261122-21 (REQ-UI-084) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Add model: the Provider list did not offer Venice although its key was saved and tested. Cause: under the Mac app's CSS zoom (1.5) popups were placed at 1.5 times their position, so the list began at the window's bottom edge and Venice was below it |
| MISS-TrStudio-20261122-20 (REQ-FN-104) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: Cmd+= makes boxes, fields, buttons and the logo bigger and leaves every label the same tiny size; first open on the 4K monitor starts enlarged with unreadable text. Cause: in the Mac app's iPad-family WebKit, -webkit-text-size-adjust:100% (TrBlazeUI's base style) divides every font siz |
| MISS-TrStudio-20261122-19 (REQ-UI-011) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: a character card shows a placeholder although the character has a picture. Cause: the card draws an initial on a gradient and never loads the character's saved picture. |
| MISS-TrStudio-20261122-18 (REQ-UI-051) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: every picture and clip shows a placeholder tile instead of a real thumbnail or poster frame, and a clip cannot be played. Cause: the screens were built from the mockups' gradient art classes (art-a/b/c, art-v) and never load the saved file through the existing assets/{id}/content route |
| MISS-TrStudio-20261122-17 (REQ-UI-050) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: every picture and clip shows a placeholder tile instead of a real thumbnail or poster frame, and a clip cannot be played. Cause: the screens were built from the mockups' gradient art classes (art-a/b/c, art-v) and never load the saved file through the existing assets/{id}/content route |
| MISS-TrStudio-20261122-16 (REQ-UI-010) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Same too-short wait as REQ-UI-086 (owner 21 Nov asked to look): Avatar studio's submit polls 8 times 200 ms (1.6 s) and then reports the job as not blocked, so a real render is left running with nothing shown. |
| MISS-TrStudio-20261122-15 (REQ-UI-071) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: HeyGen, fal.ai and RunPod are switched on although no key is entered; fifteen models listed with no provider connected, including Stub Echo, Stub Voice and rows that answer DEV SYNTHETIC; the line under the title is written for a developer. Causes: AdminRegistry lists a known provider |
| MISS-TrStudio-20261122-14 (REQ-UI-005) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: the round T at the top right signed me out on one click, by accident. Cause: MainLayout wires the user chip straight to SignOutAsync (by design: the identity chip doubles as the sign-out control); it shows an initial, not the first name. |
| MISS-TrStudio-20261122-13 (REQ-UI-080) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: a green API pill shows in the header although there is no API a user knows about. Cause: ApiStatusIndicator is left over from the phase 1-2 client/server design and polls the app's own in-process health, so it is always green. Also the role (admin) stands beside the logo, not with the |
| MISS-TrStudio-20261122-12 (REQ-UI-070) | 2026-11-22 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Owner 21 Nov: a green Node healthy pill shows with nothing connected and nobody knows what it means. Cause: the pill words the in-app readiness check in server terms (node) with no plain explanation; page text also says node. |
| MISS-TrStudio-20261122-11 (REQ-FN-101) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261122-10 (REQ-FN-100) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261122-09 (REQ-UI-123) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-08 (REQ-UI-122) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-07 (REQ-UI-121) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-06 (REQ-UI-120) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-05 (REQ-UI-119) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-04 (REQ-UI-114) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-03 (REQ-UI-113) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-02 (REQ-UI-112) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261122-01 (REQ-UI-106) | 2026-11-22 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-16 (REQ-UI-060) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261121-15 (REQ-UI-020) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261121-14 (REQ-UI-082) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-13 (REQ-UI-081) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-12 (REQ-UI-080) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261121-11 (REQ-UI-076) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-10 (REQ-UI-075) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-09 (REQ-UI-073) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-08 (REQ-UI-072) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-07 (REQ-UI-071) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261121-06 (REQ-UI-070) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261121-05 (REQ-UI-060) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-04 (REQ-UI-051) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261121-03 (REQ-UI-050) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261121-02 (REQ-UI-020) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261121-01 (REQ-UI-011) | 2026-11-21 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261119-01 (REQ-UI-086) | 2026-11-19 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Image studio ends on Ready with no picture when a real Venice model takes more than 2 seconds; the picture is saved but not shown |
| MISS-TrStudio-20261118-04 (REQ-UI-070) | 2026-11-18 by owner | 2026-11-18 by log-miss | the app's spec | Hardware's mockup still drew the old Python and ComfyUI download steps after decision 17B, so the render check failed; and on open the address field showed the default, not the kept address, when the kept one did not answer. Mockup and page fixed |
| MISS-TrStudio-20261118-03 (REQ-NFR-010) | 2026-11-18 by owner | 2026-11-18 by log-miss | the check was too weak | REQ-NFR-010's browser test inserted fixed row ids, so a second run on the same host hit the unique key on the kept fresh row; ids now unique per run |
| MISS-TrStudio-20261118-02 (REQ-FN-010) | 2026-11-18 by owner | 2026-11-18 by log-miss | the framework never said it | REQ-FN-010's browser test still checked the replaced acceptance (provision Python on Hardware) after decision 17B changed it; rewritten to the Mac acceptance |
| MISS-TrStudio-20261118-01 (REQ-FN-009) | 2026-11-18 by owner | 2026-11-18 by log-miss | the framework never said it | Hardware's ComfyUI badge stayed orange after a successful connect: the TrBlazeUI Badge kept its first Class (TR-016); fixed with @key; about 5 minutes to find (builder's smoke) |
| MISS-TrStudio-20261117-79 (REQ-FN-025) | 2026-11-17 by owner | 2026-11-17 by log-miss | the app's spec | Gallery mockup gave each tile's picture art a fixed colour, but the art stands for the user's own picture, so its colour is data; the mockup now marks the tile art as sample data |
| MISS-TrStudio-20261117-78 (REQ-FN-067) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-77 (REQ-FN-065) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-76 (REQ-FN-054) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-75 (REQ-FN-040) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-74 (REQ-FN-039) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-73 (REQ-FN-036) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-72 (REQ-FN-034) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-71 (REQ-FN-033) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-70 (REQ-FN-029) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-69 (REQ-FN-025) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-68 (REQ-FN-024) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-67 (REQ-FN-023) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-66 (REQ-FN-022) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-65 (REQ-FN-014) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-64 (REQ-UI-082) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-63 (REQ-UI-081) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-62 (REQ-UI-080) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-61 (REQ-UI-076) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-60 (REQ-UI-073) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | the check was too weak | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-59 (REQ-UI-070) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-58 (REQ-UI-060) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-57 (REQ-UI-052) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-56 (REQ-UI-051) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-55 (REQ-UI-050) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | the check was too weak | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-54 (REQ-UI-030) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-53 (REQ-UI-020) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | the check was too weak | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-52 (REQ-UI-011) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-51 (REQ-UI-010) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | the check was too weak | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-50 (REQ-UI-005) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-49 (REQ-FN-051) | 2026-11-17 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Video studio's image-to-video sent only the start frame's file name, never the picture (same cause as REQ-FN-052); fixed. Live Venice clip 18 Nov: asked 2 s 9:16, got 480x848 2.04 s (/bin/zsh.05) |
| MISS-TrStudio-20261117-48 (REQ-FN-052) | 2026-11-17 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Video studio sent only the pinned frames' file names, never the pictures, so the model never saw them (also the start frame of every image-to-video job). Fixed: each frame is uploaded as the creator's own picture and sent as sourceAssetId / endImageAssetId; check p2-venice.spec.ts REQ-FN-052 |
| MISS-TrStudio-20261117-47 (REQ-FN-010) | 2026-11-17 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Real Mac app: Provision isolated Python refused the host as 'Mac Catalyst (Arm64)' (same Catalyst-is-not-macOS cause), and the row stayed at 0 % with the failure seen only after Logs (the page never followed the step). Both fixed (HostPlatform.IsMac; the page follows a running step). Then macOS refu |
| MISS-TrStudio-20261117-46 (REQ-FN-008) | 2026-11-17 by owner | 2026-11-17 by triage-and-fix | the check was too weak | Real Mac app: Hardware & Setup said MPS + CoreML Unavailable, CPU only, and no GPU cores, on an Apple Silicon Mac. Root cause: inside the Mac app the engine is a Mac Catalyst process and IsOSPlatform(OSX) is false there, so the Apple probe never ran; the check ran only as plain macOS. Fixed with Hos |
| MISS-TrStudio-20261117-45 (REQ-FN-016) | 2026-11-17 by owner | 2026-11-17 by triage-and-fix | said and ignored | Login's Sign in measured as neutral against the mockup's accent: the mockup's sign-in id sat on a plain wrapper, not on the button; moved onto the button (parity now PASS at 1280/390, light and dark) |
| MISS-TrStudio-20261117-44 (REQ-UI-001) | 2026-11-17 by owner | 2026-11-17 by triage-and-fix | said and ignored | Login's Sign in measured as neutral against the mockup's accent: the mockup's sign-in id sat on a plain wrapper, not on the button; moved onto the button (parity now PASS at 1280/390, light and dark) |
| MISS-TrStudio-20261117-43 (REQ-UI-040) | 2026-11-17 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Model box cut a long seeded model name at 1280 px (owner screen check 17 Nov); fixed with a wrapping label, check video-model-fit.spec.ts |
| MISS-TrStudio-20261117-42 (REQ-RAG-005) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-41 (REQ-FN-067) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-40 (REQ-FN-065) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-39 (REQ-FN-054) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-37 (REQ-FN-052) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-36 (REQ-FN-051) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-35 (REQ-FN-040) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-34 (REQ-FN-039) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-32 (REQ-FN-036) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-31 (REQ-FN-034) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-30 (REQ-FN-033) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-28 (REQ-FN-029) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-26 (REQ-FN-025) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-25 (REQ-FN-024) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-24 (REQ-FN-023) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-23 (REQ-FN-022) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-19 (REQ-FN-014) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-18 (REQ-UI-082) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-17 (REQ-UI-081) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-16 (REQ-UI-080) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-15 (REQ-UI-076) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-14 (REQ-UI-073) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-13 (REQ-UI-070) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-12 (REQ-UI-060) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-11 (REQ-UI-052) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-10 (REQ-UI-051) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-09 (REQ-UI-050) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-08 (REQ-UI-040) | 2026-11-17 by gate | 2026-11-22 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261117-07 (REQ-UI-030) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-06 (REQ-UI-020) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-05 (REQ-UI-011) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-04 (REQ-UI-010) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-03 (REQ-UI-005) | 2026-11-17 by gate | 2026-11-18 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261117-02 (REQ-FN-116) | 2026-11-17 by owner | 2026-11-17 by triage-and-fix | the app's spec | Owner asked to remove the placeholder HeyGen key through the app's own screen, but Registry & providers has no way to remove a key: the engine's delete route was never given a button, and no requirement asked for one. |
| MISS-TrStudio-20261117-01 (REQ-UI-040) | 2026-11-17 by owner | 2026-11-22 by triage-and-fix | the check was too weak | Video studio's Model box cuts a long seeded model name at 1280 px. Root cause: the box is a one-line native select in a 320 px column (240 px for text); names of 264-350 px were cut, and the sweep only checked that the screen rendered, never that the chosen text fit. Fixed: the chosen name is drawn |
| MISS-TrStudio-20261116-09 (REQ-FN-097) | 2026-11-16 by owner | 2026-11-17 by triage-and-fix | the app's spec | A Mac Catalyst app can only use the data protection keychain, whose access group must be authorised by a Mac provisioning profile; the design never said so, so the unsigned app cannot keep keys or a kept sign-in |
| MISS-TrStudio-20261116-08 (REQ-FN-016) | 2026-11-16 by owner | 2026-11-16 by amend-docs | the app's spec | AppManager sends its own role names (user 1 Admin, user 2 Manager); TrStudio read Admin as Operator and never knew Admin=Owner, Manager=Operator, User=Creator, so both test users landed wrong |
| MISS-TrStudio-20261116-07 (REQ-UI-005) | 2026-11-16 by owner | 2026-11-16 by triage-and-fix | the check was too weak | Real Mac app at 390 wide: choosing a screen from the folded menu left the menu sheet open over that screen (and over the page after widening back). Fixed: the sidebar closes the phone menu on every route change |
| MISS-TrStudio-20261116-06 (REQ-UI-010) | 2026-11-16 by owner | 2026-11-16 by triage-and-fix | the check was too weak | Real Mac app @1280: the Render tier column covered the Script box; under the app's CSS zoom (about 1.27) neither the 1100px media query nor a container query folds the 300 + 1fr + 300 studio grid. Fixed: the studio row wraps by itself (flex-wrap), same wide layout; zoom tests at 1.25 and 1.6 in Chro |
| MISS-TrStudio-20261116-05 (REQ-FN-094) | 2026-11-16 by owner | 2026-11-16 by triage-and-fix | the check was too weak | Real Mac app: a job closed mid-run (stub, 10%) was marked Failed with 'TrStudio was closed while this job was running' on the next open, but the reason showed nowhere: Account's Recent jobs reads the generation log, which the start-up marking never wrote. Fixed: the marking writes the failed log row |
| MISS-TrStudio-20261116-04 (REQ-FN-104) | 2026-11-16 by owner | 2026-11-16 by triage-and-fix | the check was too weak | Real Mac app: at the default 1.6 zoom the sidebar of every signed-in screen drew 1.6 windows tall; its footer (Sign out, surface switch) sat at y=2377 in a window ending at 1651, out of reach. Fixed: full-height utilities divide by --tr-zoom; the sidebar scrolls and pins its footer |
| MISS-TrStudio-20261116-03 (REQ-FN-099) | 2026-11-16 by owner | 2026-11-16 by triage-and-fix | the check was too weak | Real Mac app: with Remember me ticked, sign-in as test user 1 failed outright ('Sign-in failed'): keeping the sign-in uses the Keychain, which refuses this unsigned build (MissingEntitlement). Fixed: the person is signed in for the session and told the sign-in could not be kept |
| MISS-TrStudio-20261116-02 (REQ-FN-096) | 2026-11-16 by owner | 2026-11-16 by triage-and-fix | the check was too weak | Real Mac app: saving a key on Registry & providers failed with 'Couldn't store provider keys — check your admin session'; the real cause is the macOS Keychain refusing this unsigned build (MissingEntitlement), so no Keychain item is made and no key is kept. Fixed: the page now says the Keychain refu |
| MISS-TrStudio-20261116-01 (REQ-FN-086) | 2026-11-16 by owner | 2026-11-16 by triage-and-fix | the check was too weak | Real Mac app: sign-in as test user 1 refused with 'A public API key call must name its device in the X-Device-Id header (1 to 200 characters)'; the app sent no device id. Fixed: a per-install id kept in the data folder is sent as X-Device-Id |
| MISS-TrStudio-20261115-07 (REQ-UI-004) | 2026-11-15 by owner | 2026-11-17 by triage-and-fix | the check was too weak | Setup required: the Waiting for admin setup badge used a blended amber, not the design's --warn family (app side changed); the mockup's Local library ready badge had no .badge.ok style (mockup side changed) |
| MISS-TrStudio-20261115-06 (REQ-FN-015) | 2026-11-15 by owner | 2026-11-15 by triage-and-fix | the check was too weak | Register: the chosen account type colour differs from the mockup (same defect as REQ-UI-002, app side changed) |
| MISS-TrStudio-20261115-05 (REQ-UI-002) | 2026-11-15 by owner | 2026-11-15 by triage-and-fix | the check was too weak | Register: the chosen account type is drawn as a solid primary button; the design's Selected/active rule and the mockup draw it as a brand-soft segment with brand-ink text (app side changed) |
| MISS-TrStudio-20261115-04 (REQ-FN-016) | 2026-11-15 by gate | 2026-11-17 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261115-03 (REQ-FN-015) | 2026-11-15 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261115-02 (REQ-UI-002) | 2026-11-15 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261115-01 (REQ-UI-001) | 2026-11-15 by gate | 2026-11-17 by triage-and-fix | not sorted | no sentence recorded (regression, src) |
| MISS-TrStudio-20261114-24 (REQ-UI-095) | 2026-11-14 by owner | 2026-11-15 by triage-and-fix | the check was too weak | A refused Venice video call whose answer gives its reset time in milliseconds crashed the error reader (ArgumentOutOfRangeException), and a 400 dropped the fields Venice named, so Venice's own reason never reached the screen |
| MISS-TrStudio-20261114-23 (REQ-FN-104) | 2026-11-14 by owner | 2026-11-15 by triage-and-fix | the app's spec | Zoom keeps the Mac app's screens laid out to the window |
| MISS-TrStudio-20261114-22 (REQ-FN-077) | 2026-11-14 by owner | 2026-11-15 by triage-and-fix | the check was too weak | The fixed-character check uses a stand-in model id without 'reference-to-video', so the tick it expects after reload was never set |
| MISS-TrStudio-20261114-21 (REQ-UI-097) | 2026-11-14 by owner | 2026-11-15 by triage-and-fix | the check was too weak | The Fill from Venice check uses a stand-in model id without 'reference-to-video', so 'Keeps a fixed character' is rightly left unticked and the check fails |
| MISS-TrStudio-20261114-20 (REQ-UI-091) | 2026-11-14 by owner | 2026-11-15 by triage-and-fix | the check was too weak | The Image to video check clicks the words 'Image to video', but the tab reads 'Image → Video' and carries no test name |
| MISS-TrStudio-20261114-19 (REQ-UI-089) | 2026-11-14 by owner | 2026-11-15 by triage-and-fix | the check was too weak | The Text to video check never switches Video studio to Text to video, so the text-to-video rows are never listed |
| MISS-TrStudio-20261114-18 (REQ-UI-086) | 2026-11-14 by owner | 2026-11-15 by triage-and-fix | the check was too weak | Generating with a Venice model on Image studio shows a coloured stand-in tile with no Venice badge: the job-result call never says which provider made the picture |
| MISS-TrStudio-20261114-17 (REQ-UI-097) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-16 (REQ-UI-096) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-15 (REQ-UI-091) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-14 (REQ-UI-089) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-13 (REQ-UI-086) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-12 (REQ-UI-085) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-11 (REQ-FN-077) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-10 (REQ-UI-084) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-09 (REQ-UI-084) | 2026-11-14 by agent-review | 2026-11-15 by triage-and-fix | the check was too weak | On Registry and providers, opening Add or Edit model ended the page (a list carried a control name the library list cannot take), and a newly added model row was saved switched off so no studio listed it; both fixed. |
| MISS-TrStudio-20261114-08 (REQ-UI-075) | 2026-11-14 by gate | 2026-11-15 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-07 (REQ-UI-004) | 2026-11-14 by gate | 2026-11-17 by triage-and-fix | not sorted | no sentence recorded (partial-implementation, src) |
| MISS-TrStudio-20261114-06 (REQ-FN-014) | 2026-11-14 by agent-review | 2026-11-14 by triage-and-fix | the check was too weak | With personal mode off, Premium on Avatar studio was queued without checking the licence; the tier check was registered but never called, and the route now refuses with the upgrade message. |
| MISS-TrStudio-20261114-05 (REQ-FN-026) | 2026-11-14 by agent-review | 2026-11-14 by triage-and-fix | the check was too weak | Reproduce on Projects answered not found (the screen sent a job id where a log id was expected) and a reproduced run lost its seed and project; it now takes either id and keeps both. |
| MISS-TrStudio-20261114-04 (REQ-UI-005) | 2026-11-14 by agent-review | 2026-11-14 by triage-and-fix | the check was too weak | In light mode the green and amber status badges on eight screens used their tint colour for text, below 3:1 contrast; they now use darker text colours. |
| MISS-TrStudio-20261114-03 (REQ-UI-005) | 2026-11-14 by agent-review | 2026-11-15 by triage-and-fix | the check was too weak | The app frame and 18 phase-1 screens never carried their mockups' control names, so the screen checker graded every signed-in screen empty; the frame's names are added, the screens' own names wait for decision 11. |
| MISS-TrStudio-20261114-02 (REQ-UI-098) | 2026-11-14 by agent-review | 2026-11-14 by build-phase | the check was too weak | Alerts on Login, Register, Forgot password and four admin screens showed an empty gap instead of their icon: three icon names (alert-triangle, alert-circle, check-circle) are not in the icon package; the screens now use its names. |
| MISS-TrStudio-20261114-01 (REQ-FN-101) | 2026-11-14 by agent-review | 2026-11-14 by build-phase | the check was too weak | On the test host the sign-in-again notice flashed and vanished: Login's start-up ran twice (pre-render, then live), and the first run used up the kept sign-in; it now runs once after the first live render. |
| MISS-TrStudio-20261113-09 (REQ-UI-004) | 2026-11-13 by agent-review | 2026-11-14 by triage-and-fix | the check was too weak | On Setup required the theme toggle overlapped the card at phone width; auth screens now start below the toggle (pre-existing since phase 1). |
| MISS-TrStudio-20261113-08 (REQ-UI-004) | 2026-11-13 by agent-review | 2026-11-14 by triage-and-fix | the check was too weak | Login and Setup required never carried their mockups' control names, so the framework's screen check could not map them; the names were added (pre-existing since phase 1). |
| MISS-TrStudio-20261113-07 (REQ-UI-098) | 2026-11-13 by agent-review | 2026-11-13 by build-phase | the check was too weak | The headless checks typed before the screen was interactive, so the typing was lost and the click waited on a disabled button. |
| MISS-TrStudio-20261113-06 (REQ-NFR-020) | 2026-11-13 by agent-review | 2026-11-13 by build-phase | the framework never said it | The test host was marked not publishable, which broke the framework's boot step that publishes it before running. |
| MISS-TrStudio-20261113-05 (REQ-UI-099) | 2026-11-13 by agent-review | 2026-11-13 by build-phase | the app's spec | An unreachable sign-in service showed a technical error with its address instead of the plain message. |
| MISS-TrStudio-20261113-04 (REQ-FN-097) | 2026-11-13 by agent-review | 2026-11-13 by build-phase | the app's spec | A key saved under a different unlock key failed with a cryptic decryption error; it now says to enter the key again on Registry and providers. |
| MISS-TrStudio-20261113-03 (REQ-FN-091) | 2026-11-13 by agent-review | 2026-11-13 by build-phase | the app's spec | The job runner was shut down twice by the service container and threw on the second time; shutting down is now done once. |
| MISS-TrStudio-20261113-02 (REQ-FN-093) | 2026-11-13 by agent-review | 2026-11-13 by build-phase | the app's spec | Start-up recovery could queue a job a second time while it was already waiting, so it ran twice; the runner now holds each job once. |
| MISS-TrStudio-20261113-01 (REQ-NFR-016) | 2026-11-13 by agent-review | 2026-11-14 by amend-docs | the app's spec | The Mac app would not link: ONNX Runtime ships no Mac Catalyst library, so local ONNX picture generation cannot run inside the Mac app until a Mac build of it is shipped. |
| MISS-TrStudio-20261112-01 (REQ-UI-086) | 2026-11-12 by agent-review | 2026-11-15 by triage-and-fix | not sorted | No route returned a generated picture's file, so no studio could show the picture a provider returned; an owner-only asset content route was added. |
