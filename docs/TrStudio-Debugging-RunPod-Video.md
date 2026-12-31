# TrStudio: the rented-card way, read and stepped through in Visual Studio on Windows

For the owner, taking over code he did not write. Written 24 December 2026 from the code as it is on the Mac mini today (not yet committed). **The rented-card way is parked since 24 December 2026, by the owner's decision.** Nothing here asks for money: the walk below runs against a stand-in for the rented computer.

Line numbers (`l.N`) are today's and always stand next to a method name; trust the method name when a line has moved. Paths are under `src/` unless they start with `tests/`. Secrets are written `<runpod-key>`, `<hf-key>`, `<comfy-pw>`.

What was proved today, on the Windows laptop (192.168.1.12), from a copy of this Mac's working tree in a scratch folder (since deleted):

- `tests/TrStudio.TestHost` and `tests/unit/TrStudio.Tests.Unit` build with the laptop's .NET SDK 11.0.101: 0 errors. The Windows desktop app `src/TrStudio` builds too: 0 errors (it was not started).
- The rented-card unit tests: 131 passed, 0 failed, 1 skipped (`HighTierJobStartsAndStopsLiveRunPodWorker`, which needs a live RunPod key).
- The whole unit suite: 1147 passed, 11 failed, 25 skipped. None of the 11 is rented-card code: 9 need `ffmpeg` on the laptop, 1 expects `\n` line ends (`TheLanguageIsInTheFileNames`), 1 expects a `/` path (REQ-UI-153 export folder).
- The test host started on the laptop from the launch profile alone (`dotnet run --launch-profile RentedCardStandIn`): it listened on `http://localhost:5099` with the arguments `--TestHost:StandIn=true --TestHost:SignIn=unreachable`.
- The whole flow was clicked through against the test host running on the laptop: Start, Ready to install, Install (4 of 4), Wan files (11 of 11), the shot (clip on the timeline 13 s after Generate), Stop, Check account (Pods 0, Volumes 0), the money-limit stop. The pictures in section 5 are from that run.

## 1. The whole way on one page

The screens call the engine through an `HttpClient` named `TrStudioApi` whose handler runs the route in the same process (`TrStudio.InProcess/InProcessEngineHandler.cs`, `InProcessEngineHandler.SendAsync` l.46). Nothing goes over a socket between screen and engine. Route prefix: `/api/v1/admin/runpod/computer` (`ApiRoutes.RunPodComputer`, `TrStudio.Models/ApiRoutes.cs` l.46), install prefix `/api/v1/admin/installs`.

RunPod is called by REST only (no GraphQL in the pod path) at `RunPod:ApiAddress` (`https://api.runpod.io/v2`), header `Authorization: Bearer <runpod-key>`, all through `RunPodPodApi.SendAsync` (`TrStudio.Engine/Domain/RunPod/Pods/RunPodPodApi.cs` l.326). The rented ComfyUI is called at `RunPod:PortAddress` with `{pod}` and `{port}=8188` filled in (`https://<pod>-8188.proxy.runpod.net`); the header `Authorization: Bearer <comfy-pw>` is added by `ComfyPasswordHandler.SendAsync` (`TrStudio.Engine/Domain/Comfy/ComfyServerPasswords.cs` l.62), which is attached to every HttpClient in the process.

1. **RunPod & Ops opens** (`/admin/ops`). `RunPodComputerCard.OnAfterRenderAsync` (l.282) → `LoadAsync` → GET `.../runpod/computer` → `RunPodComputerService.GetOverviewAsync` (l.219) + `RunPodComputerEndpoints.FillAsync` (l.83). Network: GET `/billing/balance` (reads `balanceAmount`), GET `/account/limits` (`spendRate.current`), GET `/catalog/gpus?product=POD&cloud=SECURE&include=AVAILABILITY` (`id, name, memory, price.secure, availability`). The card then re-reads every 15 s with POST `.../refresh` while a computer runs.
2. **Start** (`btn-runpod-start`). `RunPodComputerCard.StartAsync` (l.356): POST `.../settings` `{"idleMinutes":15}`, then POST `.../start` `{"cardId":"<gpu id>"}` → `RunPodComputerService.StartAsync` (l.292). Checks: key saved, no open computer row, card offered (GET `/catalog/gpus` again), balance covers one hour (GET `/billing/balance`), month cap (`CapRefusalAsync` l.425). Template: GET `/catalog/templates?source=official&search=comfyui`, first whose name has "ComfyUI" and image has "comfyui"; on 403, `RunPod:FallbackImage`. **The rent:** `RunPodPodApi.CreatePodAsync` (l.231) → POST `/pods`:
   ```json
   { "name":"trstudio-comfyui-1224-1405", "image":"<template image>",
     "gpu":{"id":"<card id>","count":1,"minCudaVersion":"12.8"},
     "cloud":"SECURE", "disk":<ContainerDiskGb>, "ports":["8188/http"],
     "env":{"COMFYUI_PASSWORD":"<comfy-pw>","FILEBROWSER_PASSWORD":"<random>"},
     "startSsh":false, "startJupyter":false, "stopAt":"<now + max(idle,45) min>" }
   ```
   Back: `id, status, cost, gpu.id, startedAt, stopAt` (`RunPodPodApi.ToPod` l.407). The app then inserts a `RunPodComputer` row with the pod id and the sealed password (l.370-376). Money is spent from here on.
