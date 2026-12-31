# TrStudio — Architecture

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Large |
| Stack answer set | none |
| Date | 2026-11-14 |

One `TrStudio` app with a role-based surface (ADR-012). Phase 2 adds Venice (ADR-014, [phase 2 BRD](TrStudio-P2-BRD.md)). Phase 3 makes one desktop app holding the engine, SQLite and the job queue (ADR-015 to ADR-023, [phase 3 BRD](TrStudio-P3-BRD.md)), Mac first.


## 1. Stack decisions

One row per stack question; the project predates them, so every answer is read from the code ("code").

| Q | Topic | Decision | Source |
|---|---|---|---|
| Q1 | Configuration | Since phase 3, no user-edited file or environment variables. The build embeds git-ignored `src/TrStudio/appmanager.local.json` (AppManager address, application id, API key; ADR-019). The local database holds provider and server addresses, keys. | code |
| Q2 | Secrets in development | AppManager id and key: `appmanager.local.json` beside the desktop project (Q1). User keys: local database, encrypted by `AesGcmKeyStore` with an OS-protected per-user unlock key, Keychain on Mac, DPAPI on Windows (ADR-020). Test secrets: git-ignored `testsettings.Local.json`. | code |
| Q3 | Database | Phase 3: DbUp migrates each library's SQLite `TrStudio.db` at startup (ADR-016). Failure blocks studio access and shows the folder and reason. PostgreSQL scripts remain unused. | code |
| Q4 | Authentication | AppManager as an external child application (JWT and refresh, RSA-encrypted passwords). From phase 3 the app sends `X-App-Id` and one built-in `X-Api-Key`, no API secret or signing key, and holds the signed-in user for the session (ADR-019). AppManager owns users, roles, licences, subscriptions; TrStudio keeps only the `userId`. | code |
| Q5 | Logging | Serilog structured logging plus OpenTelemetry metrics; job ids on every line; no secrets in logs or URLs. | code |
| Q6 | Tests | xUnit with NSubstitute: `tests/unit/TrStudio.Tests.Unit` and `tests/integration/TrStudio.Tests.Integration`; Playwright tests in `tests/verify/`. Settings: committed `testsettings.json` (empty values) overlaid by `testsettings.Local.json`, never environment variables. From phase 3 headless checks drive `tests/TrStudio.TestHost`, a never-shipped host of the same screens and engine on SQLite. | code |
| Q7 | Layout and naming | `src/` and `tests/`. From phase 3 the app is `TrStudio` (`src/TrStudio/TrStudio.csproj`, no "Desktop" suffix); libraries `TrStudio.Engine`, `TrStudio.Models`, `TrStudioUI`, `TrStudioDb` and `TrStudio.InProcess` (in-process routes); test host `tests/TrStudio.TestHost`. Web head deleted (ADR-022); `TrStudioApi` stays on disk, out of the build (§2). | code |
| Q8 | User interface | TrBlazeUI on Blazor (`TrStudioUI` Razor Class Library) in the MAUI Blazor Hybrid app (Mac first; Windows head later); the test host renders it with interactive server rendering. | code |
| Q11 | Standing rules | Log files go under the build output folder, never the repository root; no unnecessary root folders. No setting comes from an environment variable. Provider addresses and keys never go in appsettings or code; known providers' public addresses excepted (ADR-032). | code |

Required packages: `TrBlazeUI.Components`, `TrBlazeUI.Icons.Lucide`, `TechieRag`, `TechieRag.Media` (from BRD-363, ADR-076), `Dapper`, `dbup-sqlite`, `Microsoft.Data.Sqlite`, `Serilog.Extensions.Logging`, `xunit`

### Technology choices

| Layer | Choice | Version | Notes |
|-------|--------|---------|-------|
| Runtime | .NET | 10 (LTS) | — |
| Creator + Management UI | `TrStudio` — **one Blazor app** by role (MAUI Blazor Hybrid; ADR-012, ADR-022) | .NET 10 | Mac first, Windows later |
| Shared UI | `TrStudioUI` — Razor Class Library on **TrBlazeUI** | .NET 10 | Shared components/layouts/screens |
| Backend / API | `TrStudio.InProcess` answers the API routes in-app (ADR-015; `TrStudioApi` set aside) | .NET 10 | Provider abstraction, registry, orchestrator |
| Background jobs | **In-app job runner** over `GenerationJob` (ADR-018) | — | Durable queue, concurrency cap, recovery at start |
| Cache | `IMemoryCache` (in-process) | — | — |
| Local image inference | **ONNX Runtime** (CoreML/CPU EP) | — | SDXL/FLUX image path; aligns with TechieRag's ONNX usage |
| Media inference | **ComfyUI** (managed, isolated Python) | — | Mac MPS (Fast tier) + RunPod serverless (High tier) |
| Premium avatar | **HeyGen API** | — | Premium tier, user-selectable per job |
| Closed image/video | Aggregator adapter (fal.ai / Replicate / WaveSpeed) | — | Vendor adapters later |
| Text / LLM / RAG | **TechieRag** (GitHub Packages) | .NET 10 | Script, captions, prompt chat, bible search on SQLite (`UseSqliteVec`, no vector extension) |
| Pictures and talking shots | **TechieRag.Media** (GitHub Packages; Apple Silicon) | .NET 10 | SD-Turbo pictures, H3 talking shots; needs FFmpeg (ADR-076). On the feed only after the tag's Mac job runs |
| DB | **SQLite** (`Microsoft.Data.Sqlite`), one file per user; vectors through TechieRag too (ADR-016, ADR-017) | 3.x | Only provider calls leave the machine |
| Data access | **Dapper** | — | Micro-ORM; **no EF Core**; parameterized SQL in the engine's `Infrastructure/` folder |
| Migrations | **DbUp** (`TrStudioDb` project; `dbup-sqlite` from phase 3) | — | Embedded SQL scripts run on every app start |
| Object storage | Object store (assets) + RunPod network volume (models) | — | — |
| Auth / Identity | **AppManager** (external child-app API) | — | JWT, RSA-encrypted passwords; from phase 3 `X-App-Id` + `X-Api-Key` built in, no secret (ADR-019); **not** the app DB |
| List and menu placement | **Floating UI** (`@floating-ui/dom`, MIT) | 1.5.3 | Places lists and menus under CSS zoom (ADR-034) |
| Logging / Telemetry | **Serilog** (structured) + **OpenTelemetry** | — | Queue/memory/latency/spend metrics, traceable job IDs |
| Packaging | **Desktop app installer** (Mac first) + RunPod template image | — | Docker set aside |

## 2. Solution structure

