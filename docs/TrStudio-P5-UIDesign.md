# TrStudio — UI Design — Phase 5: Cartoon reels

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Small |
| Phase | 5 of 5 |

## Screens

### Screen: Episodes — film steps (`/episodes`)

**Mockup:** [mockups/episodes.html](mockups/episodes.html) · **Roles:** Creator · **BRD:** BRD-349 to BRD-354

| Region | Control | Shows or binds |
|---|---|---|
| Script and film look | File pick, `FilmLookPicker` | Local · live action or saved cartoon cast |
| Film steps | `FilmSteps` | Same inventory, sheets, shot list, camera, lens and sequence prompts as Cartoon reels |
| Make and repair | `Button`, `Textarea` | One press to finish; one note for a shot retake |
| Talking shots `select-episode-talking` | `Select` | First, and picked at first: "This Mac (TechieRag): the speakers' voices copied, about 15 minutes a shot"; the ComfyUI choices follow; the silent shots stay on ComfyUI (owner, 29 Dec 2026; BRD-369) |

| Field | Type | Required | Validation |
|---|---|---|---|
| Script | file | yes | readable episode |
| Film look | choice | for film shots | default from Hardware & Setup; not shown with a saved ComfyUI video model |
| Talking shots | choice | on Local | This Mac (TechieRag) at first (BRD-369) |

**States:** empty: pick a script · loading: current step · error: reason and retry; a model file or the talking node missing in ComfyUI → one line says what and where to add it, and nothing starts (BRD-355) · ready: joined film.

### Screen: Hardware & Setup (`/admin/setup/hardware`)

**Mockup:** [mockups/admin-hardware.html](mockups/admin-hardware.html) · **Roles:** Operator · **BRD:** BRD-350

| Region | Control | Shows or binds |
|---|---|---|
| Film settings | `FilmLookPicker`, four `Textarea` controls | Default look, cameras, lenses, moves and angles |
| Save | `Button` | Saves a validated set for new films |

| Field | Type | Required | Validation |
|---|---|---|---|
| Default look | choice | yes | live action initially |
| Each table | text | yes | unique name = purpose per line |

**States:** empty: built-in tables · loading: save disabled · error: inline message · saved: confirmation.

### Screen: RunPod & Ops (`/admin/ops`)

**Mockup:** [mockups/admin-ops.html](mockups/admin-ops.html) · **Roles:** Owner · **BRD:** BRD-359

| Region | Control | Shows or binds |
|---|---|---|
| ComfyUI computer on RunPod | password `Input` beside the saved RunPod key, `Button` Save | The owner's Hugging Face key; once saved the box says so and never shows it |
| Below the box | status line | Saved, or why not (Hugging Face does not know the key; Hugging Face did not answer) |

| Field | Type | Required | Validation |
|---|---|---|---|
| Hugging Face key | password | no | Hugging Face must know it before it is kept |

**States:** empty: no key, optional placeholder · loading: Save disabled while Hugging Face is asked · error: one line, nothing kept · saved: placeholder says saved, key never shown.

### Screen: Model Library (`/admin/models`)

**Mockup:** [mockups/admin-models.html](mockups/admin-models.html) · **Roles:** Owner · **BRD:** BRD-359, BRD-360, BRD-363

| Region | Control | Shows or binds |
|---|---|---|
| This Mac (TechieRag) `card-techierag-models`, above the model sources | a row each for SD-Turbo (pictures, about 4.9 GB) and MiniMax H3 (talking shots, about 134 GB): `Button` Get / Cancel, `Progress`, a line | the file and MB so far; "Ready" when the files are in place; the folder under ~/Library/Application Support/TechieRag/models/media/ (owner, 29 Dec 2026; BRD-363) |
| Install queue | status line above the video files | Rented computer · price an hour · ran · cost so far, while video files are in the queue |
| Each video file | size line | Waiting and the size for a file that waits; done / size · % · speed of the last half minute while it comes |
| Each video file | status line | One plain line when it comes slower than 2 MB/s for two minutes, with the speed |

