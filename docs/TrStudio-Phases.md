<!-- tf-schema
doc: phases
file: docs/TrStudio-Phases.md
header: App, Kind, Size, Date
section: Phases | required
budget: S 300 600 | M 300 600 | L 300 600
rule: phases-table
-->
<!-- Authoring notes (agent only; never visible text).
     Large projects only. One row per phase; each phase fits Medium on its own (at most 20 screens,
     100 requirements). Phase 1 keeps the plain file names (docs/TrStudio-BRD.md, -Checklist, -UIDesign,
     -DevGuide); phase 2 onward are docs/TrStudio-P2-BRD.md and so on. BRD-N and REQ- ids run on across
     phases and are never reused, so the ranges never overlap. An item added to an earlier phase after a
     later phase exists takes the next free id and the row gets a second range: "BRD-1 to BRD-73, BRD-111 to BRD-118". Every screen sits in exactly one phase;
     the screens of a phase are exactly the "### Screen:" entries of that phase's UIDesign.
     Status is planned, building, done or kept-whole. kept-whole is only for a phase finished before the
     size cap that the owner chose to keep as one document: its cap and word maximum then WARN, not FAIL. The phase being worked is appPhase in core-config.yaml
     (bash .tfcore/utils/tf-day1-files.sh TrStudio --phase N); handoff moves it on.
     tf-doc-check.sh --app TrStudio refuses a screen in two phases, an id in two phases, a BRD id outside
     its phase's range, and a phase row without its BRD file. -->

# TrStudio — Phases

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Large |
| Date | 2026-12-20 |

## Phases

| Phase | Name | Screens | BRD range | Status |
|---|---|---|---|---|
| 1 | Studio and platform (built July 2026) | Register, Login, Forgot password, Setup required (first-run gate), Avatar studio, Character library, Image studio, Voice studio, Video studio, Prompt studio, Gallery, Projects, Comparison, Library, Account & spend, Admin — Hardware & setup, Admin — Model Sources, Admin — Model Library, Admin — Model & Provider Registry, Admin — ComfyUI import & debug, Admin — RunPod & ops, Admin — Content policy (NSFW) | BRD-1 to BRD-92 | kept-whole |
| 2 | Venice cloud provider | — | BRD-93 to BRD-123 | planned |
| 3 | One desktop app with the engine inside (Mac first) | Admin — Provider | BRD-124 to BRD-178, BRD-179 to BRD-180, BRD-181 to BRD-198, BRD-199 to BRD-213 | building |
| 4 | The owner's tests of 24 and 26 November | Compare pictures, Compare video, Episodes | BRD-214 to BRD-313 | building |
| 5 | Local film studio | Films, Episodes — film steps, Hardware & Setup, RunPod & Ops, Model Library, Realistic people, Chat | BRD-334 to BRD-398 | building |
| 6 | ComfyUI servers and RunPod |  | BRD-314 to BRD-333 | building |

Phase 1 (22 screens, 114 rows) predates the size rule and is kept whole.

Phase 2 adds no new screen. It adds Venice controls to five phase-1 screens: Admin — Model & Provider Registry, Image studio, Video studio, Projects and Gallery. Their mockups mark those controls as phase 2.

Phase 3 adds no new screen. It makes TrStudio one Mac-first desktop app holding the engine, a local SQLite database and the job queue, with AppManager sign-in and a 30-day "Remember me". Changed controls are marked as phase 3 in their mockups. Phase 2 is built and not yet verified.

On 17 Nov 2026 phase 3 took three deferred phase-1 rows, built on Venice: the digital twin (was BRD-32), multi-shot assembly (BRD-33) and making a clip longer (BRD-46), now BRD-161 to BRD-176, with the role mapping and the approved logo (BRD-177, BRD-178). They change Avatar studio, Video studio and Content policy, marked as phase 3 in those mockups.

On 23 Nov 2026, after the owner's test of 22 Nov 2026, phase 3 gained one new screen, Admin — Provider (BRD-199 to BRD-213): adding a provider, connecting it and choosing its models happen there. Each signed-in user gets a library of their own. Login, Register, Forgot password, Hardware & Setup, Registry & Providers and Content policy change, marked as phase 3 in their mockups.

On 27 Nov 2026 the owner's findings of 24 and 26 Nov 2026 became phase 4 (BRD-214 to BRD-240), because phase 3 was at its size limit. Phase 4 adds two screens, Compare pictures and Compare video, and changes controls on Character library, Avatar studio, Library, Image studio, Video studio, Prompt studio, RunPod & ops, Hardware & Setup, Registry & Providers and Admin — Provider. Six phase 1 and phase 3 rows the owner found broken stay in their own checklists, marked Needs re-verify.

Briefs of 4 Dec (BRD-286 to BRD-300) and 9 Dec 2026 (family reels, BRD-301 to BRD-313) added no screen.

On 16 Dec 2026 the owner asked for Cartoon reels (story in, cartoon out): phase 5.

On 20 Dec 2026, 20 server requirements moved to [phase 6](TrStudio-P6-BRD.md). The [checklist](TrStudio-P6-Checklist.md) keeps their numbers and results. No new screens.