| Project | Kind | Purpose |
|---|---|---|
| `TrStudio` | desktop app (MAUI Blazor Hybrid; Mac first, Windows head later) | Shipped from phase 3: `TrStudioUI` screens, engine, SQLite store, job runner in one process. Was `TrStudio.Desktop` until 2026-11-14, when the old web head of this name was deleted (ADR-022) |
| `TrStudio.InProcess` | class library (phase 3) | Route table and message handler answering the screens' `/api/v1/...` calls without a socket; local session; start-up (migrate, recover jobs, start runner) |
| `TrStudio.TestHost` | test host (phase 3, under `tests/`) | Same screens and in-process engine on SQLite for headless checks; never shipped |
| `TrStudioUI` | Razor Class Library | Shared layouts, screens and components on TrBlazeUI; creator and management screens behind role-gated routes |
| `TrStudioApi` | API (ASP.NET Core) | Set aside from phase 3, on disk and out of the build with the PostgreSQL scripts, for the set-aside external REST API row (owner decision 8) |
| `TrStudio.Engine` | class library | Domain rules, Dapper data access, providers (`IGenerationProvider` implementations), workers |
| `TrStudio.Models` | class library | Shared entities, DTOs, enums (`ProviderKind`, `GenerationTaskType`) and interfaces |
| `TrStudioDb` | migrations project | DbUp runner with ordered embedded SQL scripts |
| `TrStudio.Tests.Unit` | test project | xUnit unit tests by area (Comfy, Registry, Spine, Cost, …) |
| `TrStudio.Tests.Integration` | test project | Live API tests (`LiveApiFixture`, SignalR push) and, from phase 2, the Venice live tests |


## 3. Component map

```mermaid
flowchart TB
  subgraph Exp["Experience (Blazor Web + MAUI Blazor Hybrid)"]
    Creator["TrStudio (one role-based app: creator and management screens)"]
    RCL["TrStudioUI RCL (TrBlazeUI)"]
  end
  subgraph Api["TrStudioApi (ASP.NET Core .NET 10)"]
    Gen["Generation endpoints"]
    Orch["Orchestrator + Hangfire queue"]
    Reg["Model & Provider Registry"]
    Prov["Provider abstraction (IGenerationProvider)"]
    Cost["Cost estimation & guardrails"]
    Safety["Safety pipeline (SAFE-01..06)"]
    Sig["SignalR progress hub"]
    Rag["TechieRag (text / RAG)"]
    Media["TechieRag.Media (pictures, talking shots)"]
    PChat["PromptChatService (Prompt Studio, chat-only)"]
  end
  subgraph Inf["Inference providers"]
    Onnx["OnnxLocalProvider (images, Mac)"]
    Comfy["ComfyUIProvider (Mac MPS / RunPod)"]
    HeyGen["HeyGenProvider (Premium avatar)"]
    Closed["ClosedApiProvider (aggregator)"]
    Venice["VeniceProvider (cloud pictures and video, phase 2)"]
  end
  subgraph Data["Data (India, DPDP)"]
    PG[("PostgreSQL + PgVector")]
    Obj[("Object storage / RunPod volume")]
  end
  AppMgr[/"AppManager (external identity & licensing)"/]

  Creator --> RCL
  Creator -->|"HTTPS / JWT"| Gen
  Gen --> Orch
  Gen --> Cost
  Gen --> Safety
  Orch --> Prov
  Prov --> Reg
  Prov --> Onnx
  Prov --> Comfy
  Prov --> HeyGen
  Prov --> Closed
  Prov -->|"HTTPS, Bearer key from the database"| Venice
  Orch --> Sig
  Sig -->|"live progress"| Creator
  Gen --> Rag
  Creator -->|"prompt-crafting chat"| PChat
  PChat --> Reg
  PChat --> Rag
  PChat --> PG
  Rag --> PG
  Orch --> PG
  Reg --> PG
  Prov --> Obj
  Api -->|"X-Api-Key + JWT"| AppMgr
```

**How a request travels** (one job; per-screen detail in the DevGuide):
1. The creator picks a model and parameters on a studio screen; `TrStudioUI` posts `POST /api/v1/jobs` with the AppManager JWT.
2. `TrStudioApi` resolves the registry row to one provider and tier, checks the cost estimate against the monthly cap and runs safety floors on the inputs.
3. The job is enqueued in Hangfire (Postgres storage); the API answers with job id and cost estimate.
4. A worker calls the provider (`submit`, then `status` until done); progress reaches the screen over SignalR.
5. The output is safety-checked and provenance-stamped; asset and generation-log rows are written with the owner filter; the screen shows the result.

### Data flow — primary generation job path

The creator submits *"task T, model M, params P"*; the UI never learns which provider runs it. Cost and safety are checked **before** enqueue.

```mermaid
sequenceDiagram
  actor U as "Creator"
  participant W as "TrStudio UI"
  participant A as "TrStudioApi"
  participant SF as "Safety pipeline"
  participant R as "Registry"
  participant Q as "Hangfire queue"
  participant P as "Provider (Onnx / ComfyUI / HeyGen)"
  participant DB as "Postgres + PgVector"
  U->>W: "pick model + params, submit"
  W->>A: "POST /jobs (JWT)"
  A->>R: "resolve M to provider + tier"
  A->>A: "estimateCost(job)"
  A->>SF: "pre-check inputs (CSAM / NCII / consent)"
  SF-->>A: "allow or block"
  A->>Q: "enqueue durable job"
  A-->>W: "jobId + cost estimate"
  Q->>P: "submit(job)"
  P-->>A: "progress events"
  A-->>W: "SignalR progress + eta"
  P->>SF: "post-check + provenance stamp output"
  P->>DB: "persist asset metadata + generation log"
  A-->>W: "assetRef on completion"
  W-->>U: "render result in gallery"
```

#### 3.1 Prompt-crafting chat path (F-PROMPT, added 2026-07-07)

Prompt Studio skips the queue, provider abstraction and media safety (its output is advisory text): the picked `text-chat` LLM is called through **TechieRag chat-completion, no RAG**. Sessions persist per user (BRD-81); tokens count toward the BRD-56 budget.

```mermaid
sequenceDiagram
  actor U as "Creator"
  participant W as "Prompt studio (/prompt-studio)"
  participant A as "TrStudioApi (PromptChatService)"
  participant R as "Registry (text-chat models)"
  participant T as "TechieRag chat-completion (no RAG)"
  participant DB as "Postgres (PromptChatSession / Message)"
  U->>W: "pick LLM, type request (+ optional image)"
  W->>A: "POST /prompt-chat/{sessionId}/messages (JWT)"
  A->>R: "resolve LLM (endpoint, key, visionCapable)"
  A->>A: "reject image if model not vision-capable"
  A->>T: "chat-completion (history + message + image)"
  T-->>A: "assistant reply (crafted prompt)"
  A->>DB: "persist message pair (userId-scoped) + token usage (BRD-56)"
  A-->>W: "reply"
  W-->>U: "copy / save to library (BRD-50) / send to studio"
```

#### 3.2 Pictures and talking shots through TechieRag (BRD-363 to BRD-372)

One `MediaGenerator`: `GeneratePictureAsync` (PNG), `GenerateVideoAsync` (MP4), `EnsureModelAsync` (fetch). One at a time, in-process.

### Provider abstraction and the three execution tiers

`TrStudioApi` resolves **M → a provider** and routes the job. Every provider implements:

```
IGenerationProvider
  ├─ supports(task, model) : bool
  ├─ submit(job) : jobId           // async
  ├─ status(jobId) : {state, progress, eta}
  ├─ result(jobId) : assetRef
  └─ estimateCost(job) : money
```

**Concrete providers (MVP):**
- `OnnxLocalProvider` — ONNX Runtime, CoreML/CPU EP; image + upscale (*Fast tier*).
- `ComfyUIProvider` — drives ComfyUI (local MPS or RunPod) via HTTP `/prompt` + WebSocket progress; serves all ComfyUI-backed models (*Fast/High tiers*).
- `HeyGenProvider` — HeyGen API adapter (*Premium tier*, avatars).
- `ClosedApiProvider` — aggregator (fal.ai/Replicate/WaveSpeed) or direct vendor for closed image/video (*Premium tier*).

