# TrStudio — Developer Guide, phase 4

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Small |
| Phase | 4 of 5 |
| Verified on | 2026-12-25 |
| Date | 2026-12-25 |

## Architecture cheat-sheet

Phase 4 adds three screens: Compare pictures and Compare video (one shared component, `CompareModels`) and Episodes. The app shape is phase 3's: a screen calls `/api/v1/...` through the named `TrStudioApi` client (`src/TrStudio/MauiProgram.cs:77`), and `InProcessEngineHandler` answers in the same process.

```mermaid
flowchart LR
  UI["CompareModels / Episodes"] --> H["InProcessEngineHandler"] --> R["ComparisonEndpoints, EpisodeEndpoints"] --> Svc["Domain/Compare, Domain/Episodes, JobOrchestrator"] --> Data["ComparisonStore, EpisodeRepository"] --> DB[("TrStudio.db (SQLite)")]
  Svc --> Prov["Venice or ComfyUI"]
```

| Layer | Project or folder | What lives here |
|---|---|---|
| UI | `src/TrStudioUI/Pages/Compare`, `Pages/Episodes` | `CompareModels.razor` (both compare routes); `Episodes.razor` with `EpisodeScreenRules.cs`, `RunCardRules.cs`, `SpeechCheckRules.cs` |
| Routes | `src/TrStudio.InProcess/Routes` | `ComparisonEndpoints.cs`, `EpisodeEndpoints.cs` |
| Services | `src/TrStudio.Engine/Domain/Compare`, `Domain/Episodes`, `Domain/Jobs` | `ModelComparisonService`, `EpisodeService`, `EpisodeRunner`, `LocalEpisodeMaker`, `EpisodeScriptReader`, `JobOrchestrator` (balance check) |
| Data access | `Domain/Compare/ComparisonStore.cs`, `Infrastructure/Data/EpisodeRepository.cs` | Dapper |
| Database | `src/TrStudioDb/SqliteScripts` | `1770_ModelComparison.sql`, `1780_Episodes.sql`, `1790_CallRecord.sql`, `1810_LocalEpisode.sql` |
| Test host | `tests/TrStudio.TestHost` | Never shipped; serves the same screens headless; sample data from `tests/verify/seed/*.sh` |

## Roles and menu map

| Role | Test user | Menu items and the screen each opens |
|---|---|---|
| Owner | test host, sign-in mode `fake` (user 4242) | Studios → Episodes (`/episodes`, `src/TrStudioUI/Navigation/TrStudioNavSets.cs:33`), Compare pictures (`/compare/pictures`, `:41`), Compare video (`/compare/video`, `:42`) |
| Creator | test host `POST /test/session?role=Creator` | The same three Studios items (`TrStudioNavSets.cs:20-47`) |
| Operator | test host `POST /test/session?role=Operator` | None of these; the management menu only, landing on `/admin/setup/hardware` (`:14`) |

Screens were seen running as the Owner only. The Creator and Operator rows come from the navigation code.

## Screen-by-screen code map

### Compare pictures (`/compare/pictures`) and Compare video (`/compare/video`)

![Compare pictures](screenshots/TrStudio/owner-compare-pictures.png) · [390 wide](screenshots/TrStudio/owner-compare-pictures-mobile.png) · ![Compare video](screenshots/TrStudio/owner-compare-video.png) · [390 wide](screenshots/TrStudio/owner-compare-video-mobile.png)

Seen running on 25 Dec (test host, headless, Owner, sample data): both render at 1280 and 390 wide, in light and dark; 56 controls checked on each. Both routes are one line each (`ComparePictures.razor:6`, `CompareVideo.razor:6`) and hand `Kind` to `src/TrStudioUI/Pages/Compare/CompareModels.razor`. Controls: prompt `field-prompt` (`:53`), model ticks `chip-model-{n}` (`:61`, at most 4, `ToggleModel` `:339`), price `quote-total` (`:72`), balance `ProviderBalanceLine` (`:77`), Start `btn-start` (`:80`), slots `card-slot-{a..d}` (`:92`) with `making-{x}` (`:98`) and `failed-{x}` (`:102`), ratings `btn-rate-{x}-{1..5}` (`:127`), reveal `reveal-{x}` (`:132`), saved table `table-saved` (`:155`) with Open `btn-open-saved` (`:168`) and Delete `btn-delete-saved-{n}` (`:169`). With fewer than two connected models, `card-empty` (`:40`) links to `/admin/registry` (`link-registry`, `:44`). There is no `.razor.cs`.

