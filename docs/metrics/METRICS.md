# TrStudio — Development Metrics

<!-- Written by .tfcore/tasks/metrics-report.md (`*metrics`). Regenerated on demand,
     never hand-edited. Source: docs/metrics/*.jsonl (append-only); schema at
     .tfcore/telemetry/SCHEMA.md. Every figure is taken as printed by
     `tf-metrics.sh --report . --json` (plus `--phases` and `--estimates`); none is
     worked out by hand. No combined figure crosses live/backfilled, project_type,
     attribution confidence, cost attribution, or estimate/measurement. -->

**Snapshot as of 2026-11-23, 04:37 UTC** (covers the run started 2026-11-23T03:48:57Z) · project_type `app` · schema v1

This snapshot adds the owner run of 23 Nov 2026 (morning): a `triage-and-fix` run that started at 2026-11-23T03:48:57Z and went through owner's test parts 3 to 7 on the real Mac app with a real Venice key, the scoped `verify-phase` it chained at 2026-11-23T04:32:00Z, and the three defects it found and fixed: REQ-UI-132 (the model filter ignored typing), REQ-UI-122 (the first press on a clip's play button did not play) and REQ-FN-116 (Disconnect left the Venice key on the text model's row). All three were found by the owner's test (gate `escaped`); their fixes passed every check, but each stays open (Needs re-verify) until the owner sees it fixed, because a passing check cannot clear a defect a person found. Their records are folded into every figure on this page.

| Stream | Records |
|---|---|
| `runs.jsonl` | 85 |
| `gates.jsonl` | 1478 (0 backfilled, 0 malformed) — 216 REQs scored |
| `sessions.jsonl` | 13 (1 duplicate session_id collapsed — normal cumulative snapshot) |
| `commits.jsonl` | 19 (commit hook installed on this clone) |
| `misses.jsonl` | 184 miss + 270 miss-fix (6 miss-amend folded in) |

All gate records are **live** (written at the moment the check ran) and of one project type (`app`). There is no backfilled data and no unclassified (`project_type_inferred`) row, so no table below needs a reconstruction footnote, and no REQ is excluded for backfilled history (0).

---

## 1. First-pass rate

*What share of REQs reach `Verified` on their first attempt.*

| Provenance | project_type | REQs scored | First-pass | Rate |
|---|---|---|---|---|
| **Live** | app | 216 | 183 | 85% |

Excluded from the live rate for backfilled history: none (0 REQs).

---

## 2. Gate catch distribution

*Of all failures, which check caught them.*

### Live · `app` — 207 failures

| Gate | Caught | Share |
|---|---|---|
| mockup-parity | 94 | 45% |
| **escaped** — no gate caught it | 54 | 26% |
| visual | 31 | 15% |
| acceptance | 20 | 10% |
| render | 7 | 3% |
| test-users | 1 | 0% |

**Rates for checks added part-way through the project** — a check's rate over the records it actually ran on is not the same as its share in the table above:

| Gate (added) | Ran on | Caught | Rate |
|---|---|---|---|
| mockup-parity (2026-08-31) | 698 | 94 | 13% |
| assets (2026-08-31) | 690 | 0 | 0% |
| test-users (2026-11-01) | 1403 | 1 | 0% |
| perf (2026-08-10) | 0 | — | not yet run on this data |

---

## 3. Escape rate

*What share of faulty REQs reached the owner's testing or production instead of being caught by a check.*

| Provenance | project_type | Escape rate |
|---|---|---|
| **Live** | app | 49% |

Escapes are the `gate:"escaped"` records written by `*triage-issues` — a person found the defect after every check had passed it.

---

## 4. Throughput and rework — safe to pool

*These are comparable across project types and provenance, so they are pooled on purpose.*

| Metric | Value |
|---|---|
| Runs total | 85 (amend-docs 6, build-phase 5, estimate-phase 1, handoff-phase 3, metrics-report 5, triage-and-fix 25, triage-issues 1, verify-phase 39) |
| Rework ratio (fix-mode runs ÷ build-phase runs) | 520% |
| Batch size — median REQs per `build-phase` run | 10 |
| REQ throughput — median REQs/hour | 150.0 |
| Sessions / total tokens | 13 / 5,954,013 |
| Tokens per `Verified` REQ | 4684.5 |
| Commit cadence | 1.19 commits/active day (19 commits over 16 days) |

**Cost in dollars is not reported.** Every record here is from Claude Code, which stores `cost_usd: null` — there is no source for a dollar figure, and pricing tokens from a published price list would be a guess presented as a measurement. Tokens are the honest figure. Every run was paid for by subscription.

`commits.jsonl` runs one commit behind (the pre-commit hook records the previous commit); the hook checks itself against the git history, so the lag never turns into a loss.

---

## 5. Misses — what was missed, who missed it, what the fix cost

| Metric | Value |
|---|---|
| Misses logged | 184 (13 open, 171 resolved, 0 wont-fix) |
| Design-miss share (`unspecified-gap` — the spec, not the build) | 4% |
| Found by a person (`owner` / `production`) | 30% |

*Shown **beside** the 46% escape rate in §3, never merged with it: that figure comes from `gates.jsonl` `gate:"escaped"` records and is counted a different way.*

**Miss classes** — *what* was missed

| Class | n | Share |
|---|---|---|
| regression | 72 | 40% |
| partial-implementation | 69 | 38% |
| wrong-behaviour | 28 | 15% |
| unspecified-gap | 7 | 4% |
| other | 4 | 2% |
| spec-contradiction | 1 | 1% |

Found by: gate 110 · owner 54 · agent-review 17.

**Why it was missed** — *which practice failed* (47 of 181 misses assessed; 0 predate the field)

| Practice | n | Share |
|---|---|---|
| insufficient-verify-method | 44 | 94% |
| missing-checklist-item | 2 | 4% |
| dependency-not-declared | 1 | 2% |

**7 escapes carry no `why_missed`** — something got past every check and nothing recorded why. Complete them with `bash .tfcore/utils/tf-emit.sh --amend <miss_id> why_missed <value>` (SCHEMA §5.5.7), never by editing `misses.jsonl`.

**Whose gap** (`sort`; 74 of 181 misses sorted; 0 predate the field)

| Sort | n | Share |
|---|---|---|
| weak-check — the check was too weak | 58 | 78% |
| spec — the app's spec did not say it | 11 | 15% |
| unsaid — the framework never said it | 3 | 4% |
| ignored — said and ignored | 2 | 3% |

Amendments: 6 fields completed by `miss-amend` records; 0 amends with no parent miss; 0 fixes with no parent miss.

### 5a. Who let it through — `linked` records only

**27 of 181 misses are attributed; 154 are left out** because they name a phase that no `runs.jsonl` record backs, so the model that produced them is unknown.

| By | Counts (n=27) |
|---|---|
| Origin phase | build-phase=27 |
| Origin agent | builder=17, flow-master=7, tf-builder=3 |
| Origin model | claude-opus-5-5=27 |

**These show what happened, not what caused it.** Which model gets the hard work is not random, so a model at the top of this list may be doing the hardest building rather than the worst. Read it as a question to look into, never as a ranking to choose models by.

### 5b. Rework cost — measured and shared-out costs never combine

| | Fix records | Tokens out per miss |
|---|---|---|
| **Measured** (`sole` — the run fixed only this REQ) | 0 | insufficient data (n=0) |
| Shared out (`shared:n` — one run's tokens divided equally, **not a measurement**) | 247 | 7950.5 (n=247) |
| Cannot be costed (`none` — no usable token window) | 20 | — |

**Dollars.** No measured dollars (0 priced records). Claude Code stores `cost_usd: null` permanently, and pricing tokens from a price list would be a guess presented as a measurement.

A miss fixed inline, inside a longer run with no separate fix record, cannot be costed; it counts toward the miss count and adds nothing to the cost.

### 5c. Finding cost beside fixing cost

| | Value |
|---|---|
| Finding a miss (measured) | 20154.7 tokens out, 2.7 min per miss (n=46) |
| Finding cost not measured | 135 misses (for example, one verify pass that found 2 defects at once has a single token window; misses found by the owner have no run window at all) |

The per-miss detail (finding cost beside fixing cost) is in the `misses.per_miss_cost` block of `tf-metrics.sh --report . --json`. Finding cost is never an even share of one run's window.

---

## 6. Effort per phase — time, tokens, model, fan-out

Counted over **82 live run records**. How each run's tokens were measured: `tree 58` (saw the subagents too) · `main 22` (main conversation only) · `none 2` (nothing measured — left out of every token figure, never counted as zero).

| Phase (`cmd`) | Runs | Wall clock (total / median) | Tokens out | % of all output | % of time | Tokens measured on |
|---|---|---|---|---|---|---|
| `amend-docs` | 6 | 1h38m / 13m50s | 2.1M | 23% | 5% | 6 of 6 |
| `build-phase` | 5 | 1h56m / 13m16s | 2.1M | 23% | 6% | 5 of 5 |
| `estimate-phase` | 1 | 1m15s / 1m15s | 115.6k | 1% | 0% | 1 of 1 |
| `handoff-phase` | 3 | 1h00m / 3m33s | 161.6k | 2% | 3% | 3 of 3 |
| `metrics-report` | 5 | 4m31s / 0m34s | 87.2k | 1% | 0% | 5 of 5 |
| `triage-and-fix` | 23 | 16h19m / 6m39s | 4.1M | 44% | 54% | 22 of 23 (1 left out) |
| `triage-issues` | 1 | 0m07s / 0m07s | 1.4k | 0% | 0% | 1 of 1 |
| `verify-phase` | 38 | 8h56m / 5m24s | 556.4k | 6% | 30% | 37 of 38 (1 left out) |

Tokens out per run (mean / median): amend-docs 346.8k / 314.1k · build-phase 429.2k / 636.2k · handoff-phase 53.9k / 24.1k · metrics-report 17.4k / 13.1k · triage-and-fix 185.3k / 18.3k · verify-phase 15.0k / 3.6k · estimate-phase insufficient data (n=1) · triage-issues insufficient data (n=1).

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
| `handoff-phase` | `claude-opus-5-5` | 161.6k | 100% | 3 |
| `metrics-report` | `claude-opus-5-5` | 87.2k | 100% | 5 |
| `triage-and-fix` | `claude-opus-5-5` | 3.9M | 95% | 22 |
| `triage-and-fix` | `claude-sonnet-5-5` | 199.7k | 5% | 2 |
| `triage-and-fix` | `claude-haiku-5-5` | 9.2k | 0% | 1 |
| `triage-issues` | `claude-opus-5-5` | 1.4k | 100% | 1 |
| `verify-phase` | `claude-opus-5-5` | 482.3k | 87% | 37 |
| `verify-phase` | `claude-sonnet-5-5` | 74.1k | 13% | 1 |

**This shows what happened, not what caused it** — the same warning as §5a. Model routing as recorded: no run in any phase ran on its planned model tier (amend-docs drifted 6, build-phase 5, estimate-phase 1, handoff-phase 3, metrics-report 5, triage-and-fix 22 + 1 unknown, triage-issues 1, verify-phase 37 + 1 unknown). Routing is recorded, never enforced.

### 6b. Subagent fan-out — measured, on its own count of runs

| Phase | Runs observed | Spawns (total / median / max) | Runs that fanned out | Output tokens in subagents | Subagent share |
|---|---|---|---|---|---|
| `amend-docs` | 5 of 6 | 13 / 1 / 6 | 4 | 631.5k | 43% |
| `build-phase` | 3 of 5 | 7 / 2 / 5 | 2 | 1.2M | 88% |
| `estimate-phase` | 0 of 1 | — | 0 | 0 | — |
| `handoff-phase` | 3 of 3 | 3 / 1 / 2 | 2 | 68.1k | 42% |
| `metrics-report` | 4 of 5 | 3 / 1.0 / 1 | 3 | 47.2k | 59% |
| `triage-and-fix` | 13 of 23 | 25 / 0 / 18 | 4 | 1.9M | 57% |
| `triage-issues` | 1 of 1 | 0 / 0 / 0 | 0 | 0 | 0% |
| `verify-phase` | 29 of 38 | 1 / 0 / 1 | 1 | 74.1k | 14% |

Every unobserved run in this table is left out because its token window covered the main conversation only (`tree` scope is needed to see subagents) — **`0` there means *not looked*, not *none ran***. None was left out for predating the `subagent_runs` field (0).

**What the agent said vs what was counted** — where they disagree, **the counted figure is right**:
- `build-phase`: said 4 (builder, general-purpose, tf-builder, trblazeui — one each) vs counted 7.
- `triage-and-fix`: said 12 (builder 7, none 3, general-purpose 1, trblazeui 1) vs counted 25.
- `amend-docs`: said tf-builder 3, general-purpose 2, web-fetch 2 and one each of architecture, checklist-repair, mockup-repair, other-docs, uidesign, web-research; counted 13 spawns.
- `handoff-phase`: said general-purpose 2, Explore 1; counted 3 — these agree.

---

## 6c. Estimate against actual — two columns, never one number

Phase 3 was estimated by `claude-opus-5-5` at 2026-11-13T20:08:41Z for 29 rows.

| Phase | Estimated by | Step | Estimate mid (low–high) | Actual | In range | Actual runs (shared out · named no row) |
|---|---|---|---|---|---|---|
| 3 | `claude-opus-5-5` | `build-phase` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 0) |
| 3 | `claude-opus-5-5` | `verify-phase` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 1) |
| 3 | `claude-opus-5-5` | `fix-issues` [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 0) |
| 3 | `claude-opus-5-5` | after handoff [0/29] | no precedent | insufficient data (n=0) | — | 0 (0 · 15) |

In three parts (build · machine checks · after handoff): every part reads "no precedent" beside "insufficient data (n=0)". No ratio is printed. "After handoff" means `*triage-and-fix` and `*triage-issues` runs — the bugs a person found after the checks passed. A run that named no row cannot be placed in any phase, so it is counted but never shared out. No run so far, tonight's included, touched a phase-3 row in a way the script could place, so every phase-3 actual is still empty. The owner's own testing time is not measured.

---

## 7. What is missing

- **Measured (`sole`) rework cost** — `insufficient data (n=0)`; all 247 costed fixes are shared out and 20 cannot be costed.
- **Estimate against actual for phase 3** — no precedent on any row, and `insufficient data (n=0)` for every step's actual.
- **`why_missed`** — assessed on 47 of 181 misses; 7 escapes lack it (`tf-emit.sh --amend`).
- **`sort`** — on 74 of 181 misses.
- **Miss attribution** — 154 of 181 misses are not `linked` and stay out of §5a.
- **Finding cost** — not measured for 135 misses.
- **Token windows** — 2 runs measured nothing (`none`): 1 `triage-and-fix`, 1 `verify-phase`; both are left out of the token figures.
- **Fan-out** — not observed on the main-conversation-only runs listed per phase in §6b.
- **perf gate** — not yet run on this data.
- **Tokens per run** for `estimate-phase` (n=1) and `triage-issues` (n=1) — insufficient data.
- **Dollars** — none measured; Claude Code records store `cost_usd: null`.

---

<!-- Privacy: IDs, counts, durations, verdicts and file paths only. -->
