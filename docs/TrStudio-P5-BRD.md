# TrStudio — Business Requirements — Phase 5: Cartoon reels

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Small |
| Phase | 5 of 5 |
| Status | Approved |
| Date | 2026-12-16 |

## 1. Summary

The owner's word of 16 Dec 2026: the owner puts in a story and the cartoon comes out. Cartoon reels is a screen of its own in the Creator studio. The story can come from anywhere: pasted or typed in as text, or picked as a file (a Lekhak file, or a story file with scenes). There is one button, Make cartoon, and nothing to approve on the way: no stop after the story, the pictures or the scenes. The only thing the owner reviews is the finished video.

Live action is the initial default. Selecting Cartoon uses the owner's saved Characters, their established look and their voices. Cartoon reels and local Episodes share the film steps below. Hardware & Setup controls the default and camera tables.

17 Dec 2026: every video plays inside the app, and an outside film can be added. Phase 4 is full, so this is its own phase.

25 Dec 2026: TechieRag makes pictures and talking shots inside TrStudio (BRD-363 to BRD-372). 29 Dec 2026, option A for all five: TechieRag is one more choice on every screen, the default only for talking scenes and shots, and TrStudio runs on the Mac mini.

## 2. Screens and flow

| Screen | Route | Role | Mockup | Fields |
|---|---|---|---|---|
| Cartoon reels | `/cartoon-reels` | Creator | [mockup](mockups/cartoon-reels.html) | film look, shots made on (This Mac (TechieRag), the default for talking scenes; This Mac (ComfyUI); Rented computer), shared film steps, title, story, story file, Make cartoon, message, progress, scenes, player, Show in Finder, scene number, what is wrong, Make this scene again, title of a finished video, Add a finished video, earlier cartoons |
| Episodes — film steps | `/episodes` | Creator | [mockup](mockups/episodes.html) | script, film look, shots made on (as Cartoon reels), shared film steps, remake, finished video |
| Hardware & Setup | `/admin/setup/hardware` | Operator | [mockup](mockups/admin-hardware.html) | default film look, cameras, lenses, moves and angles |
| RunPod & Ops | `/admin/ops` | Owner | [mockup](mockups/admin-ops.html) | RunPod key, Hugging Face key, Save |
| Model Library | `/admin/models` | Owner | [mockup](mockups/admin-models.html) | Install video models, install queue (true size and speed of each file), slow line, cost of the rented computer, TechieRag picture and talking-shot models (Get, progress, folder) |

BRD-364 to BRD-372 also change Image studio, Character library, Video studio and Avatar studio; their designs stay in phase 1.

**Primary journey:**
1. The owner opens Cartoon reels, pastes a story or picks a file, and presses Make cartoon.
2. The screen shows which scene is being made. Nothing is asked.
3. The finished video plays on the same screen. If a scene is wrong, the owner writes what is wrong and only that scene is made again.

## 3. Requirements

### Cartoon reels

One screen that turns a story and the kept characters into a finished cartoon.

- **BRD-334** — One screen takes a story, pasted or typed or picked as a file (a Lekhak file or a story file with scenes), and has one button, Make cartoon; nothing is approved on the way. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator pastes a story or picks a file on Cartoon reels and presses Make cartoon, then the making starts and no approval is asked before the finished video.
- **BRD-335** — Except for the selected visual style, a file with scenes or shots is used exactly as written: the same order, people, place, hands, props, actions and spoken words. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator picks a file with scenes on Cartoon reels, then every scene and line reaches the video requests complete, in the file's order and words.
- **BRD-336** — Plain text is first turned into scenes by the text model chosen in the app's settings; no model is named in the code. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator gives plain text on Cartoon reels and no text model is chosen, then one line says so and nothing is made.
- **BRD-337** — In Cartoon mode each character comes from the Character library: the kept picture as it is, never a new one, the clothes and the voice. A finished picture goes in unchanged, with its look and voice clip, through New Character ("A picture as it is") or the command `--add-character`; no picture model is asked and nothing is priced; a name already there changes nothing (changed 2026-12-17). *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html), [Characters](mockups/character-library.html)
  - *Acceptance:* When a Cartoon story on Cartoon reels names someone, then that person's kept file goes into the video request unchanged, or the screen names the missing person before anything is made.
