# TrStudio: every issue the owner raised, and what happened to it

One row per point of the owner's test files. The numbers are the numbers in those files, so a row can be found in its source. Kept current by every fix run.

| Test | Source file |
|---|---|
| 24 Nov 2026 | `docs/screenshots/Nov-24-Run/RunIssues.txt` |
| 26 Nov 2026 | `docs/screenshots/Nov-26-Run/RunIssues.txt` |
| 28 Nov 2026 | `docs/screenshots/Nov-28-Run/RunIssues.txt`, and one point told in chat the same evening |

**What the words in the State column mean**

- **Fixed, you confirmed:** fixed in a run, and your later test file says the step worked.
- **Fixed, not re-tested by you:** fixed in a run and it passes the checks; your later test did not touch it or does not mention it.
- **Open again:** fixed once, and your later test found it still wrong or wrong in a new way.
- **Open:** raised, not yet worked on. The point number of the next run's prompt file is given.
- **Answered:** it was a question or "works as expected"; nothing to fix.

**The count on 30 Nov 2026:** 51 rows (the count of 28 Nov said 52; the rows were counted again and there are 51). 44 fixed: 15 confirmed by you, 29 not yet re-tested by you (the style preset row is in both: its script half you confirmed). 7 were questions or "works as expected", answered. None open. Venice has no setting to remove its watermark from pictures you edit or enlarge, so that half of 24 Nov, 5.3 is answered, not fixed.

## Test of 24 November

Fixed in the run of 27 Nov (11:23 to 18:50, on the Mac).

| # | What you raised | State | What was done |
|---|---|---|---|
| 1 | Open and read: works | Answered | Nothing to fix |
| 2.1 | "Switch to Management" opened RunPod & Ops | Fixed, you confirmed | It opens Hardware & Setup |
| 2.2 | RunPod & Ops showed figures, a "Healthy" worker and a generation log with nothing connected | Fixed, you confirmed | No made-up figures. Each unconnected service says so and has a Connect button. The "Healthy" line was the app's own job runner and is gone; the test model's log row is hidden |
| 2.3 | Hardware & Setup shows as described | Answered | Nothing to fix |
| 3.1 | The sentence about keys and the Keychain does not belong on the screen | Fixed, not re-tested by you | Removed from the screen; it is in the usage guide under "Where keys are kept" |
| 3.2 | ComfyUI "not connected" on one screen and "connected" on another | Fixed, not re-tested by you | One true state everywhere; "Connected" only when ComfyUI really answers |
| 3.3 | "Text model for scripts and captions": what fills it? | Fixed, not re-tested by you | The card says in one line what it is for and where its list comes from |
| 3.4 | ComfyUI pre-selected in Add provider | Fixed, not re-tested by you | Add provider opens with nothing chosen |
| 4 | Venice models as a long list; no searchable drop-down; chosen models not shown; a second click gives an error | Fixed, you confirmed | A searchable drop-down with tick boxes; only chosen models are listed below, each with Remove; a second click does nothing |
| 5.1 | Image Studio: Prompt and Generate at the bottom; Upscale and Restore at the bottom | Fixed, you confirmed | Prompt and Generate at the top; Upscale and Restore on the right under Export |
| 5.2 | "batch · 4" unclear; the seed printed on the picture; no way to open the picture in Finder | Fixed, you confirmed | It reads "N pictures"; the seed is beside the picture, never on it; every result and Gallery item has Show in Finder |
| 5.3 | The Venice watermark on pictures | Fixed for new pictures, you confirmed. Edited and upscaled pictures: answered | New pictures ask Venice for no watermark. 29 Nov: Venice's edit, multi-edit and upscale calls have no watermark setting (its documents checked), so those pictures keep it; the guide says so |
| 6.1 | Video Studio: Generate at the bottom of the timeline editor | Fixed, not re-tested by you | Generate sits directly under the prompt |
| 6.2 | The quality tiers Fast, High, Premium: long text on the screen, and the model list does not change with the tier | Fixed, not re-tested by you | 27 Nov: the text became a tooltip and the tier changes the model list. 29 Nov: two choices only, Local and Paid, in Avatar and Video Studio and the history columns |
| 6.3 | Drop-down values far too small, in the whole app | Fixed, not re-tested by you | Every drop-down is the app's own list at normal text size |
| 7.1 | "Text only / takes a picture" beside the model: is it by model? Which model takes a picture? | Fixed, you confirmed | The label follows the chosen model. Google Gemma 4 26B A4B Instruct takes a picture; Mistral Small 3.2 24B also |
| 7.2 | Chat tokens equal the month's tokens | Fixed, you confirmed | The chat shows this chat's tokens, the top shows the month's; the month's total survives a restart |
| 7.3 | "Send to Image Studio / Video Studio" left the old picture or clip on the screen | Fixed, you confirmed | Arriving from Prompt Studio clears the old result |
| 8 | Works as expected | Answered | Nothing to fix |
| New-Issue.png | Switch icons look wrong in the folded side menu; Switch belongs under the user's name | Fixed, you confirmed | Switch is in the menu under your name, above Account and Sign out; Switch and Sign out are gone from the side menu |

