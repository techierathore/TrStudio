---
project: TrStudio
last_updated: 2026-11-23
current_phase: Phase 3 of 3 (One desktop app with the engine inside (Mac firs…) · Build — 3 to fix, 83 of 86 verified, 5 not applicable
last_verified_build: PASS
last_verified_date: 2026-11-23
---

# TrStudio — Status

## Where I am

Phase 3 of 3: One desktop app with the engine inside (Mac first). Owner's test parts 3 to 7 ran on the real app with a real Venice key, paid steps included (0.14 USD). Three defects found, fixed and checked: the model filter, one-press clip play, and Disconnect leaving the key on a text model. Their rows stay Needs re-verify until the owner sees them fixed. Phase 3: 83 of 86 verified. The signed app is in /Applications.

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
| Needs re-verify | 3 |
| Blocked | 0 |

- [ ] REQ-FN-116 — A stored provider key can be removed on Registry & providers (Needs re-verify)
- [ ] REQ-UI-122 — Image studio and Video studio show the finished result in their preview (Needs re-verify)
- [ ] REQ-UI-132 — Opening a connected provider from Registry & Providers gives the same screen: change the key, test again, add or remove its models, disconnect (Needs re-verify)

## Known blockers

- No ComfyUI runs on this Mac: REQ-FN-045, 046, 047 wait (decision 18A).
- RunPod endpoint and key not entered: REQ-FN-028 waits (decision 18A).
- REQ-UI-099's on-app check runs only without real AppManager settings, so it is not re-measured here.
- Mac Catalyst workload 26.5 against Xcode 27.2: `sudo dotnet workload update` needs the owner's password.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-11-19 | build-phase | 54/54 Verified, 3 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-20 | handoff-phase | 54/54 Verified, 4 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-22 | triage-and-fix | 72/72 Verified, 4 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-23 | handoff-phase | 86/86 Verified, 5 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |
| 2026-11-23 | triage-and-fix | 83/86 Verified, 5 N/A | docs/TrStudio-P3-Checklist.md#requirements-status |

## Library feedback summary

- AppManager: 1 open · 0 closed — docs/TrStudio-AppManager-Feedback.md
- TechieFlow: 1 open · 7 fixed upstream, not yet re-checked (TF-001, TF-002, TF-003 …) · 4 closed — docs/TrStudio-TechieFlow-Feedback.md
- TechieRag: 5 open · 1 closed — docs/TrStudio-TechieRag-Feedback.md
- TrBlazeUI: 4 open · 14 closed — docs/TrStudio-TrBlazeUI-Feedback.md

## Standards compliance

- Last check 2026-11-23: 0 findings, see the checklist Remarks.

## Deferred / future

- Windows build of the desktop app (REQ-FN-102, decision 17B).
- Local ONNX pictures on Mac (REQ-FN-103), with REQ-FN-019, 020, 021 (decision 18C).
- Local voice, lip-sync and Whisper captions on Mac (REQ-FN-117), with REQ-FN-031, 037, 038, REQ-RAG-002 (decision 18C).
- Frame interpolation and video upscale (REQ-FN-053): waits for a model.
- Character-bible search by meaning (REQ-RAG-008, decision 9).
- Webhooks and the MCP server (REQ-FN-070, 071, decision 14A).
- Set aside: the API project and PostgreSQL scripts (REQ-FN-069).
