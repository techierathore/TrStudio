# TrStudio — UI Design (phase 4)

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Medium |
| Phase | 4 of 4 |
| UI library | TrBlazeUI (.NET 10 Blazor, Tailwind v4, shadcn/ui design language) |
| Theme | both (dark by default, light by toggle) |

## Screens

Phase 4 adds three screens. The phase 1 and phase 3 screens whose controls it changes keep their entries in [the phase 1 UI design](TrStudio-UIDesign.md); their mockups carry the changes.

### Screen: Compare pictures (/compare/pictures)

**Mockup:** [docs/mockups/compare-pictures.html](./mockups/compare-pictures.html) · **Role(s):** Creator · **BRD:** BRD-239 · **REQ:** REQ-FN-132

**Layout (one line):** prompt box; tick 2 to 4 connected picture models; results as A to D with names hidden, each with 1 to 5 rating buttons; once every result is rated, each shows its model name, price and time; a table of saved comparisons with Open.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Setup | `Textarea` + checkbox `Badge` chips + `Button` | prompt, chosen models (2 to 4), the start button with the price | fewer than 2 models → button off |
| Results | `Card` per slot, five `Button`s for the rating | A to D, picture or clip, rating | names hidden until all rated |
| Saved | `Table` + `Button` Open | date, prompt, number of models, best | none → "No comparisons yet" |

**Fields:**

| Field | Type | Required | Validation |
|-------|------|----------|------------|
| Prompt | text, many lines | yes | not empty |
| Models | 2 to 4 ticks | yes | only connected picture models |
| Rating | 1 to 5 | yes, per result | one value each |

**Empty/loading/error:** empty: with fewer than two connected picture models, a card says to connect two and links Registry & Providers; loading: each slot shows "Making…" until its job ends; error: a slot whose job failed shows the provider's reason and is rated as 1 only if the creator chooses.

### Screen: Compare video (/compare/video)

**Mockup:** [docs/mockups/compare-video.html](./mockups/compare-video.html) · **Role(s):** Creator · **BRD:** BRD-240 · **REQ:** REQ-FN-133

**Layout (one line):** prompt box; tick 2 to 4 connected video models; before anything is sent, a line states the total price and the Start button carries it; results as A to D with names hidden, each with 1 to 5 rating buttons; once every result is rated, each shows its model name, price and time; a table of saved comparisons with Open.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Setup | `Textarea` + checkbox `Badge` chips + `Button` | prompt, chosen models (2 to 4), the start button with the price | fewer than 2 models → button off |
| Results | `Card` per slot, five `Button`s for the rating | A to D, picture or clip, rating | names hidden until all rated |
| Saved | `Table` + `Button` Open | date, prompt, number of models, best | none → "No comparisons yet" |

**Fields:**

| Field | Type | Required | Validation |
|-------|------|----------|------------|
| Prompt | text, many lines | yes | not empty |
| Models | 2 to 4 ticks | yes | only connected video models |
| Rating | 1 to 5 | yes, per result | one value each |

**Empty/loading/error:** empty: with fewer than two connected video models, a card says to connect two and links Registry & Providers; loading: each slot shows "Making…" until its job ends; error: a slot whose job failed shows the provider's reason and is rated as 1 only if the creator chooses.

### Screen: Episodes (/episodes)

**Mockup:** [docs/mockups/episodes.html](./mockups/episodes.html) · **Role(s):** Creator · **BRD:** BRD-259 to BRD-268 · **REQ:** REQ-FN-141 to REQ-FN-146, REQ-UI-163 to REQ-UI-166

**Layout (one line):** left: script, choices, price, Make, Stop; right: a card per episode with bars, shots, player.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Script | two file pickers | title, characters, shots | fault → Make off |
| Choices | `Select`s, segmented `Button`s, `Checkbox` | model, server, look, shape, captions | ComfyUI part missing → named |
| Start | `Button` + `Button` Stop | price, Make episode, Stop | busy → choices off |
| Runs | `Card`, `Badge`, bars | state, price, a bar per call | none → empty text |
| Calls | `Table` | Memory column (Local) | Local waits → "Waiting for ComfyUI" |
| Result | player, `Button` Show in Finder | size, length, cost | when finished |
| Shots (film) | row per shot: `Badge` + `Button`; `Textarea` note | speech check, Make this shot again | finished film-shot run only |
| Final | `Button` Make final + estimate | measured time | finished draft only |
| Reel | `Checkbox`, `Select`, alert | music, language, unstaged shots | listed before Make |

**Fields:**

| Field | Type | Required | Validation |
|-------|------|----------|------------|
| Episode script | files (.json, .txt) | yes | reads without a fault |
| Model | one, Local or RunPod | yes | Local needs a server |
| Server | one | default | none |
| Picture model | pick one | keeps-faces or saved ComfyUI model | none |
| Look | pick one, or No look | no | none |
| Shape | Horizontal or Vertical | yes, Horizontal at first | one value |
| Captions | tick box | no, off at first | none |
| Voice | Local voice or a paid voice | yes | Local voice only when connected |
| What was wrong | text | to remake a shot | not empty |
| Music | tick box | no, on at first | ACE-Step in ComfyUI |
| Language | pick one of the script's languages | yes | the script has its lines |

**Empty/loading/error:** "No episodes yet"; a bar per call; a failed call retried once, then dropped.

## Where the rest lives

Phase 1 screens: [TrStudio-UIDesign.md](TrStudio-UIDesign.md). Requirements: [phase 4 BRD](TrStudio-P4-BRD.md). Checklist: [phase 4 checklist](TrStudio-P4-Checklist.md). The brief of 9 Dec 2026 changes two phase 1 screens, drawn in their mockups: Character library (Make from photo, voice sample, real-person badge) and Hardware & Setup (music model, voice per language; the Talking video program choice was removed on 23 Dec 2026). The later brief of 9 Dec 2026 (BRD-314 to BRD-325) adds no screen and changes these mockups: Hardware & Setup (a list of ComfyUI servers with Add, Edit, Remove, Make default and Test results; helper address and key; addresses only as typed or as "e.g." placeholders), Image studio, Video studio and ComfyUI import (a ComfyUI server pick, the default at first), Model Library (install destination server and folder, queue rows naming the server, the "no TrStudio helper; nothing was downloaded" message) and Episodes (above).
