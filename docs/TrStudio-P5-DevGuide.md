# TrStudio — Developer Guide, phase 5

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Small |
| Phase | 5 of 5 |
| Verified on | 2026-12-24 |
| Date | 2026-12-24 |

## Architecture cheat-sheet

Phase 5 adds Cartoon reels: a story goes in and a finished cartoon comes out, made on this Mac by ComfyUI, or shot by shot on a rented RunPod computer. Cartoon reels and Episodes share one local film path (`Domain/Film`). The app shape is phase 3's: the screens call `/api/v1/...` through the named `TrStudioApi` client, and `InProcessEngineHandler` answers in the same process.

```mermaid
flowchart LR
  UI["CartoonReels / Episodes / Admin pages"] --> H["InProcessEngineHandler"] --> R["CartoonEndpoints, EpisodeEndpoints, RunPodComputerEndpoints, SetupEndpoints"] --> Svc["Domain/Cartoons, Domain/Film, Domain/RunPod, Domain/Install"] --> Data["Dapper repositories"] --> DB[("TrStudio.db (SQLite)")]
  Svc --> Comfy["ComfyUI (this Mac or rented)"]
```

| Layer | Project or folder | What lives here |
|---|---|---|
| UI | `src/TrStudioUI/Pages/Cartoons`, `Pages/Episodes`, `Pages/Admin` | The five phase-5 screens |
| Routes | `src/TrStudio.InProcess/Routes` | `CartoonEndpoints.cs`, `EpisodeEndpoints.cs`, `RunPodComputerEndpoints.cs`, `SetupEndpoints.cs` |
| Cartoon making | `src/TrStudio.Engine/Domain/Cartoons` | `CartoonMaker`, `CartoonStoryReader`, `CartoonWriter`, `CartoonWords`, `FinishedFilms`, `CartoonCommand` (`--add-cartoon`) |
| Shared film steps | `src/TrStudio.Engine/Domain/Film` | `FilmPlanner`, `FilmWriter`, `FilmPictures`, `FilmPrompt`, `FilmLook`, `FilmProduction`, `Clips/` |
| Rented computer | `src/TrStudio.Engine/Domain/RunPod`, `Domain/Install` | `RunPodOps`, `RunPodHttpClient`, `DownloadPace`, install queue |
| Database | `src/TrStudioDb/SqliteScripts` | `1890_ComfyServer.sql`, `1900_RunPodComputer.sql`, `1910_CartoonReel.sql` |
| Test host | `tests/TrStudio.TestHost` | Never shipped; serves the same screens headless; `POST /test/session?role=` opens a session |

## Roles and menu map

| Role | Test user | Menu items and the screen each opens |
|---|---|---|
| Owner | test host, sign-in mode `fake` (user 4242, shown as verify-owner) | Studios → Episodes (`/episodes`), Cartoon reels (`/cartoon-reels`) (`src/TrStudioUI/Navigation/TrStudioNavSets.cs:33-34`); management switch → Hardware & Setup (`/admin/setup/hardware`), RunPod & Ops (`/admin/ops`) (`:61-62`), Model Library (`/admin/models`) (`:67`) |
| Operator | test host `POST /test/session?role=Operator` (`tests/TrStudio.TestHost/Program.cs:136`) | The management menu only (`TrStudioNavSets.cs:55`); lands on Hardware & Setup (`ManagementLandingPath`, `:14`) |
| Creator | test host `POST /test/session?role=Creator` | Studios only, Episodes and Cartoon reels included (`:20-47`); `/admin/*` routes are refused by the route policy check (`src/TrStudio.InProcess/InProcessEngineHandler.cs:93`) |

Screens were seen running as the Owner only. The Operator and Creator rows are read from the navigation code.

## Screen-by-screen code map

### Cartoon reels (`/cartoon-reels`)

![Cartoon reels](screenshots/TrStudio/owner-cartoon-reels.png) · [390 wide](screenshots/TrStudio/owner-cartoon-reels-mobile.png)