**Call chain:** `CompareModels.razor:StartAsync` (`:394`) → `POST /api/v1/comparisons` (`ComparisonEndpoints.StartAsync`, `src/TrStudio.InProcess/Routes/ComparisonEndpoints.cs:40`) → `ModelComparisonService.StartAsync` (`src/TrStudio.Engine/Domain/Compare/ModelComparisonService.cs:162`) → `JobOrchestrator.SubmitAsync` per slot (`:191`) → `ComparisonStore.InsertAsync` (`src/TrStudio.Engine/Domain/Compare/ComparisonStore.cs:87`) → `ModelComparison`, `ModelComparisonSlot`

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudioUI/Pages/Compare/CompareModels.razor:220` | `CanStart` | `objChosen.Count`, `objPrompt`, `objQuote` | true only with 2 to 4 models, a prompt and a price |
| `src/TrStudio.Engine/Domain/Compare/ModelComparisonService.cs:149` | `QuoteAsync` | `vQuote.TotalUsd` | the sum of each model's price |
| `src/TrStudio.Engine/Domain/Compare/ModelComparisonService.cs:170` | `StartAsync` | `vConfirmed` against `vQuote.TotalUsd` | equal within 0.005; otherwise a 409 (`ComparisonEndpoints.cs:51-53`) |
| `src/TrStudio.Engine/Domain/Jobs/JobOrchestrator.cs:208` | `SubmitAsync` | `vPrice`, `vAmount` | price above balance throws `BalanceShortException` (`:211`); nothing is sent |
| `src/TrStudio.Engine/Domain/Compare/ModelComparisonService.cs:200` | `StartAsync` catch | `vSlot.State` | "Failed" with the reason, for a refused or failed job |
| `src/TrStudio.Engine/Domain/Compare/ModelComparisonService.cs:263` | `RateAsync` | every slot's `Rating` | revealed only when none is null |
| `src/TrStudio.Engine/Domain/Compare/ModelComparisonService.cs:397` | `ViewOf` | `aRow.Revealed` | `ModelName`, `PriceUsd`, `DurationMs` stay null until true |
| `src/TrStudioUI/Pages/Compare/CompareModels.razor:440` | `FollowAsync` | `objView.Making` | polls every 2.5 seconds while true |

**Calculations on this screen:** `QuoteAsync` adds the prices (`ModelComparisonService.cs:149`); each price comes from `ComparisonPriceSource.PriceAsync` (`:45-63`), Venice by `EstimateCostAsync`, others by `ICostEstimator`. The real cost replaces the estimate once the job log has one (`:370-373`). Best is the highest rating, ties to the lowest letter (`ListAsync`, `:282`). `StartLabel` (`CompareModels.razor:223-225`) puts the total on the button.

- **Rate:** `RateAsync` (`CompareModels.razor:484`) → `POST /api/v1/comparisons/{id}/slots/{slot}/rating` (`ComparisonEndpoints.cs:75`) → `ModelComparisonService.RateAsync` (`:243`) → `ComparisonStore.UpdateSlotAsync` (`:129`), `SetRevealedAsync` (`:143`).
- **Open saved:** `OpenAsync` (`CompareModels.razor:469`) → `GET /api/v1/comparisons/{id}` (`ComparisonEndpoints.cs:64`) → `ModelComparisonService.GetAsync` (`:222`).
- **Delete saved (REQ-FN-136):** `DeleteSavedAsync` (`CompareModels.razor:280`) after `ConfirmDeleteDialog` → `DELETE /api/v1/comparisons/{id}` (`ComparisonEndpoints.cs:97`) → `LibraryDeletionService.DeleteComparisonAsync` (`src/TrStudio.Engine/Domain/Library/LibraryDeletionService.cs:161`) → `ComparisonStore.DeleteAsync` (`:167`); a picture is kept while a character or another comparison uses it (`LibraryDeletionService.cs:175-176`).

### Episodes (`/episodes`)

![Episodes](screenshots/TrStudio/owner-episodes-p4.png) · [390 wide](screenshots/TrStudio/owner-episodes-p4-mobile.png)

Seen running on 25 Dec (Owner, sample data): renders at 1280 and 390 wide, light and dark; 109 controls checked. Not reached (need a Local episode with a ready ComfyUI): `film-look`, `select-comfy-server`, `select-episode-talking`. Film steps are [phase 5's](TrStudio-P5-DevGuide.md#episodes--film-steps-episodes). Phase-4 controls in `src/TrStudioUI/Pages/Episodes/Episodes.razor`: `btn-pick-file` (`:55`), `btn-pick-folder` (`:60`), `select-episode-model` (`:92`), `btn-horizontal`/`btn-vertical` (`:262-264`), `btn-resolution-*` (`:284-291`) or Local `text-local-size` (`:272`), `check-music` (`:307`), `select-episode-language` (`:320`), `text-episode-price` (`:344`), `text-episode-balance` (`:355`), `btn-make-episode` (`:368`), `btn-stop-episode` (`:381`). Run cards (`:403`) show `text-run-cost` (`:413`), `take-waiting-comfyui` (`:432`), `table-episode-calls` (`:488`), `episode-player` (`:530`) and `btn-show-in-finder` (`:540`).

**Call chain:** `Episodes.razor:MakeAsync` (`:859`) → `POST /api/v1/episodes` (`EpisodeEndpoints.StartAsync`, `src/TrStudio.InProcess/Routes/EpisodeEndpoints.cs:94`) → `EpisodeService.StartAsync` (`src/TrStudio.Engine/Domain/Episodes/EpisodeService.cs:378`) → `EpisodeRepository.InsertAsync` (`src/TrStudio.Engine/Infrastructure/Data/EpisodeRepository.cs:38`) → `EpisodeRunner.RunAsync` (`src/TrStudio.Engine/Domain/Episodes/EpisodeRunner.cs:152`) → Local: `LocalEpisodeMaker.MakeAsync` (`LocalEpisodeMaker.cs:156`, chosen at `EpisodeRunner.cs:175`); paid: `MakeTakeAsync` (`:379`) → `JobOrchestrator.SubmitAsync` → `EpisodeRun`, `EpisodeTake`, `EpisodeCall`

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudio.Engine/Domain/Episodes/EpisodeScript.cs:149` | `Read` | `vFaults` | empty for a good script; any fault turns Make off |
| `src/TrStudioUI/Pages/Episodes/Episodes.razor:588` | `CanMake` | `objFiles.Count`, `objRead.Faults`, model | true only with a script, no faults, a model and no quote problem |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeService.cs:311` | `QuoteAsync` | `vPrice` | Venice's estimate per shot length and resolution; 0 for anything else |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeService.cs:353` | `QuoteAsync` | `vQuote.Balance` | the provider's balance; the shortfall is total minus balance |
| `src/TrStudio.Engine/Domain/Jobs/JobOrchestrator.cs:208` | `SubmitAsync` | `vPrice`, `vAmount` | above the balance → `BalanceShortException`; the run pauses (REQ-UI-172) |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeRunner.cs:413` | `MakeTakeAsync` | `aTake.Attempts` | 0, then 1; stops at `MaxAttempts` 2 (`:66`) |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeRunner.cs:451` | `MakeTakeAsync` | `aTake.State` | Skipped after the second failure (REQ-FN-145) |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeRunner.cs:198` | `RunAsync` | `vTake.State` | Succeeded and Skipped takes are passed over on carry-on (REQ-FN-146) |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeRunner.cs:109` | `Stop` | `vEntry.Stop` | cancelled; the run ends Stopped |
| `src/TrStudioUI/Pages/Episodes/Episodes.razor:984` | `PollAsync` | delay | 2 seconds while busy, else 6 |