- **BRD-338** — A character's kept voice sample is copied by the sample-copying local voice when it speaks that character's lines; without a sample the voice already set on the card speaks them (closes REQ-UI-184). *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator makes a cartoon on Cartoon reels with a character who has a kept sample, then that character's lines are spoken from that sample.
- **BRD-339** — Every line is spoken and its words are checked before the first scene is made. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator makes a cartoon on Cartoon reels, then no scene is made until every line is spoken and its words are checked.
- **BRD-340** — Scenes are made one after another, each as one ComfyUI job on this Mac. FLUX.2 klein draws the scene's first picture from its pictures, place, hands and action; a talking scene gives that picture and each speaker's own recorded line to the talkinghead node, one line after the other, and a listener is not lip-moved. A scene lasts its voices plus about one second. Nothing is joined, dropped or reordered. When the creator picks the rented computer, the shot itself is made there instead (BRD-356) (changed 23 Dec 2026). *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator makes a cartoon of 36 scenes on Cartoon reels, then 36 scenes are made in order, each with its pictures, place, hands, action and lines.
- **BRD-341** — Each clip is checked for wrong words, missing words and a line said twice, also a short one. A repeat at the end is cut; anything else is made again, up to four tries. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a clip on Cartoon reels says a line twice at its end, then the repeat is cut; when its words are wrong, the scene is made again.
- **BRD-342** — The scenes are joined with a tune, made by the same ComfyUI on this Mac as the shots, a closing picture from the story's last line and even loudness. Ready shows only when every scene is in the file and the file was opened and measured (changed 23 Dec 2026). *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a scene fails on Cartoon reels, then the screen says in plain words which scene failed and why, and does not say Ready.
- **BRD-343** — The finished video plays and can be shown in Finder. In the Mac app every finished video, of any size, plays in the app's own player with sound, seek, full screen and Close: on Cartoon reels and wherever else a clip has a play button (changed 2026-12-17). *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator presses play on a Ready cartoon on Cartoon reels, then its video plays with sound, whatever its size, and Show in Finder opens its folder.
- **BRD-344** — One box says what is wrong in a scene; only that scene is made again, and the old video stays until the new one is ready. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator says what is wrong in a scene on Cartoon reels, then only that scene is remade and the old video stays until the new one is ready.
- **BRD-345** — A cartoon stopped in the middle goes on from its last finished scene. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When the app was closed in the middle and a creator presses Make cartoon on Cartoon reels, then the finished scenes are kept and the next one is made.
- **BRD-347** — Add a finished video: a film edited outside TrStudio joins Your cartoons with its title. The file is copied into the library byte for byte, has a poster picture, shows Ready and plays. It has no scenes, so "Make this scene again" does not show. A title already there changes nothing, and a line says so. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator types a title, presses Add a finished video and picks an MP4 on Cartoon reels, then the film shows there as Ready and plays, and its kept file is the same byte for byte.
- **BRD-348** — The same from Terminal: `--add-cartoon "Title" <file.mp4>` in the manner of `--add-character`, with files in `~/FamilyCartoon/` or `~/Movies/`. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When the owner runs `--add-cartoon` with a title and an MP4 in an allowed folder, then one line says it was added and the film shows as Ready on Cartoon reels; the same title again changes nothing and the line says so.

### Film steps in Cartoon reels and Episodes

- **BRD-349** — Cartoon reels and Episodes share one local path from story through inventory, sheets and shots to voiced video, with no approval between steps. Each shot is one ComfyUI job on this Mac. The text model writes the first picture, last picture and movement of every shot once, before any picture is made. When that model is on disk only, LM Studio is asked to load it with a working memory of 32,768 tokens, which takes about 25 to 37 GB instead of 48 GB. TrStudio then asks LM Studio to unload it, because it and the pictures do not fit in memory together. For a silent shot FLUX.2 klein also draws the picture its action ends with and a small last reaction, and LTXV 2B 0.9.8 moves from one picture to the next in parts of at most 65 frames, 24 a second; a talking shot follows BRD-287. The writer keeps a body seated or standing where it is inside a shot (a bend is a lean of head and shoulders) and expressions mild. When ComfyUI is busy with somebody else's job, the film waits up to 30 minutes instead of stopping. It takes about 36 seconds for each second of film (changed 23 Dec 2026). *Screen:* Episodes · *Screen:* Cartoon reels · *Mockup:* [Episodes](mockups/episodes.html), [Cartoon reels](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator presses Make on Cartoon reels or Episodes, then the steps appear there and the finished cut follows automatically.
- **BRD-350** — Creators choose live action (initial default) or Cartoon. Hardware & Setup stores the default and editable camera, lens, move and angle tables. In Episodes on Local, Film look shows and counts only for film shots; with a saved ComfyUI video model chosen it does not (BRD-280) (changed 23 Dec 2026). *Screen:* Hardware & Setup · *Screen:* Cartoon reels · *Screen:* Episodes · *Mockup:* [Hardware & Setup](mockups/admin-hardware.html), [Cartoon reels](mockups/cartoon-reels.html), [Episodes](mockups/episodes.html)
  - *Acceptance:* When a creator selects a look on Cartoon reels or Episodes, then that choice overrides story style and the writer chooses shots from the saved tables.
