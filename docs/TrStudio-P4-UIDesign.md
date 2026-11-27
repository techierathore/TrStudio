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

Phase 4 adds two screens. The phase 1 and phase 3 screens whose controls it changes keep their entries in [the phase 1 UI design](TrStudio-UIDesign.md); their mockups carry the changes.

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

## Where the rest lives

Phase 1 screens: [TrStudio-UIDesign.md](TrStudio-UIDesign.md). Requirements: [phase 4 BRD](TrStudio-P4-BRD.md). Checklist: [phase 4 checklist](TrStudio-P4-Checklist.md).