**Calculations on this screen:** paid price per call `EpisodeService.cs:306-318`, pictures `:333-349`, total `:323`, `:348`; Local price is 0 (`:872`). Film time estimate `EpisodeService.cs:902-921` with the measured rates. Money, m:ss length and MB size: `EpisodeScreenRules.cs:50`, `:55-64`, `:69-70`. Finished size: `EpisodePlanner.Size` (`EpisodePlanner.cs:21-23`), Vertical 1080 × 1920.

- **Read a script:** `OnFilesPickedAsync` (`Episodes.razor:748`) → `POST /api/v1/episodes/read` (`EpisodeEndpoints.cs:35`) → `EpisodeService.Read` (`EpisodeService.cs:108`) → `EpisodeScriptReader.Read` (`EpisodeScript.cs:135`); then the quote is fetched.
- **Stop:** `StopAsync` (`Episodes.razor:950`) → `POST /api/v1/episodes/stop` (`EpisodeEndpoints.cs:178`) → `EpisodeRunner.Stop` (`EpisodeRunner.cs:109`). A job already sent is picked up later, not paid twice (`:381-393`).
- **Progress and calls:** `LoadRunsAsync` (`Episodes.razor:964`) → `GET /api/v1/episodes` (`EpisodeEndpoints.cs:184`) → `EpisodeService.CallTableAsync` (`:477`) → `EpisodeCallTable.Rows` (`EpisodeCallTable.cs:177`).
- **Show in Finder:** `RevealAsync` (`Episodes.razor:999`) → `IFileReveal` (`FinderFileReveal`, `MauiProgram.cs:67`).