- **BRD-351** — Use one look for all sheets. Match the same real human, age, face, hair and clothes across face, front and back, with natural skin and no modelled texture. Keep saved cartoon identities. Show two location views, details and prop views at scale. The text model that plans the sheets is loaded with a small working memory and let go once the plan is written (BRD-349) (changed 23 Dec 2026). *Screen:* Cartoon reels · *Screen:* Episodes · *Mockup:* [Cartoon reels](mockups/cartoon-reels.html), [Episodes](mockups/episodes.html)
  - *Acceptance:* When a creator opens the sheets on Cartoon reels or Episodes, then people, places and props match the selected look, including after a repair.
- **BRD-352** — Bind each named sheet to its actual image in mention order; FLUX.2 klein draws each shot's pictures on this Mac from the relevant sheets. The words for a shot's opening picture give the framing first, then point to the pictures of its people; of a person they add at most the age, and clothes and looks come from the character sheet. Every silent shot is looked over before it is used: when the picture slides away or jumps inside a movement, that movement is made again, up to two times, and the best one is kept. Preserve the original cartoon character files and voices (changed 23 Dec 2026). *Screen:* Cartoon reels · *Screen:* Episodes · *Mockup:* [Cartoon reels](mockups/cartoon-reels.html), [Episodes](mockups/episodes.html)
  - *Acceptance:* When a creator makes a film on Cartoon reels or Episodes, then missing or ambiguous pictures stop the shot and the screen names the problem.
- **BRD-353** — Show the cast, locations and handled props, sheets, ordered shots with camera and lens, timed sequence prompts, hands, sound and risks. Use one place to report what is wrong; that note leads the shot's pictures when it is made again, in Episodes as in Cartoon reels (changed 23 Dec 2026). *Screen:* Cartoon reels · *Screen:* Episodes · *Mockup:* [Cartoon reels](mockups/cartoon-reels.html), [Episodes](mockups/episodes.html)
  - *Acceptance:* When a creator reports a shot on Cartoon reels or Episodes, then the correction reaches the remake and other shots are kept.
- **BRD-355** — When ComfyUI lacks a needed model file or the talking node, Cartoon reels and Episodes say in one line what is missing and where to add it (on Episodes, the line under the Local choice), and nothing is started. Files: klein4b-distilled.safetensors, qwen_3_4b.safetensors, flux2-vae.safetensors, ltxv-2b-0.9.8-distilled.safetensors and t5xxl_fp16.safetensors (added in the Model Library). Node: Ampixa talkinghead, added in ComfyUI from https://github.com/voidash/ComfyUI-talkinghead (package github.com/Ampixa/talkinghead, weights ampixa/talkinghead on Hugging Face, Apache-2.0). *Screen:* Cartoon reels · *Screen:* Episodes · *Mockup:* [Cartoon reels](mockups/cartoon-reels.html), [Episodes](mockups/episodes.html)
  - *Acceptance:* When ComfyUI lacks a file or the talking node and a creator presses Make on Cartoon reels, then one line names it and nothing is made.

### Shots on the rented computer

> **Parked, 24 Dec 2026, by the owner's decision.** The rented-card (RunPod) way is not worked on further; its code stays as it is, nothing is deleted. The next work is talking shots and pictures through TechieRag on the Mac mini. How the code works and where it is weak: `docs/TrStudio-Debugging-RunPod-Video.md`.

The owner's word of 23 Dec 2026: the whole chain, story to film, with the shots made on the rented card by MiniMax H3 with voice, the clip he liked in Video Studio.

