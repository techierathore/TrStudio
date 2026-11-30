---
project: TrStudio
last_updated: 2026-11-30
current_phase: Phase 3 of 4 (One desktop app with the engine inside (Mac firs…) · Build — 7 to fix, 79 of 86 verified, 5 not applicable
last_verified_build: PASS
last_verified_date: 2026-11-30
---

# TrStudio — Status

## Where I am

Phase 3 of 4: One desktop app with the engine inside (Mac first). The owner's findings of 28 Nov are built: 28 new phase 4 rows, 27 Verified, the digital twin Implemented after one paid run. Episodes makes a horizontal 1920 by 1080 video with voice from a Lekhak part; proved in the real app. Venice spend 3.00 USD. Owner-found rows wait for the owner's re-test. The signed app is in /Applications.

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
| Implemented | 0 |
| Needs re-verify | 7 |
| Blocked | 0 |

- [ ] REQ-FN-042 — Shots of one subject are made in order and joined into one video (Needs re-verify)
- [ ] REQ-FN-116 — A stored provider key can be removed on Registry & providers (Needs re-verify)
- [ ] REQ-UI-103 — RunPod & ops shows the in-app queue (Needs re-verify)
- [ ] REQ-UI-104 — Registry & providers carries no sentence about where keys are kept; the usage guide says it (Needs re-verify)
- [ ] REQ-UI-122 — Image studio and Video studio show the finished result in their preview (Needs re-verify)
- [ ] REQ-UI-123 — A character card shows the character's picture when one exists (Needs re-verify)
- [ ] REQ-UI-132 — Opening a connected provider from Registry & Providers gives the same screen: change the key, test again, add or remove its models, disconnect (Needs re-verify)

## Known blockers

- No ComfyUI runs on this Mac: REQ-FN-045, 046, 047 and Episodes' Local wait (decision 18A).
- RunPod endpoint and key not entered: REQ-FN-028 waits (decision 18A).
- HeyGen: the real call is written and proven against a recorded answer; the live proof waits for the owner's HeyGen key.
- REQ-UI-099's on-app check runs only without real AppManager settings, so it is not re-measured here.
- Mac Catalyst workload 26.5 against Xcode 27.2: `sudo dotnet workload update` needs the owner's password.
- The Mac screen check relaunches the app on the owner's library (TF-014): real-app checks go only through the project's own test-library driver.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-11-22 | triage-and-fix | 72/72 Verified, 4 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-23 | handoff-phase | 86/86 Verified, 5 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-23 | triage-and-fix | 83/86 Verified, 5 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-27 | handoff-phase | 79/86 Verified, 5 N/A; phase 4 27/27 Verified | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-30 | triage-and-fix | 79/86 Verified, 5 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |

## Library feedback summary

- AppManager: 1 open · 0 closed — docs/TrStudio-AppManager-Feedback.md
- TechieFlow: 3 open · 7 fixed upstream, not yet re-checked (TF-001, TF-002, TF-003 …) · 4 closed — docs/TrStudio-TechieFlow-Feedback.md
- TechieRag: 5 open · 1 closed — docs/TrStudio-TechieRag-Feedback.md
- TrBlazeUI: 4 open · 14 closed — docs/TrStudio-TrBlazeUI-Feedback.md

## Standards compliance

- Last check 2026-11-30: 0 findings, see the checklist Remarks.

## Deferred / future

- Windows build of the desktop app (REQ-FN-102, decision 17B).
- Local ONNX pictures on Mac (REQ-FN-103), with REQ-FN-019, 020, 021 (decision 18C).
- Local voice, lip-sync and Whisper captions on Mac (REQ-FN-117), with REQ-FN-031, 037, 038, REQ-RAG-002 (decision 18C).
- Frame interpolation and video upscale (REQ-FN-053): waits for a model.
- Character-bible search by meaning (REQ-RAG-008, decision 9).
- Webhooks and the MCP server (REQ-FN-070, 071, decision 14A).
- Episodes: several calls at once to shorten a 150-shot run; a player for very long videos.
- Set aside: the API project and PostgreSQL scripts (REQ-FN-069).
