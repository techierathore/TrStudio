# TrStudio — Metrics

Written 2026-12-24 from `bash .tfcore/telemetry/tf-metrics.sh --report .` (figures copied, none recomputed by hand).
Project type: app. All records are live; none are backfilled.

## Streams

| Stream | Records |
|---|---|
| gates | 2338 (0 backfilled), 360 REQs scored |
| runs | 229 |
| sessions | 46 |
| commits | 29 |
| misses | 394 (509 fix records) |

## 1. First-pass rate (app, live)

69% of REQs reached Verified on their first attempt.

## 2. Gate catch distribution (app, live; 465 failures)

| Gate | Caught | Share |
|---|---|---|
| mockup-parity | 171 | 37% |
| escaped (no gate caught it) | 128 | 28% |
| render | 103 | 22% |
| visual | 32 | 7% |
| acceptance | 30 | 6% |
| test-users | 1 | 0% |

Rate when the gate ran (not the share above): mockup-parity 171 of 1451 records (12%), assets 0 of 1438, test-users 1 of 2187. The speed gate has not run on this data.

## 3. Escape rate

Gates stream: 46% (app, live). Miss stream, reported beside it and never merged: 32% of misses were found by a person (owner or production).

## 4. Misses

- 388 logged: 31 open, 357 resolved, 0 won't-fix.
- Design-miss share 9%.
- Found by: gate 248, owner 120, agent-review 17, production 3.
- Discovery cost: 14,336.3 tokens out and 3.1 min per miss (measured on 74; 314 not measured). No blended figure is given here.

## 5. Effort per phase

Dollars are absent: every record is Claude Code on a subscription, which measures no cost. Token figures cover runs whose window was computed (coverage: tree 151, main 51, none 11, absent 1).

| Phase | Runs | Wall clock | Tokens out | Share of output | Share of time |
|---|---|---|---|---|---|
| triage-and-fix | 64 | 34h56m | 6.4M | 44% | 42% |
| build-phase | 13 | 18h31m | 3.8M | 26% | 22% |
| amend-docs | 32 | 7h16m | 2.6M | 18% | 9% |
| verify-phase | 84 | 21h26m | 1.2M | 8% | 26% |
| handoff-phase | 4 | 1h01m | 182.9k | 1% | 1% |
| metrics-report | 13 | 22m57s | 131.1k | 1% | 0% |
| estimate-phase | 1 | 1m15s | 115.6k | 1% | 0% |
| triage-issues | 1 | 0m07s | 1.4k | 0% | 0% |
| log-miss | 1 | 0m02s | 462 | 0% | 0% |
| fix-issues | 1 | 0m12s | not measured | 0% | 0% |

A phase costing more than another says what the phase is, not how well it ran.

## 6. Estimate against actual

No estimate has a precedent to compare: every phase row prints `insufficient data (n=0)`.
