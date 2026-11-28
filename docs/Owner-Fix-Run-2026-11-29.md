# TrStudio: the owner's findings of 28 November and three things still owed, one run

Owner, 29 Nov 2026, on the Mac, at night. I am asleep: do not wait for me, do not stop between steps, do not ask for a "go", and do not end with a next command for me. One job in this one session: triage, any new rows written into the documents, the build, the checks, the fixes, the full check, the handoff, one closing message.

## Evidence, read all of it first

- `docs/screenshots/Nov-28-Run/RunIssues.txt` and the 15 pictures beside it.
- `docs/TrStudio-Owner-Issues-and-Fixes.md`: every point I have raised since 24 Nov and what happened to it. Its last table maps my points of 28 Nov to the points below.

That file is the source, in my own words. The list below gives my order and adds what I decided since. Where the list and my file differ, my file wins. Every point of my file gets an answer in the closing message, by its number in the file. Several of my points are questions ("why", "what is the use of"): answer each from the code in the closing message, in two or three plain lines, and put the same answer into `docs/TrStudio-UsageGuide.md` where a user would look for it.

## A. Things that do not work

1. **Avatar Studio, Script tab: Render says it succeeded and nothing is made; Export says it succeeded and nothing is exported** (my points 4.3, `Avatar-Studio-Render-NotWorking.png`, `Export-Note-Working.png`). No success message without a result. Render makes the video on the service chosen, or says in plain words what is missing. Export writes the file and shows where.
2. **Multi-shot: no sign of work in progress beyond a line of text, and no way to play the result where I made it** (5.1, the three `Avatar-Studio-Video-Creation-*.png`). Show progress per shot that the eye catches, and when it is done, play the joined video on that screen. It is already in Gallery; the fault is only the preview in Avatar Studio. Beside the result show its size in pixels, its length and its file size, and let me choose 480p, 720p or 1080p before I start, with the price of each.
3. **A style preset opened Image Studio with the character's picture on it** (4.4, `Image-Studio-FromStylePreset.png`). Arriving with a preset shows no earlier picture.
4. **A style preset makes no difference I can see** (my point 5). Show that the style words really reach the model; if they do, make the difference visible in the test by a style that cannot be missed, and show on the result which style it was made with.
5. **The Venice provider page takes four to five seconds to open** (2.4, `Provider-Detail-Loading-Issue.png`). Find the cause; the page opens at once from what is already known and refreshes the model list behind it.
6. **Delete is missing everywhere** (3.1, 4.1, 5.2, point 7): characters (a failed one from an earlier run is still in my library), presets, Gallery items, saved comparisons. Each gets Delete with one confirmation, removes its files from the disk too, and Account or Hardware & Setup shows how much disk my library uses.
7. **Prompt Studio: the attach button does not work** (told on 28 Nov, after my file was written). With a model that takes a picture chosen (Google Gemma 4 26B A4B Instruct), the attach button must let me pick a picture from the Mac, show it in the chat, and send it with my message, so that "write an image prompt from this picture" works. With a text-only model the button is off and says why. Prove it with one real call on my Venice key.

## B. Changes I decided or asked for

8. **Local and Paid, in place of Fast, High and Premium** (4.2, `Avatar-Studio-Frm-Preset.png`; my decision of 27 Nov). Everywhere a tier is chosen there are two choices only:
   - **Local:** the ComfyUI on this Mac.
   - **Paid:** any paid service I have connected (Venice, RunPod, any other key), with that service's models to pick from.
   - No tier is tied to one company. HeyGen is no tier; it stays only as one more service someone could connect. Change the requirements, the mockups and the guide to match.