Seen running on 24 Dec (test host, headless, Owner): it renders at 1280 and 390 wide; 47 controls checked; "No cartoons yet" before any making. A story comes from `cartoon-story` (`src/TrStudioUI/Pages/Cartoons/CartoonReels.razor:62`) or a picked file (`cartoon-file`, `:65`); `cartoon-make` (`:82`) starts or picks up the making. Progress shows in `cartoon-progress` (`:94`) and `cartoon-scenes` (`:101`); the video plays in `cartoon-player` (`:128`) with Show in Finder (`cartoon-finder`, `:133`). One scene is made again through `cartoon-wrong-scene`, `cartoon-wrong-text` and `cartoon-redo` (`:139`, `:148`, `:154`). "Shots made on" (`cartoon-shots-on`, `:46`) switches to the rented computer and shows `cartoon-rented-note` (`:53`). There is no `.razor.cs`; the logic is in the `@code` block (`:202-456`).

**Call chain:** `CartoonReels.razor:MakeAsync` (`:389`) → `SendAsync` (`:397`) → `POST /api/v1/cartoon-reels` (`CartoonEndpoints.MakeAsync`, `src/TrStudio.InProcess/Routes/CartoonEndpoints.cs:58`) → `CartoonMaker.MakeAsync` (`src/TrStudio.Engine/Domain/Cartoons/CartoonMaker.cs:120`) → `CartoonRepository.InsertAsync` (`src/TrStudio.Engine/Infrastructure/Data/CartoonRepository.cs:20`) → `CartoonReel`; the scenes then run through `BeginAsync` (`CartoonMaker.cs:306`) and `RunAsync` (`:322`)

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudioUI/Pages/Cartoons/CartoonReels.razor:389` | `MakeAsync` | `objFileName`, `objCartoon`, `Rented` | a file name means `objFileText` is sent; `objCartoon` from the film look; `Rented` from `objShotsOn` |
| `src/TrStudioUI/Pages/Cartoons/CartoonReels.razor:406` | `SendAsync` | `vAnswer?.Problem` | empty on success; otherwise the one line shown in `cartoon-message` (`:80`) |
| `src/TrStudio.Engine/Domain/Cartoons/CartoonMaker.cs:124` | `MakeAsync` | `vKey` | SHA-256 of the trimmed story, prefixed `live:` when not Cartoon; an unfinished reel with the same key is reused |
| `src/TrStudio.Engine/Domain/Cartoons/CartoonMaker.cs:151` | `MakeAsync` | `vMissing` | null when every named person is in the Character library |
| `src/TrStudio.Engine/Domain/Cartoons/CartoonMaker.cs:156` | `MakeAsync` | `vNoRented` | null; `PicturesOnly` when Rented computer is picked and none runs (REQ-FN-186) |
| `src/TrStudio.Engine/Domain/Cartoons/CartoonMaker.cs:174` | `MakeAsync` | `vNotReady` | null when ComfyUI has the model files and the talking node (REQ-FN-185) |
| `src/TrStudio.Engine/Domain/Cartoons/CartoonMaker.cs:215` | `MakeAsync` | `vScene.Round` | goes up by one only for a Failed scene; the rest go back to Waiting |
| `src/TrStudioUI/Pages/Cartoons/CartoonReels.razor:245` | `OnAfterRenderAsync` | `vUnfinished` | a Making or Stopped reel opens again on the first render (REQ-FN-178) |

**Calculations on this screen:** `CartoonMaker.MakeAsync` builds the story key (`:124`); `Round` (`:215`) counts the tries. `CartoonMaker.View` (`:919`) turns a `CartoonReel` row into what the screen shows. `Word` and `Look` (`CartoonReels.razor:431-448`) only map states to words and badge colours.

- **Add a finished video:** `OnFilmPickedAsync` (`CartoonReels.razor:347`) → `POST /api/v1/cartoon-reels/films` (`CartoonEndpoints.AddFilmAsync`, `:71`) → `FinishedFilms.AddAsync` (`src/TrStudio.Engine/Domain/Cartoons/FinishedFilms.cs:69`). The same from Terminal: `CartoonCommand` (`--add-cartoon`).
- **Make this scene again:** `AgainAsync` (`CartoonReels.razor:391`) → `POST /api/v1/cartoon-reels/{reelId}/scenes/{n}/again` (`CartoonEndpoints.cs:25`) → `CartoonMaker.AgainAsync` (`CartoonMaker.cs:232`).
- **Picking up after a close:** `OnAfterRenderAsync` (`CartoonReels.razor:232-248`) reopens the first Making or Stopped reel; `PollAsync` (`:270`) reloads every 1.5 seconds while one is Making.

### Episodes — film steps (`/episodes`)

![Episodes](screenshots/TrStudio/owner-episodes.png) · [390 wide](screenshots/TrStudio/owner-episodes-mobile.png)

Seen running on 24 Dec (Owner): it renders at 1280 and 390 wide; 109 controls checked. Three pickers belong to a Local episode with a ready ComfyUI and were not reached on the sample data: `film-look`, `select-comfy-server`, `select-episode-talking`. The film steps card is shared with Cartoon reels (`src/TrStudioUI/Pages/Cartoons/FilmSteps.razor`): cast, places and props (`film-subject`, `:26`), shots (`film-shot`, `:42`) and one prompt per sequence (`film-job`, `:50`). Film look (`film-look`, `src/TrStudioUI/Pages/Cartoons/FilmLookPicker.razor:3`) shows only when `IsFilm` is true (`src/TrStudioUI/Pages/Episodes/Episodes.razor:48`). Each finished shot has `btn-remake-shot-{n}` (`:456`), which opens `field-remake-note` (`:464`) and `btn-remake-shot-go` (`:465`).

**Call chain:** `Episodes.razor:MakeAsync` (`:859`) → `POST /api/v1/episodes` (`EpisodeEndpoints.StartAsync`, `src/TrStudio.InProcess/Routes/EpisodeEndpoints.cs:94`) → `EpisodeService.StartAsync` (`src/TrStudio.Engine/Domain/Episodes/EpisodeService.cs:378`) → `FilmPlanner.PrepareAsync` (`src/TrStudio.Engine/Domain/Film/FilmProduction.cs:67`, called from `LocalEpisodeMaker.Film.cs:35`) → `EpisodeRepository.InsertAsync` (`src/TrStudio.Engine/Infrastructure/Data/EpisodeRepository.cs:36`) → `EpisodeRun`, `EpisodeTake`

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudioUI/Pages/Episodes/Episodes.razor:43` | page render | `vNewest.RunId` | the newest Local run's id, the key its film plan is kept under |
| `src/TrStudioUI/Pages/Episodes/Episodes.razor:602` | `IsFilm` | `objTalking` | true only when Local, `ClipsReady` and talking is `h3` |
| `src/TrStudioUI/Pages/Episodes/Episodes.razor:805` | `Request()` | `bigShot` | null unless film shots are on and a shot number is picked |
| `src/TrStudioUI/Pages/Cartoons/FilmSteps.razor:89` | `OnParametersSetAsync` | `vProgress` | "" when nothing runs |
| `src/TrStudioUI/Pages/Cartoons/FilmSteps.razor:94` | `OnParametersSetAsync` | `objMessage` | the plan's message, such as "Missing picture: …" when a sheet is gone (REQ-FN-184) |
| `src/TrStudio.Engine/Domain/Film/FilmPlanner.cs:88` | `ResultAsync` | `vShots` | shot numbers 1 to N in story order |
| `src/TrStudio.Engine/Domain/Film/Clips/FilmClips.cs:68` | `Missing` | `vFiles` | empty when every model file is in ComfyUI |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeService.cs:206` | `OptionsAsync` | `vView.ClipsNote` | the missing-file line, or the limits text; never shown on the screen (see Known issues) |
| `src/TrStudio.Engine/Infrastructure/Data/EpisodeRepository.cs:38` | `InsertAsync` | `aRun.EpisodeRunId` | the new run's id |

**Calculations on this screen:** `FilmPlanner.ResultAsync` numbers the shots across the whole film (`FilmPlanner.cs:88-90`); `FilmClips.Missing` (`FilmClips.cs:51-72`) picks which ComfyUI files count (5 for moving shots, 3 for still ones); `EpisodeScreenRules.StagingMissing` (`src/TrStudioUI/Pages/Episodes/EpisodeScreenRules.cs:15`) writes the staging line (`text-staging-missing`, `Episodes.razor:335`).

- **Make this shot again:** `RemakeAsync` (`Episodes.razor:899`) → `POST /api/v1/episodes/{runId}/remake` (`EpisodeEndpoints.RemakeAsync`, `:127`) → `EpisodeService.RemakeShotAsync` (`src/TrStudio.Engine/Domain/Episodes/EpisodeService.Remake.cs:66`); the note leads the shot's pictures (REQ-UI-205).
- **Make final:** `MakeFinalAsync` (`Episodes.razor:915`) → `POST /api/v1/episodes/{runId}/final` (`EpisodeEndpoints.cs:31`) → `EpisodeService.MakeFinalAsync` (`EpisodeService.Remake.cs:117`).

### Admin — Hardware & Setup (`/admin/setup/hardware`)

![Hardware & Setup](screenshots/TrStudio/owner-admin-hardware.png) · [390 wide](screenshots/TrStudio/owner-admin-hardware-mobile.png)

Seen running on 24 Dec (Owner): it renders at 1280 and 390 wide; 79 controls checked. Phase 5 adds `FilmSettingsCard` (`src/TrStudioUI/Pages/Admin/AdminHardware.razor:125`). Its Default look (`film-look`, `src/TrStudioUI/Pages/Cartoons/FilmLookPicker.razor:2`) offers Live action and Cartoon; a new install starts on live action because `FilmSettings.Cartoon` is false (`FilmPlan.cs:34`). "Camera, lens, move and angle tables" (`FilmSettingsCard.razor:12`) opens four boxes (`:16-23`), one `name = purpose` a line, first filled from `FilmChoices` (`FilmPlan.cs:35-38`). Save film settings is `film-save` (`FilmSettingsCard.razor:27`). The default ComfyUI server is the row marked Default (`badge-server-default`, `AdminHardware.razor:196`), changed with Make default (`:221`).

**Call chain:** `FilmSettingsCard.razor:SaveAsync` → `POST /api/v1/film-steps/settings` (`CartoonEndpoints.SaveSettingsAsync`, `src/TrStudio.InProcess/Routes/CartoonEndpoints.cs:45`) → `FilmPlanner.SaveSettingsAsync` (`src/TrStudio.Engine/Domain/Film/FilmProduction.cs:31`) → `IAppSettingStore.SetAsync("Film:Settings")` (`AppSettingStore.cs:55`) → `AppSetting`

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudioUI/Pages/Admin/FilmSettingsCard.razor:46` | `OnAfterRenderAsync` | `vSettings.Cartoon` | false on a new install; four tables filled |
| `src/TrStudioUI/Pages/Admin/FilmSettingsCard.razor:65` | `Parse` | `vRows.TryAdd` | false for a name used twice, which shows "use a unique name…" (`:66`) |
| `src/TrStudioUI/Pages/Admin/FilmSettingsCard.razor:75` | `SaveAsync` | `vSettings` after `Validate()` | 1 to 64 rows a table, names up to 80 characters, no `=` in a name |
| `src/TrStudioUI/Pages/Cartoons/FilmLookPicker.razor:13` | `ChangeAsync` | `aEvent.Value` | "cartoon" gives true, anything else false |
| `src/TrStudio.InProcess/Routes/CartoonEndpoints.cs:49` | `SaveSettingsAsync` | `aSettings.Cartoon` | 200 with the saved settings; 400 with a message for a bad table (`:54`) |
| `src/TrStudio.Engine/Domain/Film/FilmProduction.cs:34` | `SaveSettingsAsync` | `SettingsKey` | `Film:Settings` (`:23`) |
| `src/TrStudioUI/Pages/Admin/AdminHardware.razor:637` | `MakeDefaultAsync` | `vResponse` | success, then `LoadServersAsync` (`:639`) moves the Default badge |