- **BRD-356** — Cartoon reels has one choice, Shots made on: This Mac (as before) or Rented computer. With Rented computer, every shot of the film is made on the rented RunPod computer by MiniMax H3 with voice, from the shot's first picture, its prompt and its spoken lines, and the clip comes back into the film. The first picture is still drawn on this Mac from the sheets by the picture model; no video model is loaded on this Mac. The clip goes through the same path as Video Studio's "MiniMax H3 · 10 s with voice", not a copy of it. The story steps, the sheets, the speaking and hearing checks, the joining and the tune stay as they are. Wan is not used. The H3 node takes no voice sample, so the voices are H3's own, each described by the person's age and sex. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator picks Rented computer on Cartoon reels and presses Make cartoon, then MiniMax H3 on the rented computer makes every scene's clip.
- **BRD-357** — Starting and stopping the rented computer stay on RunPod & Ops, and installing its model files stays in the Model Library. When Rented computer is picked and no rented computer runs, or it lacks the MiniMax H3 files, Cartoon reels first draws every scene's first picture on this Mac and keeps it, and nothing is started on the rented computer. Then one line says that every first picture is ready and where to click (RunPod & Ops, Start; Model Library, Install video models). After Start, Make cartoon sends the kept pictures as they are, so the paid time holds only the install and the shots (changed 24 Dec 2026). *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator makes a rented-computer cartoon on Cartoon reels with none running, then every first picture is drawn here and one line says press Start.
- **BRD-358** — A paid shot is never thrown away. How many times a rented shot is tried is a value in the app's settings file (Film:RentedTries, 2 at first). When no try is heard right, the best-heard clip is kept, the scene counts as made, and its note says what was heard. *Screen:* Cartoon reels · *Mockup:* [mockup](mockups/cartoon-reels.html)
  - *Acceptance:* When no rented try of a scene is heard right on Cartoon reels, then the best clip stays in the film and the scene's note says so.

### Fast and sure model downloads on the rented computer

> **Parked, 24 Dec 2026, by the owner's decision.** The rented-card (RunPod) way is not worked on further; its code stays as it is, nothing is deleted. The next work is talking shots and pictures through TechieRag on the Mac mini. How the code works and where it is weak: `docs/TrStudio-Debugging-RunPod-Video.md`.

Jarvis's word of 23 Dec 2026, after the run "reels on the rented card" ended without a film: two rented computers fetched the MiniMax H3 files from Hugging Face at about 0.1 MB/s while this Mac fetched the same file at 18 MB/s.

- **BRD-359** — RunPod & Ops has one more box beside the saved RunPod key: the owner's Hugging Face key, kept and shown the same way as the RunPod key (sealed in the app's own key store, never shown again, never logged, never in a file of the project). TrStudio asks Hugging Face whether it knows the key before keeping it. When a key is saved, Install video models on the rented computer signs in to Hugging Face, and fetches each large file in 8 streams at once, each carrying on from where it stopped; without a saved key it downloads as before. *Screen:* RunPod & Ops · *Screen:* Model Library · *Mockup:* [RunPod & Ops](mockups/admin-ops.html), [Model Library](mockups/admin-models.html)
  - *Acceptance:* When the owner saves a Hugging Face key on RunPod & Ops and installs video models, then each file comes signed in, in several resumable streams.
- **BRD-360** — The install queue shows the true size and the true speed of each file: a file that waits says Waiting and its size, never the numbers of an earlier install, and the speed is what came in the last half minute (0 when nothing comes). When a file comes slower than 2 MB/s for two minutes, its row says so in one plain line with the speed, and the cost of the rented computer stays in sight above the queue, so the owner or a run can stop it before money is wasted. When every video model file fails, the rented computer stops by itself after the seconds in RunPod:AllFailedStopSeconds of the settings file (60), unless Keep running is pressed; the queue says so in one line, with Stop and Keep running beside it (changed 24 Dec 2026). *Screen:* Model Library · *Mockup:* [Model Library](mockups/admin-models.html)
  - *Acceptance:* When a video file is slow, or every file fails, in the Model Library, then one line says so, with the speed or with Stop and Keep running.
