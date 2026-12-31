# TrStudio — Build & Run Guide (Mac first)

> **Audience:** the owner, or anyone building and running TrStudio on a Mac. Prerequisite installs will eventually be one click in **TrSetup** (see `TrSetup/docs/TrSetup-BRD.md`); until then this guide lists them by hand.
>
> **Mac first:** the first released version of TrStudio is for Mac only. Windows (and possibly Linux) come in a later version. No step of the first version needs a Windows machine.

## 1. What TrStudio ships as

TrStudio is **one desktop app**: `src/TrStudio/TrStudio.csproj`, a .NET MAUI Blazor Hybrid app (root namespace `TrStudio`, app title TrStudio, app id `com.techierathore.trstudio`). It is a unified role-based app (ADR-012 / BRD-87): creator screens and the admin screens under `/admin/*` live in the same app, gated by role.

The engine runs inside the app. There is no API process, no web server and no database server.

| Project | Role |
|---|---|
| `src/TrStudio` | The app: native window hosting the screens and the engine |
| `src/TrStudioUI` | Every screen (Razor Class Library on TrBlazeUI) |
| `src/TrStudio.InProcess` | Runs the engine inside the app process |
| `src/TrStudio.Engine` | Jobs, providers, safety floors, cost guardrails, job runner |
| `src/TrStudio.Models` | Shared models and contracts |
| `src/TrStudioDb` | SQLite migrations |

Data lives in a local SQLite file, `TrStudio.db` (plus `TrStudio.vectors.db`), in the user's own app data folder. The app creates and migrates it on first start. Jobs run inside the app.

`src/TrStudioApi` and the PostgreSQL scripts stay on disk, out of the solution build, set aside for a later external REST API.

## 2. Build & run on the Mac

1. Prerequisites: **full Xcode** with the licence accepted (Command Line Tools alone are not enough), the .NET 10 SDK, and `sudo dotnet workload install maui`.
2. Private packages (TrBlazeUI, TechieRag) come from a private feed: copy `nuget.config.template` to `nuget.config` and fill in the token. The file is git-ignored, so every copy of the source needs it recreated.
3. Sign-in settings: copy `src/TrStudio/appmanager.template.json` to `src/TrStudio/appmanager.local.json` (git-ignored) and fill in the AppManager address, application id and API key. They are put into the build. Without them the app still opens, and Login says the copy was built without its sign-in settings.
4. Build and open:
   ```bash
   dotnet build src/TrStudio/TrStudio.csproj -f net10.0-maccatalyst
   open src/TrStudio/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/TrStudio.app
   ```
5. The whole solution builds with `dotnet build TrStudio.slnx` on a Mac. The framework's own build script is `bash .tfcore/utils/tf-build.sh` (build) and `bash .tfcore/utils/tf-build.sh test` (unit and integration tests).

The csproj sets `ValidateXcodeVersion=false` itself: this Mac has Xcode 27.2 while the Mac Catalyst workload names 26.5. A `sudo dotnet workload update` that catches the workload up lets that line be removed.

Every Mac build, Debug and Release, is signed with the owner's Personal Team and carries the Keychain access group (decision 15, changed 10 Dec 2026, ADR-060). An ad hoc signed app cannot keep a provider key or "Remember me".

## 2a. Build with the TechieRag made on this Mac (no wait for GitHub)

TrStudio builds with the published TechieRag by default. When TechieRag has a change that is not published yet, build TrStudio with the packages TechieRag made on this Mac instead (ADR-079, BRD-373). TechieRag must sit beside TrStudio, as `../TechieRag`, and have made its local packages into `../TechieRag/nupkg/local`.

1. Choose the local TechieRag:
   ```bash
   bash tools/techierag-source.sh local
   ```
   You should see: `TechieRag in use: 1.3.1-local.1 (local, from …/TechieRag/nupkg/local)`, with the newest local number. It puts the git-ignored file `techierag-local.switch` in the TrStudio folder, and the commit check into this copy's pre-commit hook.
   If not: `NOT CHANGED: no local TechieRag packages` means TechieRag has not made them yet. Make them in TechieRag first.
2. Build and test as usual (`dotnet build`, `bash .tfcore/utils/tf-build.sh test …`). Each build takes the newest local version whose TechieRag and TechieRag.Media packages are both in the folder, so a new one needs no new command. A number TechieRag reserved without making both packages is passed over. The build prints `TechieRag in use: … (local …)`.
3. See which TechieRag is in use at any time:
   ```bash
   bash tools/techierag-source.sh
   ```
4. Go back to the published TechieRag:
   ```bash
   bash tools/techierag-source.sh published
   ```
   You should see: `TechieRag in use: 1.2.3 (published)`. The next Mac build makes its app folder again, so none of the local files stay inside.