One UI control (AV-04) picks the tier per job — **Fast (Mac local)**, **High (RunPod serverless)** or **Premium (HeyGen API)** — and the abstraction swaps the provider.

**Design driver: scale-to-zero.** 36 GB unified memory and $100/mo rule out heavy avatar/video on the Mac *or* an always-on GPU (24/7 A100 ≈ $860/mo). Heavy jobs run on GPUs started on demand, idle-stopping to $0.

```mermaid
sequenceDiagram
  participant Orch as "Orchestrator"
  participant RP as "RunPod control"
  participant Pod as "RunPod serverless GPU"
  participant Vol as "Network volume (models)"
  participant Cost as "Cost guardrails"
  Orch->>Cost: "estimate job cost"
  Cost-->>Orch: "within monthly cap?"
  Orch->>RP: "ensure worker (heavy job)"
  RP->>Pod: "cold start (scale from zero)"
  Pod->>Vol: "mount cached models"
  Pod-->>Orch: "ready"
  Orch->>Pod: "run workflow"
  Pod-->>Orch: "progress + result"
  Orch->>RP: "idle timer expired"
  RP->>Pod: "scale to zero (billing stops)"
  Cost->>Cost: "record spend-to-date (RunPod + closed APIs)"
```

### Venice cloud provider (phase 2, planned)