- **BRD-361** — The screens give one plain, fixed line for each moment a person or a run waits for, each with its own data-testid: "Ready to install: the rented computer's ComfyUI answers." (ready-to-install) on RunPod & Ops and Model Library when the rented ComfyUI answers and the video model files are not all in; "All files are in: N of N." (all-files-in) on the install queue when every file is in; "Money limit reached ($X.XX): the rented computer was stopped." (money-limit) where the cost line is. The app itself presses Stop when the rented computer's cost since Start reaches RunPod:MoneyLimitDollars in the settings file (3.00 at first; 0 turns it off), so no watcher has to. Jarvis, 23 Dec 2026: a run pressed Install 6½ minutes late and passed its money stop by $0.05 because its waits read the wrong words. *Screen:* RunPod & Ops · *Screen:* Model Library · *Mockup:* [RunPod & Ops](mockups/admin-ops.html), [Model Library](mockups/admin-models.html)
  - *Acceptance:* When the rented computer's cost reaches the settings file's money limit on RunPod & Ops, then the app presses Stop and the money-limit line shows.
- **BRD-362** — Before Install video models downloads anything, TrStudio asks the rented computer's ComfyUI whether it has the MiniMax H3 node. When it has not, one plain line says the files would be of no use there and to press Stop, and nothing is downloaded. When the question gets no answer, the install goes on as before. *Screen:* Model Library · *Mockup:* [Model Library](mockups/admin-models.html)
  - *Acceptance:* When the owner presses Install video models in the Model Library and the rented ComfyUI has no MiniMax H3 node, then one line says so and nothing is downloaded.

### Pictures and talking shots through TechieRag

> The owner's decision of 24 Dec 2026, carried out from the published TechieRag on 25 Dec 2026. TechieRag makes pictures and talking shots inside TrStudio's own program on the Mac that runs it: no ComfyUI, no rented computer, no separate model program. Its package TechieRag.Media is on GitHub Packages only once its Mac job has run; until then the build that moves the package cannot restore it. The rented-card rows above stay as they are. Where the published TechieRag does not yet give what a row needs, the row says so and names the entry in `docs/TrStudio-TechieRag-Feedback.md`. Which way each screen uses where two ways exist, and on which Mac TrStudio runs, the owner answered on 29 Dec 2026 (option A for all five; kept in `docs/OldDocs/TrStudio-Decision-Request-20261229.md`).

- **BRD-363** — The Model Library has a TechieRag part with two models, the picture model (SD-Turbo) and the talking-shot model (MiniMax H3), each with a Get button. Get asks TechieRag to fetch the model's files from Hugging Face into its own model folder; the row shows the file being fetched and its bytes so far, says Ready when TechieRag finishes, and shows the folder. A stopped fetch carries on from where it stopped the next time. When a Hugging Face key is saved on RunPod & Ops (BRD-359), TechieRag is given it for the fetch; TechieRag sends it only to Hugging Face and never keeps it. Not yet given by TechieRag: whether all files are already in place, and their size, before Get is pressed (TR-RAG-011), so the row shows nothing about them until Get. *Screen:* Model Library · *Mockup:* [mockup](mockups/admin-models.html)
  - *Acceptance:* When the owner presses Get beside the picture model in the Model Library, then the bytes coming in show and the row says Ready with the folder.
- **BRD-364** — Image studio makes a picture through TechieRag from a line of text: the owner types the prompt and may change the size (multiples of 64, 512 by 512 at first), the steps (4 at first) and the seed, and presses Make. The screen shows the fetch and then the drawing steps, and the PNG appears in the run card and in the Gallery. Cancel stops a fetch at once; a picture already being drawn finishes, which takes about ten seconds. The one picture model TechieRag gives is SD-Turbo; FLUX.2 klein is not yet given (TR-RAG-009). SD-Turbo is one more model in Image studio's model list, "SD-Turbo · This Mac (TechieRag)"; today's default model stays the default (owner, 29 Dec 2026). *Screen:* Image studio · *Mockup:* [mockup](mockups/image-studio.html)
  - *Acceptance:* When a creator presses Make on Image studio with TechieRag as the way, then a PNG made on this Mac appears in the run card.
- **BRD-365** — Character library's New Character can make the character's picture through TechieRag from the image prompt, and the picture is kept as the character's picture like any other. Not yet given by TechieRag: a new picture that follows a kept picture, so the same face and clothes cannot be asked for (TR-RAG-008); a kept picture is still never replaced (BRD-337). SD-Turbo is one more picture model on New Character; today's default stays (owner, 29 Dec 2026). *Screen:* Character library · *Mockup:* [mockup](mockups/character-library.html)
  - *Acceptance:* When a creator presses Make picture in New Character on Character library with TechieRag as the way, then a picture made on this Mac becomes the new character's kept picture.
