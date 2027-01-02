---
project: TrStudio
last_updated: 2027-01-01
current_phase: Phase 5 of 6 (Local film studio) · Build — 6 not built, 16 to fix, 18 of 65 verified
last_verified_build: PASS
last_verified_date: 2026-12-31
---

# TrStudio — Status

## Where I am

Phase 5 of 6 (Local film studio): 18 of 65 rows verified. Films, Models, Voice, Chat and Compare are merged here and installed as one app on the mini, without helper programs. 21 rows are built and wait for a verify, 6 are built in part. The unit suite passes (2,349 passed, 17 skipped). Open: the one-minute film with the owner's story, both comparisons with real models, a talking shot, and a silent film shot with LTX.

## Next command to run

Claude Code:
```
/TechieFlow:agents:flow-master *build-phase TrStudio
```
OpenCode:
```
/flow-master *build-phase TrStudio
```

## Open requirements

| Status | Count |
|---|---|
| Not Started | 0 |
| In Progress | 0 |
| Implemented | 21 |
| Needs re-verify | 20 |
| Blocked | 0 |
| PARTIAL | 6 |

- [ ] REQ-UI-218, REQ-FN-197 to REQ-FN-199 — making and editing on this Mac (PARTIAL)
- [ ] REQ-FN-202, REQ-RAG-015 — chat tools; the long talking avatar (PARTIAL)
- [ ] REQ-UI-213, REQ-UI-214, REQ-FN-192, REQ-FN-195 — Films and real people (Implemented)
- [ ] REQ-UI-215, REQ-FN-190, REQ-FN-191, REQ-FN-196 — Models, the contract, one queue (Implemented)
- [ ] REQ-FN-193, REQ-FN-194 — own voice (Implemented)
- [ ] REQ-UI-216, REQ-UI-219, REQ-FN-200, REQ-FN-201 — Chat (Implemented)
- [ ] REQ-UI-217 — comparing two versions (Implemented)
- [ ] REQ-UI-220, REQ-UI-221, REQ-FN-203, REQ-RAG-016, REQ-NFR-038, REQ-NFR-039 (Implemented)
- [ ] REQ-UI-203, REQ-FN-183 to REQ-FN-185 — one-minute film (Needs re-verify)
- (16 more open rows in docs/TrStudio-P5-Checklist.md)

## Known blockers

- The one-minute film waits for the owner's choice of a story.
- No `*verify` since the merge of 1 Jan.
- The installed app needs Homebrew's ffmpeg and ffprobe on this mini.
- H3 from a first picture lacks 66.3 GB of files; LTX made 2 seconds of film in 514 seconds.
- Screen check signs in before seeds run (TF-029); name the test project for the document tests (TF-031).
- Three Live tests fail on a malformed integration settings file (owner's, untouched).
- REQ-RAG-015: the joined 40-second avatar was not made.
- REQ-UI-206 to REQ-UI-209 (rented card): parked.
- Phase 4: REQ-UI-171 waits for a fix; REQ-FN-163, REQ-NFR-028, REQ-UI-178 wait for a verify.
- Phase 1: REQ-UI-030, REQ-FN-032, REQ-FN-058 wait for a verify.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-12-31 | owner-findings | 21/40 Verified | docs/TrStudio-P5-Checklist.md#requirements-status |
| 2026-12-31 | *owner-findings | 21/40 Verified | docs/TrStudio-P5-Checklist.md#requirements-status |
| 2026-12-31 | status | 21/40 Verified | docs/TrStudio-P5-Checklist.md#requirements-status |
| 2027-01-01 | owner-findings | 18/62 Verified | docs/TrStudio-P5-Checklist.md#requirements-status |
| 2027-01-01 | owner-findings | 18/65 Verified | docs/TrStudio-P5-Checklist.md#requirements-status |

## Library feedback summary

- AppManager: 1 open · 0 closed — docs/TrStudio-AppManager-Feedback.md
- TechieFlow: 9 open · 18 fixed upstream, not yet re-checked (TF-001, TF-002, TF-003 …) · 4 closed — docs/TrStudio-TechieFlow-Feedback.md
- TechieRag: 8 open · 5 fixed upstream, not yet re-checked (TR-RAG-002, TR-RAG-003, TR-RAG-004 …) · 1 closed — docs/TrStudio-TechieRag-Feedback.md
- TrBlazeUI: 5 open · 14 closed — docs/TrStudio-TrBlazeUI-Feedback.md

## Standards compliance

- Last check 2026-12-31: 0 findings that stop a verify, see the checklist Remarks.

## Deferred / future

- Rented card (RunPod): parked 24 Dec.
- Windows app (REQ-FN-102): compiles, not run.
- Character search by meaning (REQ-RAG-008, decision 9).
- Webhooks, MCP server (REQ-FN-070, 071, decision 14A).
- Episodes: parallel calls for 150 shots; player for long videos.
- Films: one look per film (TR-RAG-008).
- Family reels: Instagram, YouTube posting.
- Frame interpolation (REQ-FN-053): needs a model.
- Bundle ffmpeg and ffprobe in the app.
- Left out on purpose, 31 Dec 2026: coding agent, use from phone or browser, chat over documents.