## Test of 26 November

Fixed in the run of 27 Nov.

| # | What you raised | State | What was done |
|---|---|---|---|
| 1.1 | A new character's card shows initials, not a picture | Fixed, you confirmed | Create character makes the picture, with its price shown first |
| 1.2 | The app named him "Arjun, an Indian" | Fixed, you confirmed | You type the name; the prompt's first words are only a suggestion |
| 1.3 | No way to add a note in the Character Bible | Fixed, you confirmed. Your new question on it is 28 Nov, 3.4 | Add, Edit and Delete for notes; Script-assist sends the character's notes to the text model |
| 2.1 | Avatar Studio is big and confusing; Multi-shot and Digital twin should open on a click | Fixed, not re-tested by you | Script, Multi-shot and Digital twin are three tabs; each fits a 1920 by 1080 window without scrolling |
| 2.2 | Render tier and Cost estimate show every tier, with services never connected | Fixed, not re-tested by you | 27 Nov: only the chosen tier shows, the cost appears after Show price. 29 Nov: the tiers are Local and Paid; Paid lists only the services you connected |
| 2.3 | Digital twin and Multi-shot should be tabs beside Script | Fixed, not re-tested by you | Done with 2.1 |
| 2.4 | The preview is in phone shape only | Fixed, not re-tested by you | The preview follows 9:16, 16:9 or 1:1 |
| 2.5 | Drop-down values too small here too | Fixed, not re-tested by you | Done with 24 Nov, 6.3 |
| 2.6 | The three-shot video failed | Fixed, you confirmed | The character had no picture to send. Shot 1 now uses it; a character without one is refused in plain words. Your joined video of 28 Nov is in Gallery |
| 3.1 | What are Tags for in Add Preset? | Fixed, you confirmed | The box says what tags are for; search finds a preset by tag |
| 3.2 | Preset tiles ugly, texts overlap, no list view | Fixed, not re-tested by you | Tidy tiles; a List view with Use and Edit on every row |
| 3.3 | A script preset and a style preset say "applied" and nothing happens | Script preset: fixed, you confirmed. Style preset: fixed, not re-tested by you (29 Nov, see 28 Nov, 4.4 and 5) | A script preset fills Avatar Studio's script. A style preset shows a "Style on" chip and is added to the prompt |

**Built in the same run, at your request of 24 Nov:** Compare pictures (you tested it on 28 Nov: works) and Compare video (not tested by you yet).

## Test of 28 November

Fixed in the run of 29 Nov (19:47 to 22:00, on the Mac). The last column says what was done.

