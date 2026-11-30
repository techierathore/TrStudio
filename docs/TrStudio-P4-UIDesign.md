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

**Layout (one line):** left card: pick a Lekhak file or a folder of parts, a read-out, then model, picture model, look, shape, Captions, price line, Make episode and Stop; right side: one card per episode with state, price so far, a moving bar per call, and when finished the player with size, length, file size, cost and Show in Finder.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Script | two file pickers | title, characters, shots, length, calls | a fault → shown, Make off |
| Choices | `Select` x3 + segmented `Button`s + `Checkbox` | model, picture model, look, shape, captions | Local with no ComfyUI answering → says so |
| Start | `Button` + `Button` Stop | price line, Make episode with the price, Stop | busy → choices off, Stop shown |
| Runs | `Card` per episode, `Badge`, progress bars | state, price so far, one bar per call | none → "No episodes yet" |
| Result | video player + `Button` Show in Finder | size, length, file size, cost | only when finished |

**Fields:**

| Field | Type | Required | Validation |
|-------|------|----------|------------|
| Episode script | one or more files (.json, .txt) | yes | must read without a fault |
| Model | pick one, or Local | yes | Local only when a ComfyUI answers |
| Picture model for the characters | pick one | only for a model that keeps characters the same | none |
| Look | pick one, or No look | no | none |
| Shape | Horizontal or Vertical | yes, Horizontal at first | one value |
| Captions | tick box | no, off at first | none |

**Empty/loading/error:** empty: "No episodes yet" asks for a file, a model and a shape; loading: a bar for each call that is being made; error: a call that failed is tried once more, then left out with a note, and the episode still finishes; if the screen cannot load, it says to close and reopen TrStudio.

## Where the rest lives

Phase 1 screens: [TrStudio-UIDesign.md](TrStudio-UIDesign.md). Requirements: [phase 4 BRD](TrStudio-P4-BRD.md). Checklist: [phase 4 checklist](TrStudio-P4-Checklist.md).