9. **Registry & Providers, the provider tile** (2.1 to 2.3, `Venice-Tile.png`): a clear button on the tile to manage models (the name as a link is not enough), Disconnect on the tile, the chosen models under a label "Connected models", and the sub-line under the name removed or made useful.
10. **Characters** (3.2 to 3.4, `New-Character.png`, `Character-Library.png`, `Character-Bible.png`): the tile carries buttons, Regenerate (with a model to pick), Bible and Delete, and a click on the tile no longer opens the Bible by itself. The picture model in New Character is one I choose, starting from the one I used last. In the Bible, make plain what "Add a note" is for beside editing a note, on the screen and in the guide.
11. **The Venice watermark on edits and upscales.** New pictures come without it; edited and upscaled ones must too. If Venice has no switch for those calls, say so and say what TrStudio does instead.
12. **The digital twin, walked for the first time.** No run has walked it. Use one clip of me from `~/Movies/StreamClips` (read only; copy what you need into this repository's test bin and delete it afterwards) on a Venice model, with the consent step the Content policy asks for. Fix what fails. If no clip there is fit for it, say what a fit clip needs and do the rest.
13. **Pages nobody has given me a test for** (my point 1): Model Sources, Model Library, ComfyUI models, RunPod. For each: say what it is for in two lines, say whether it works today without a ComfyUI running and without a RunPod key, and write its test or say plainly "not testable until you start ComfyUI / enter a RunPod key", with the exact steps to do that.

## C. The one new thing: a finished episode from one button

14. **"Make episode": a Lekhak episode script in, a finished vertical video out, with no screen to fly in between.** This is what TrStudio is for me: my story engine (Lekhak) writes a series of short parts, and TrStudio turns each part into a video for a channel, without me clicking through studios.
   - **In:** one part of a Lekhak series, as Lekhak downloads it. Its exact shape is in `docs/reference/Lekhak-EpisodeScript.cs.txt` (the model) and `docs/reference/Lekhak-EpisodeExport.cs.txt` (the text form): a hook, a list of shots, each with Seen (English, with every character's look written out in full), Spoken, On-screen text and Seconds, and a closing line. Read both forms, the JSON and the text.
   - **One screen, "Episodes":** I pick the file (or a folder of parts), a picture-and-video model or "Local", the look (a style preset), and press **Make episode**. Nothing else is asked.
   - **What it does by itself:** keeps each character the same across shots (from the look in Seen: one reference picture per character, reused); makes every shot at the Seconds given; puts the On-screen text and the Spoken line on the picture as captions I can read on a phone; joins the shots; adds the hook at the start and the closing line at the end; writes one vertical 1080 by 1920 MP4 and a title and description text file beside it.
   - **While it works:** a progress line per shot that the eye catches, the price so far, and Stop. A failed shot is tried once more, then skipped with a note; the episode still finishes.
   - **When done:** the video plays on that screen, with Show in Finder, its size, length and cost. A folder of parts is made one after another without me.
   - **No voice yet** is fine: captions carry the words. Leave the place for a voice track so a local or paid voice can be added later.
   - **Local first where it exists:** if a ComfyUI is running on this Mac, "Local" uses it; otherwise the paid service I chose. Nothing in the chain is tied to one company.
   - Prove it with one real part of three or four shots on my Venice key, inside the money limit below, from a sample part you write in Lekhak's shape under the test bin. Tell me what it cost and how long it took.
   - Requirements, mockup, tests and the guide's section for it, as for any feature.

A first, then C (point 14), then B. If the night is not enough, stop after a finished point, never in the middle of one, and say which points are left.

## Rules

- Start `caffeinate` in the background and stop it at the end.
- This is my working Mac. Do everything that needs no real screen first: documents, the build, the signing, unit tests, checks in a test browser. Screen-driving checks come after that, in one block. Before any step that opens TrStudio on the real screen or starts Appium, check that no other project's app or Appium is running; while one is, wait and look again every five minutes. Never quit or touch another project's app.
- The app is built on this Mac, signed with my free Apple Development profile as before, and copied to /Applications as TrStudio.app, replacing the old one. That is the one thing outside this folder. No Visual Studio here.
- Apart from that, create no folder and no file outside this repository. Build and test in its own bin and obj. Scratch data lives under the test project's bin and is deleted afterwards.
- My own library, pictures, clips, presets and chats in the app are mine: change or delete nothing of mine, the failed character included; I delete it myself with the new button. Before any test runs, show that no script or test setting names my own data folder.
- Money: real calls go to Venice only, on my key, and stay under 4 USD for the whole run. Say the total at the end.
- Test settings come from the JSON file beside the tests, never environment variables. No password on a command line. No command, log line or reply prints a key, a password, a token or a connection string.
- Never run git, not even to read. Tell your helpers the same. Use at most three helpers at a time, on Sonnet.
- Check the rows of each point as you go, then one full check of every screen at the end, each changed screen compared with its mockup. Log each root cause with what it cost to find, and refresh the metrics.
- Before the closing message, stop every background command you started, quit the app and stop Appium.

## The closing message

- Every point of my file, by its number, with: fixed, not fixed and why, or answered.
- `docs/TrStudio-Owner-Issues-and-Fixes.md` brought up to date: every row of 28 Nov gets its state and what was done, in the same plain words as the older rows; the count at the top is corrected; nothing of the older rows is rewritten except a state that really changed. Every later fix run keeps this file current: write that into the project's own rules where the agents will read it.
- What is still not built, as a short list, so I know before I test.
- What the Venice calls of this run cost.
- "My test of 30 Nov" written into `docs/TrStudio-UsageGuide.md` and copied in full into the message. Only what is new or changed since my test of 28 Nov: no step I have already done, no model I have already added, no preset I have already made. Clicks only, starting from Finder › Applications › TrStudio; every model to pick and every text to paste is given; each step says in one line what I should see.
- "Ready for the owner's test: yes or no".