## Cross-cutting flows

The other 30 routes in the code are not phase-4 screens. Most are mapped in [phase 3's guide](TrStudio-P3-DevGuide.md#screen-by-screen-code-map) and the phase-5 changes in [phase 5's guide](TrStudio-P5-DevGuide.md). Phase 4 also changed some earlier screens (Character library, Hardware & Setup, Image and Video studio, ComfyUI import, Model Library); those keep their entries in phase 3's guide.

Sign-in, start-up, the in-process route handler and the job runner have not changed since phase 3: see [phase 3's Cross-cutting flows](TrStudio-P3-DevGuide.md#cross-cutting-flows).

### Price and balance before sending (REQ-UI-171, REQ-UI-172, new in phase 4)

Each screen gets a price, shows it beside the provider's balance, and the job runner refuses any call that costs more than the balance.

**Call chain:** screen quote → `ProviderBalanceLine` (`src/TrStudioUI/Components/ProviderBalanceLine.razor:43`) → `IProviderBalanceReader` (registered in `src/TrStudio.Engine/DependencyInjection/CostModule.cs:33`) → `JobOrchestrator.SubmitAsync` (`JobOrchestrator.cs:205-211`)

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TrStudio.Engine/Domain/Jobs/JobOrchestrator.cs:208` | `SubmitAsync` | `vPrice > vAmount` | false; true throws `BalanceShortException` before anything is saved or sent |
| `src/TrStudio.Engine/Domain/Episodes/EpisodeService.cs:353` | `QuoteAsync` | `vQuote.Balance` | read once per quote |

### Configuration, logging, errors

Errors reach the screens as plain one-line notices. A refused compare slot keeps the refusal's words as its failure reason (`ModelComparisonService.cs:200-204`).

## Known issues

- REQ-UI-171: Compare shows the balance of only the first ticked model's provider (`CompareModels.razor:77`), but the price covers every ticked model. Logged; row set to Needs re-verify.
- REQ-FN-151: the Local size line is fixed text, "1280 x 704, finished at 1920 x 1080" (`EpisodeContracts.cs:185`, `Episodes.razor:1053`), shown for Vertical too (`:272`). Logged on the row.
- REQ-FN-148: a paid video model that is not Venice is priced at 0 (`EpisodeService.cs:311-313`). Today only Venice video models are paid, so this does not show yet. Logged on the row.
- Compare: when a model's price is above the balance, Start stays on; the slot then shows "Failed" with the reason and is saved, instead of a refusal before sending (`ModelComparisonService.cs:200`). Nothing is sent, so REQ-UI-172 holds.
- Compare: a failed result can be rated and counts toward the reveal (`ModelComparisonService.cs:256`, `:263`). The UI design allows this ("rated as 1 only if the creator chooses").
- Episodes: REQ-UI-166's "otherwise the paid service" is not automatic; Make stays off until a paid model is picked (`Episodes.razor:589`, `:831-836`).
- REQ-FN-163 (Needs re-verify): the stray "{" the checklist describes is no longer in the code (`Episodes.razor:316-330`). The two-language picker was not seen on screen, because the sample script has one language.
- REQ-FN-129 and REQ-NFR-028 (Needs re-verify) are not on these three screens.
- Not seen running: the Creator's and Operator's views (read from the navigation code), and the three Episodes pickers that need a Local episode with a ready ComfyUI.