5. See which TechieRag is inside a built Mac app: `bash tools/mac-install.sh --which-techierag`, or every file compared with its package: `bash tests/verify/techierag-in-app.sh` (byte for byte; an engine that a Release build changed is compared by its identity number, LC_UUID). `tools/mac-install.sh` says it before it installs.

Rules that hold either way:

- The version stands in one place: `TechieRagPublishedVersion` in `Directory.Build.props`. To move to a new published TechieRag, change it there only.
- A local version can never be committed. The pre-commit check refuses a staged `techierag-local.switch` or a `-local.N` version in any build file. A build on GitHub's build machines always takes the published packages, even if a switch file were there.
- Every unit test run, the document checks included, keeps "Category!=Live" and leaves out the four tests that make or can make real media: AFinishedPictureWentOnlyToHuggingFace, AFinishedTalkingShotWentOnlyToHuggingFace, LiveOnePictureFromATestPhotoOnTheRealComfyUi, APictureSendsOutOnlyTheModelListAsk. TheFetchGoesOnlyToHuggingFace still runs. This is the default filter in `tests/unit/TrStudio.Tests.Unit/TrStudio.Tests.Unit.csproj`; run one of the four only by naming it in your own `--filter`.

## 3. Settings and keys

- No setting comes from an environment variable anywhere.
- AppManager sign-in settings: `src/TrStudio/appmanager.local.json`, put into the build (§2).
- Keys a user owns (Venice, RunPod, HeyGen, closed API, text models) are entered on **Registry & providers** in the app and kept in the local database, protected by the Mac Keychain for that user. They need no file.
- **Remember me:** the Login screen has a "Remember me" box. Ticked (the app keeps it for 30 days), the AppManager refresh token is kept on this computer, encrypted with the same Keychain-held key as the provider keys, and the next open signs in without asking, for up to 30 days from that sign-in. Not ticked, nothing is kept. Sign out always removes what was kept. AppManager may end a kept sign-in sooner than 30 days.

### Windows (later version)

The Windows head stays in the project; the csproj picks the Windows target only when building on Windows. On a Windows machine:

```powershell
dotnet build src/TrStudio/TrStudio.csproj -f net10.0-windows10.0.19041.0
```

## 4. Mac runtime prerequisites (what TrStudio needs to actually generate)

TrSetup's "app runner" role will install these; the list by hand until then:

| # | Requirement | Check | Install |
|---|---|---|---|
| 1 | ffmpeg on PATH (video export) | `ffmpeg -version` | `brew install ffmpeg` |
| 2 | Local model runtime (Fast tier) | Admin → Hardware & readiness shows green | **TrSetup installs the runtime**; model provisioning then runs in the app's admin guided setup (`/admin/*`, role-gated) |
| 3 | Keys, only for the tiers you use | Registry & providers → Test connection | Entered in the app (§3) |
| 4 | Disk space for models | — | ~400 GB free is the BRD reference for a full local library; less is fine for light use |

No database server is needed: the app creates its own SQLite files. The Mac is the natural TrStudio host (capability detection targets Apple Silicon/MPS).

## 5. First run on the Mac

1. Open `TrStudio.app` → the app creates `TrStudio.db` in your app data folder → sign in through AppManager (tick "Remember me" if you want the next opens to skip it). With setup incomplete you land in the **setup-required gate** (BRD-85), which routes admins into guided setup.
2. Complete: hardware readiness → guided setup → Model sources → install at least one model (admin screens under `/admin/*`).
3. Back in the creator screens: generate a test image (Fast tier, local MPS) → check it appears in the Gallery with where it came from.

Headless checks do not need the app window: `tests/TrStudio.TestHost` is a test-only web host (never shipped) serving the same screens and engine on a temporary SQLite folder. Boot it with `bash .tfcore/utils/tf-verify-boot.sh start --head web --project tests/TrStudio.TestHost/TrStudio.TestHost.csproj --port 5099`, then run `npx playwright test` (specs in `tests/verify/`).

## 6. Where TrSetup takes over

Once TrSetup P3 ships, §4 collapses to: *run TrSetup on the Mac → role "App runner" → app "TrStudio" → Fix all*, and the Xcode and MAUI toolchain (§2) is one more Fix click. This guide stays as the manual reference.

---
*Created 2026-07-05. Rewritten 2026-11-14 for phase 3: one desktop app (`src/TrStudio`) with the engine, SQLite store and job runner inside, and no separate server process; Mac first, Windows in a later version; "Remember me" sign-in added. Full run and test steps: `docs/TrStudio-UsageGuide.md`.*