**Calculations on this screen:** none; `FilmSettings.Validate` (`FilmPlan.cs:40-48`) checks ranges and characters.

- **Default server:** `AdminHardware.razor:MakeDefaultAsync` (`:634`) → `POST /api/v1/admin/comfy-servers/{id}/default` (`ComfyServerEndpoints.DefaultAsync`, `:61`) → `ComfyServerStore.MakeDefaultAsync` (`ComfyServerStore.cs:217`) → `ComfyServer.IsDefault` (`:226`). Cartoon reels ignores a RunPod default and makes its film on this Mac (`CartoonMaker.cs:318`, REQ-NFR-035).

### Admin — RunPod & Ops (`/admin/ops`)

![RunPod & Ops](screenshots/TrStudio/owner-admin-ops.png) · [390 wide](screenshots/TrStudio/owner-admin-ops-mobile.png)

Seen running on 24 Dec (Owner, sample data connected): it renders at 1280 and 390 wide; 81 controls checked; the money-limit line reads "$3.00". The phase-5 controls are in `RunPodComputerCard` (`src/TrStudioUI/Pages/Admin/AdminOps.razor:324`), shown only while RunPod is connected (`:322`). The Hugging Face key is `input-huggingface-key` and `btn-huggingface-key-save` (`RunPodComputerCard.razor:30-33`), its state `text-huggingface-key` (`:36`). The fixed wait lines are `ready-to-install` (`:75`), `all-files-in` (`:79`) and `money-limit` (`:127`). Before Start, `text-runpod-plan` (`:117`), `text-runpod-plan-over-limit` (`:120`) and `text-runpod-money-limit` (`:122`) show minutes, dollars and the limit; Start is off while the plan costs more than the limit (`:102`).