Venice, a second cloud provider for pictures and video, sits behind the same seam (ADR-014, BRD-93 to BRD-123); facts from its API docs (https://docs.venice.ai), read 2026-11-12.

- **Seam.** New `ProviderKind.Venice` and `VeniceProvider : IGenerationProvider` in `src/TrStudio.Engine/Providers`: `TextToImage`, `ImageToImage`, `Upscale`, `TextToVideo` and `ImageToVideo`, only for Venice registry rows. Inpaint, background removal, lip-sync, speech and workflows are never Venice (its edit endpoint has no mask).
- **Configuration, database only.** `ProviderKey` gains `BaseUrl` (DbUp migration); the key is encrypted by `AesGcmKeyStore`, masked on read; a named `HttpClient` reads both per call (block below).
- **Registry.** `RegistryModel` gains `ProviderModelId` (the Venice model id, allowing a row per task), `TakesReferencePicture`, `KeepsFixedCharacter` and `MaxInputImages`, which studios filter on with task. The params schema carries allowed durations, resolutions and aspect ratios.
- **Calls** (the Venice API reference, as read on 2026-11-12):

```text
Address         https://api.venice.ai/api/v1, header Authorization: Bearer <key>
Text to image   POST /image/generate (JSON; base64 images[] back; style_references[] where supported; safe_mode)
Image to image  POST /image/edit, or POST /image/multi-edit for several inputs; binary image back
Upscale         POST /image/upscale with scale 2 or 4
Video           POST /video/quote -> {quote} in US dollars; POST /video/queue -> queue_id;
                a Hangfire job polls POST /video/retrieve (PROCESSING with average_execution_time and
                execution_duration, shown as SignalR progress; then the mp4 or a download_url);
                POST /video/complete frees Venice's copy
Image to video  sends image_url; a fixed character sends its reference set as reference_image_urls[]
                or elements[] to a reference-to-video model; local pictures go as base64 data URLs
Errors          body {"error": "..."} or {error: {message, type}}; 401 AUTHENTICATION_FAILED,
                402 INSUFFICIENT_BALANCE, 422 CONTENT_POLICY_VIOLATION (with suggested_prompt),
                429 RATE_LIMIT_EXCEEDED (honour x-ratelimit-*), 503 MODEL_AT_CAPACITY and others
```

- **Price (owner decision 1A, 2026-11-12).** Venice returns no per-call cost; TrStudio stores the `/video/quote` taken before queueing, or the `GET /models` list price for pictures, in `GenerationLog.ActualCost` with `PriceSource` (`venice-quote` or `venice-list`).
- **Errors.** `FailureMessage` keeps "Venice: <its text>" verbatim.
- **Safety and spend.** `safe_mode` is on unless the owner's unrestricted mode is; safety floors run before enqueue; Venice spend counts to the monthly cap; a call over the balance is refused (ADR-036).
- **ComfyUI unchanged.** A ComfyUi row still resolves to `ComfyUiProvider`.
- **Fill from Venice (owner decision 4B).** `POST /api/v1/admin/registry/venice/fill` returns a Venice model's task, abilities, durations, sizes and aspects from its public list; nothing saves until Save.
- **Desktop settings (owner decision 5A).** API address, developer role and start page come from `appsettings.json` (section `Desktop`), never environment variables (BRD-123).
- **Live tests (owner decision 6A).** `tests/integration/TrStudio.Tests.Integration/Venice/`: one `Category=Live` test per task, cheapest models, shortest clips; skipped without a key.

### Desktop app with the engine inside (phase 3)

Since phase 3 `src/TrStudio` hosts screens, engine, database and jobs together.

```mermaid
flowchart LR
  subgraph App["TrStudio (one process, Mac first)"]
    UI["TrStudioUI screens (BlazorWebView)"]
    H["TrStudio.InProcess (route table, local session)"]
    E["TrStudio.Engine (orchestrator, providers, safety, cost)"]
    J["In-app job runner"]
    K["Key protector (Keychain / DPAPI)"]
  end
  DB[("TrStudio.db (SQLite, app data folder)")]
  V[("TrStudio.vectors.db (TechieRag)")]
  AM[/"AppManager"/]
  P[/"Venice, RunPod, HeyGen, ComfyUI"/]
  UI -->|"HttpClient TrStudioApi, no socket"| H
  H --> E
  E --> J
  E --> DB
  E --> V
  E --> K
  H -->|"X-App-Id + X-Api-Key"| AM
  J --> P
```

- **Start-up.** Under `FileSystem.AppDataDirectory/TrStudio` (Mac) or `%LOCALAPPDATA%\TrStudio` (Windows), migrate SQLite, recover jobs, start workers, show Login. Setup required reports failures (Q3).
- **Libraries (ADR-031, ADR-035).** The root holds the owner's library and shared sign-in. Other users' databases, pictures, clips and keys live in `users/<AppManager userId>/`.
- **Routes.** Each API endpoint file has a twin in `TrStudio.InProcess/Routes` with the same path and answers. Admin routes keep the Owner or Operator check.
- **Session.** Login posts to the in-process `/api/v1/auth/login`, which calls AppManager and keeps user, role and token in the session every route reads; signed out, protected routes answer 401.
- **Remember me (ADR-021).** `RememberedSignInStore` keeps the refresh token in `remembered-sign-in.bin`, encrypted with the `IKeyProtector` key. On open, Login calls `/api/v1/auth/resume`, which renews it through `AuthSvc/refresh` and opens the session; ended or refused, it is removed; unreachable, it stays.
- **Jobs.** `JobOrchestrator` queues jobs; workers (default 2) claim the oldest Queued row with a guarded `UPDATE`, so a row runs once; Venice polling is its own step.
- **Keys.** `IKeyProtector` gives `AesGcmKeyStore` its 256-bit key: Mac, a generic-password Keychain item per app; Windows (later), a DPAPI current-user blob in the data folder; test host, a temporary test-only key file.
- **Providers (ADR-032, ADR-033).** Known providers' public addresses ship in the app; Connect stores the address with the key. Only `AddedByUser` registry rows reach studios.
- **Test host.** `tests/TrStudio.TestHost` (never referenced by the desktop project) serves the same `TrStudio.InProcess` handler and screens to Playwright over a temporary data folder.

### Episodes on Local: family reels (phase 4, 9 Dec 2026)

The method proved by `~/FamilyCartoon/tools` moves into Episodes (BRD-301 to BRD-313), by ADR-048 to ADR-053.

### Cartoon reels (phase 5, 16 Dec 2026)

Story and cast to video (BRD-334–346, ADR-064–066): C# levelling, one soundtrack, closing segment. Imported films: `CartoonReel` without scenes (ADR-069).

Cartoon reels and Episodes share film steps: local writing, camera tables, ComfyUI edits, ImageSharp sheets and owner-scoped jobs with picture bytes (ADR-070).

### ComfyUI servers on the network and the TrStudio helper (phase 6, 9 Dec 2026, later)

BRD-314 to BRD-320; ADR-054 to ADR-059.

```mermaid
flowchart LR
  subgraph AppMac["App's Mac: TrStudio"]
    S["ComfyServer rows (SQLite): name, address, default, helper address, helper key (encrypted), last test"]
    R["Server resolver: server id to its address"]
    C["ComfyUI calls (Image, Video, Import, Episodes)"]
    T["LocalVoiceClient, speech check: local, or remote through the helper"]
    I["Model install queue (polls helper progress)"]
  end
  subgraph Srv["Server machine, at the address the owner typed"]
    CU["ComfyUI (listens as the helper's settings say)"]
    W["TrStudio helper: tools/trstudio-worker/worker.py, standard library only, launchd LaunchAgent, key header on every call"]
    V["Local voice and speech check, on the server's own loopback"]
    M[("ComfyUI models folder")]
  end
  S --> R --> C --> CU
  T -->|"/health, voice and speech check"| W
  I -->|"/models download"| W
  W --> V
    W --> M
```

```jsonc
// The helper's settings file: ~/.trstudio-worker/settings.json, or the path given with --settings.
// Asked at install with a suggestion, changeable later; never environment variables. Placeholders only.
{
  "listen": ["<address on this machine>"], "port": "<port>", "allowedNetworks": ["<network>"],
  "key": "<key the app sends in a header on every call>",
  "comfyModelsFolder": "<ComfyUI>/models", "comfyListen": "<how ComfyUI is told to listen>",
  "localVoice": "<loopback address on this machine>", "speechCheck": "<loopback address on this machine>"
}
// In the app, ComfyUiOptions.BaseUrl becomes the default server's address; every default is empty.
```

### Model and provider registry

`TrStudioApi` owns the model registry. Parameter definitions drive controls, so `TrStudioAdmin` adds models without code (NFR-09).

```jsonc
{
  "id": "musetalk-v1",
  "displayName": "MuseTalk (real-time lip-sync)",
  "task": "lip-sync",
  "providerType": "comfyui",
  "tier": "fast",              // fast | high | premium
  "workflowRef": "workflows/musetalk_v1.api.json",
  "hardware": { "minVramGb": 8, "recommended": "A100", "runsOnMac": true },
  "params": [
    { "key": "sourceImage", "type": "image", "required": true },
    { "key": "audio", "type": "audio", "required": true },
    { "key": "resolution", "type": "enum", "values": ["256","512"], "default": "256" }
  ],
  "languages": ["en","hi","language-agnostic"],
  "license": "MIT",            // VERIFY per release
  "safetyClass": "avatar-synthetic-default",
  "cost": { "kind": "serverless-seconds", "estimateSecPerJob": 90 }
}
```

Each row carries a **license** (for the build-time license check, ADR-006) and a **safetyClass** (`synthetic-default` | `real-person-gated`) that scopes the safety floors (§9) on its jobs.

**Text-chat LLMs are registry rows too (F-PROMPT).** Prompt Studio reads `text-chat` rows from the same Registry and key store; `PromptChatService` calls them outside the queue (§3.1).

```jsonc
{
  "id": "gpt-4o-chat",
  "displayName": "GPT-4o (prompt crafting)",
  "task": "text-chat",         // Prompt Studio picker filters on this
  "providerType": "textllm",   // routed to PromptChatService, not IGenerationProvider
  "endpoint": "https://api.openai.com/v1",
  "apiKeyRef": "encrypted-key-store",
  "visionCapable": true,       // gates image attachment in the chat UI (BRD-90)
  "cost": { "kind": "tokens", "inPer1k": 0.005, "outPer1k": 0.015 }
}
```

### ComfyUI pipeline management

ComfyUI is a media engine (Fast/High tiers) and adds new models through its import screen. It exposes `POST /prompt`, `GET /history/{id}`, `/view` and a progress WebSocket; editable node fields map to UI controls via the params schema.

```mermaid
flowchart LR
  Import["Import workflow JSON (drag-drop / paste)"] --> Parse["Parse nodes, list editable inputs"]
  Parse --> Map["Map inputs to registry params (types, defaults, required)"]
  Map --> Debug["Run + Debug (per-node status, WebSocket previews)"]
  Debug --> Smoke["Sandbox smoke test"]
  Smoke --> Save["Save as registered model (graph hidden)"]
  Save --> Use["Served to TrStudio via TrStudioApi"]
```

## 4. Data model

Main tables, from the DbUp scripts in `src/TrStudioDb/Scripts/`. Every user-owned table carries `UserId` (the AppManager user); every query applies the owner filter (BRD-81).

```mermaid
erDiagram
  PROJECT ||--o{ GENERATEDASSET : groups
  GENERATIONJOB ||--o{ GENERATEDASSET : produces
  GENERATIONJOB ||--|| GENERATIONLOG : "is logged as"
  REGISTRYMODEL ||--o{ GENERATIONJOB : "is run by"
  PROVIDERKEY ||--o{ REGISTRYMODEL : "serves (by ProviderKind)"
  CHARACTER ||--o{ CHARACTERBIBLEENTRY : has
  PROMPTCHATSESSION ||--o{ PROMPTCHATMESSAGE : holds
  COMFYWORKFLOW ||--o{ COMFYWORKFLOWVERSION : versions
  GENERATIONJOB {
    uuid GenerationJobId PK
    text UserId
    text ModelId
    text Task
    text Tier
    numeric CostEstimate
    numeric ActualCost
    text FailureMessage
  }
  GENERATEDASSET {
    uuid GeneratedAssetId PK
    uuid GenerationJobId FK
    uuid ProjectId FK
    text StoragePath
    jsonb ProvenanceJson
  }
  GENERATIONLOG {
    uuid GenerationLogId PK
    uuid GenerationJobId FK
    numeric ActualCost
    text Outcome
    text FailureMessage
  }
  REGISTRYMODEL {
    text RegistryModelId PK
    text Task
    text ProviderKind
    text Tier
    jsonb ParamsJson
  }
  PROVIDERKEY {
    uuid ProviderKeyId PK
    text ProviderName
    text EncryptedKey
    bool IsEnabled
  }
```

| Entity | Key fields | Notes |
|---|---|---|
| GenerationJob | `GenerationJobId`, `UserId`, `ModelId`, `Task`, `State` | One submitted job; cost estimate, actual cost, failure message, remediation hint |
| GeneratedAsset | `GeneratedAssetId`, `GenerationJobId`, `ProjectId` | Output file, seed, parameters, C2PA provenance |
| GenerationLog | `GenerationLogId`, `GenerationJobId` | The auditable trail; phase 2 adds `PriceSource` |
| RegistryModel | `RegistryModelId`, `Task`, `ProviderKind` | One model and one task; params schema; text-chat columns; phase 2 adds `ProviderModelId`, `TakesReferencePicture`, `KeepsFixedCharacter`, `MaxInputImages` |
| ProviderKey | `ProviderName` (unique) | Encrypted key per provider; phase 2 adds `BaseUrl` |
| ModelSource, ModelInstall, SetupState | — | Model sources, resumable installs, guided setup |
| Character, CharacterBibleEntry | `UserId` | Characters and their bible (PgVector) |
| PromptChatSession, PromptChatMessage | `UserId` | Prompt studio history |
| Project, Preset, SpendRecord, ApiKey | `UserId` | Workspace, library presets, spend ledger, external API keys |
| VoiceClone, VoiceConsentEvidence, ConsentEvidence, PublicFigureRights | — | Consent gates |
| SafetyPolicy, SafetyAuditEntry, AbuseReport | — | Content policy and audit |
| ComfyWorkflow, ComfyWorkflowVersion | — | Imported ComfyUI workflows, pinned versions |
| ComfyServer (ADR-054) | `ComfyServerId`, `IsDefault` | Address, helper address and key, last test |


## 5. Cross-cutting

- **Identity:** AppManager (subsection below).
- **Configuration:** appsettings per head and Visual Studio user secrets for development secrets; provider addresses and keys in the database; never environment variables.
- **Logging:** Serilog structured logging, traceable job ids, no secrets in logs or URLs (NFR-05/08).
- **Telemetry:** OpenTelemetry metrics: queue depth, memory, latency, spend-to-date.
- **Errors:** global middleware returning `ProblemDetails`; a provider's own failure text is kept on the job and shown with an actionable hint (ADM-09).
- **Auth:** AppManager JWT bearer for users; `X-Api-Key`/`X-Api-Secret` for the child-app handshake; admin-scoped endpoints for `TrStudioAdmin`-only operations.
- **Caching:** `IMemoryCache` in-process only (no Redis).
- **Cost control:** per-job estimate before run; RunPod idle auto-stop; monthly cap and alerts across RunPod **and** closed APIs incl. HeyGen (ADM-10 / NFR-07).
- **Safety (binding):** a pipeline on every provider that cannot be switched off: CSAM hash+classifier blocks, NCII/real-person-deepfake refusal, consent gating for real faces/voices, C2PA-style provenance, public-figure impersonation block, full audit trail (SAFE-01..06).
- **Privacy / Compliance:** local jobs stay local; UI flags jobs routed to a closed API; data resident in India; DPDP-aligned; configurable retention (NFR-06/10).

### Identity and licensing — AppManager integration

**AppManager** (`docs/AppManager-api-usage-guide.md`) provides users, login, licences, feature gating and payments; TrStudio is its **child application** (key and secret handshake, JWT) and stores only the AppManager `userId` as owner — **never passwords; AppManager is never the application database.**

```mermaid
sequenceDiagram
  actor U as "User"
  participant W as "TrStudio UI"
  participant A as "TrStudioApi"
  participant AM as "AppManager (AuthSvc / LicenseSvc / FeatureSvc)"
  U->>W: "login (email, password)"
  W->>A: "credentials (RSA-encrypted password)"
  A->>AM: "authenticate (X-Api-Key + X-Api-Secret)"
  AM-->>A: "JWT + refresh + userId"
  A-->>W: "session token"
  U->>W: "select Premium (HeyGen) tier"
  W->>A: "submit job (tier=premium)"
  A->>AM: "check feature / license entitlement"
  AM-->>A: "allowed or gated"
  A-->>W: "proceed or upgrade prompt"
```

**Staying signed in (ADR-021).** The guide documents a one-hour access token and a new refresh token per refresh, but no refresh-token lifetime, so 30 days is the app's own limit (asked in `docs/TrStudio-AppManager-Feedback.md`).

Personal mode offers all tiers; multi-user/SaaS gates them via AppManager FeatureSvc/LicenseSvc (e.g. Premium behind a paid license).

## 6. Decisions log

One row per decision; every added package has a row saying why. Dates before 2026-07-05 are the decision set's day-1 date.

| Date | Decision | Why | Status |
|---|---|---|---|
| 2026-07-03 | ADR-001: Two Blazor apps plus a shared RCL on TrBlazeUI, both web and MAUI Blazor Hybrid | Separate creator experience (`TrStudio`) from model and provider management (`TrStudioAdmin`) with one component set; requirement §25 asked for web and desktop for both | superseded by ADR-012 |
| 2026-07-03 | ADR-002: PostgreSQL with PgVector as the single datastore; no Redis | Vector and relational in one database; Hangfire on Postgres gives durable jobs; `IMemoryCache` for in-process caching | superseded by ADR-016 and ADR-018 |
| 2026-07-03 | ADR-003: PgVector (TechieRag `UsePgVector`) as the vector store | Character bible, prompt and script memory and embeddings on the same Postgres instance | superseded by ADR-017 |
| 2026-07-03 | ADR-004: Provider abstraction with a three-tier selector (Fast, High, Premium) | HeyGen-grade realism, open-model parity and budget control through one `IGenerationProvider` seam; the UI never knows the provider | done |
| 2026-07-03 | ADR-005: RunPod serverless, scale-to-zero, for heavy jobs | 36 GB and $100 a month rule out always-on GPUs; heavy avatar and video work must be bursty and stop when idle | done |
| 2026-07-03 | ADR-006: ONNX Runtime directly for the image path (not TensorStack) | Already used by TechieRag; removes a thin dependency; ComfyUI covers media models | done |
| 2026-07-03 | ADR-007: AppManager as the external identity and licensing service, not the app database | Personal-first, SaaS-ready; delegates auth, licence, feature, payment and support; TrStudio keeps its own India-resident data | done |
| 2026-07-03 | ADR-008: TechieRag (NuGet) for text, LLM and RAG only | A text-only library; the image path is a separate ONNX implementation | done |
| 2026-07-03 | ADR-009: Hard safety floors cannot be switched off; the general adult-content filter is an owner-only toggle | CSAM, NCII, real people, minors and impersonation are always blocked; the owner may lift the general filter for synthetic adults in personal mode (BRD-79/80); multi-user mode forces it on | done |
| 2026-07-03 | ADR-010: Dapper for data access and DbUp for migrations (not EF Core) | Parameterized SQL for PgVector and the owner filter; ordered scripts run on API start | done |
| 2026-07-03 | ADR-011: One `TrStudio.Engine` library plus a shared `TrStudio.Models` library | Domain, infrastructure, providers, workers: folders of one assembly; shared contracts never drift | done |
| 2026-07-05 | ADR-012: One `TrStudio` app with a role-based surface, as Blazor web and MAUI Blazor Hybrid desktop (Windows, Mac); supersedes ADR-001 | One desktop app; `TrStudioAdmin` retired into `TrStudioUI` (BRD-86/87) | done; its API part superseded by ADR-015 |
| 2026-07-07 | ADR-013: Prompt studio uses TechieRag direct chat-completion (no RAG); text-chat models are registry rows outside the generation-provider seam | Advice needs no job queue or media safety (BRD-88 to BRD-92) | done |
| 2026-11-12 | ADR-014: Venice as a second cloud provider for pictures and video behind `IGenerationProvider` (`ProviderKind.Venice`), configured only in the database | Generate without local ComfyUI; studios stay provider-blind; addresses and keys only in the database (BRD-93 to BRD-123) | planned |
| 2026-11-14 | ADR-015: The engine runs inside the desktop app. Screens call `/api/v1/...` through a handler, `TrStudio.InProcess`, that calls engine services in-process with no web server | One app; ASP.NET Core does not run on Mac Catalyst (BRD-146, BRD-147) | planned |
| 2026-11-14 | ADR-016 replaces ADR-002: Dapper on per-user `TrStudio.db`; `dbup-sqlite` applies pending `TrStudioDb/SqliteScripts/` at startup | Automatic creation and migration without a server (BRD-129 to BRD-133) | planned |
| 2026-11-14 | ADR-017: Character-bible vectors through TechieRag `UseSqliteVec` on `TrStudio.vectors.db` beside the app database, falling back to in-process similarity if the vector extension cannot load. Replaces ADR-003 | Same local store, no PgVector; bible rows stay in `TrStudio.db` (BRD-145) | planned |
| 2026-11-14 | ADR-018: An in-app job runner replaces Hangfire; workers take Queued `GenerationJob` rows. At start a Running Venice clip resumes polling; other Running rows fail with "TrStudio was closed while this job was running" | Work survives a close (BRD-134 to BRD-139) | planned |
| 2026-11-14 | ADR-019: AppManager sign-in with `X-App-Id` and one `X-Api-Key`, no signing key. Address, id and key come from `appmanager.local.json`, embedded at build. The user is held in memory | Nothing for a user to edit (BRD-124 to BRD-128, BRD-149) | planned |
| 2026-11-14 | ADR-020: Every user-owned key (Venice, RunPod, HeyGen, closed API, text models) is a `ProviderKey` row encrypted by `AesGcmKeyStore` with a per-user key the OS keeps (Keychain, DPAPI) | Nothing in settings files or code; works without a restart (BRD-140 to BRD-144, BRD-148) | planned |
| 2026-11-14 | ADR-021: "Remember me" (decision 6B) keeps the refresh token, encrypted with the ADR-020 key, for 30 days, renewed on each open; sign out or refusal removes it | Stay signed in on one's own computer (BRD-153 to BRD-157) | built |
| 2026-11-14 | ADR-022: Old web head deleted (decision 8); `src/TrStudio.Desktop` becomes `src/TrStudio`. `TrStudioApi` and the PostgreSQL scripts stay on disk, out of the build | The API project serves the set-aside REST API row (REQ-FN-069) | built |
| 2026-11-14 | ADR-023: Mac first: version one is Mac only; Windows, possibly Linux, later, keeping the Windows head and ADR-020's Windows protection for it | No first-version row waits on a Windows machine (BRD-152 amended, BRD-158 deferred) | planned |
| 2026-11-14 | Owner decisions 1 to 10 answered: A for 1 to 5, 7, 9, 10; B for 6 (ADR-021); 8 as ADR-022; 9A and 10A leave two later rows (BRD-160, BRD-159) | `docs/TrStudio-Decision-Request.md` | answered |
| 2026-11-17 | ADR-024: AppManager roles map to TrStudio's: `Admin` is Owner, `Manager` is Operator, `User` is Creator (`UserRoleMapper`); older names Owner, Operator and Creator are still read; Register provisions `User` or `Manager` | `Admin` was read as Operator (BRD-177) | built |
| 2026-11-17 | ADR-025: Digital twin on Venice Wan 3.0 reference to video: pictures, one clip and the spoken line go as `@Image`, `@Video`, `@Audio`. Off by default; consent checked each time | The owner has Venice, not HeyGen (BRD-161 to BRD-167) | planned |
| 2026-11-17 | ADR-026: Multi-shot runs shots in sequence on Wan 3.0, each starting on the previous shot's last frame; they are joined on this Mac | Continuity without a cloud editor (BRD-168 to BRD-172) | planned |
| 2026-11-17 | ADR-027: Clip joining and frame reading go through `IClipJoiner`: AVFoundation in the Mac app, ffmpeg on the test host. Extending a clip uses Wan 3.0 with the clip as `@Video1` | A sandboxed app cannot rely on ffmpeg (BRD-173 to BRD-175) | planned |
| 2026-11-17 | ADR-028: The approved logo files are copied unchanged into `assets/brand/`; the Mac app's icon, splash and Login and Register logo are those bytes | Owner approved a new logo (BRD-176, BRD-178) | built |
| 2026-11-17 | Owner decisions 12A and 13A confirmed as taken; 14: B for digital twin, multi-shot and clip stitching (built now on Venice), A for webhooks and the MCP server (still deferred; their tests wait for the feature) | `docs/TrStudio-Decision-Request.md` | answered |
| 2026-11-19 | ADR-029: The Mac App Sandbox stays (17B). Setup asks for a running ComfyUI's address, checks `/system_stats` and stores `AppSetting` `ComfyUI:BaseUrl`; Windows keeps the managed download (ADR-023) | macOS will not run what a sandboxed app downloaded; leaving moves the library (BRD-9, BRD-10) | planned |
| 2026-11-19 | ADR-030: Retention (decision 19A). "Keep log rows for N days" (default 0, for ever). Daily, older `GenerationLog` and `SafetyAuditEntry` rows go; pictures, clips and provenance never do | Removing outputs could lose work (REQ-NFR-010, BRD-78) | planned |
| 2026-11-19 | Owner decisions 16–20 (18 Nov): 16A one Keychain item; 17B (ADR-029); 18C REQ-FN-019–021, 053, A REQ-FN-045–047, 028; 19A REQ-NFR-022 and ADR-030 replace REQ-NFR-003; 20B end-frame mark 40 (`Venice:Models:EndFrame`) | `docs/OldDocs/TrStudio-Decision-Request-20261119.md` | answered |
| 2026-11-20 | Owner decision 18C extended (owner, 19 Nov 2026, night): REQ-FN-031, 037, 038 and REQ-RAG-002 need local models the app does not ship; they join later item BRD-180 (REQ-FN-117), not applicable in phase 1 | as decision 18 | planned (BRD-180) |
| 2026-11-23 | ADR-031: One library per signed-in user, `users/<AppManager userId>/` (database, pictures, clips, keys); one engine per library, switched at sign-in; sessions stay in the data folder; the first Owner gets the existing library (`library-owner.json`) | Users must not see each other's work | planned (BRD-212) |
| 2026-11-23 | ADR-032: Known providers' public addresses (Venice, HeyGen, fal.ai, RunPod, ComfyUI default) ship in the app; Connect stores the address with the key. Reverses ADR-014 for public addresses only; keys never ship | Users enter only what a provider needs | planned (BRD-205) |
| 2026-11-23 | ADR-033: Registry rows gain `AddedByUser`; shipped rows are a catalogue to tick; only added rows reach studios and Registry. Both Wan 3.0 rows stay: features use them by id | Models appeared unasked | planned (BRD-211) |
| 2026-11-23 | ADR-034: Package Floating UI 1.5.3 (MIT), shipped in `TrStudioUI`, wrapped to place menus under the Mac app's CSS zoom; no CDN | Menus left the window | planned (BRD-203) |
| 2026-11-23 | ADR-035: A Debug Mac build accepts `--library test-<name>`, opening `TrStudio-test-libraries/<name>` in the app's data area, never the owner's; other values stop the app with a plain message | Protect the owner's library | planned (BRD-213) |
| 2026-11-30 | ADR-036: Call record = `GenerationLog`/`LlmUsage` row with sent, received, balance before/after (script 1790); Local pays 0. `IProviderBalanceReader`: Venice `rate_limits`, others "not given". `BalanceShortException` refuses unaffordable calls; `EpisodeCall` feeds table and .csv | Compare providers per call | planned (BRD-269 to BRD-276) |
| 2026-12-02 | ADR-037: The ComfyUI provider runs real jobs one at a time (a process-wide gate, waiting while ComfyUI's queue is busy); uploads pictures, reads outputs from /view, samples memory from /system_stats | One Mac must not be overloaded | planned (BRD-277, BRD-279, BRD-282) |
| 2026-12-02 | ADR-038: ComfyUI's own workflow format becomes the API format on import, using /object_info of the connected ComfyUI | Templates import as they are | planned (BRD-278) |
| 2026-12-02 | ADR-039: Local voice is a small Python server in `tools/local-voice` (open TTS model, models in `data/`) called on this Mac's loopback, port 8190, as ComfyUI is | Speech stays on this Mac | planned (BRD-284) |
| 2026-12-02 | ADR-040: The Debug app takes its test library folder, inside the project, from the launch arguments | Checks never write under the owner's Library | planned (BRD-285) |
| 2026-12-04 | ADR-041: MiniMax H3 runs as child process `h3`; `AppSetting` stores paths, `H3Plan` checks limits | ComfyUI lacked memory | built (BRD-286 to BRD-290) |
| 2026-12-04 | ADR-042: No black cards; hook and closing line are overlays on the first and last shots | Files began black | built (BRD-291) |
| 2026-12-04 | ADR-043: `CharacterLook` writes the full look from the story's place by rules, kept as the character's description; a same-named library character is reused | Nobody is asked | built (BRD-292) |
| 2026-12-04 | ADR-044: Speech check: local service on this Mac's loopback, port 8191 (faster-whisper, own venv) | Wrong words reached video | planned (BRD-297) |
| 2026-12-04 | ADR-045: Planner frames talkers close, facing; one `--ref-image` per character | Lips, faces wrong | planned (BRD-293 to BRD-296) |
| 2026-12-04 | ADR-046: Remake one shot, rejoin kept clips; Make final reruns the plan at 768 x 1344 | Fix one shot | planned (BRD-298, BRD-299) |
| 2026-12-04 | ADR-047: Release and Debug have read-only access to `~/AI-Tools/h3.c/`. Each library updates old H3 paths once before jobs start. The Mac client discovers unset paths there without saving them. | Tools moved 20 Dec 2026 | built (BRD-300, REQ-NFR-028) |
| 2026-12-09 | ADR-048: `ITalkingVideoProgram` declares its limits; H3 first, picked on Hardware & Setup | Replaceable | planned (BRD-312) |
| 2026-12-09 | ADR-049: `H3Request` takes every character's picture and voice sample and all lines; `Character` gets photo, real-person mark, voice per language | People together | planned (BRD-287, BRD-293, BRD-302, BRD-303) |
| 2026-12-09 | ADR-050: Photo to character by a ComfyUI keep-the-face workflow (`characters.py`); Local only | Family characters | planned (BRD-301, BRD-313) |
| 2026-12-09 | ADR-051: ACE-Step music in ComfyUI, ducked under speech; no voice laid over a clip | Music; lips | planned (BRD-304, BRD-307) |
| 2026-12-09 | ADR-052: App started with `--make-next <folder>`, no window, same library, one maker | Nightly | planned (BRD-310, BRD-311) |
| 2026-12-09 | ADR-053: Script reader takes staging, actions, lines per language | Staging; Bhojpuri | planned (BRD-305, BRD-306, BRD-308, BRD-309) |
| 2026-12-09 | ADR-054: `ComfyServer` rows; calls take a server id | Any ComfyUI | planned (BRD-314, BRD-315) |
| 2026-12-09 | ADR-055: Helper `tools/trstudio-worker` (§3) | Remote h3, voice, models | planned (BRD-317) |
| 2026-12-09 | ADR-056: H3, voice, speech check: remote mode via helper | Episodes on a server | planned (BRD-318) |
| 2026-12-09 | ADR-057: Helper downloads models; app polls | Models on the server | planned (BRD-316) |
| 2026-12-09 | ADR-058: No literal addresses; reverses ADR-039, ADR-044 | Nothing hard-coded | planned (BRD-320) |
| 2026-12-09 | ADR-059: RunPod worker from runpod/worker-comfyui | Awaits owner's key | planned (BRD-321 to BRD-324) |
| 2026-12-10 | ADR-060: decision 15 changed: Release signed like Debug, with the Keychain group | Ad hoc kept no key | built |
| 2026-12-11 | ADR-061: ComfyUI and RunPod models are read from each computer's file lists; Registry keeps only online services | Nothing showed without a hand step | planned (BRD-327, BRD-328) |
| 2026-12-11 | ADR-062: RunPod's port address, cards and image live in the settings file | Nobody can know them | planned (BRD-329) |
| 2026-12-11 | ADR-063: a macOS Local Network refusal is said as such | It read "Nothing answered" | planned (BRD-330) |
| 2026-12-16 | ADR-064: Cartoon reels sends its scenes to the video program itself, past the shot planner | The planner joined and dropped shots | planned (BRD-335, BRD-340) |
| 2026-12-16 | ADR-065: `tools/local-voice/clone_server.py` (port 8193) copies samples; the app sends `sampleBase64` to the Local voice's saved address and `server.py` passes it on; loaded at the first line, freed before video | No new address; memory | planned (BRD-338) |
| 2026-12-16 | ADR-066: A `CartoonReel` table of its own | Going on after a stop; Episodes untouched | planned (BRD-345, BRD-346) |
| 2026-12-17 | ADR-067: Sandbox reads `~/FamilyCartoon/` | Owner's pictures | built (BRD-337) |
| 2026-12-17 | ADR-068: Every clip in the Mac app plays in its own player (AVPlayer, from the file), never the web view | The web view refuses over 64 MB of text: clips of 50 to 64 MB did nothing | built (BRD-343) |
| 2026-12-17 | ADR-069: An added film is a `CartoonReel` without scenes; window and `--add-cartoon` share one service | No second store | built (BRD-347, BRD-348) |
| 2026-12-21 | ADR-070: Both creators use one local planner and shot binder, per-run saved look, admin tables, versioned sheets and original cartoon anchors | A name alone carries no picture; a failed edit must keep the last good sheet | planned (BRD-349 to BRD-354) |
| 2026-12-23 | ADR-071: A RunPod computer films typed text only, drawing the first frame itself; H3 may talk there. TrStudio waits while ComfyUI names the job. Narrows ADR-059 | No picture leaves | planned (BRD-322, BRD-324, BRD-327) |
| 2026-12-23 | ADR-072: Film shots are ComfyUI workflows (`ClipGraph`, `FilmClips`), node talkinghead. Reverses ADR-041/047/048, H3 in 049/056/064 | Owner's models rule | planned (BRD-349) |
| 2026-12-23 | ADR-073: Films use this Mac's ComfyUI, never the default; text model loads with 32,768 tokens; `ClipWatch` remakes broken movements (maximum twice) | Memory, cost | planned (BRD-346, BRD-349, BRD-352) |
| 2026-12-23 | ADR-074: Rented Cartoon reels shots via `RentedClips`, `RentedVideoGraph` H3 | Owner | planned (BRD-356–358) |
| 2026-12-24 | ADR-075: Rented shots keep first pictures; money-limit stop | Money | planned (BRD-357, BRD-361, BRD-362) |
| 2026-12-25 | ADR-076: Pictures and talking shots through `TechieRag.Media`, ending ADR-008's text only; TechieRag packages share one version property; ADR-017's extension fall-back is moot | Owner, 24 Dec 2026 | planned (BRD-363 to BRD-372) |
| 2026-12-29 | ADR-077: TechieRag is one more choice on each screen, never a replacement: SD-Turbo beside picture models; H3 beside video models (first for a shot with a voice sample); a fourth Avatar tier; a third "Shots made on" choice (first for a new cartoon, talking scenes only). Work runs in the app on the Mac mini; no helper. One `TechieRagMedia` service holds one `MediaGenerator`, one job at a time ("waiting for the one before"). The sandboxed app reads `~/Library/Application Support/TechieRag/models/` (read-write exception, so a fetch carries on) and runs FFmpeg from `/opt/homebrew` (read-only) | Owner, 29 Dec 2026 (decisions 1 to 5, all A) | planned (BRD-363 to BRD-372) |
| 2026-12-30 | ADR-078: Every TechieRag request passes `TechieRagSafety` first: the same `ISafetyPipeline` floors and audit as every other job, then recorded face consent for each real person seen and voice consent for each real person heard (kept or uploaded sample of that character), latest record wins so a withdrawal refuses; a refusal is one plain line and nothing is made. A picked file that belongs to no character carries no real-person mark and is checked by the floors only. A TechieRag cartoon scene gets BRD-341's four tries (was two, 29 Dec); a scene still heard wrong is Failed, its best try kept only to look at. Episodes' run key carries the maker. A finished reel records each scene's maker | Codex review, 30 Dec 2026 (findings 1, 2, 6, 7); a choice that adds a check and removes nothing | built (BRD-341, BRD-369, BRD-372) |
| 2026-12-31 | ADR-079: One TechieRag version (`Directory.Build.props`); git-ignored `techierag-local.switch` picks the newest `../TechieRag/nupkg/local` package; pre-commit refuses local versions | Owner, 31 Dec 2026 | built (BRD-373) |


## 7. Module responsibilities

| Module | Type | Responsibility | Depends on |
|--------|------|----------------|------------|
| `src/TrStudio` | Blazor app | **One app (Web + MAUI Hybrid desktop, Win/Mac)** — avatar/image/video/voice studios, gallery, projects AND the role-gated management surface | `TrStudioUI`, `TrStudio.Models`, `TrStudioApi` (HTTP) |
| `src/TrStudioAdmin` | **Retired 2026-07-05 (ADR-012)** | Merged into `TrStudio`; its management screens are in `TrStudioUI` | — |
| `src/TrStudioUI` | Razor Class Library | Shared TrBlazeUI layouts, screens and components for Web + desktop, incl. the role-gated management screens formerly in `TrStudioAdmin` | TrBlazeUI, `TrStudio.Models` |
| `src/TrStudio.InProcess` | Class library (phase 3) | In-process routes, message handler, local session and start-up for the desktop app and test host | `TrStudio.Engine`, `TrStudio.Models`, `TrStudioDb` |
| `src/TrStudioApi` | ASP.NET Core host, **set aside from phase 3** | Backend contract — generation, orchestrator wiring, registry, queue, cost, safety, auth, SignalR; runs `TrStudioDb` (DbUp) on startup | `TrStudio.Engine`, `TrStudio.Models`, `TrStudioDb` |
| `src/TrStudio.Engine` | Class library | **`Domain/`** (entities & rules — Character, Job, Asset, registry rows, GenerationLog, Consent), **`Infrastructure/`** (Dapper data access, Hangfire wiring, object storage, encrypted key store, AppManager client), **`Providers/`** (`OnnxLocalProvider`, `ComfyUIProvider`, `HeyGenProvider`, `ClosedApiProvider`), **`Workers/`** (ComfyUI worker control local MPS + RunPod, in-process ONNX image worker) | `TrStudio.Models` |
| `src/TrStudio.Models` | Class library | Shared models/DTOs/entities, **interfaces** (`IGenerationProvider`, repository contracts), provider/registry contracts, enums — used by every app, the RCL and the engine | (none) |
| `src/TrStudioDb` | Class library | **DbUp** runner — embedded, ordered SQL scripts (schema, PgVector, registry/jobs/characters, seed); run on `TrStudioApi` startup | DbUp, `TrStudio.Models` (optional) |

**`TrStudio.Engine`** is one assembly with four folders; `Infrastructure/` holds the Dapper layer with the per-user `userId` owner filter on every query (BRD-81).

**`TrStudioApi`** (set aside from phase 3): management screens are UI over admin-scoped endpoints.

**DbUp.** `TrStudioDb` scripts upgrade the schema.

### Build roadmap (phased target, July 2026)

Later phases are in [TrStudio-Phases.md](TrStudio-Phases.md).


## 8. Open questions

- **Model licences** vary (MiniMax H3: outputs not to be shown in the US, EU, UK or South Korea); the registry `license` field is checked before commercial use.
- **ComfyUI on Apple Silicon (MPS/GGUF)** can be flaky — default to GGUF, low-res first, auto-fallback to RunPod on OOM.
- **HeyGen / aggregator price changes** — open-model parity keeps Premium optional.
- **Credentials at build and run:** the private-feed token (`read:packages`) and AppManager id and key (`appmanager.local.json`); provider keys are entered in the app.
- **Deployment.** From phase 3 the desktop app, Mac first (ADR-023); hosting rows are N/A; signing at UAT. Below: the set-aside July plan.

```mermaid
flowchart LR
  Dev["Dev box (Mac)"] --> Build["dotnet build + tests"]
  Build --> ApiImg["Docker: TrStudioApi + workers"]
  Build --> WorkerImg["RunPod template image (GPU worker)"]
  ApiImg --> Host["App host (India region)"]
  Host --> PG[("PostgreSQL + PgVector")]
  Host --> Obj[("Object storage")]
  Host -->|"on-demand"| RunPod["RunPod serverless (scale-to-zero)"]
  WorkerImg --> RunPod
  RunPod --> Vol[("Network volume — cached models")]
  Mac["Mac M4 Max"] --> LocalComfy["Local ComfyUI (MPS) + ONNX"]
  Host -->|"X-Api-Key + JWT"| AppMgr[/"AppManager service"/]
```

### Sources harvested

- `docs/TrStudio-Requirements-v0.3.md` (sections 2 to 13).
- `docs/AppManager-api-usage-guide.md` — child-app integration model (referenced; stays in `docs/` as its own authority).