| Field | Type | Required | Validation |
|---|---|---|---|
| Install video models | button | no | a running rented computer is picked |

**States:** empty: no installs yet · loading: Waiting and the size · error: the file's plain failure line, Resume · slow: one plain line with the speed · no rented computer: no cost line.

### Screen: Cartoon reels (`/cartoon-reels`)

**Mockup:** [mockups/cartoon-reels.html](mockups/cartoon-reels.html) · **Roles:** Creator · **BRD:** BRD-334 to BRD-354

| Region | Control | Shows or binds |
|---|---|---|
| Title `cartoon-title` | `Input` | the cartoon's title; the story's own when empty |
| Story `cartoon-story` | `Textarea` | the story as text |
| Story file `cartoon-file` | file pick | a Lekhak file or a story file with scenes |
| Film look and steps | `FilmLookPicker`, `FilmSteps` | Same controls as Episodes |
| Message `cartoon-message` | plain alert line | what is missing or which scene failed |
| Make `cartoon-make` | `Button` | Make cartoon |
| Progress `cartoon-progress`, `cartoon-scenes` | `Badge` rows | current step and resume advice |
| Video `cartoon-player`, `cartoon-finder` | player, `Button` | finished video, Show in Finder |
| A wrong scene `cartoon-wrong-scene`, `cartoon-wrong-text`, `cartoon-redo` | `Select`, `Textarea`, `Button` | the scene, what is wrong, Make this scene again; not shown for an added film |
| Add a finished video `cartoon-add-title`, `cartoon-add-file`, `cartoon-add-message` | `Input`, file pick, plain line | the film's title; picking the MP4 adds it; what went wrong |
| Earlier cartoons `cartoon-list` | rows with `Badge` and `Button` | title, state, Open |

| Field | Type | Required | Validation |
|---|---|---|---|
| Title | text | no | none |
| Story | text, many lines | yes, unless a file is picked | not empty |
| Story file | file (.json, .txt) | yes, unless text is typed | reads without a fault |
| Scene | pick one | to make a scene again | a scene of this cartoon |
| What is wrong | text | to make a scene again | not empty |
| Title of a finished video | text | no; the file's name when empty | not a title already there |
| Finished video | file (.mp4) | to add a film | opens as a video |

**New Character** ([mockup](mockups/character-library.html), BRD-337): “A picture as it is” keeps a picture, look and voice sample.

**Dialogs opened here:** none

**States:** empty: "No cartoons yet." · loading: the progress line and the scene rows · error: one plain line above the button (also a model file or the talking node missing in ComfyUI, BRD-355; nothing starts); the old video stays

#### This Mac (TechieRag) (owner, 29 Dec 2026; BRD-369, BRD-371)

| Region | Control | Shows or binds |
|---|---|---|
| Shots made on `cartoon-shots-on` | `select`, in order: This Mac (TechieRag), This Mac (ComfyUI), Rented computer · MiniMax H3 with voice | This Mac (TechieRag) is picked at first for a new cartoon |
| Note `cartoon-techierag-note` | plain line under the list, shown with This Mac (TechieRag) | "The talking scenes are made by TechieRag on this Mac with each speaker's kept voice sample; the first pictures and the silent scenes are made on ComfyUI. A talking scene takes about a quarter of an hour." |
| Progress `cartoon-progress` | `Badge` row | "Making scene n of N on TechieRag: …" (TechieRag's step) while a scene is made there |

## Where the rest lives

| What | Where |
|---|---|
| UI library, theme and the design system | [phase 1 UI design](TrStudio-UIDesign.md) |
| The click-through flow across every phase | [phase 1 UI design](TrStudio-UIDesign.md) |
| This phase's requirements | [TrStudio-P5-BRD.md](TrStudio-P5-BRD.md) |