- **BRD-366** — Video studio makes a video shot through TechieRag from one or more pictures and a line of direction (scene, action, camera), with no voice sample: the owner picks the pictures, writes the direction, sets the seconds (up to 15) and the size (multiples of 32, 480 by 864 at first) and presses Make. The screen shows each stage TechieRag reports (fetch, text encoder, denoise, video VAE, FFmpeg) with its count, and the MP4 plays in the app's player (BRD-343). Cancel stops the shot at TechieRag's next step. The pictures guide the look; they are not the shot's exact first and last frame, and the shot always has sound: a silent shot from a first picture to a last picture is not yet given (TR-RAG-010). TechieRag is one more model in Video studio's list, "MiniMax H3 · This Mac (TechieRag)"; the other models stay (owner, 29 Dec 2026). *Screen:* Video studio · *Mockup:* [mockup](mockups/video-studio.html)
  - *Acceptance:* When a creator gives a picture and a direction on Video studio with TechieRag as the way, then the MP4 made here plays in the app.
- **BRD-367** — Video studio makes a talking shot through TechieRag: pictures of the people (Picture 1, Picture 2 in the direction), the spoken line in quotes in the direction, and up to three voice samples, each 2 to 15 seconds and 15 seconds together, taken from the characters' kept samples or picked as files. The voice is copied from the sample, unlike the parked rented way (BRD-356). Progress, Cancel and the player are as in BRD-366. When a voice sample is given, TechieRag is the model picked at first; another can still be picked (owner, 29 Dec 2026). *Screen:* Video studio · *Mockup:* [mockup](mockups/video-studio.html)
  - *Acceptance:* When a creator gives a picture, a line and a voice sample on Video studio, then the MP4 shows that person saying it in that voice.