| # | What you raised | State | What was done |
|---|---|---|---|
| 1 | No guide to test RunPod or ComfyUI models; what are Model Sources and Model Library for, and why no tests for them | Answered | Each of the four pages now says at its top what it is for and what it needs. Each has a test of its empty state. Model Sources and Model Library work with nothing connected; ComfyUI Import and RunPod need a running ComfyUI or a RunPod key; the guide gives the steps |
| 2.1 | To add models you must click the provider's name, which nobody will guess; Disconnect should be on the tile | Fixed, not re-tested by you | The tile has a Manage models button and a Disconnect button (it asks first) |
| 2.2 | What is the sub-line under the provider's name for | Fixed, not re-tested by you | It said what the provider does, which helped nobody. It now says how many models are connected and that the key is saved on this Mac |
| 2.3 | The chosen models on the tile need a label "Connected models" | Fixed, not re-tested by you | The models sit under "Connected models" |
| 2.4 | The Venice provider page takes four to five seconds to open | Fixed, not re-tested by you | It asked Venice for five model lists before drawing anything. It now opens at once from the saved list and refreshes behind ("Refreshing list…") |
| 2.5 | The test asked you to add two models that were already added | Answered | A fault of the test steps, not of the app. The next test holds only what is new |
| 3.1 | No Delete for a character; a failed one from an earlier run is still there | Fixed, not re-tested by you | Delete on every character tile, with one confirmation; its notes and reference files leave the disk; its picture stays in Gallery until you delete it there. Your failed character is left for you to delete |
| 3.2 | Why is Flux 2 Pro chosen by default in New Character | Fixed, not re-tested by you | It was simply the first picture model by name. New Character now starts on the model you used last, and you choose it |
| 3.3 | A click on a character tile opens the Bible; the tile needs Regenerate, Bible and Delete | Fixed, not re-tested by you | The whole tile carried the click. Now only the Regenerate (pick a model, see the price), Bible and Delete buttons do anything |
| 3.4 | Why is "Add a note" still there when a note can be edited | Answered | Add a note adds a new fact; Edit changes one. Script-assist sends up to 20 notes, newest first, with every script, so an extra note is always sent. The Bible and the guide now say this |
| 4.1 | The preset steps were confusing; no Delete on preset tiles | Fixed, not re-tested by you | Delete on every preset tile and list row. The confusing steps were a fault of the test |
| 4.2 | Render tier still reads Fast, High, Premium, not Local and Paid | Fixed, not re-tested by you | Your decision of 27 Nov reached the documents but not the code. Now Local and Paid only, everywhere a tier is chosen |
| 4.3 | Render says success and makes nothing; Export says success and exports nothing | Fixed, not re-tested by you | Render did make the clip (it was in Gallery); the preview only drew a play icon. Now the clip plays there, and no success shows without a clip. Export MP4 writes the file to Movies/TrStudio and offers Show in Finder |
| 4.4 | A style preset opened Image Studio with the character's picture on it | Fixed, not re-tested by you | Arriving from a preset reopened your last result. Now Image and Video Studio start clean |
| 5 | No difference to see between the picture with the style and the one without | Fixed, not re-tested by you | The style words did reach Venice (a test reads the request). The result card and Gallery now name the style. Test with a strong style such as a pencil sketch |
| 6 (5.1 in your file) | Multi-shot: no visible sign of work in progress; no play button when done, though the video is in Gallery | Fixed, not re-tested by you | A moving bar per shot; the joined video plays on that screen with its size, length and file size; Quality offers 480p, 720p and 1080p, each with its price |
| 6 (5.2 in your file) | No Delete in Gallery | Fixed, not re-tested by you | Delete on every Gallery tile and in the details, with one confirmation; the file leaves the disk. Account shows how much disk your library uses |
| 7 | Compare pictures works; no Delete there either | Fixed, not re-tested by you | Delete on every saved comparison |
| 8 | Prompt Studio works as described | Answered | Nothing to fix |
| Chat, 28 Nov | Prompt Studio: the attach button, to make a prompt from a picture, does not work | Fixed, not re-tested by you | The cause was in the Mac app's sandbox settings: they lacked the permission to show the Open panel, so every file button opened nothing. Added. Proved with one real call: Gemma 4 read a picture and wrote its prompt |

**Done in the same run, owed from earlier:** the digital twin was walked end to end for the first time, with consent and a clip of you, on Venice (one 2-second clip made in 119 seconds). The watermark on edits and upscales: Venice has no setting for it (24 Nov, 5.3).

**Built in the same run, at your request of 29 Nov:** Episodes, a Lekhak script in and a finished video with voice out. Proved with one real part: see the closing message of the run of 29 Nov.
