# TrStudio: the owner's findings of 24 and 26 November, one run

Owner, 27 Nov 2026, on the Mac, at night. I am asleep: do not wait for me, do not stop between steps, do not ask for a "go", and do not end with a next command for me. One job in this one session: triage, any new rows written into the documents, the build, the checks, the fixes, the full check, the handoff, one closing message.

## Evidence, read all of it first

- `docs/screenshots/Nov-24-Run/RunIssues.txt` and the 16 pictures beside it.
- `docs/screenshots/Nov-26-Run/RunIssues.txt` and the 10 pictures beside it.

Those two files are the source, in my own words. The list below gives my order and adds what was read from the code on 26 Nov. Where the list and my files differ, my files win. Every point of both files gets an answer in the closing message, by its number in the file.

## A. Things that do not work

1. **Multi-shot fails on its first shot** (`Multi-Shot-Gen-Failed.png`): Venice answers "At least one visual input is required". Cause as read from the code: a new character is saved with a name and a description only and no picture, so the shot has no reference picture to send. Fix it at the root:
   - **Create character** makes the character's picture from the prompt, on the picture model I have connected, shows its price first, and the card shows that picture, not initials.
   - The character's name is one I type; the prompt's first words are only the suggestion ("Arjun, an Indian" was the result).
   - Multi-shot uses that picture as the reference of shot 1, and refuses to start, in plain words, when a character has none.
   - Prove it with one real three-shot run on my Venice key, 2s, 480p; tell me what it cost.
2. **Character Bible has no way to add a note** (`Character-Bible.png`). Add, edit and delete of notes, and show that Script-assist uses them.
3. **Library: a Script preset and a Style preset say "applied" and nothing happens** (`Avatar-With-Preset.png`, `Image-Studio-With-Style.png`).
   - A script preset fills the script box of Avatar Studio.
   - A style preset is added to the prompt in Image Studio and Video Studio, and the screen shows which style is on, with a way to take it off.
   - Avatar Studio gets "Save to Library" for its script; Image Studio and Video Studio get "Save style". Today only Prompt Studio can save, although the Library's empty page says all studios can.
   - The Tags box says in a few words what tags are for, and the Library's search finds by tag.
4. **Library tiles look bad and texts overlap** (`Library-Tiles-Issue.png`). Fix the tiles, and add a list view with Use and Edit on each row.
5. **RunPod & Ops shows figures, a "Healthy" worker and a generation log although I never connected RunPod, HeyGen or fal.ai** (`Runpod-n-ops.png`). No made-up figure anywhere: with nothing connected the page says so and offers the button to connect. "Switch to Management" lands on Hardware & Setup, not on this page.
6. **ComfyUI is "not connected" on Hardware & Setup and "connected" on Registry & Providers** (`Hardware-n-Setup.png`, `Registry-Providers.png`), and is pre-selected in Add provider (`Add-Provider.png`). One true state everywhere; nothing pre-selected.
7. **The Venice watermark on pictures** (`Image-Studio.png`). My plan is paid and Venice's own site puts none. Pictures come without it by default; if Venice needs a setting for that, send it.
8. **Session tokens equal the month's tokens in Prompt Studio** (`Prompt-Studio.png`). The chat shows the tokens of this chat; the top shows the month.
9. **"Send to Image Studio / Video Studio" leaves the old picture or clip on the screen** (`Prompt-2-Image.png`, `Prompt-2-Video.png`). Arriving with a new prompt clears the old result.
10. **Avatar Studio's Render makes no real video on any tier.** Read from the code: Premium returns a stand-in clip even with a HeyGen key, because the call to HeyGen is not written. Write the real HeyGen call, with the key entered on Registry & Providers. I have no HeyGen key yet: prove it against a recorded answer in a test, and say in the closing message that the real proof waits for my key. No tier may hand back a stand-in clip as if it were a result: with nothing connected the screen says what to connect.

## B. Screens I found confusing: change them

