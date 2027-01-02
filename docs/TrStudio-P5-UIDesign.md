# TrStudio — UI Design — Phase 5: Local film studio

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Medium |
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

#### Versions, links and removal (1 Jan 2027; BRD-377, BRD-385, BRD-386)

| Region | Control | Shows or binds |
|---|---|---|
| On this Mac `card-techierag-models`, `row-…`, `row-…-state`, `row-…-facts` | a row for each exact version, `Badge`, `Button` Try it, Remove, Get, Cancel, Resume, Look again | state; parts, size, bytes left, fit, what it takes, folder |
| Remove `card-remove-preview`, `btn-remove-undo` | `Card`, `Button` | what goes, what stays, space freed; Undo after it |
| Available `card-models-available` | the same rows | what can be fetched; too large says why |
| Linked folders `card-model-links` | rows, `Button` | LM Studio, Ollama or a chosen folder, read only; Forget link |

#### Local studio controls on screens of other phases (1 Jan 2027)

| Screen | Region | Shows or binds |
|---|---|---|
| Voice studio | `card-own-voice`, `btn-voice-interrupt`, `btn-voice-listen` | state, "Starting Local voice…", Interrupt, speech to text (BRD-380) |
| Voice studio | `card-voice-consents`, `btn-withdraw-n` | everybody who agreed, also not a character; Withdraw (BRD-382) |
| Character library | `card-photo-consent`, `photo-adult`, `photo-agreed` | Adult and consent for this very photo, Withdraw (BRD-379) |
| Image studio | `card-local-version`, `local-takes`, `local-missing` | exact version, edit, mask, background, enlarge, adapter, 3D object (BRD-386 to BRD-389) |
| Video studio | `card-local-version`, `local-queue`, `local-missing` | exact version, longer, follow a movement, talk, enlarge, place in the line (BRD-378, BRD-387) |
| Image studio, Video studio | `studio-from-chat`, `studio-own-words`, `studio-may-not-go` | the chat the words came from; Write my own description; why nothing is sent (BRD-397) |
| Image, Video and Avatar studio | `paid-order`, `btn-fetch-order`, `btn-new-order`, `btn-hide-order` | a paid order that gave nothing back: fetch the same one, or place a new one (BRD-75) |
| Episodes | `take-order-n`, `btn-take-fetch-n`, `btn-take-new-n` | the same two buttons under a paid shot that was left out (BRD-265) |
| Studio menu | `nav-models`, `btn-back-to-studio` | Models under Films; the way back (BRD-375) |
| Gallery | kinds | 3D object and music open beside pictures and clips (BRD-389) |
| Compare pictures, Compare video | `card-local-compare`, `table-local-results` | two versions or saved results, same inputs, differences, both together, benchmark, Retry one side (BRD-383) |

### Screen: Realistic people (`/realistic-people`)

**Mockup:** [mockups/realistic-people.html](mockups/realistic-people.html) · **Roles:** Creator · **BRD:** BRD-375, BRD-379

| Region | Control | Shows or binds |
|---|---|---|
| Actions `people-new`, `people-make-film` | two `Button` links | New Character on Character library; Films with Realistic people and this cast chosen |
| Cast `people-list`, `person-n` | `Card` grid | picture, name, made up or from a photo, `Badge` with Ready, the day of consent, or Cartoon look only |
| Missing consent `person-n-consent` | `Button` link | the photo's Adult and consent boxes on Character library |

| Field | Type | Required | Validation |
|---|---|---|---|
| none | — | — | the page only lists and leads on |

**States:** empty: "No realistic people yet" · loading: grey cards · error: one line, nothing changed · ready: the cast.

### Screen: Chat (`/chat`)

**Mockup:** [mockups/chat.html](mockups/chat.html) · **Roles:** Creator · **BRD:** BRD-381, BRD-390 to BRD-393, BRD-396, BRD-397

| Region | Control | Shows or binds |
|---|---|---|
| Chats `chat-list`, `chat-project`, `chat-new`, `chat-import`, `chat-export` | `Card`, `Select`, `Button` | the chats of the account or of one project; read and save files |
| Who answers `chat-provider`, `chat-model`, `chat-effort`, `chat-persona`, `chat-where` | four `Select`, a line | who answers, exact model, effort and persona where the model has them; whether words leave this Mac |
| Messages `chat-messages`, `chat-stop`, `chat-again`, `chat-read-aloud` | message list, `Badge`, `Button` | the answer as it is written, Stop, Answer again, Read aloud |
| Under each answer `chat-make-film`, `chat-make-video`, `chat-make-picture`; `chat-film`, `chat-mark` | `Button` | Make a film (then the look), a video, a picture; a film from the marked messages |
| Write `chat-text`, `chat-picture`, `chat-speak`, `chat-send` | `Textarea`, `Button` | text, a picture where the model takes one, the microphone, Send |
| Remembered `chat-memory`, `chat-forget-n` | rows with `Button` | each kept line and Forget |
| Tools `chat-tools-on`, `chat-read-only`, `chat-tool-asked` | `Checkbox`, `Card` | off at first; what a tool would do, Allow once, No |

