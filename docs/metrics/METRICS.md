# TrStudio — Development Metrics

<!-- Written by .tfcore/tasks/metrics-report.md (`*metrics`). Regenerated on demand,
     never hand-edited. Source: docs/metrics/*.jsonl (append-only); schema at
     .tfcore/telemetry/SCHEMA.md. Every figure is taken as printed by
     `tf-metrics.sh --report . --json` (plus `--phases` and `--estimates`); none is
     worked out by hand. No combined figure crosses live/backfilled, project_type,
     attribution confidence, cost attribution, or estimate/measurement. -->

**Snapshot as of 2026-11-29, 21:30 UTC** (covers the run started 2026-11-29T19:47:34Z) · project_type `app` · schema v1

This snapshot adds the owner run of 29 Nov 2026: a `triage-and-fix` run that started at 2026-11-29T19:47:34Z and covered the owner's findings of 28 Nov (21 points), plus three things owed and the new Make episode feature. It logged 28 new phase 4 rows (REQ-FN-134 to 146, REQ-UI-152 to 166): 27 are Verified and 1 is Implemented (REQ-FN-140, the digital twin, proved by one paid run that a verify never repeats). The tool prints 270 REQs scored, 27 more than the 243 of the last snapshot. It also demoted 6 rows (REQ-FN-131, REQ-UI-141, REQ-UI-143, REQ-FN-127 and REQ-UI-149 in phase 4; REQ-FN-042 in phase 3). They pass every check and stay Needs re-verify until the owner re-tests, because a passing check cannot clear a defect a person found. Their records are folded into every figure on this page.

**Real Venice spend of this run: 3.00 USD, measured from Venice's balance before and after (0.38 for the Prompt Studio picture call and the digital twin, 1.32 for the first episode with two character pictures, 1.30 for the same call made again after the run's own Gallery delete removed its clip).** This is a Venice charge, not a model-token cost; it is its own line, is not a `cost_usd` figure from any run record, and is never added to or divided into any other figure on this page.

| Stream | Records |
|---|---|
| `runs.jsonl` | 95 |
| `gates.jsonl` | 1560 (0 backfilled, 0 malformed) — 270 REQs scored |
| `sessions.jsonl` | 15 (2 duplicate session_ids collapsed — normal cumulative snapshots) |
| `commits.jsonl` | 27 (commit hook installed on this clone) |
| `misses.jsonl` | 222 miss + 309 miss-fix (6 miss-amend folded in) |

All gate records are **live** (written at the moment the check ran) and of one project type (`app`). There is no backfilled data and no unclassified (`project_type_inferred`) row, so no table below needs a reconstruction footnote, and no REQ is excluded for backfilled history (0).

---

## 1. First-pass rate

*What share of REQs reach `Verified` on their first attempt.*

| Provenance | project_type | REQs scored | First-pass | Rate |
|---|---|---|---|---|
| **Live** | app | 270 | 210 | 78% |

Excluded from the live rate for backfilled history: none (0 REQs).

---

## 2. Gate catch distribution

*Of all failures, which check caught them.*

### Live · `app` — 245 failures

| Gate | Caught | Share |
|---|---|---|
| mockup-parity | 94 | 38% |
| **escaped** — no gate caught it | 92 | 38% |
| visual | 31 | 13% |
| acceptance | 20 | 8% |
| render | 7 | 3% |
| test-users | 1 | 0% |

**Rates for checks added part-way through the project** — a check's rate over the records it actually ran on is not the same as its share in the table above:

| Gate (added) | Ran on | Caught | Rate |
|---|---|---|---|
| mockup-parity (2026-08-31) | 742 | 94 | 13% |
| assets (2026-08-31) | 732 | 0 | 0% |
| test-users (2026-11-01) | 1447 | 1 | 0% |
| perf (2026-08-10) | 0 | — | not yet run on this data |

---

## 3. Escape rate

*What share of faulty REQs reached the owner's testing or production instead of being caught by a check.*

| Provenance | project_type | Escape rate |
|---|---|---|
| **Live** | app | 64% |

Escapes are the `gate:"escaped"` records written by `*triage-issues` — a person found the defect after every check had passed it.

---

## 4. Throughput and rework — safe to pool

*These are comparable across project types and provenance, so they are pooled on purpose.*

| Metric | Value |
|---|---|
| Runs total | 95 (amend-docs 6, build-phase 5, estimate-phase 1, handoff-phase 4, metrics-report 7, triage-and-fix 29, triage-issues 1, verify-phase 42) |
| Rework ratio (fix-mode runs ÷ build-phase runs) | 600% |
| Batch size — median REQs per `build-phase` run | 10 |
| REQ throughput — median REQs/hour | 140.9 |
| Sessions / total tokens | 15 / 6,223,511 |
| Tokens per `Verified` REQ | 4732.7 |
| Commit cadence | 1.29 commits/active day (27 commits over 21 days) |

**Cost in dollars is not reported.** Every record here is from Claude Code, which stores `cost_usd: null` — there is no source for a dollar figure, and pricing tokens from a published price list would be a guess presented as a measurement. Tokens are the honest figure. Every run was paid for by subscription.

**Venice spend, a separate line:** the 29 Nov run spent 3.00 USD of real Venice credit, measured from Venice's balance before and after (0.38 for the Prompt Studio picture call and the digital twin, 1.32 for the first episode with two character pictures, 1.30 for the same call made again after the run's own Gallery delete removed its clip). It is a Venice charge, not a model-token cost, and it is not added to, divided into or compared with any token figure above.

`commits.jsonl` runs one commit behind (the pre-commit hook records the previous commit); the hook checks itself against the git history, so the lag never turns into a loss.

---

## 5. Misses — what was missed, who missed it, what the fix cost

| Metric | Value |
|---|---|
| Misses logged | 222 (24 open, 198 resolved, 0 wont-fix) |
| Design-miss share (`unspecified-gap` — the spec, not the build) | 15% |
| Found by a person (`owner` / `production`) | 43% |

*Shown **beside** the 64% escape rate in §3, never merged with it: that figure comes from `gates.jsonl` `gate:"escaped"` records and is counted a different way.*

**Miss classes** — *what* was missed

| Class | n | Share |
|---|---|---|
| regression | 85 | 38% |
| partial-implementation | 69 | 31% |
| unspecified-gap | 34 | 15% |
| wrong-behaviour | 29 | 13% |
| other | 4 | 2% |
| spec-contradiction | 1 | 0% |

Found by: gate 110 · owner 95 · agent-review 17.

**Why it was missed** — *which practice failed* (88 of 222 misses assessed; 0 predate the field)

| Practice | n | Share |
|---|---|---|
| insufficient-verify-method | 58 | 66% |
| missing-checklist-item | 29 | 33% |
| dependency-not-declared | 1 | 1% |

**7 escapes carry no `why_missed`** — something got past every check and nothing recorded why. Complete them with `bash .tfcore/utils/tf-emit.sh --amend <miss_id> why_missed <value>` (SCHEMA §5.5.7), never by editing `misses.jsonl`.

**Whose gap** (`sort`; 115 of 222 misses sorted; 0 predate the field)

| Sort | n | Share |
|---|---|---|
| weak-check — the check was too weak | 72 | 63% |
| spec — the app's spec did not say it | 38 | 33% |
| unsaid — the framework never said it | 3 | 3% |
| ignored — said and ignored | 2 | 2% |

Amendments: 6 fields completed by `miss-amend` records; 0 amends with no parent miss; 0 fixes with no parent miss.

### 5a. Who let it through — `linked` records only

**29 of 222 misses are attributed; 193 are left out** because they name a phase that no `runs.jsonl` record backs, so the model that produced them is unknown.

| By | Counts (n=29) |
|---|---|
| Origin phase | build-phase=29 |
| Origin agent | builder=17, flow-master=9, tf-builder=3 |
| Origin model | claude-opus-5-5=29 |

**These show what happened, not what caused it.** Which model gets the hard work is not random, so a model at the top of this list may be doing the hardest building rather than the worst. Read it as a question to look into, never as a ranking to choose models by.

### 5b. Rework cost — measured and shared-out costs never combine

| | Fix records | Tokens out per miss |
|---|---|---|
| **Measured** (`sole` — the run fixed only this REQ) | 0 | insufficient data (n=0) |
| Shared out (`shared:n` — one run's tokens divided equally, **not a measurement**) | 289 | 10174.1 (n=289) |
| Cannot be costed (`none` — no usable token window) | 20 | — |

**Dollars.** No measured dollars (0 priced records). Claude Code stores `cost_usd: null` permanently, and pricing tokens from a price list would be a guess presented as a measurement.

A miss fixed inline, inside a longer run with no separate fix record, cannot be costed; it counts toward the miss count and adds nothing to the cost.

### 5c. Finding cost beside fixing cost

| | Value |
|---|---|
| Finding a miss (measured) | 17892.8 tokens out, 2.3 min per miss (n=52) |
| Finding cost not measured | 170 misses (for example, one verify pass that found 2 defects at once has a single token window; misses found by the owner have no run window at all) |

The per-miss detail (finding cost beside fixing cost) is in the `misses.per_miss_cost` block of `tf-metrics.sh --report . --json`. Finding cost is never an even share of one run's window.

---

## 6. Effort per phase — time, tokens, model, fan-out

Counted over **95 live run records**. How each run's tokens were measured: `tree 67` (saw the subagents too) · `main 26` (main conversation only) · `none 2` (nothing measured — left out of every token figure, never counted as zero).

| Phase (`cmd`) | Runs | Wall clock (total / median) | Tokens out | % of all output | % of time | Tokens measured on |
|---|---|---|---|---|---|---|
| `amend-docs` | 6 | 1h38m / 13m50s | 2.1M | 20% | 4% | 6 of 6 |
| `build-phase` | 5 | 1h56m / 13m16s | 2.1M | 21% | 5% | 5 of 5 |
| `estimate-phase` | 1 | 1m15s / 1m15s | 115.6k | 1% | 0% | 1 of 1 |
| `handoff-phase` | 4 | 1h01m / 3m02s | 182.9k | 2% | 3% | 4 of 4 |
| `metrics-report` | 7 | 5m35s / 0m34s | 94.3k | 1% | 0% | 7 of 7 |
| `triage-and-fix` | 29 | 24h05m / 6m39s | 5.1M | 49% | 61% | 28 of 29 (1 left out) |
| `triage-issues` | 1 | 0m07s / 0m07s | 1.4k | 0% | 0% | 1 of 1 |
| `verify-phase` | 42 | 10h38m / 5m24s | 728.0k | 7% | 27% | 41 of 42 (1 left out) |

Tokens out per run (mean / median): amend-docs 346.8k / 314.1k · build-phase 429.2k / 636.2k · handoff-phase 45.7k / 22.7k · metrics-report 13.5k / 7.1k · triage-and-fix 180.4k / 18.3k · verify-phase 17.8k / 3.6k · estimate-phase insufficient data (n=1) · triage-issues insufficient data (n=1).

**Per-phase effort describes what each phase is, not how well it did** — `*triage-and-fix` costing more than `*metrics-report` reflects the work each was given.

### 6a. Which model did the work

| Phase | Model | Output tokens | Share of the phase | Runs |
|---|---|---|---|---|
| `amend-docs` | `claude-opus-5-5` | 1.7M | 81% | 6 |
| `amend-docs` | `claude-sonnet-5-5` | 296.9k | 14% | 1 |
| `amend-docs` | `claude-haiku-5-5` | 102.1k | 5% | 1 |
| `build-phase` | `claude-opus-5-5` | 2.0M | 95% | 5 |
| `build-phase` | `claude-sonnet-5-5` | 101.5k | 5% | 1 |
| `estimate-phase` | `claude-opus-5-5` | 115.6k | 100% | 1 |
| `handoff-phase` | `claude-opus-5-5` | 170.2k | 93% | 4 |
| `handoff-phase` | `claude-sonnet-5-5` | 12.7k | 7% | 1 |
| `metrics-report` | `claude-opus-5-5` | 93.3k | 99% | 7 |
| `metrics-report` | `claude-sonnet-5-5` | 971 | 1% | 1 |
| `triage-and-fix` | `claude-opus-5-5` | 4.3M | 84% | 28 |
| `triage-and-fix` | `claude-sonnet-5-5` | 784.9k | 16% | 4 |
| `triage-and-fix` | `claude-haiku-5-5` | 15.8k | 0% | 2 |
| `triage-issues` | `claude-opus-5-5` | 1.4k | 100% | 1 |
| `verify-phase` | `claude-opus-5-5` | 604.7k | 83% | 41 |
| `verify-phase` | `claude-sonnet-5-5` | 123.3k | 17% | 3 |

**This shows what happened, not what caused it** — the same warning as §5a. Model routing as recorded: no run in any phase ran on its planned model tier (amend-docs drifted 6, build-phase 5, estimate-phase 1, handoff-phase 4, metrics-report 7, triage-and-fix 28 + 1 unknown, triage-issues 1, verify-phase 41 + 1 unknown). Routing is recorded, never enforced.

### 6b. Subagent fan-out — measured, on its own count of runs

| Phase | Runs observed | Spawns (total / median / max) | Runs that fanned out | Output tokens in subagents | Subagent share |
|---|---|---|---|---|---|
| `amend-docs` | 5 of 6 | 13 / 1 / 6 | 4 | 631.5k | 43% |
| `build-phase` | 3 of 5 | 7 / 2 / 5 | 2 | 1.2M | 88% |
| `estimate-phase` | 0 of 1 | — | 0 | 0 | — |
| `handoff-phase` | 4 of 4 | 5 / 1.5 / 2 | 3 | 80.8k | 44% |
| `metrics-report` | 5 of 7 | 4 / 1 / 1 | 4 | 48.2k | 57% |
| `triage-and-fix` | 17 of 29 | 35 / 0 / 18 | 6 | 2.5M | 59% |
| `triage-issues` | 1 of 1 | 0 / 0 / 0 | 0 | 0 | 0% |
| `verify-phase` | 32 of 42 | 3 / 0.0 / 1 | 3 | 123.3k | 18% |

Every unobserved run in this table is left out because its token window covered the main conversation only (`tree` scope is needed to see subagents) — **`0` there means *not looked*, not *none ran***: amend-docs 1, build-phase 2, estimate-phase 1, metrics-report 2, triage-and-fix 12, verify-phase 10.

**What the agent said vs what was counted** — where they disagree, **the counted figure is right**:
- `build-phase`: said 4 (builder, general-purpose, tf-builder, trblazeui — one each) vs counted 7.
- `triage-and-fix`: said 22 (builder 14, none 4, general-purpose 1, trblazeui 1, admin 1, and one free-text entry describing 3 Sonnet helpers by screen group plus 1 for mockup parity) vs counted 35.
- `metrics-report`: said 1 (a metrics refresh on Sonnet) vs counted 4.
- `handoff-phase`: said 4 (general-purpose 2, Explore 1, a devguide refresh on Sonnet 1) vs counted 5.
- `amend-docs`: said tf-builder 3, general-purpose 2, web-fetch 2 and one each of architecture, checklist-repair, mockup-repair, other-docs, uidesign, web-research; counted 13 spawns.

---

## 6c. Estimate against actual — two columns, never one number

Phase 3 was estimated by `claude-opus-5-5` at 2026-11-13T20:08:41Z for 29 rows.

| Phase | Estimated by | Step | Estimate mid (low–high) | Actual | In range | Actual runs (shared out · named no row) |
|---|---|---|---|---|---|---|
| 3 | `claude-opus-5-5` | `build-phase` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 0) |
| 3 | `claude-opus-5-5` | `verify-phase` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 4) |
| 3 | `claude-opus-5-5` | `fix-issues` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 0) |
| 3 | `claude-opus-5-5` | after handoff [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 18) |

In three parts (build · machine checks · after handoff): every part reads "no precedent" beside "insufficient data (n=0)". No ratio is printed. "After handoff" means `*triage-and-fix` and `*triage-issues` runs — the bugs a person found after the checks passed. A run that named no row cannot be placed in any phase, so it is counted but never shared out. No run so far, this one included, touched a phase-3 row in a way the script could place, so every phase-3 actual is still empty. The owner's own testing time is not measured.

---

## 7. What is missing

- **Measured (`sole`) rework cost** — `insufficient data (n=0)`; all 289 costed fixes are shared out and 20 cannot be costed.
- **Estimate against actual for phase 3** — no precedent on any row, and `insufficient data (n=0)` for every step's actual.
- **`why_missed`** — assessed on 88 of 222 misses; 7 escapes lack it (`tf-emit.sh --amend`).
- **`sort`** — on 115 of 222 misses.
- **Miss attribution** — 193 of 222 misses are not `linked` and stay out of §5a.
- **Finding cost** — not measured for 170 misses.
- **Token windows** — 2 runs measured nothing (`none`): 1 `triage-and-fix`, 1 `verify-phase`; both are left out of the token figures.
- **Fan-out** — not observed on the main-conversation-only runs listed per phase in §6b.
- **perf gate** — not yet run on this data.
- **Tokens per run** for `estimate-phase` (n=1) and `triage-issues` (n=1) — insufficient data.
- **Dollars** — none measured; Claude Code records store `cost_usd: null`.

---

<!-- Privacy: IDs, counts, durations, verdicts and file paths only. -->