11. **Avatar Studio is too long and I had to scroll far** (`Avatar-Studio-1.png`, `Avatar-Studio-2.png`). Script, Multi-shot and Digital twin become three tabs in the place where the script is now. On a 1920 by 1080 window each tab fits without scrolling the page.
12. **Render tier and Cost estimate on Avatar Studio, Quality tier on Video Studio** (`Video-Studio-General.png`). Remove the explaining paragraphs; a short tooltip at most. The tier choice changes which models the model list offers, and my connected Venice models are in that list. Only the chosen tier's detail is shown. The cost estimate appears after I have written the script and pressed a button, for the model I chose, not before.
13. **Avatar Studio's preview is phone-shaped only.** Add 16:9 for YouTube beside 9:16, and the preview follows the aspect ratio chosen.
14. **Prompt and Generate sit under the canvas in Image Studio; "Generate from prompt" sits under the timeline in Video Studio.** The prompt and its Generate button go to the top, the button directly under the prompt box. Upscale and Restore go to the right side, under Export.
15. **Image Studio results:** say what "batch" means or drop the word; the seed is shown beside the picture, never on it; add "Show in Finder" on every result, in Gallery too.
16. **Venice's model list** (`Venice-Provider-Screen.png`, `Venice-Model-Selection.png`, `Venice-Model-Selection2.png`). A searchable drop-down with tick boxes to choose models; under it only the models I have chosen, each with a remove button. A second click on a chosen model does nothing and shows no error.
17. **"Text model for scripts and captions" on Registry & Providers:** say in one line what it is for and where its list comes from; with no text model connected, say which provider to connect.
18. **"Text only / image attach" beside the model in Prompt Studio:** it follows the chosen model. In the closing message name one of Venice's models that takes a picture, so I can try it.
19. **Remove the sentence about keys and the macOS Keychain from Registry & Providers.** It belongs in the usage guide.
20. **Drop-down values are drawn very small, in the whole app** (`Video-Studio-Aspect.png`, `Video-Studio-Resolution.png`, `Video-Studio-Duration.png`, `Avatar-Studio-DD-Issue.png`). The usage guide says these are lists drawn by macOS itself. Replace every such list with the library's own drop-down so the text is the size of the rest of the screen; no text under 13 px at actual size, measured on the built app.
21. **Folded side menu: the Switch icon shows text and looks broken** (`New-Issue.png`). Move "Switch to Management / Creator studio" into the menu under my name at the top right, above Account and Sign out, and remove Switch and Sign out from the side menu.

## C. Two new screens, my idea of 24 Nov

22. **Compare pictures across models.** One prompt, two to four of my connected picture models. The results are shown side by side as A, B, C, D with the model names hidden. I give each a rating of 1 to 5. Only then the names, each one's price and time are shown. The comparison and my ratings are kept and can be opened again.
23. **Compare video across models.** The same for video models, with the total price shown and confirmed before anything is sent.

## Order

A first, then B, then C. If the night is not enough, stop after a finished group, never in the middle of one, and say which points are left.

## Rules

- Start `caffeinate` in the background and stop it at the end.
- This is my working Mac. Do everything that needs no real screen first: documents, the build, the signing, unit tests, checks in a test browser. Screen-driving checks come after that, in one block. Another run may share the screen tonight: before any step that opens TrStudio on the real screen or starts Appium, check that no other project's app or Appium is running; while one is, wait and look again every five minutes, with a wait that cannot match its own command line. Never quit or touch another project's app.
- The app is built on this Mac, signed with my free Apple Development profile as before, and copied to /Applications as TrStudio.app, replacing the old one. That is the one thing outside this folder. No Visual Studio here.
- Apart from that, create no folder and no file outside this repository. Build and test in its own bin and obj. Scratch data lives under the test project's bin and is deleted afterwards.
- My own library, pictures, clips, presets and chats in the app are mine: change or delete nothing of mine. Before any test runs, show that no script or test setting names my own data folder.
- Money: real calls go to Venice only, on my key, and stay under 2 USD for the whole run. Say the total at the end.
- Test settings come from the JSON file beside the tests, never environment variables. No password on a command line. No command, log line or reply prints a key, a password, a token or a connection string.
- Never run git, not even to read. Tell your helpers the same. Use at most three helpers at a time, on Sonnet.
- Check the rows of each group as you go, then one full check of every screen at the end, each changed screen compared with its mockup. Log each root cause with what it cost to find, and refresh the metrics.
- Before the closing message, stop every background command you started, quit the app and stop Appium.

## The closing message

- Every point of my two files, by its number, with: fixed, not fixed and why, or answered.
- What the Venice calls of this run cost.
- "My test of 28 Nov" written into `docs/TrStudio-UsageGuide.md` and copied in full into the message: clicks only, starting from Finder › Applications › TrStudio, covering the character with its picture, a three-shot video, a script preset and a style preset in use, and one picture comparison. Every model to pick and every prompt to paste is given.
- "Ready for the owner's test: yes or no".