3. **Wait for ComfyUI** (no button). `RunPodComputerWatcher.ExecuteAsync` (l.32) every 20 s, and the card's 15 s refresh, both call `RunPodComputerService.RefreshAsync` (l.439): GET `/pods/{id}`; when `RUNNING`, `ProbeComfyAsync` (l.762) does GET `{comfy}/queue` (20 s). The first 2xx joins the computer to the ComfyUI server list: `ComfyServerStore.SaveRunPodAsync` (l.291), then `ComfyServerService.TestAsync` reads `/system_stats`, `/queue`, `/models`, `/models/{folder}` and keeps the file list in `ComfyServer.LastTestJson`. If the pod's `stopAt` drifts, PATCH `/pods/{id}` `{"stopAt":"..."}`.
4. **"Ready to install"** (a line, `data-testid="ready-to-install"`). `RentedLines.ShowsReadyToInstall` (`TrStudio.Models/Contracts/RentedLines.cs` l.44): state Running, ComfyUI answers, not installing, files in < files wanted. Counts from `RunPodComputerEndpoints.FillAsync` l.93-113.
5. **Install video models** (Model Library, `btn-install-video-models`). `AdminModels.InstallVideoModelsAsync` (l.955) → POST `/api/v1/admin/installs/video-models/{serverId}` → `SetupEndpoints.StartVideoModelsAsync` (`TrStudio.InProcess/Routes/SetupEndpoints.cs` l.196) → `ModelInstallService.StartVideoModelsAsync` (l.158): `RentedVideoModels.For("h3")` gives the 4 H3 files (61.7 GB); GET `{comfy}/object_info/MiniMaxH3ImageToVideo` checks the node exists; one `ModelInstall` row per file. The second button `btn-install-wan-models` adds `?model=wan` (6 Wan files + RealVisXL, 44.9 GB).
6. **Each file** (one at a time). `ModelInstallService.RunDownloadAsync` (l.368) → `ServerModelInstaller.RunOnRunPodAsync` (l.163). Every command is POST `/pods/{id}/exec` `{"command":[...],"timeoutSeconds":20,"env":{...}}` (`RunPodPodApi.ExecAsync` l.295): find the models folder; place `/tmp/trstudio/fetch.sh` (the script's text travels as a private value of the call); start `["sh","/tmp/trstudio/fetch.sh","<models>/<folder>","<file>","<url>"]` with the Hugging Face key as a private value of the call when a key is saved; then every 2 s a look command that answers `DONE <bytes>`, `RUN <bytes>` or `FAIL <log tail>`. No new bytes for 60 s: stop and start again, 5 times at most. On DONE, `ConfirmAsync` (l.499) does GET `{comfy}/models/{folder}` and needs the file name in the list.
7. **File rows** (Model Library queue). `AdminModels.LoadQueueAsync` (l.605) → GET `/api/v1/admin/installs`, again every 2 s (`FollowQueueAsync` l.743). "All files are in: N of N" when every wanted row is completed.
8. **The shot** (Video Studio, Image → Video, rented server, `generate-btn`). `VideoStudio.LoadRentedModelsAsync` (l.554) → GET `.../video-models/{serverId}` → `RentedVideoModels.Available`. `GenerateAsync` (l.954) → `GenerateRentedAsync` (l.1022) → POST `.../video` `{"serverId":"...","model":"h3","prompt":"...","spokenLine":"..."}` → `RunPodComputerEndpoints.MakeVideoAsync` (l.71) → `RentedClips.StartAsync` (`TrStudio.Engine/Domain/Comfy/RentedClips.cs` l.27) → `RentedVideoGraph.Create` (l.36) builds the workflow in code → `ComfyUiProvider.RunAsync` (l.363): GET `{comfy}/queue` until empty, then POST `{comfy}/prompt` with the workflow and a name for this caller ("trstudio-" and the job); back comes ComfyUI's number for the job, which every later look uses.
9. **Wait for the clip.** `ComfyUiProvider.WaitForRentedPromptAsync` (l.551) every 5 s: `ComfyApiClient.ProbeRentedPromptAsync` (l.295) GET `{comfy}/history/{prompt_id}` (reads `status.status_str`, `status.completed`, `outputs`), else GET `/queue`. Lost for 2 minutes = failed. **No overall time limit.** The screen asks GET `.../video/{runId}` every 3 s.
10. **Clip on disk.** `ComfyApiClient.DownloadAsync` (l.413) GET `{comfy}/view?filename=..&subfolder=..&type=output` → `ComfyAssetIo.SaveAsync` (l.77) writes `{assets root}/{userId}/comfyui/{jobId}-{assetId}.mp4` and a `GeneratedAsset` row. Video Studio adds it to the timeline.
11. **Stop** (`btn-runpod-stop`). `RunPodComputerCard.StopAsync` (l.385) → POST `.../stop` → `RunPodComputerService.StopAsync` (l.579) → `StopRowAsync` (l.706): GET `/pods/{id}`, then `RemovePodAsync` (l.727) → `RunPodPodApi.TerminateAsync` (l.281) DELETE `/pods/{id}` (404 counts as gone) → `EndAsync` (l.740) writes end time, cost (`CostOf` l.828 = price × hours, the app's own clock), clears the password, records spend.
12. **Check account** (`btn-runpod-check-account`). `RunPodComputerCard.CheckAccountAsync` (l.191) → GET `.../account` → `RunPodComputerService.CheckAccountAsync` (l.632): GET `/pods`, `/account/limits`, `/billing/balance`, `/network-volumes`, `/global-volumes`. Shown as "Balance · Pods · Volumes · Spend rate".
13. **Money-limit stop** (no button). `MoneyLimitStop.CheckAsync` (`TrStudio.Engine/Domain/RunPod/Pods/MoneyLimitStop.cs` l.46), called by the watcher every 20 s and by the refresh route every 15 s: when `CostSoFar >= Limit` (`RunPod:MoneyLimitDollars`, default 3.00) it calls `StopAsync` with the line "Money limit reached ($X): the rented computer was stopped."
14. **All files failed** (no button). `ModelInstallService.CheckAllFailedAsync` (l.454) → `AllFailedStop.AllFailed` (l.51): after `RunPod:AllFailedStopSeconds` (60) it stops the computer unless **Keep running** is pressed.

Cartoon reels sends its talking shots through the same `RentedClips.StartAsync` (step 8), from `CartoonMaker.MakeRentedAsync` (l.695), with a first picture drawn **on the local ComfyUI** first (`CartoonMaker.FirstPictureAsync` l.649) and uploaded with POST `{comfy}/upload/image` (`ComfyUiProvider.UploadPicturesAsync` l.463).

## 2. Set-up on the Windows laptop

What the laptop has (checked 24 Dec): Visual Studio Community 2026 18.12 with the ASP.NET and web workload and the .NET MAUI workload; .NET SDKs 9.0.321 and 11.0.101 (no 10.0 SDK, but 11.0 builds the `net10.0` projects, proved); .NET runtimes 8, 9, 10.0.16 and 11; the TrBlazeUI package feed with its sign-in in `%APPDATA%\NuGet\NuGet.Config`. **Nothing is missing for this walk.** Missing only for 9 unit tests outside this code: `ffmpeg`.

- **Step 1.** On the Mac mini: commit and push today's work. The laptop's copy (`C:\1MyCode\TrStudio`) is at 30 November and has none of this code.
- **Step 2.** On the laptop, in `C:\1MyCode\TrStudio`: `git pull`.
- **Step 3.** Open `TrStudio.slnx` in Visual Studio 2026.
- **Step 4.** In Solution Explorer, right-click `tests/TrStudio.TestHost` → **Set as Startup Project**.
- **Step 5.** In the green Start button's list, pick the profile **RentedCardStandIn** (`tests/TrStudio.TestHost/Properties/launchSettings.json`). It passes `--TestHost:StandIn=true --TestHost:SignIn=unreachable` and serves `http://localhost:5099`.
- **Step 6.** Put the breakpoints of section 3.
- **Step 7.** Press **F5**. The first build restores packages (about a minute). The browser opens `http://localhost:5099/test/walk`, which connects RunPod with a fake key, switches the stand-in on, signs you in as owner (`owner-walk`) and opens **RunPod & Ops**.
- **Step 8.** Walk: pick **NVIDIA RTX A5000**, **Start**, wait for "Ready to install" (about 15 s); **Model Library** → Destination **RunPod · NVIDIA RTX A5000** → **Install video models** (4 of 4), then **Only for a Wan shot: install the Wan files** (11 of 11: Video Studio needs it, see section 6); **Video Studio** → Image → Video → the RunPod server → **MiniMax H3** → type a prompt and a spoken line → **Generate**; back to **RunPod & Ops** → **Stop** → **Check account**.
- **Step 9.** The money-limit stop: **Start** again, wait for "Ready to install", then open `http://localhost:5099/test/walk?limit=0.0001` in the same tab. Within about 20 s the app stops the computer by itself. (A limit set before Start does not work: Start is held off when the limit is below the try's cost, picture 09a.)

What the test host is, and what you are and are not stepping through:

- It is the web host the browser tests use (`tests/TrStudio.TestHost/Program.cs`): the same `TrStudioUI` screens, the same in-process engine, the same SQLite store. Blazor Server, so the Razor code runs in this process too: breakpoints in `TrStudioUI`, `TrStudio.InProcess` and `TrStudio.Engine` all hit.
- **Database:** none to install. Each start makes a new folder `tests\.artifacts\testhost-data\<new id>\`; `EngineHost` creates and migrates the SQLite file there on start (`SqliteDatabaseMigrator.MigrateDatabase`, called from `EngineHost`, l.194). Each F5 is a fresh, empty library.
- **Settings:** no settings file to make. RunPod's port address, cards and image are read from `src/TrStudio/appsettings.template.json` (`TestHostSettings.AppSetting`); the rest is set in `Program.cs` (`ExtraSettings`, l.92-110).
- **The stand-in** is the one the browser tests use, not a second one. `TestRunPodPodApi` replaces `IRunPodPodApi` (registered in `Program.cs` l.81), so **`RunPodPodApi` is never called** and no request leaves the machine. `TestRentedComputer` answers the exec commands and serves a pretend ComfyUI at `/test/pod/{pod}/8188/...`; those ComfyUI calls are real HTTP through the real `ComfyApiClient`, `ComfyPasswordHandler` and `ComfyUiProvider`. To see what RunPod would have received, break in `TestRunPodPodApi.CreatePodAsync` and `TestRunPodPodApi.ExecAsync` (l.65) instead of `RunPodPodApi.SendAsync`.
- The one-click page is `tests/TrStudio.TestHost/Components/Pages/Walk.razor` (new today, test-only). It calls the host's own test endpoints `/test/seed/admin-registry`, `/test/rented-computer?on=true`, `/test/money-limit`, `/test/session`, the same ones the browser tests call.

**What cannot work on Windows, and what to do:**

- **The first picture of a cartoon or film shot is drawn on a local ComfyUI** (with the flux2-klein model), not on the rented computer. There is no ComfyUI on the laptop. Point the app on the laptop at the Mac mini's ComfyUI:
  - On the mini: start ComfyUI listening on the network, `python main.py --listen 0.0.0.0 --port 8188`, with the picture models in place. The mini is `192.168.1.24` today.
  - **Cartoon reels** uses the default ComfyUI server of the server list (`CartoonMaker.ServerAsync` l.315, never a RunPod one): in the app, **Hardware & Setup → ComfyUI servers → Add** `http://192.168.1.24:8188`, and make it the default.
  - **Film steps** (`Film:Comfy`) refuse anything but a loopback address: `FilmHttp.Local` throws "Film steps need a model on this computer. Use a loopback address." For those, open a tunnel on the laptop so the mini's ComfyUI appears as `localhost:8188`: `ssh -N -L 8188:localhost:8188 <your user>@192.168.1.24` (needs Remote Login switched on in the mini's sharing settings). The tunnel also works for Hardware & Setup (`http://localhost:8188`).
- **Export MP4** writes nothing on a build that is not the Mac (`MauiProgram.cs`, `#if MACCATALYST` around the export folder). The test host uses `NoClipExport` anyway.
- **The warning when the app is closed with a computer running** is Mac only (`src/TrStudio/Platforms/MacCatalyst/RunPodCloseWarning.cs`).

**A real paid run from Windows later (not done today):**

- The test host cannot rent: `TestRunPodPodApi` refuses `CreatePodAsync` unless the stand-in is on, and `RunPod:ApiAddress` is a closed port. A real run is the desktop app `src/TrStudio` (profile **Windows Machine**). It builds on Windows (proved today) but was not started there; "builds and runs on Windows" is still a deferred row (REQ-FN-102).
- It needs `src/TrStudio/appmanager.local.json` (sign-in settings, git-ignored; the template stands beside it) and the settings file `src/TrStudio/appsettings.json` (git-ignored, put into the build) for `RunPod:MoneyLimitDollars` and the rest.
- The RunPod key and the Hugging Face key go in through the app's own screen: **RunPod & Ops → ComfyUI computer on RunPod** → the key box and **Connect**; the **Hugging Face key** box and **Save**. Both are kept in the SQLite table `ProviderKey` (rows `RunPod` and `HuggingFace`), sealed with AES-GCM by `AesGcmKeyStore`; the AES key lives in MAUI SecureStorage (`SecureStorageKeyProtector`, name `trstudio.keystore.unlock.v1`): the Keychain on the Mac, DPAPI for the signed-in Windows user on Windows. A key saved on the Mac does not travel: on Windows it is typed again.

## 3. The breakpoints, in the order you hit them

Put a condition on the first one (`aRequest.RequestUri.AbsolutePath.Contains("runpod") || aRequest.RequestUri.AbsolutePath.Contains("installs")`): the screens poll every 2 to 15 s.

| # | File | Class.Method (line today) | Look at | Next stop |
|---|---|---|---|---|
| 0 | `TrStudio.InProcess/InProcessEngineHandler.cs` | `InProcessEngineHandler.SendAsync` (l.46) | `aRequest.Method`, `aRequest.RequestUri`; in `AnswerAsync` the matched route | catches every screen call |
| 1 | `TrStudioUI/Pages/Admin/RunPodComputerCard.razor` | `StartAsync` (l.356) | `objCardId`, `PlanOverLimit` | 2 |
| 2 | `TrStudio.Engine/Domain/RunPod/Pods/RunPodComputerService.cs` | `StartAsync` (l.292); stop again at l.340 (template) and l.368 (the rent) | `vGpu`, `vBalance`, `vTemplate.Image`, `vCreate` (its `Env` holds the ComfyUI password: do not show it while sharing), `vPod.Id` | 3 |
| 3 | `tests/TrStudio.TestHost/TestRunPodPodApi.cs` (stand-in) / `Domain/RunPod/Pods/RunPodPodApi.cs` (real run only) | `CreatePodAsync`; real run: `RunPodPodApi.SendAsync` (l.326), every call to RunPod | `aCreate`; real: `aMethod`, `aPath`, `vResponse.StatusCode` | 4 |
| 4 | `TrStudio.Engine/Domain/RunPod/Pods/RunPodComputerWatcher.cs` | `ExecuteAsync` (l.42) | `vComputer` | 5 |
| 5 | `RunPodComputerService.cs` | `RefreshAsync` (l.439); l.479 address, l.485 join | `vPod.Status`, `vAddress`, `vAnswers`, `vRow.ServerId` | 6 |
| 6 | `RunPodComputerService.cs` | `ProbeComfyAsync` (l.762) | `aAddress`, `vQueue.StatusCode` (401 = password not added) | 7 |
| 7 | `TrStudio.Engine/Domain/Comfy/ComfyServerPasswords.cs` | `ComfyPasswordHandler.SendAsync` (l.62) | `aRequest.RequestUri`, whether a password was found | 8 |
| 8 | `TrStudio.Engine/Infrastructure/ComfyServers/ComfyServerStore.cs` | `SaveRunPodAsync` (l.291); **fault 1 repaired today: l.316**, the DELETE of the last computer's file rows | `vExisting.RunPodPodId`, `aPodId`, `vServerId` | 9 |
| 9 | `TrStudio.InProcess/Routes/RunPodComputerEndpoints.cs` | `FillAsync` (l.83); **fault 1, the count: l.97 and l.108** | `vServer.LastTestedUtc`, `vWanted`, `vIn`, `aSpeed.Mbps` | 10 |
| 10 | `TrStudio.Models/Contracts/RentedLines.cs` | `ShowsReadyToInstall` (l.44) | `aComputer.State`, `aFilesIn`, `aFilesTotal` | 11 |
| 11 | `TrStudioUI/Pages/Admin/AdminModels.razor` | `InstallVideoModelsAsync` (l.955) | `aModel` (null = H3, "wan"), `vProblem` | 12 |
| 12 | `TrStudio.Engine/Infrastructure/Install/ModelInstallService.cs` | `StartVideoModelsAsync` (l.158); **fault 2 repaired today: l.170** `RentedVideoModels.For(aModel)` | `aModel`, `vFiles.Count` (4 for H3, 7 for Wan), `vReason` | 13 |
| 13 | `ModelInstallService.cs` | `RunDownloadAsync` (l.368) | `vItem.FileName`, `vItem.TotalBytes`, whether a key was found (do not show it) | 14 |
| 14 | `TrStudio.Engine/Infrastructure/Install/ServerModelInstaller.cs` | `RunOnRunPodAsync` (l.163); l.174 find folder, l.206 start | `vModels`, the look's `Stdout`, `vStart.ExitCode` | 15 |
| 15 | `tests/TrStudio.TestHost/TestRentedComputer.cs` (stand-in) | `Exec` (l.68) | `aCommand`: the exact command RunPod would run | 16 |
| 16 | `ServerModelInstaller.cs` | `RunOnRunPodAsync` loop: l.238 (reads DONE/RUN/FAIL), l.281 (stall restart) | `vBytes`, `vLastBytes`, `vMovedAt`, `vRestarts` | 17 |
| 17 | `ServerModelInstaller.cs` | `ConfirmAsync` (l.499) | `aFolder`, `vListed` | 18 |
| 18 | `TrStudioUI/Pages/Video/VideoStudio.razor` | `LoadRentedModelsAsync` (l.554), then `GenerateRentedAsync` (l.1022) | `vModels` (empty after H3 only, section 6), `vRequest` | 19 |
| 19 | `TrStudio.Engine/Domain/Comfy/RentedClips.cs` | `StartAsync` (l.27) | `vServer.Address`, `vServer.RunPodPodId`, `aShot` | 20 |
| 20 | `TrStudio.Engine/Domain/Comfy/RentedVideoGraph.cs` | `Create` (l.36); l.70 the H3 prompt text | `vSpeech`, `vGraph` | 21 |
| 21 | `TrStudio.Engine/Providers/ComfyUiProvider.cs` | `RunAsync` (l.363); l.391 POST `/prompt` | `aExecution.Server`, `aExecution.PromptId` | 22 |
| 22 | `ComfyUiProvider.cs` | `WaitForRentedPromptAsync` (l.551) | `vProbe.Active`, `vProbe.End`, `vLastSeen` | 23 |
| 23 | `TrStudio.Engine/Domain/Comfy/ComfyAssetIo.cs` | `SaveAsync` (l.77) | `vPath` (where the clip lands) | 24 |
| 24 | `RunPodComputerCard.razor` | `StopAsync` (l.385) | `vResult` | 25 |
| 25 | `RunPodComputerService.cs` | `StopRowAsync` (l.706) → `RemovePodAsync` (l.727) → `EndAsync` (l.740) | `vGone`, `vEnd`, `vCost` | 26 |
| 26 | `RunPodComputerService.cs` | `CheckAccountAsync` (l.632) | `vCheck.Pods`, `vCheck.Volumes`, `vCheck.Balance` | 27 |
| 27 | `RunPodComputerCard.razor` | **fault 3 repaired today:** `PlanOverLimit` (l.183), used by Start's `Disabled` (l.102) | `PlanPrice`, `PlanCost`, `objOverview.MoneyLimit` | 28 |
| 28 | `TrStudio.Models/Contracts/RentedPlan.cs` | `Minutes` (l.34), `Cost` (l.41), `OverLimit` (l.47) | `aGb`, `aMbps` (from `DownloadSpeedFloor`, `RunPod:SlowestDownloadMBps`) | 29 |
| 29 | `TrStudio.Engine/Domain/RunPod/Pods/MoneyLimitStop.cs` | **the money stop:** `CheckAsync` (l.46) | `aComputer.CostSoFar`, `Limit`, `objStoppedPod` | 30 (only after all files fail) |
| 30 | `TrStudio.Engine/Domain/RunPod/Pods/AllFailedStop.cs` | `AllFailed` (l.51), `StopLaterAsync` (l.93) | `Seconds`, `Kept`, `StopsAtUtc` | end |

The three faults repaired today (24 Dec), each with its stop above: (1) a new computer showed the last computer's "All files are in: 11 of 11" (stops 8, 9); (2) Install fetched all 11 files, about 117 GB, instead of the 4 H3 files (stop 12); (3) nothing showed the minutes and dollars before Start, and Start was not held when the limit was below the cost (stops 27, 28).

## 4. What is a script, what is hard-coded, what is a setting

**Nothing of TrStudio's own is installed on the rented computer.** Every command is C# text sent through RunPod's exec call. To change any of it: edit the C# and rebuild. There is no workflow file either.

| Kind | What | Where | How it reaches the rented computer / how it is used | How to change it |
|---|---|---|---|---|
| Script | Find the ComfyUI models folder (`find / -maxdepth 5 ... main.py`) | `ServerModelInstaller.RunOnRunPodAsync` l.174, inline | POST `/pods/{id}/exec`, `["sh","-c",...]`, 25 s | edit C#, rebuild |
| Script | Place the fetch script | `ServerModelInstaller.PlaceCommand` l.400 | exec; the script text travels in env `TRSTUDIO_FETCH_SCRIPT` (an argument may hold at most 4,096 characters; env 16,384); placed once per pod per app run (`objPlaced`) | edit C#, rebuild |
| Script | The fetch script `/tmp/trstudio/fetch.sh <dir> <name> <url>`: HEAD for size; under 64 MiB one `curl -C -`; otherwise 8 ranged parts, joined; 6 tries; the key reaches curl on stdin (`curl -K -`) | `ServerModelInstaller.FetchScript` l.346-397 (constant) | started by `StartCommand` l.411; key in env `TRSTUDIO_HF_KEY` (`StartEnv` l.416) | edit C#, rebuild. `Streams` (8) and `OneStreamBelow` (64 MiB) in C# change nothing: the script has its own `8` and `67108864` |
| Script | Look (`DONE`/`RUN`/`FAIL`) every 2 s | `RunOnRunPodAsync`, local `vLookScript` l.190 | exec, 20 s | edit C#, rebuild |
| Script | Stop the download (`pkill`) | `RunOnRunPodAsync`, local `vStopScript` l.191 | exec on stall, give-up, pause, cancel | edit C#, rebuild |
| Image | RunPod's official "comfyui" template; on 403 `runpod/comfyui:4.0.0-comfyuiv0.45.0-cuda12.8` with a 50 GB disk | `RunPodComputerService.StartAsync` l.340-341; setting `RunPod:FallbackImage` | POST `/pods` `image` | template: hard-coded search `comfyui` and name filter "ComfyUI"; fallback: settings file |
| Workflow | H3 and Wan workflows, built in code; **no JSON file exists** | `RentedVideoGraph.Create` l.36-138 | POST `{comfy}/prompt` | edit C#, rebuild |
| Workflow, filled in | Prompt → node 2 (with a fixed "Live action film still..." prefix) and H3 node 14; spoken line → H3 node 14 only; seed `Random.Shared` (l.48), not yours; first picture → node 40 `LoadImage` (cartoon shots only), else drawn on the pod by nodes 1-6 (RealVisXL, 1024×576, 24 steps) | `RentedVideoGraph.Create` l.48-75 | | |
| Hard-coded | The 11 file names, Hugging Face addresses and sizes (H3: fl2va 40.2, qwen3vl 15.7, video VAE 5.2, audio VAE 0.6 GB; Wan: 2 × 14.3, umt5 6.7, VAE 0.3, 2 LoRA 1.2; RealVisXL 6.9) | `TrStudio.Models/Contracts/RentedVideoModels.cs` | | should be a settings or JSON file |
| Hard-coded | H3 1024×576, 243 frames, 20 steps, fps 24; Wan 1280×720, 81 frames, 4 steps, fps 16; cartoon shot 576×1024 | `RentedVideoGraph.Create`; `CartoonMaker.RentedJob` | | should be settings |
| Hard-coded | Port 8188; pod name `trstudio-comfyui`; `cloud: SECURE`; disk rule (80 GB card → max(200, base+150), else base+30); first self-stop ≥ 45 min; balance must cover 1 hour | `RunPodComputerService.ComfyPort`, `PodNamePrefix`, `ContainerDiskGb`, `StartAsync`; `RunPodPodApi.CreatePodAsync` | | |
| Hard-coded | Timings: watcher 20 s (static `Interval`), card refresh 15 s, ComfyUI probe 20 s, progress 2 s, stall 60 s, 5 restarts, 15 failed looks, shot poll 5 s, job lost after 2 min, **no overall shot limit**, RunPod HTTP 60 s, 429 retried 3 × (cap 60 s), exec 1-25 s | `RunPodComputerWatcher`, `RunPodComputerCard` (l.293), `ServerModelInstaller` (`PollInterval`, `StallLimit`, `StallRestarts`, `LookFailuresAllowed`), `ComfyUiProvider.WaitForRentedPromptAsync`, `RunPodModule.AddRunPodModule`, `RunPodPodApi.SendAsync` | | |
| Hard-coded | The plan's minutes: Start 2.0, Install 0.2, shot 6.5, Stop 0.2 | `RentedPlan.StartMinutes`, `InstallMinutes`, `ShotMinutes`, `StopMinutes` | | measured once each; should be settings |
| Setting | `RunPod:ApiAddress` = `https://api.runpod.io/v2` | `RunPodOptions.FromConfiguration`; a `ProviderKey.BaseUrl` row overrides it (`DesktopProviderSettings.RefreshAsync` l.86) | | `src/TrStudio/appsettings.template.json`, overridden by `appsettings.json` |
| Setting | `RunPod:PortAddress` = `https://{pod}-{port}.proxy.runpod.net` | `RunPodComputerService.ReadSettingsAsync` (the database row first) | | same file |
| Setting | `RunPod:FallbackCards` (6 cards), `RunPod:FallbackImage` | `RunPodComputerService.ReadFallbackAsync` | used only when the key may not read the catalog | same file |
| Setting | `RunPod:MoneyLimitDollars` = 3.00 (0 or unreadable = **off, with no warning**) | `MoneyLimitStop` constructor | | same file |
| Setting | `RunPod:AllFailedStopSeconds` = 60 | `AllFailedStop` constructor | | same file |
| Setting | `RunPod:SlowestDownloadMBps` = 120 (lowered in memory when slower is seen; never written back) | `DownloadSpeedFloor` constructor; `RunPodComputerEndpoints.FillAsync` l.116 | | same file, by hand |
| Setting | `Film:RentedTries` = 2 | `CartoonMaker.MakeScenesAsync` l.506 | | same file |
| Setting | `RunPod:IdleMinutes` = 15 | `RunPodComputerService.ReadSettingsAsync` | | **database only** (`AppSetting` table), from the idle box on RunPod & Ops |
| Setting, dead | `RunPod:BaseUrl`, `RunPod:AutoIdleStop`, `RunPod:IdleTimeoutSeconds` | `RunPodOptions.FromConfiguration` | | cannot be set from the desktop app: `DesktopSettings.RunPodKeys` lets only 7 RunPod keys through; `IdleTimeoutSeconds` is used nowhere |

How settings reach the engine in the desktop app: `DesktopSettings.Load()` reads the template and then `appsettings.json`, both put into the build, keeps only the keys in its whitelist (`DesktopSettings.RunPodKeys` and the Film keys), and hands them to the engine in memory (`EngineHost`, `AddInMemoryCollection`). **A new RunPod setting that is not added to that whitelist does nothing, silently.**

## 5. Screen by screen

All pictures are from the test host running on the Windows laptop against the stand-in, unless marked "Mac".

### RunPod & Ops (`/admin/ops`), the card "ComfyUI computer on RunPod"

![Before Start](screenshots/RentedCard-24-Dec/01-ops-before-start.png)

| Button / line | test id | Calls |
|---|---|---|
| Key box + **Connect** | `btn-runpod-key-save` | POST `.../runpod/computer/connect` → `ProviderSetupService.ConnectAsync("runpod")` |
| **Check account** | `btn-runpod-check-account` | `CheckAccountAsync` (l.191) → GET `.../account` → `RunPodComputerService.CheckAccountAsync` (l.632) |
| Hugging Face key + **Save** | `btn-huggingface-key-save` | `SaveHfKeyAsync` (l.247) → POST `.../huggingface-key` → `HuggingFaceKey.SaveAsync` (checks it at `huggingface.co/api/whoami-v2`, then stores it) |
| Graphics card list | `select-runpod-card` | cards from GET `.../runpod/computer` (`GetOverviewAsync`) |
| Stop when idle for (minutes) | `input-runpod-idle-minutes` | saved by Start: POST `.../settings` |
| **Start** | `btn-runpod-start` | `StartAsync` (l.356) → POST `.../start` → `RunPodComputerService.StartAsync` (l.292); disabled by `PlanOverLimit` |
| The plan line | `text-runpod-plan` | `RentedPlan.Line`, worked out in the Razor (l.179-183) |
| Money limit line | `text-runpod-money-limit` | `objOverview.MoneyLimit`, from `RunPod:MoneyLimitDollars` |
| **Stop** | `btn-runpod-stop` | `StopAsync` (l.385) → POST `.../stop` → `RunPodComputerService.StopAsync` (l.579) |

The upper half of the same page ("RunPod control", **Start endpoint**, **Stop**, "scaled to zero") is the **older serverless way** (`RunPodOps`, `RunPodProvider`): a different RunPod product, not used by the rented-card way. Its **Stop** has the same test id `btn-stop` as the computer's Stop in RunPod control.

![Running, Ready to install](screenshots/RentedCard-24-Dec/02-ops-ready-to-install.png)

![Stopped, account checked](screenshots/RentedCard-24-Dec/08-ops-stopped-checked.png)

![The app stopped the computer at the money limit](screenshots/RentedCard-24-Dec/09-ops-money-limit-stop.png)

Mac: a limit below the try's cost holds Start off, with the plan said in red.

![Start held off](screenshots/RentedCard-24-Dec/09a-ops-start-held-off.png)

### Model Library (`/admin/models`)

![Before install](screenshots/RentedCard-24-Dec/03-models-before-install.png)

| Button / line | test id | Calls |
|---|---|---|
| Destination, ComfyUI server | `select-install-server` | `OnServerPicked` (l.943); the two buttons show only for a RunPod server |
| **Install video models** | `btn-install-video-models` | `InstallVideoModelsAsync(null)` (l.955) → POST `/api/v1/admin/installs/video-models/{serverId}` → `ModelInstallService.StartVideoModelsAsync` ("h3", 4 files) |
| **Only for a Wan shot: install the Wan files** | `btn-install-wan-models` | the same with `?model=wan` (6 Wan files + RealVisXL) |
| "N files, biggest first · X GB will come" | `text-install-video-gb` | `H3GbToCome` (l.652) |
| Install queue rows | | `LoadQueueAsync` (l.605) → GET `/api/v1/admin/installs`, every 2 s (`FollowQueueAsync` l.743) |
| "All files are in" | `all-files-in` | `AllFilesInCount` (l.655), from the queue rows only (the card on RunPod & Ops counts differently, in `FillAsync`) |
| **Stop** / **Keep running** (after every file failed) | `btn-all-failed-stop`, `btn-keep-running` | `StopRentedAsync` (l.675) / `KeepRentedAsync` (l.697) → POST `.../keep-running` → `AllFailedStop.KeepRunning` |

![Installing](screenshots/RentedCard-24-Dec/04-models-installing.png)

![The 4 H3 files in](screenshots/RentedCard-24-Dec/05-models-all-files-in.png)

![All 11 files in](screenshots/RentedCard-24-Dec/05b-models-wan-files-in.png)

### Video Studio (`/video`), Image → Video, the screen that sends a single shot

![Before Generate](screenshots/RentedCard-24-Dec/06-video-before-generate.png)

| Button / box | test id | Calls |
|---|---|---|
| ComfyUI server | `select-comfy-server` | `OnServerPickedAsync` (l.532) → `LoadRentedModelsAsync` (l.554) → GET `.../video-models/{serverId}` → `RentedVideoModels.Available` |
| Model | `field-video-model` | offers only models whose files are all on that computer |
| Prompt / Spoken line | `rented-video-prompt`, `rented-spoken-line` | go into `RentedVideoRequest` |
| **Generate** | `generate-btn` | `GenerateAsync` (l.954) → `GenerateRentedAsync` (l.1022) → POST `.../video` → `RunPodComputerEndpoints.MakeVideoAsync` → `RentedClips.StartAsync` |
| **Export MP4** | `btn-export-mp4` | `ExportAsync` → `IClipExport.SaveAsync` (does nothing in the test host and on Windows) |

![Clip on the timeline](screenshots/RentedCard-24-Dec/07-video-clip.png)

Mac: after **Install video models** alone (H3 only), the rented computer offers **No model available** (see section 6).

![H3 only: no model](screenshots/RentedCard-24-Dec/06a-video-h3-only-no-model.png)

### Cartoon reels (`/cartoon-reels`), the screen that sends a reel's talking shots

Mac picture. **Shots made on** (`cartoon-shots-on`) chooses *This Mac* or *Rented computer · MiniMax H3 with voice*; **Make cartoon** (`cartoon-make`) → `MakeAsync` (l.389) → POST `/api/v1/cartoon-reels` with `Rented: true` → `CartoonEndpoints.MakeAsync` → `CartoonMaker.MakeAsync` (l.120). The first pictures are drawn on the local ComfyUI (`FirstPictureAsync` l.649); each talking shot then goes to the rented computer through `CartoonMaker.MakeRentedAsync` (l.695) → `RentedClips.StartAsync`, `Film:RentedTries` times at most. With no running computer holding the H3 files, it makes the pictures only and leaves the scenes waiting. A whole cartoon was not walked against the stand-in today: it needs a local ComfyUI for the first pictures.

![Cartoon reels](screenshots/RentedCard-24-Dec/10-cartoon-reels-rented.png)

## 6. An honest reading of this code

**Counted, not guessed** (24 Dec, `wc -l` and a grep for type declarations):

- 31 files touch the rented-card way: 9,370 lines, 60 classes, records and interfaces (Engine 18 files, 5,147 lines; InProcess 2, 441; Models 4, 391; UI 5, 3,223; desktop 2, 168). Six of them are only partly about it (`ModelInstallService`, `ComfyServerStore`, `ComfyApiClient`, `ComfyUiProvider`, `AdminModels.razor`, `VideoStudio.razor`). **The files that are wholly rented-card code: 4,432 lines.** The older serverless code beside it: another 602 lines.
- Unit tests aimed at this code: about 110 tests in 18 files (`tests/unit/TrStudio.Tests.Unit/RunPod/` 46 in 5 files, `ComfyServers/` 38 in 8, `Cartoons/CartoonRented*` 12 in 2, three bUnit page tests 14). The filter used on Windows today (names with RunPod, Rented, ModelInstall, ServerModelInstaller, HuggingFace, MoneyLimit, InstallFaults) matched 132, serverless tests included: 131 passed, 1 skipped.
- **Named in no test at all:** `RunPodComputerWatcher`, `RunPodModule` (the wiring), `RunPodComputerEndpoints` (the routes, including `FillAsync`, which holds counting logic), `RunPodCommandHost`, `RunPodCloseWarning`, `RunPodHttpClient`. `RunPodComputerCard.razor` is rendered only inside `AdminOps` page tests.
- **The shell scripts are tested as text, never run.** Tests assert the command arrays and that certain strings are present; no test runs `fetch.sh`, the look or the stop under `sh`.
- Browser tests against the stand-in: `tests/verify/p6-rented-computer.spec.ts` 10, `p5-rented-downloads.spec.ts` 2. Integration tests: none.

**What is sound:**

- One place talks to RunPod (`RunPodPodApi.SendAsync`) and one place adds the ComfyUI password (`ComfyPasswordHandler`): a breakpoint each sees everything.
- The computer's row is written right after the rent and before anything else, so Stop can always find a pod the app rented (`StartAsync` l.370-376).
- The keys never travel on a command line: the RunPod key is a header; the Hugging Face key goes in exec env and reaches curl on stdin; error texts have env values replaced by "(hidden)" (`RunPodPodApi.ExecAsync` l.312-317).
- RunPod's own `stopAt` is set at create and kept up to date, so a computer stops even if TrStudio is closed.
- The stand-in is honest about what it replaces: only `IRunPodPodApi`. Everything above it runs as in the app.

**What is tangled, duplicated, dead or weak:**

- **Two RunPod ways in one code base.** The serverless way (`IRunPodClient`, `RunPodHttpClient`, `RunPodOps`, `RunPodProvider`, 602 lines) is still registered, mapped and drawn on RunPod & Ops, though no shipped model uses it. It shares `RunPodOptions` with the pod way, which has two ideas of "configured" (`IsConfigured`, `ComputersConfigured`), and `DesktopProviderSettings.RefreshAsync` copies the pod address into the serverless `BaseUrl`.
- **Long methods that do several jobs:** `ServerModelInstaller.RunOnRunPodAsync` 158 lines (four local functions, shell text built inline), `RunPodCommandHost.ProofAsync` about 160, `RunPodComputerService.StartAsync` 114, `RunPodComputerService.RefreshAsync` 108 (probe, join, stop-at, idle stop and cap stop in one), `RentedVideoGraph.Create` 103.
- **Logic in the wrong layer:** the plan and "Start held off" live only in the Razor (`RunPodComputerCard.PlanOverLimit`); **the engine's `StartAsync` never checks the plan or the money limit**, so POST `.../start` or `RunPodCommandHost --runpod-proof` starts regardless. `RunPodComputerEndpoints.FillAsync` (a route file) counts files and changes `DownloadSpeedFloor` inside a GET. "All files are in" is counted two ways on two screens (`FillAsync` and `AdminModels.AllFilesInCount`).
- **A second orchestrator:** `RunPodCommandHost.ProofAsync` re-does start → install → shot → stop by itself, skipping the install queue, `AllFailedStop`, the plan and the money check. Untested.
- **Hidden state:** a process-wide static password map (`ComfyServerPasswords`) plus an `AsyncLocal` (`ComfyServerScope`) decide which ComfyUI a call reaches and with which password. When a call goes to the wrong ComfyUI or gets 401, look there. `ComfyRunGate.Shared` lets one ComfyUI job run at a time in the whole process, local and rented together. `ServerModelInstaller.objPlaced` is never cleared.
- **Money logic with holes:** `MoneyLimitStop.CheckAsync` marks the pod as stopped *before* calling Stop and ignores the answer, so if RunPod does not confirm, it never tries that pod again (RunPod's `stopAt` is then the only stop). A limit that does not parse turns the stop off with no warning. `CostSoFar` is the app's own clock × list price, not RunPod's bill (24 Dec: app $0.56, balance $0.51). `AllFailedStop` is one object for the process, not tied to a pod. `RefreshAsync` has two callers (watcher 20 s, card 15 s) and no lock.
- **No overall time limit on a rented shot** (`WaitForRentedPromptAsync`): a job ComfyUI keeps listing bills until the idle stop or the money limit, and every poll renews the idle timer.
- **Duplicated:** AES-GCM seal/unseal three times (`AesGcmKeyStore`, `ComfyServerStore`, `RunPodComputerService`); dollar formatting three times; the same `video-models` and Phase 3 routes mapped in both `TrStudioApi` and `TrStudio.InProcess`; RunPod setting names spelled in four places.
- **Dead:** `ServerModelInstaller.Streams` and `OneStreamBelow`; `RunPodOptions.IdleTimeoutSeconds`; the three RunPod settings the whitelist cannot pass.
- **Strings for states:** "Running", "Stopped", "Starting", "h3", "wan", "completed" as plain text across Engine, Models and UI.

**Faults still open:**

- **Video Studio offers no model after "Install video models" alone.** Since today's change (REQ-UI-208) that button brings the 4 H3 files only, but `RentedVideoModels.Available` returns nothing unless the RealVisXL picture file is also there, because Video Studio draws its first frame on the rented computer. The Wan button brings it. Cartoon reels is not affected (it checks `HasH3`). Picture 06a. Also: under the empty Model box the hint text is drawn cut in half.
- **The spoken words standing twice in the H3 prompt.** By code they go in once: Video Studio's template at `RentedVideoGraph.Create` l.70; for a cartoon shot, l.73-74 puts the action (`CartoonPrompt.Shot`) and then the speech (`CartoonPrompt.Spoken`). They stand twice when the story's action text already quotes the words (reel 06 does), or when the owner types them into Video Studio's Prompt box too. Nothing strips them. What H3 then does was never seen: no clip was made.
- **The old web API project (`src/TrStudioApi`) does not start:** `DesktopProviderSettings` is not registered there. It is out of the solution build.
- **REQ-UI-193's browser test** (`p6-rented-computer.spec.ts`, Video Studio lists the rented computer's models) fails when it runs after the Cartoon reels tests on the same test host: that spec leaves another ComfyUI server as the default, and the test then finds 4 clips where it expects 2. On a fresh host it passes (8 of 8 on 23 Dec; 12 of 12 on 24 Dec). The test depends on the order; it was never made independent. Separately, the verifier cannot sign in on the test host, so REQ-UI-208, REQ-UI-209 and REQ-FN-171 stay "Needs re-verify" although their tests pass.
- The H3 node takes no voice sample: the voices are H3's own, not the family's.

**Five changes that would make it simpler** (none made today):

1. **Delete the serverless way.** Remove `IRunPodClient.cs`, `RunPodHttpClient.cs`, `RunPodOps.cs`, `Providers/RunPodProvider.cs`, `IRunPodOps.cs`, their registrations in `DependencyInjection/RunPodModule.cs`, the route in `TrStudio.InProcess/Routes/Phase3Endpoints.cs`, the "RunPod control" half of `AdminOps.razor`, the serverless half of `RunPodOptions.cs`, and their tests (`RunPodOpsTests`, `RunPodProviderTests`).
2. **Move the money rules into the engine.** `RunPodComputerService.StartAsync` refuses when `RentedPlan.OverLimit` is true; `MoneyLimitStop.CheckAsync` marks the pod only after a confirmed stop; `RunPodComputerCard.razor` only shows the refusal. Files: `RunPodComputerService.cs`, `MoneyLimitStop.cs`, `RentedPlan.cs`, `RunPodComputerCard.razor`, `RunPodCommandHost.cs`.
3. **Make the scripts real files and test them.** Put `fetch.sh`, the look and the stop as embedded `.sh` resources next to `ServerModelInstaller.cs`, delete the dead `Streams`/`OneStreamBelow` or pass them in, and add one test that runs the scripts under `sh` against a local folder. Files: `ServerModelInstaller.cs`, a new `Scripts/` folder, `ServerModelInstallerTests.cs`.
4. **Put the model list and the workflow in a JSON file.** Move the 11 files, sizes, addresses and the shot sizes/steps out of `RentedVideoModels.cs` and `RentedVideoGraph.cs` into one JSON file read at start, and fix `Available` so H3 does not need the picture model when a first picture is given. Files: `RentedVideoModels.cs`, `RentedVideoGraph.cs`, `RunPodComputerEndpoints.cs` (`FillAsync`), `AdminModels.razor`.
5. **Split `RunPodComputerService` (878 lines) and `RunOnRunPodAsync`.** One class for start/stop/account, one for the refresh loop (with one lock and one caller: the watcher), one for the download loop; move the counting out of `RunPodComputerEndpoints.FillAsync` into the engine; replace `RunPodCommandHost.ProofAsync` by calls to the same services. Files: `RunPodComputerService.cs`, `RunPodComputerWatcher.cs`, `ServerModelInstaller.cs`, `RunPodComputerEndpoints.cs`, `RunPodCommandHost.cs`.

## 7. The history in ten lines

| When | What happened | Cost | Why no clip |
|---|---|---|---|
| 22 Dec, 09:10–12:00 | Model test on the RTX PRO 6000, four rentals | $3.54 (balance) | One H3 clip and no Wan clip: a picture model stalled, a Wan run outlasted the app's wait. Not a reel shot. |
| 23 Dec, 00:48–01:35 | Video Studio by clicks | $1.68 (balance) | Two clips were made (H3 10.1 s, Wan 5.1 s). The last clips the rented card made. |
| Try 1, 23 Dec 18:11–20:10 | Reel 06, two computers | $1.09 | Hugging Face downloads at 0.1–0.5 MB/s without a key; stopped. |
| Try 2, 23 Dec 22:09–22:37 | Reel 06, one shot, with the key | $0.45 (balance) | Every download refused (HTTP 422): the 870-character key made the command argument longer than RunPod's 4,096. |
| Try 3, 23 Dec 22:40–23:55 | Second try after the fix | $0.89 (balance) | All 11 files in at 100–900 MB/s; the shot was refused: "This model needs a picture (image) and none was given." |
| Try 4, 24 Dec 01:11 | Third try | $0 | Not started: the Mac's screen was locked. |
| Try 5, 24 Dec 09:56–10:35 | Fourth try, limit $0.55 | $0.51 (balance), $0.56 (app) | A new computer showed the last one's "All files are in", 4 minutes lost; 11 files (117 GB) queued instead of 4; 120 MB/s; the app stopped itself at the limit before the shot. |
| 24 Dec, 10:29–11:05 | The three faults of try 5 repaired, without money | $0 | |
| 24 Dec | **Parked by the owner.** The next work is talking shots and pictures through TechieRag on the Mac mini. | | |

Reel 06's five tries cost $2.94 by the balance and made no clip.