**Call chain:** `RunPodComputerCard.razor:SaveHfKeyAsync` (`:247`) → `POST /api/v1/admin/runpod/computer/huggingface-key` (`RunPodComputerEndpoints.cs:49`) → `HuggingFaceKey.SaveAsync` (`src/TrStudio.Engine/Infrastructure/Install/HuggingFaceKey.cs:62`) → `AesGcmKeyStore.StoreAsync` (`AesGcmKeyStore.cs:40`) → `ProviderKey`

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudioUI/Pages/Admin/RunPodComputerCard.razor:249` | `SaveHfKeyAsync` | `vKey`, `objHfKey` | the typed key; the box is emptied at once; never print it |
| `src/TrStudio.Engine/Infrastructure/Install/HuggingFaceKey.cs:76` | `SaveAsync` | `vResponse.StatusCode` | 200; 401 or 403 gives "Hugging Face does not know this key. Nothing was saved." |
| `src/TrStudio.Engine/Infrastructure/Install/HuggingFaceKey.cs:97` | `SaveAsync` | `StoreName` | `HuggingFace`, reached only after Hugging Face answered |
| `src/TrStudio.Engine/Domain/RunPod/Pods/MoneyLimitStop.cs:31` | constructor | `Limit` | 3.00 when the setting is missing; 0 (off) when it is 0 |
| `src/TrStudio.Engine/Domain/RunPod/Pods/MoneyLimitStop.cs:40` | `Reached` | `aCost >= Limit` | true once the computer has cost the limit |
| `src/TrStudio.Engine/Domain/RunPod/Pods/MoneyLimitStop.cs:48` | `CheckAsync` | `PodId`, `objStoppedPod` | each computer is stopped once |
| `src/TrStudioUI/Pages/Admin/RunPodComputerCard.razor:183` | `PlanOverLimit` | `PlanCost`, `MoneyLimit` | true only when the limit is above 0 and below the cost |

**Calculations on this screen:** `RentedPlan.Minutes` (`RentedPlan.cs:34-35`) adds Start 2.0, Install 0.2, download time, the shot 6.5 and Stop 0.2, rounded up to a tenth; `DownloadMinutes` (`:28`) is GB × 1000 ÷ MB/s ÷ 60, with the slowest speed seen (`RunPodComputerEndpoints.cs:122`); `RentedPlan.Cost` (`:41`) is minutes × hourly price ÷ 60, rounded up to a cent.

- **Money-limit stop:** `RunPodComputerWatcher.cs:16` → `MoneyLimitStop.CheckAsync` (`MoneyLimitStop.cs:46`) → `RunPodComputerService.StopAsync` (`RunPodComputerService.cs:579`) → RunPod.

### Admin — Model Library (`/admin/models`)

![Model Library](screenshots/TrStudio/owner-admin-models.png) · [390 wide](screenshots/TrStudio/owner-admin-models-mobile.png)

Seen running on 24 Dec (Owner): it renders at 1280 and 390 wide; 85 controls checked. Phase 5 adds "Install video models" to the Destination card when a running rented computer is picked (`src/TrStudioUI/Pages/Admin/AdminModels.razor:278-282`): the GB still to come (`text-install-video-gb`, `:281`), then `btn-install-video-models` (H3, `:282`), `btn-install-wan-models` (`:283`), `btn-install-all-video-models` (`:285`) and `ready-to-install` (`:289`). The queue shows size and speed through `InstallQueueText.Size` (`:387`), a slow line in `text-install-error` (`:398`), `all-files-in` (`:344`) and `money-limit` (`:348`). A refusal from the H3 node check shows in `alert-no-helper` (`:297-300`).

**Call chain:** `AdminModels.razor:InstallVideoModelsAsync` (`:957`) → `POST /api/v1/admin/installs/video-models/{serverId}` (`SetupEndpoints.StartVideoModelsAsync`, `src/TrStudio.InProcess/Routes/SetupEndpoints.cs:196`) → `ModelInstallService.StartVideoModelsAsync` (`src/TrStudio.Engine/Infrastructure/Install/ModelInstallService.cs:158`) → `ServerModelInstaller.NoH3NodeReasonAsync` (`ServerModelInstaller.cs:523`) → `ModelInstallRepository.InsertAsync` (`:34`) → `ModelInstall`

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudioUI/Pages/Admin/AdminModels.razor:282` | button | `aModel` | null; no `model=` is sent and the server installs H3 |
| `src/TrStudio.Engine/Infrastructure/Install/ModelInstallService.cs:173` | `StartVideoModelsAsync` | `vReason` | null when the node answers; otherwise a 409 with the line (`SetupEndpoints.cs:204`) and nothing downloaded (REQ-FN-188) |
| `src/TrStudio.Engine/Infrastructure/Install/ServerModelInstaller.cs:537` | `NoH3NodeReasonAsync` | `vAnswer.ContainsKey(RentedVideoModels.H3Node)` | true gives null; false gives `NoH3NodeLine` (`:550`) |
| `src/TrStudio.Engine/Infrastructure/Install/ServerModelInstaller.cs:284` | poll loop | `vPace.BytesPerSecond` | the bytes of the last half minute ÷ its seconds; 0 when nothing comes |
| `src/TrStudio.Engine/Domain/Install/DownloadPace.cs:54` | `Add` | `BytesPerSecond` | under 2,000,000 counts as slow |
| `src/TrStudio.Engine/Infrastructure/Install/ServerModelInstaller.cs:299` | slow check | `vSlow` | "Slow download: … for over 2 minutes" after `SlowLimit` (`:26`) |
| `src/TrStudioUI/Pages/Admin/InstallQueueText.cs:24` | `Size` | `DownloadedBytes`, `TotalBytes` | "0.1 / 15.7 GB · 1% · 0.1 MB/s"; "Waiting · 15.7 GB" for a queued file |