| Field | Type | Required | Validation |
|---|---|---|---|
| Who answers, Model | choice | yes | a model that can answer now |
| Message | text | yes, unless a picture is added | not empty |
| Picture | Library picture | no | only with a model that takes pictures |

**States:** empty: "No chats yet" · loading: Answering with Stop · listening: a line · error: one line with Retry, nobody else is asked · ready: the chat.

### Screen: Films (`/cartoon-reels`)

**Mockup:** [mockups/cartoon-reels.html](mockups/cartoon-reels.html) · **Roles:** Creator · **BRD:** BRD-334 to BRD-354, BRD-376, BRD-384, BRD-396, BRD-398

| Region | Control | Shows or binds |
|---|---|---|
| Look first `card-film-look` | `FilmLookPicker` | Realistic people or Cartoon |
| Four steps `film-steps-bar`, `film-step-story`, `film-step-sheets`, `film-step-shots`, `film-step-film` | `Badge` row | what is planned and done; no approval; the same on Episodes |
| Missing `film-missing` | plain line | which step has no version that can do it; nothing starts |
| Title `cartoon-title` | `Input` | the story's own when empty |
| Story `cartoon-story` | `Textarea` | the story as text |
| Kept story `film-clear`, `film-aside`, `film-bring-back`, `film-scenes-swap` | `Button` | what is typed stays; Clear the story; every earlier story can be brought back or thrown away; the words or the scenes |
| Write scenes `film-scenes-model`, `film-scenes-write`, `film-scenes-stop`, `film-scenes-from-chat`, `film-scenes-problem` | `Select`, `Button`, line | who writes; the button names a provider outside this Mac; the chat with its link; Stop; one line with Retry |
| Story file `cartoon-file` | file pick | a Lekhak file or a story file with scenes |
| Film steps `film-steps` | `FilmSteps` | same as Episodes |
| Made on `cartoon-shots-on`, note `cartoon-techierag-note`, `cartoon-only-here` | `Select`, plain line | This Mac (picked at first), This Mac (ComfyUI), Rented computer (off for a chat's story, with one line why); what it needs, how long it takes |
| Message `cartoon-message` | plain alert line | what is missing or which scene failed |
| Make `cartoon-make` | `Button` | Make film |
| Progress `cartoon-progress`, `cartoon-scenes` | `Badge` rows | current step, TechieRag's own step, resume advice |

| Field | Type | Required | Validation |
|---|---|---|---|
| Title | text | no | none |
| Story | text, many lines | yes, unless a file is picked | not empty |
| Story file | file (.json, .txt) | yes, unless text is typed | reads without a fault |

**New Character** ([mockup](mockups/character-library.html), BRD-337): “A picture as it is” keeps a picture, look and voice sample.

**Dialogs opened here:** none

**States:** empty: "No films yet." · loading: the progress line and the scene rows · error: one plain line above the button (also a model file or the talking node missing in ComfyUI, BRD-355; nothing starts); the old video stays

#### A finished film (BRD-336 to BRD-347)

| Region | Control | Shows or binds |
|---|---|---|
| Video `cartoon-player`, `cartoon-finder` | player, `Button` | finished video, Show in Finder |
| A wrong scene `cartoon-wrong-scene`, `cartoon-wrong-text`, `cartoon-redo` | `Select`, `Textarea`, `Button` | the scene, what is wrong, Make this scene again; not shown for an added film |
| Add a finished video `cartoon-add-title`, `cartoon-add-file`, `cartoon-add-message` | `Input`, file pick, plain line | the film's title; picking the MP4 adds it; what went wrong |
| Earlier films `cartoon-list` | rows with `Badge` and `Button` | title, state, Open |

| Field | Type | Required | Validation |
|---|---|---|---|
| Scene | pick one | to make a scene again | a scene of this film |
| What is wrong | text | to make a scene again | not empty |
| Title of a finished video | text | no; the file's name when empty | not a title already there |
| Finished video | file (.mp4) | to add a film | opens as a video |

## Where the rest lives

| What | Where |
|---|---|
| UI library, theme and the design system | [phase 1 UI design](TrStudio-UIDesign.md) |
| The click-through flow across every phase | [phase 1 UI design](TrStudio-UIDesign.md) |
| This phase's requirements | [TrStudio-P5-BRD.md](TrStudio-P5-BRD.md) |