- **BRD-368** — Avatar studio makes the talking avatar through TechieRag from the character's kept picture, the script and the character's kept voice sample (BRD-338). TechieRag makes at most 15 seconds a call, so a longer script is made in parts of whole sentences, each at most 15 seconds, joined in order with nothing dropped; the screen shows which part is being made. It is one more choice on Avatar studio, This Mac (TechieRag), beside every existing choice, today Local and Paid; nothing is removed (owner, 29 Dec 2026). The owner's words of 29 Dec named the older tiers Fast, High and Premium; those were replaced by Local and Paid on the owner's word of 27 Nov 2026 (BRD-251, REQ-UI-159), and the phase 1 documents (BRD-30, the UI design's tier control) still carry the older wording. Avatar studio offers Local, Paid and This Mac (TechieRag) (Codex review, 30 Dec 2026). *Screen:* Avatar studio · *Mockup:* [mockup](mockups/avatar-studio.html)
  - *Acceptance:* When a creator makes a 40-second script on Avatar studio through TechieRag, then the joined video says every sentence in the kept voice.
- **BRD-369** — Cartoon reels and Episodes make each talking scene through TechieRag: the scene's first picture and its speakers' kept pictures, the scene's direction with its lines, and each speaker's kept voice sample (at most three speakers a call, 15 seconds a call; a longer scene is made in parts, in order). The speaking and hearing checks, the remake of one scene, the joining and the tune stay as they are (BRD-339 to BRD-345). Not yet given by TechieRag, so these stay on today's way: drawing the scene's first picture from the sheets (TR-RAG-008) and silent shots from a first picture to a last picture (TR-RAG-010). "Shots made on" offers three choices: This Mac (TechieRag), This Mac (ComfyUI) and Rented computer; This Mac (TechieRag) is picked at first for a new cartoon, and with it only the talking scenes go to TechieRag (owner, 29 Dec 2026). *Screen:* Cartoon reels · *Screen:* Episodes · *Mockup:* [Cartoon reels](mockups/cartoon-reels.html), [Episodes](mockups/episodes.html)
  - *Acceptance:* When a creator makes a cartoon on Cartoon reels through TechieRag, then each talking scene is made on this Mac in its speakers' kept voices.
- **BRD-370** — What TechieRag refuses or fails on is said in one plain line on the screen that asked, and nothing is left half made: a request it refuses before fetching anything (no picture, more than three voice samples, a sample or a shot longer than 15 seconds, a size that is not a multiple it needs) names what is wrong; a talking shot on a Mac without Apple Silicon says it needs one; a failure of its picture or video engine shows the engine's own message; a missing FFmpeg says to install it. Not tried yet: TechieRag's native files inside the Mac app (only a plain program was proven); if they are missing there, that goes to the feedback file. *Screen:* Video studio · *Screen:* Image studio · *Mockup:* [Video studio](mockups/video-studio.html), [Image studio](mockups/image-studio.html)
  - *Acceptance:* When a creator presses Make on Video studio with no picture and TechieRag as the way, then one line says a picture is needed and nothing is fetched.
- **BRD-371** — TechieRag makes one picture or shot at a time in TrStudio's program; a second request waits, and its screen says it is waiting for the one before. Before a talking shot starts, a large local text model is let go, as for pictures (BRD-349), and TechieRag reads the shot model from disk part by part to keep memory low. *Screen:* Video studio · *Screen:* Cartoon reels · *Mockup:* [Video studio](mockups/video-studio.html), [Cartoon reels](mockups/cartoon-reels.html)
  - *Acceptance:* When a creator presses Make on Video studio while a cartoon's shot is being made, then the screen says it is waiting and starts when that shot is done.

## 4. Non-functional requirements

| Id | Area | Requirement | Measure |
|---|---|---|---|
| BRD-346 | Privacy and cost | Nothing is sent to a paid service from Cartoon reels, and Episodes shares the local film steps. Cartoon reels makes its pictures, shots and tune on the Mac the creator sits at, whatever ComfyUI server is the default on Hardware & Setup; a rented computer is used only when the creator picks Rented computer (BRD-356); then the shots' first pictures, prompts and lines go to that computer of the creator's own, and to nothing else (changed 23 Dec 2026) | When a creator makes a cartoon on Cartoon reels with This Mac, then no request goes to a paid provider or a rented computer; with Rented computer, only the creator's own RunPod computer is called; the Episodes tests still pass. |
| BRD-354 | Film privacy | Only local text and picture models on this computer | When a model address leads elsewhere, then the film stops before sending the story or pictures. |
| BRD-372 | Privacy through TechieRag | A picture or shot made through TechieRag never leaves the Mac that makes it; the only thing TechieRag sends out is the model fetch from Hugging Face, with the saved key if there is one | When a creator makes a talking shot on Video studio through TechieRag, then nothing is sent anywhere but Hugging Face. |
| BRD-373 | Build with the TechieRag made on this Mac | The owner's words of 31 Dec 2026: "use the TechieRag in our application local code ... so that the development doesn't stop." One git-ignored switch file chooses the TechieRag packages made on this Mac in ../TechieRag instead of the published ones; one command puts it there or takes it away and says which is in use; the version stands in one place; a local version never reaches git; the installer says which TechieRag is in the app | When a developer runs `bash tools/techierag-source.sh local` and builds, then TrStudio is built and its tests run on the newest local TechieRag, with no wait for GitHub; `published` puts it back. |

## 5. Development status

Written by the status gate after every build, verify and handoff; not by hand.

**Snapshot as of 2026-12-31.** Live per-requirement status: `PROJECT-STATUS.md` and the Requirements Status table in `docs/TrStudio-P5-Checklist.md`.

| Screen | Requirements | Verified | Open | Status |
|---|---|---|---|---|
| Cartoon reels | 21 | 17 | 4 | Partial |
| Non-functional | 4 | 2 | 2 | Partial |
| Episodes — film steps | 1 | 0 | 1 | In progress |
| Hardware & Setup | 1 | 1 | 0 | Done |
| RunPod & Ops | 2 | 0 | 2 | In progress |
| Model Library | 2 | 1 | 1 | Partial |
| RAG / AI requirements | 5 | 0 | 5 | In progress |
| Video studio | 3 | 0 | 3 | In progress |
| Avatar studio | 1 | 0 | 1 | In progress |

## 6. Where the rest lives

| What | Where |
|---|---|
| Scope, users and roles, the context diagram | [phase 1 BRD](TrStudio-BRD.md) |
| Non-functional requirements for the whole application | [phase 1 BRD](TrStudio-BRD.md) |
| Constraints, assumptions and risks | [phase 1 BRD](TrStudio-BRD.md) |
| Every phase, its screens and its BRD range | [TrStudio-Phases.md](TrStudio-Phases.md) |
| This phase's work list | [TrStudio-P5-Checklist.md](TrStudio-P5-Checklist.md) |