**Calculations on this screen:** `DownloadPace.Add` (`DownloadPace.cs:34-59`) keeps the readings of the last 30 seconds (`:18`) and divides the bytes gained by the seconds; `InstallQueueText.Percent` (`:33-36`) is done ÷ total × 100, at most 100; `RentedVideoModels.GbOf` (`RentedVideoModels.cs:53`) adds the GB to one decimal; `InstallQueueText.Cost` (`:55-67`) adds at most one minute to the last cost read.

- **Queue:** `AdminModels.razor:LoadQueueAsync` (`:607`) → `GET /api/v1/admin/installs` (`SetupEndpoints.cs:63`) → `ModelInstallRepository.ListAsync` (`:63`) → `ModelInstall`.

## Cross-cutting flows

The other 28 routes in the code are not phase-5 screens. Most are mapped in [phase 3's guide](TrStudio-P3-DevGuide.md#screen-by-screen-code-map). No guide yet covers phase 4's screens (Episodes before phase 5, Gallery, Projects, Voice studio, Account, Model Sources, ComfyUI Import, Forgot password, and the `/dev/*` and `/not-found` pages).

Sign-in, start-up, the in-process route handler, the in-app job runner, key protection, joining clips and zoom are unchanged since phase 3: see [phase 3's Cross-cutting flows](TrStudio-P3-DevGuide.md#cross-cutting-flows).

### The shared local film path (REQ-UI-203, new in phase 5)

Cartoon reels and Episodes both use `Domain/Film`. A story becomes a plan (cast, places, props, sheets, shots), each shot is one ComfyUI job, and the clips are joined. Nothing waits for an approval between steps.

**Call chain:** `CartoonMaker.RunAsync` (`CartoonMaker.cs:322`) or `LocalEpisodeMaker.Film.cs:35` → `FilmPlanner.PrepareAsync` (`src/TrStudio.Engine/Domain/Film/FilmProduction.cs:67`) → `FilmPlanner.ResultAsync` (`FilmPlanner.cs:88`) → `FilmClips.Missing` (`Clips/FilmClips.cs:51`) → ComfyUI on the chosen server

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudio.Engine/Domain/Cartoons/CartoonMaker.cs:174` | `MakeAsync` | `vNotReady` | null before anything starts; otherwise one line naming the missing file or node |
| `src/TrStudio.Engine/Domain/Film/FilmProduction.cs:71` | `PrepareAsync` | `vSettings.Cartoon` | the creator's look choice, which wins over the story's own style (REQ-UI-204) |
| `src/TrStudio.Engine/Domain/Film/FilmPlanner.cs:88` | `ResultAsync` | `vShots` | 1 to N in story order |
| `src/TrStudio.Engine/Domain/Film/Clips/FilmClips.cs:68` | `Missing` | `vFiles` | empty list |

### Configuration, logging, errors

Rented tries come from the settings file key `Film:RentedTries` (2 at first, REQ-FN-187); the money limit for the rented computer is also a settings-file value (REQ-UI-209). Errors reach the screens as plain one-line notices; nothing is logged with a key in it.

## Known issues

- REQ-FN-185: Episodes never shows the line naming a missing ComfyUI file or the talking node. `EpisodeService.OptionsAsync` fills `ClipsNote` (`src/TrStudio.Engine/Domain/Episodes/EpisodeService.cs:206`) but no screen reads it (`Episodes.razor:1059`); the film choices just disappear (`:48`, `:189`). Logged; row set to Needs re-verify.
- REQ-UI-208: a file under 1 GB shows two units, e.g. "0.3 / 600 MB" (`src/TrStudioUI/Pages/Admin/InstallQueueText.cs:24-25`, `:99-103`). Logged on the row.
- REQ-UI-207 (layout): the Hugging Face key box sits under the RunPod key, not beside it (`RunPodComputerCard.razor:30-33`). Logged as `⚠ visual`.
- Install all video models is the public set and sends no Hugging Face key (`ModelInstallService.cs:172`, `:393-394`); its button says "no token" (`AdminModels.razor:284`). H3 and Wan do sign in.
- A money limit in the settings file that cannot be read turns the stop off silently, the same as 0 (`MoneyLimitStop.cs:31`); the screen then says "Money limit: off."
- `FilmSettingsCard.razor:46-55` catches only `HttpRequestException`; a bad answer (`JsonException`) is not caught.
- The comment at `ServerModelInstaller.cs:517` says 59 GB of H3 files; the list adds up to 61.7 GB (`RentedVideoModels.cs:20-23`).
- Not seen running: the Operator's and the Creator's views (read from the navigation code), and the three Episodes pickers that need a Local episode with a ready ComfyUI.
