# TrStudio — Development Metrics

<!-- Written by .tfcore/tasks/metrics-report.md (`*metrics`). Regenerated on demand,
     never hand-edited. Source: docs/metrics/*.jsonl (append-only); schema at
     .tfcore/telemetry/SCHEMA.md. Every figure is taken as printed by
     `tf-metrics.sh --report . --json` (plus `--phases` and `--estimates`); none is
     worked out by hand. No combined figure crosses live/backfilled, project_type,
     attribution confidence, cost attribution, or estimate/measurement. -->

**Snapshot as of 2026-11-22** (covers the run started 2026-11-21T20:01:58Z) · project_type `app` · schema v1

This snapshot includes tonight's run: a `triage-and-fix` fix run that started at 2026-11-21T20:01:58Z, the chain of `verify-phase` runs that followed it, and a closing `triage-and-fix` fix run whose record was written at 2026-11-22T01:42:17Z. Their records are folded into every figure below; the page does not split tonight out on its own, because the framework's script does not print a per-night figure.

| Stream | Records |
|---|---|
| `runs.jsonl` | 78 |
| `gates.jsonl` | 1381 (0 backfilled, 0 malformed) — 201 REQs scored |
| `sessions.jsonl` | 11 (1 duplicate session_id collapsed — normal cumulative snapshot) |
| `commits.jsonl` | 16 (commit hook installed on this clone) |
| `misses.jsonl` | 172 miss + 250 miss-fix (6 miss-amend folded in) |

All gate records are **live** (written at the moment the check ran) and of one project type (`app`). There is no backfilled data and no unclassified (`project_type_inferred`) row, so no table below needs a reconstruction footnote, and no REQ is excluded for backfilled history (0).

---

## 1. First-pass rate

*What share of REQs reach `Verified` on their first attempt.*

| Provenance | project_type | REQs scored | First-pass | Rate |
|---|---|---|---|---|
| **Live** | app | 201 | 168 | 84% |

Excluded from the live rate for backfilled history: none (0 REQs).

---

## 2. Gate catch distribution

*Of all failures, which check caught them.*

### Live · `app` — 195 failures

| Gate | Caught | Share |
|---|---|---|
| mockup-parity | 94 | 48% |
| **escaped** — no gate caught it | 42 | 22% |
| visual | 31 | 16% |
| acceptance | 20 | 10% |
| render | 7 | 4% |
| test-users | 1 | 1% |

**Rates for checks added part-way through the project** — a check's rate over the records it actually ran on is not the same as its share in the table above:

| Gate (added) | Ran on | Caught | Rate |
|---|---|---|---|
| mockup-parity (2026-08-31) | 624 | 94 | 15% |
| assets (2026-08-31) | 620 | 0 | 0% |
| test-users (2026-11-01) | 1318 | 1 | 0% |
| perf (2026-08-10) | 0 | — | not yet run on this data |

---

## 3. Escape rate

*What share of faulty REQs reached the owner's testing or production instead of being caught by a check.*

| Provenance | project_type | Escape rate |
|---|---|---|
| **Live** | app | 41% |

Escapes are the `gate:"escaped"` records written by `*triage-issues` — a person found the defect after every check had passed it.

---

## 4. Throughput and rework — safe to pool

*These are comparable across project types and provenance, so they are pooled on purpose.*

| Metric | Value |
|---|---|
| Runs total | 78 (amend-docs 6, build-phase 5, estimate-phase 1, handoff-phase 2, metrics-report 5, triage-and-fix 21, triage-issues 1, verify-phase 37) |
| Rework ratio (fix-mode runs ÷ build-phase runs) | 440% |
| Batch size — median REQs per `build-phase` run | 10 |
| REQ throughput — median REQs/hour | 152.02 |
| Sessions / total tokens | 11 / 5,391,980 |
| Tokens per `Verified` REQ | 4546.4 |
| Commit cadence | 1.14 commits/active day (16 commits over 14 days) |

**Cost in dollars is not reported.** Every record here is from Claude Code, which stores `cost_usd: null` — there is no source for a dollar figure, and pricing tokens from a published price list would be a guess presented as a measurement. Tokens are the honest figure. Every run was paid for by subscription.

`commits.jsonl` runs one commit behind (the pre-commit hook records the previous commit); the hook checks itself against the git history, so the lag never turns into a loss.

---

## 5. Misses — what was missed, who missed it, what the fix cost

| Metric | Value |
|---|---|
| Misses logged | 172 (15 open, 157 resolved, 0 wont-fix) |
| Design-miss share (`unspecified-gap` — the spec, not the build) | 4% |
| Found by a person (`owner` / `production`) | 26% |

*Shown **beside** the 41% escape rate in §3, never merged with it: that figure comes from `gates.jsonl` `gate:"escaped"` records and is counted a different way.*

**Miss classes** — *what* was missed

| Class | n | Share |
|---|---|---|
| partial-implementation | 69 | 40% |
| regression | 63 | 37% |
| wrong-behaviour | 28 | 16% |
| unspecified-gap | 7 | 4% |
| other | 4 | 2% |
| spec-contradiction | 1 | 1% |

Found by: gate 110 · owner 45 · agent-review 17.

**Why it was missed** — *which practice failed* (38 of 172 misses assessed; 0 predate the field)

| Practice | n | Share |
|---|---|---|
| insufficient-verify-method | 35 | 92% |
| missing-checklist-item | 2 | 5% |
| dependency-not-declared | 1 | 3% |

**7 escapes carry no `why_missed`** — something got past every check and nothing recorded why. Complete them with `bash .tfcore/utils/tf-emit.sh --amend <miss_id> why_missed <value>` (SCHEMA §5.5.7), never by editing `misses.jsonl`.

**Whose gap** (`sort`; 65 of 172 misses sorted; 0 predate the field)

| Sort | n | Share |
|---|---|---|
| weak-check — the check was too weak | 49 | 75% |
| spec — the app's spec did not say it | 11 | 17% |
| unsaid — the framework never said it | 3 | 5% |
| ignored — said and ignored | 2 | 3% |

Amendments: 6 fields completed by `miss-amend` records; 0 amends with no parent miss; 0 fixes with no parent miss.

### 5a. Who let it through — `linked` records only

**24 of 172 misses are attributed; 148 are left out** because they name a phase that no `runs.jsonl` record backs, so the model that produced them is unknown.

| By | Counts (n=24) |
|---|---|
| Origin phase | build-phase=24 |
| Origin agent | builder=15, flow-master=7, tf-builder=2 |
| Origin model | claude-opus-5-5=24 |

**These show what happened, not what caused it.** Which model gets the hard work is not random, so a model at the top of this list may be doing the hardest building rather than the worst. Read it as a question to look into, never as a ranking to choose models by.

### 5b. Rework cost — measured and shared-out costs never combine

| | Fix records | Tokens out per miss |
|---|---|---|
| **Measured** (`sole` — the run fixed only this REQ) | 0 | insufficient data (n=0) |
| Shared out (`shared:n` — one run's tokens divided equally, **not a measurement**) | 230 | 7288.8 (n=230) |
| Cannot be costed (`none` — no usable token window) | 20 | — |

**Dollars.** No measured dollars (0 priced records). Claude Code stores `cost_usd: null` permanently, and pricing tokens from a price list would be a guess presented as a measurement.

A miss fixed inline, inside a longer run with no separate fix record, cannot be costed; it counts toward the miss count and adds nothing to the cost.

### 5c. Finding cost beside fixing cost

| | Value |
|---|---|
| Finding a miss (measured) | 22265.2 tokens out, 2.7 min per miss (n=40) |
| Finding cost not measured | 132 misses (for example, one verify pass that found 9 defects at once has a single token window; misses found by the owner have no run window at all) |

The per-miss detail (finding cost beside fixing cost) is in the `misses.per_miss_cost` block of `tf-metrics.sh --report . --json`. Finding cost is never an even share of one run's window.

---

## 6. Effort per phase — time, tokens, model, fan-out

Counted over **78 live run records**. How each run's tokens were measured: `tree 54` (saw the subagents too) · `main 22` (main conversation only) · `none 2` (nothing measured — left out of every token figure, never counted as zero).

| Phase (`cmd`) | Runs | Wall clock (total / median) | Tokens out | % of all output | % of time | Tokens measured on |
|---|---|---|---|---|---|---|
| `amend-docs` | 6 | 1h38m / 13m50s | 2.1M | 23% | 6% | 6 of 6 |
| `build-phase` | 5 | 1h56m / 13m16s | 2.1M | 24% | 7% | 5 of 5 |
| `estimate-phase` | 1 | 1m15s / 1m15s | 115.6k | 1% | 0% | 1 of 1 |
| `handoff-phase` | 2 | 57m46s / 28m53s | 141.1k | 2% | 4% | 2 of 2 |
| `metrics-report` | 5 | 4m31s / 0m34s | 87.2k | 1% | 0% | 5 of 5 |
| `triage-and-fix` | 21 | 13h50m / 6m39s | 3.8M | 43% | 53% | 20 of 21 (1 left out) |
| `triage-issues` | 1 | 0m07s / 0m07s | 1.4k | 0% | 0% | 1 of 1 |
| `verify-phase` | 37 | 7h34m / 5m00s | 509.4k | 6% | 29% | 36 of 37 (1 left out) |

Tokens out per run (mean / median): amend-docs 346.8k / 314.1k · build-phase 429.2k / 636.2k · metrics-report 17.4k / 13.1k · triage-and-fix 189.4k / 18.3k · verify-phase 14.1k / 3.1k · estimate-phase insufficient data (n=1) · handoff-phase insufficient data (n=2) · triage-issues insufficient data (n=1).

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
| `handoff-phase` | `claude-opus-5-5` | 141.1k | 100% | 2 |
| `metrics-report` | `claude-opus-5-5` | 87.2k | 100% | 5 |
| `triage-and-fix` | `claude-opus-5-5` | 3.6M | 95% | 20 |
| `triage-and-fix` | `claude-sonnet-5-5` | 182.8k | 5% | 1 |
| `triage-and-fix` | `claude-haiku-5-5` | 9.2k | 0% | 1 |
| `triage-issues` | `claude-opus-5-5` | 1.4k | 100% | 1 |
| `verify-phase` | `claude-opus-5-5` | 435.2k | 85% | 36 |
| `verify-phase` | `claude-sonnet-5-5` | 74.1k | 15% | 1 |

**This shows what happened, not what caused it** — the same warning as §5a. Model routing as recorded: no run in any phase ran on its planned model tier (amend-docs drifted 6, build-phase 5, estimate-phase 1, handoff-phase 2, metrics-report 5, triage-and-fix 20 + 1 unknown, triage-issues 1, verify-phase 36 + 1 unknown). Routing is recorded, never enforced.

### 6b. Subagent fan-out — measured, on its own count of runs

| Phase | Runs observed | Spawns (total / median / max) | Runs that fanned out | Output tokens in subagents | Subagent share |
|---|---|---|---|---|---|
| `amend-docs` | 5 of 6 | 13 / 1 / 6 | 4 | 631.5k | 43% |
| `build-phase` | 3 of 5 | 7 / 2 / 5 | 2 | 1.2M | 88% |
| `estimate-phase` | 0 of 1 | — | 0 | 0 | — |
| `handoff-phase` | 2 of 2 | 2 / 1.0 / 2 | 1 | 66.2k | 47% |
| `metrics-report` | 4 of 5 | 3 / 1.0 / 1 | 3 | 47.2k | 59% |
| `triage-and-fix` | 11 of 21 | 23 / 0 / 18 | 3 | 1.9M | 60% |
| `triage-issues` | 1 of 1 | 0 / 0 / 0 | 0 | 0 | 0% |
| `verify-phase` | 28 of 37 | 1 / 0.0 / 1 | 1 | 74.1k | 15% |

Every unobserved run in this table is left out because its token window covered the main conversation only (`tree` scope is needed to see subagents) — **`0` there means *not looked*, not *none ran***. None was left out for predating the `subagent_runs` field (0).

**What the agent said vs what was counted** — where they disagree, **the counted figure is right**:
- `build-phase`: said 4 (builder, general-purpose, tf-builder, trblazeui — one each) vs counted 7.
- `triage-and-fix`: said 10 (builder 6, none 3, trblazeui 1) vs counted 23.
- `amend-docs`: said tf-builder 3, general-purpose 2, web-fetch 2 and one each of architecture, checklist-repair, mockup-repair, other-docs, uidesign, web-research; counted 13 spawns.
- `handoff-phase`: said Explore 1, general-purpose 1; counted 2 — these agree.

---

## 6c. Estimate against actual — two columns, never one number

Phase 3 was estimated by `claude-opus-5-5` at 2026-11-13T20:08:41Z for 29 rows.

| Phase | Estimated by | Step | Estimate mid (low–high) | Actual | In range | Actual runs (shared out · named no row) |
|---|---|---|---|---|---|---|
| 3 | `claude-opus-5-5` | `build-phase` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 0) |
| 3 | `claude-opus-5-5` | `verify-phase` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 1) |
| 3 | `claude-opus-5-5` | `fix-issues` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 0) |
| 3 | `claude-opus-5-5` | after handoff [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 14) |

In three parts (build · machine checks · after handoff): every part reads "no precedent" beside "insufficient data (n=0)". No ratio is printed. "After handoff" means `*triage-and-fix` and `*triage-issues` runs — the bugs a person found after the checks passed. A run that named no row cannot be placed in any phase, so it is counted but never shared out. No run so far, tonight's included, touched a phase-3 row in a way the script could place, so every phase-3 actual is still empty. The owner's own testing time is not measured.

---

## 7. What is missing

- **Measured (`sole`) rework cost** — `insufficient data (n=0)`; all 230 costed fixes are shared out and 20 cannot be costed.
- **Estimate against actual for phase 3** — no precedent on any row, and `insufficient data (n=0)` for every step's actual.
- **`why_missed`** — assessed on 38 of 172 misses; 7 escapes lack it (`tf-emit.sh --amend`).
- **`sort`** — on 65 of 172 misses.
- **Miss attribution** — 148 of 172 misses are not `linked` and stay out of §5a.
- **Finding cost** — not measured for 132 misses.
- **Token windows** — 2 runs measured nothing (`none`): 1 `triage-and-fix`, 1 `verify-phase`; both are left out of the token figures.
- **Fan-out** — not observed on the main-conversation-only runs listed per phase in §6b.
- **perf gate** — not yet run on this data.
- **Tokens per run** for `estimate-phase` (n=1), `handoff-phase` (n=2) and `triage-issues` (n=1) — insufficient data.
- **Dollars** — none measured; Claude Code records store `cost_usd: null`.

---

<!-- Privacy: IDs, counts, durations, verdicts and file paths only. -->
