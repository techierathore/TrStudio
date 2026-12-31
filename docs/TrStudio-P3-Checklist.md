# TrStudio — Checklist (phase 3)

| | |
|---|---|
| App | TrStudio |
| Size | Medium |
| Phase | 3 of 4 |

## Goal

Phase 3 makes TrStudio one desktop app, Mac first (Windows in a later version): download, open, sign in, stay signed in 30 days with "Remember me". The engine, a local SQLite database in the user's app data folder, character-bible search and the job queue all run inside the app; no API process, no web server, no database server. Sign-in uses AppManager with the application id and one API key built in. Keys a user owns are entered on Registry & providers and kept in the local database, protected by the operating system for that user. A test host, never shipped, serves the same screens for the headless checks. Each detail entry names its code check. Source: [phase 3 BRD](TrStudio-P3-BRD.md).

## Requirements Status

| ID | Requirement | Status | % | Remarks | Details |
|----|-------------|--------|---|---------|---------|
| REQ-FN-086 | Sign in through AppManager with the built-in application id and API key | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-086 LoginSendsTheSameDeviceIdOnEveryStart`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-086) |
| REQ-FN-087 | Register through AppManager with the same id and key | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-087 RegisterSendsAppIdAndKeyAndNoSecret`; Register renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-087) |
| REQ-UI-098 | A build without its sign-in settings says so instead of failing | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-098 MissingIdOrKeyIsReported`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-098) |
| REQ-UI-099 | An unreachable sign-in service is reported in plain words | Verified | 100% | 2026-11-23 verify: not measured — 1 unit test(s) named REQ-UI-099 passed but do not count while its on-app test was skipped: skipped: Real AppManager settings are present in testsettings.Local.json; the unreachable case is covered by the unit test.; screen Login renders and looks right; Verified on 2026-11-14 stands, not re-measured | [view](#d-req-ui-099) |
| REQ-FN-088 | The signed-in user scopes every engine call; signing out ends it | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-088 AdminRouteRefusesACreator`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-088) |
| REQ-FN-089 | First start creates the local database in the user's app data folder | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-089 FirstStartCreatesDatabaseAndAppliesEveryScript`; Setup required (first-run gate) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-089) |
| REQ-FN-090 | A later start applies only new migrations and keeps the data | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-090 LaterStartAppliesOnlyNewScriptsAndKeepsRows`; Setup required (first-run gate) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-090) |
| REQ-UI-100 | First run asks for no connection string, settings file or terminal | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-100 DesktopReadsNoConnectionOrAddressSetting`; Setup required (first-run gate) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-100) |
| REQ-UI-101 | Setup required shows where the data lives | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-101 setup shows data folder`; Setup required (first-run gate) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-101) |
| REQ-UI-102 | A database that cannot be created or migrated is reported on screen | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-102 UnusableFolderReportsFolderAndReason`; Setup required (first-run gate) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-102) |
| REQ-FN-091 | A generation job is queued in the local database and runs inside the app | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-091 a throwing provider ends the job Failed with its `; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-091) |
| REQ-FN-092 | No more than the set number of jobs run at once | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-092 NoMoreThanWorkerCountRunAtOnce`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-092) |
| REQ-FN-093 | A job still queued when the app closed runs on the next start | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-093 QueuedJobRunsOnNextStart`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-093) |
| REQ-FN-094 | A job running when the app closed is picked up or failed with its reason | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-094 ClosedMidJobReasonReachesRecentJobs`; Video studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-094) |
| REQ-FN-095 | Polling a provider runs inside the app | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-095 NoHangfireReference`; Video studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-095) |
| REQ-UI-103 | RunPod & ops shows the in-app queue | Needs re-verify | 75% | 2026-11-27 verify: checks pass, defect open — test `REQ-UI-103 CountsQueuedAndRunningFromTheDatabase`; Admin — RunPod & ops renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 4 sample… ⚠ UAT bug 2026-11-27: RunPod & Ops showed figures, a Healthy worker with 2 workers and a generation log with stub-echo although nothing was connected (evidence: docs/screenshots/Nov-24-Run/Runpod-n-ops.png; kind: data-logic) | [view](#d-req-ui-103) |
| REQ-FN-096 | HeyGen, closed-API and text-model keys are entered on Registry & providers; the RunPod key on RunPod & Ops | Verified | 100% | 2026-12-11 verify: PASS — test `REQ-FN-096 SavedRunPodKeyIsConfiguredAndMasked`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-096) |
| REQ-FN-097 | Keys are protected by the operating system for the signed-in user | Needs re-verify | 75% | 2026-12-10 verify: ⚠ mockup-parity — stroke on model-venice-chat-llama-3-3-70b @1280: border style differs — mockup solid, app none (tests/.artifacts/verify/parity.json); assets not graded (auth wall); mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-097) |
| REQ-FN-098 | A saved key is used on the next call without a restart | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-098 SavedHeyGenKeyIsUsedWithoutRestart`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-098) |
| REQ-RAG-006 | Script and caption writing use a text-model row from the registry | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-RAG-006 ScriptUsesTheEnabledTextChatRow`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-rag-006) |
| REQ-UI-104 | Registry & providers carries no sentence about where keys are kept; the usage guide says it | Needs re-verify | 75% | 2026-11-27 verify: checks pass, defect open — test `REQ-UI-104 Registry and Providers carries no sentence about `; Admin — Model & Provider Registry renders and looks right @1280/390 in light… ⚠ UAT bug 2026-11-27: Owner asks to remove the sentence about keys and the macOS Keychain from Registry & Providers; it belongs in the usage guide (evidence: docs/screenshots/Nov-24-Run/Registry-Providers.png; kind: layout) | [view](#d-req-ui-104) |
| REQ-RAG-007 | Character-bible search runs on the local store through TechieRag | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-RAG-007 SearchRunsOnTheLocalStore`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-rag-007) |
| REQ-NFR-016 | The engine runs inside the desktop app: no API process, no web server, no open port | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-016 HealthAnswersWithoutASocket` | [view](#d-req-nfr-016) |
| REQ-NFR-017 | Every route the screens call is answered in process | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-017 EveryRouteTheScreensCallIsAnsweredInProcess` | [view](#d-req-nfr-017) |
| REQ-NFR-018 | No key in appsettings, in code or in environment variables | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-018 DesktopHoldsNoSecretOrSigningKey` | [view](#d-req-nfr-018) |
| REQ-NFR-019 | The AppManager id and key come from a settings file outside the repository, put into the build | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-019 BuildFileIsIgnoredAndEmbedded` | [view](#d-req-nfr-019) |
| REQ-NFR-020 | A test host serves the same screens and in-process engine on SQLite for headless checks only; it is never shipped | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-020 DesktopDoesNotReferenceTheTestHost` | [view](#d-req-nfr-020) |
| REQ-NFR-021 | ComfyUI behaves exactly as before | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-021 ComfyUI test files and provider are unchanged` | [view](#d-req-nfr-021) |
| REQ-NFR-022 | The desktop project builds and runs on Mac | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-022 MacBuildProducesTrStudioApp` | [view](#d-req-nfr-022) |
| REQ-FN-099 | A ticked "Remember me" keeps the sign-in on this computer for 30 days, protected for this user | Verified | 100% | 2026-12-10 verify: PASS — test `REQ-FN-099 TheRememberMeLabelIsJustRememberMe`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-099) |
| REQ-FN-100 | With a kept sign-in, the next open signs in without asking | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-100 SecondOpenSignsInWithoutAsking`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-100) |
| REQ-FN-101 | After 30 days, or when AppManager refuses or revokes the token, the user signs in again with a plain message | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-101 After30DaysTheUserSignsInAgain`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-101) |
| REQ-UI-105 | Without the tick nothing is kept, and the user signs in each time the app opens | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-105 UntickedSignInKeepsNothing`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-105) |
| REQ-UI-106 | Signing out always removes what was kept | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-106 SignOutRemovesTheKeptSignIn`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-106) |
| REQ-FN-102 | The desktop project builds and runs on Windows | N/A | 0% | deferred 2026-11-14 (later version): TrStudio is Mac first; the Windows head stays in the project and no first-version row waits on a Windows machine. | [view](#d-req-fn-102) |
| REQ-FN-103 | Local ONNX pictures run inside the Mac app | N/A | 0% | deferred 2026-11-14 (later version, owner decision 10A): Mac pictures come from ComfyUI, RunPod or Venice. 2026-11-16 real Mac app: a local ONNX job now fails with the plain reason (ONNX Runtime is not included in the Mac app) under the title 'The picture was not made'. | [view](#d-req-fn-103) |
| REQ-RAG-008 | Character-bible search by meaning with an embedding model built into the app | N/A | 0% | deferred 2026-11-14 (later version, owner decision 9A): word matching now; a built-in embedding model later. | [view](#d-req-rag-008) |
| REQ-FN-104 | Zoom keeps the Mac app's screens laid out to the window | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-104 Mac zoom uses CSS zoom and --tr-zoom, never WKWeb`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [d](#d-req-fn-104) |
| REQ-FN-115 | AppManager's Admin is Owner, Manager is Operator, User is Creator | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-115 AppManagerRolesMapToTrStudioRoles(aApplicationRol`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-115) |
| REQ-UI-108 | Login and Register show the approved logo; in dark mode the white name | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-108 LoginAndRegisterUseTheApprovedLogo`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-108) |
| REQ-FN-041 | No twin without recorded consent from the person shown | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-041 TwinIsRefusedWithoutRecordedConsent`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-041) |
| REQ-FN-105 | Twins are off until the owner turns them on | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-105 TwinsAreOffByDefault`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-105) |
| REQ-UI-107 | Content policy has the twins switch, off on a fresh app | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-107 ContentPolicyShowsTwinsOffOnAFreshApp`; Admin — Content policy (NSFW) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-107) |
| REQ-FN-106 | With consent and twins on, the twin is kept with its pictures, clip and voice | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-106 TwinIsStoredWithItsVoice`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-106) |
| REQ-FN-107 | A twin clip says the creator's line in the twin's voice | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-107 TwinClipQueuesOneWanReferenceJob`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-107) |
| REQ-FN-108 | Consent is checked again for every twin clip | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-108 WithdrawnConsentStopsATwinClip`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-108) |
| REQ-FN-109 | A twin voice older than 7 days is made again from the kept sample | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-109 OldVoiceIsMadeAgainFirst`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-109) |
| REQ-FN-042 | Shots of one subject are made in order and joined into one video | Needs re-verify | 75% | 2026-11-30 verify: checks pass, defect open — test `REQ-FN-042 ThreeShotsJoinIntoOneVideoOfOneCharacter`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup ⚠ UAT bug 2026-11-30: Multi-shot: no visible progress beyond a line of text and no player for the joined video, though it is in Gallery (evidence: docs/screenshots/Nov-28-Run/Avatar-Studio-Video-Creation-Done.png; kind: render-empty) | [view](#d-req-fn-042) |
| REQ-FN-110 | Each shot after the first starts on the last frame of the one before | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-110 NextShotStartsOnTheLastFrame`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-110) |
| REQ-FN-111 | A failed shot stops the sequence and names itself; earlier shots are kept | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-111 FailedShotStopsTheSequenceAndKeepsEarlierShots`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-111) |
| REQ-FN-112 | Venice's price for every shot shows before the sequence starts | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-112 PriceOfAllShotsShowsBeforeStart`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-112) |
| REQ-FN-113 | A twin can be the subject of a sequence | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-113 TwinShotsCarryThePreviousLastFrame`; Avatar studio renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-113) |
| REQ-FN-055 | Finished clips are joined end to end inside the app | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-055 JoinRefusesOneClipAndAStrangersClip`; Video studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-055) |
| REQ-FN-114 | A clip is extended through Venice | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-114 ExtendQueuesOneWanReferenceJob`; Video studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-114) |
| REQ-NFR-023 | Joining clips happens on this computer; nothing is uploaded | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-023 JoiningMakesNoNetworkCallAndTheMacAppUsesAVFound` | [view](#d-req-nfr-023) |
| REQ-NFR-024 | The app icon and the splash use the approved logo files unchanged | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-024 IconAndSplashAreTheApprovedFiles` | [view](#d-req-nfr-024) |
| REQ-FN-116 | A stored provider key can be removed on Registry & providers | Needs re-verify | 75% | 2026-11-23 verify: checks pass, defect open — test `REQ-FN-116 Disconnect removes the provider's key from its te`; Admin — Model & Provider Registry renders and looks right @1280/390 in light… ⚠ UAT bug 2026-11-23: End of owner run on the real Mac app: after Disconnect on Venice, the Venice key was still stored in the library under the text model's… | [d](#d-req-fn-116) |
| REQ-FN-117 | Local voice, lip-sync and caption models run inside the Mac app | N/A | 0% | deferred 2026-11-20 (later version, owner decision 18C): phase 1's REQ-FN-031, 037, 038 and REQ-RAG-002 wait here for a local voice, lip-sync or Whisper model in the Mac app. | [view](#d-req-fn-117) |
| REQ-UI-109 | In the Mac app, text grows with zoom exactly as the boxes around it do | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-109 the shared stylesheet turns text-size-adjust off `; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-109) |
| REQ-UI-110 | At actual size no text is under 13 px, and body text, the left menu's entries included, is 15 px or more | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-110 TrBlazeUI's small text sizes are raised to the fl`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-110) |
| REQ-UI-111 | On first open the Mac app picks a level that makes body text comfortable on this screen | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-111 a level equal to the screen's own is never saved,`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-111) |
| REQ-UI-112 | Hardware & Setup's header says what this Mac can do in plain words, with nothing about the app's inside | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-112 REQ-UI-113 REQ-UI-114 REQ-UI-005 REQ-UI-080 REQ-U`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-112) |
| REQ-UI-113 | The name at the top right opens a small menu; nothing signs out on one click | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-113 /auth/me returns the first name kept from sign-in`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-113) |
| REQ-UI-114 | The role shows beside the user's name, not beside the logo | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-112 REQ-UI-113 REQ-UI-114 REQ-UI-005 REQ-UI-080 REQ-U`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-114) |
| REQ-FN-118 | A provider is off until its key is saved and its connection test has passed | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-118 Venice's connection test runs while Venice is sti`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-118) |
| REQ-FN-119 | On an existing library every provider without a key is switched off once, and nothing else changes | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-119 MigrationSwitchesOffKeylessRowsAndNothingElse`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-119) |
| REQ-UI-115 | Test rows never show in the app a person uses | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-115 TestRowsAreNotListedInTheShippedApp`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-115) |
| REQ-UI-116 | A model whose provider is not connected is not listed on Registry & Providers, and no studio offers it | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-116 NotConnectedModelIsMarkedAndNotListed`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-116) |
| REQ-UI-117 | Registry's model list has a switch "Only what I can use now", on by default | N/A | 0% | removed 2026-11-23: Registry & Providers shows only connected providers and their models, so the switch has nothing to do (owner run of 22 Nov 2026); the Wan rows that appeared on their own are BRD-211, REQ-FN-123 | [view](#d-req-ui-117) |
| REQ-UI-118 | Every page's title line and helper text say what it is for in plain words | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-118 every page title line and helper text is in plain`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-118) |
| REQ-UI-119 | A studio keeps waiting until its job has finished and then shows the result | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-119 REQ-UI-086 Image studio keeps working for the 8 s`; Image studio renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-119) |
| REQ-UI-120 | Every picture shows a real thumbnail and every clip a real poster frame | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-050 REQ-UI-120 REQ-UI-121 Gallery draws real pictures`; Gallery renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 4 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-120) |
| REQ-UI-121 | A clip plays and audio plays where the app shows one | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-050 REQ-UI-120 REQ-UI-121 Gallery draws real pictures`; Gallery renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 4 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-121) |
| REQ-UI-122 | Image studio and Video studio show the finished result in their preview | Needs re-verify | 75% | 2026-11-23 verify: checks pass, defect open — test `REQ-UI-122 one press on a clip's play button loads the clip `; Video studio renders and looks right @1280/390 in light and… ⚠ UAT bug 2026-11-23: Owner test part 6 on the real Mac app: the first press on the clip's play button only loaded the clip; it played only after a… | [view](#d-req-ui-122) |
| REQ-UI-123 | A character card shows the character's picture when one exists | Needs re-verify | 75% | 2026-11-27 verify: checks pass, defect open — test `REQ-UI-123 Character cards show their picture`; Character library renders and looks right @1280/390 in light and dark mode; matches its mockup ⚠ UAT bug 2026-11-27: The new character's card shows initials AA, not a picture: Create character never made one (evidence: docs/screenshots/Nov-26-Run/Char-Library.png; kind: data-logic) | [view](#d-req-ui-123) |
| REQ-NFR-025 | A check on the built Mac app measures real text on every screen it can reach, at the first-open level and after two Cmd+= steps (owner, 21 Nov 2026) | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-025 REQ-UI-109 REQ-UI-111 on the built Mac app every` | [view](#d-req-nfr-025) |
| REQ-UI-124 | The Login card holds only Email, Password with Forgot password, Remember me, Sign in, one divider and "New to TrStudio? Create an account"; Register and Forgot password carry no text about how sign-in works inside and no setup link either | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-001 REQ-UI-002 REQ-UI-003 REQ-UI-124 every screen wit`; Login renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-124) |
| REQ-UI-125 | Every screen's top bar shows the screen's name, or its group and the screen; never the app's name as a step | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-128 REQ-UI-116 REQ-UI-115 REQ-UI-125 Registry shows c`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-125) |
| REQ-FN-120 | Once at least one provider is connected, sign-in opens Creator studio (an Operator: Registry & Providers); Hardware & Setup opens first only while nothing is connected, and then says in one plain line what to do next | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-120 sign-in opens Hardware & Setup with a next step w`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-120) |
| REQ-UI-126 | A disk warning shows only when free space is under 20 GB, says it is too little to install a large local model, and links to nothing about cloud pods; a setup step with nothing behind it is not shown | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-126 the disk warning shows only under 20 GB, says wha`; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-126) |
| REQ-UI-127 | The user menu and every list or menu opens fully inside the window at every zoom level; no screen ever scrolls sideways | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-127 REQ-UI-113 the user menu opens inside the window `; Admin — Hardware & setup renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-127) |
| REQ-UI-128 | Registry & Providers shows the connected online services, each with its models, and one button, Add provider; no switch, and no model whose provider is not connected; the computers' models are listed under them to look at only | FAIL | 75% | 2026-12-11 verify: ⚠ acceptance — `Error: expect(locator).toBeVisible() failed` (tests/.artifacts/test-results/p2-venice-REQ-UI-084-REQ-U-33188-enice-on-Registry-Providers/test-failed-1.png); mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-128) |
| REQ-UI-129 | Add provider is a screen of its own listing Venice, HeyGen, fal.ai and, last, Custom; for a known provider the app fills in the address and the user enters only a key; only Custom asks for an address | Verified | 100% | 2026-12-11 verify: PASS — test `REQ-UI-129 Add provider lists the known providers then Custo`; Admin — Provider renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 2 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-129) |
| REQ-FN-122 | One button, Connect, saves the key, tests the connection and, when the test passes, switches the provider on; a failed test says why in plain words and nothing is switched on | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-122 ConnectSwitchesOnOnlyWhenTheTestPasses`; Admin — Provider renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-122) |
| REQ-UI-131 | The provider screen then lists that provider's models: for Venice the app fetches its list and the user ticks the ones wanted; under it, Add model for one not listed, with the provider set and only plain fields (name, what it makes, the provider's model id); the settings table is filled by the app and editable only under a closed "Advanced" | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-097 REQ-UI-131 ticking a Venice model fills its task,`; Admin — Provider renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 3 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-131) |
| REQ-UI-132 | Opening a connected provider from Registry & Providers gives the same screen: change the key, test again, add or remove its models, disconnect | Needs re-verify | 75% | 2026-11-23 verify: checks pass, defect open — test `REQ-UI-132 the provider screen's model filter is bound to th`; Admin — Provider renders and looks right @1280/390 in light and dark… ⚠ UAT bug 2026-11-23: Owner test part 4 on the real Mac app: typing sd35 in Find a model left all of Venice's models on view, so the three models… | [view](#d-req-ui-132) |
| REQ-UI-133 | The text model for scripts and captions is chosen in one place on Registry & Providers, from the chat models of connected providers only. A model shows as chosen only when it is saved; until then none is shown as chosen (changed 23 Dec 2026) | Verified | 100% | 2026-12-23 verify: PASS — test `REQ-UI-133 the text model for scripts and captions is chosen`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-ui-133) |
| REQ-UI-134 | Every Cancel in a confirm dialog or side panel is a real button that closes it and changes nothing | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-UI-075 REQ-UI-134 Cancel closes "Content policy: Enable `; Admin — Content policy (NSFW) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-ui-134) |
| REQ-FN-123 | A model the app knows of enters a user's list only when that user adds or ticks it; nothing appears on its own when a key is saved | Verified | 100% | 2026-12-11 verify: PASS — test `REQ-FN-123 AppRowsEnterTheListOnlyWhenTheUserAddsThem`; Admin — Model & Provider Registry renders and looks right @1280/390 in light and dark mode; matches its mockup; mockup-parity: 1 sample box(es) not measured, the app drew no data there (a tests/verify/seed/ script puts it in the drawn state) | [view](#d-req-fn-123) |
| REQ-FN-121 | One user's models, provider keys and library never show for another user of this Mac: each signed-in user has a library of their own; the library that exists today stays with the owner (the first Owner sign-in) | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-FN-121 ACreatorSigningInFirstDoesNotTakeTheExistingLibra`; Setup required (first-run gate) renders and looks right @1280/390 in light and dark mode; matches its mockup | [view](#d-req-fn-121) |
| REQ-NFR-026 | No check opens or changes the owner's own library: the real-app checks open the app on a named test library, and the test helpers refuse the owner's library (owner, 22 Nov 2026) | Verified | 100% | 2026-11-23 verify: PASS — test `REQ-NFR-026 RealAppScriptsUseOnlyATestLibrary` | [view](#d-req-nfr-026) |

**Status values:** `Not Started` · `In Progress` · `Implemented` · `Verified` · `Done (pre-existing)` · `Needs re-verify` · `PARTIAL` · `FAIL` · `Blocked` · `Owner-UAT` · `N/A`.

## Page: Login

<a id="d-req-fn-086"></a>
- **REQ-FN-086** — Sign in through AppManager with the built-in application id and API key. *BRD:* BRD-124 · *Mockup:* mockups/login.html
  - *Acceptance:* When a user signs in on Login, then the AppManager request carries the application id and API key and no secret header.
  - *Check:* unit `DesktopSignInTests.LoginSendsAppIdAndKeyAndNoSecret` (fake AppManager handler records the headers).

<a id="d-req-ui-098"></a>
- **REQ-UI-098** — A build without its sign-in settings says so instead of failing. *BRD:* BRD-126 · *Mockup:* mockups/login.html
  - *Acceptance:* When a build without its AppManager id or key opens on Login, then a missing-settings notice shows and Sign in is disabled.
  - *Check:* unit `SignInSettingsTests.MissingIdOrKeyIsReported`; headless `tests/verify/p3-desktop.spec.ts` "missing sign-in settings" on the test host started with no settings.

<a id="d-req-ui-099"></a>
- **REQ-UI-099** — An unreachable sign-in service is reported in plain words. *BRD:* BRD-127 · *Mockup:* mockups/login.html
  - *Acceptance:* When AppManager cannot be reached from Login, then an alert says the sign-in service cannot be reached and the user stays on Login.
  - *Check:* unit `DesktopSignInTests.UnreachableServiceGivesPlainMessage`; headless `p3-desktop.spec.ts` "sign-in service unreachable".

<a id="d-req-fn-088"></a>
- **REQ-FN-088** — The signed-in user scopes every engine call; signing out ends it. *BRD:* BRD-128 · *Mockup:* mockups/login.html
  - *Acceptance:* When the user signs out and lands on Login, then every engine call answers not signed in.
  - *Check:* unit `InProcessEngineHandlerTests.SignedOutCallAnswersUnauthorized` and `InProcessEngineHandlerTests.OtherUsersAssetIsNotFound`.

<a id="d-req-fn-099"></a>
- **REQ-FN-099** — A ticked "Remember me" keeps the sign-in on this computer for 30 days, protected for this user. The box's label is just "Remember me"; the 30 days are not shown (owner, 10 Dec 2026). *BRD:* BRD-153 · *Mockup:* mockups/login.html
  - *Acceptance:* When a user ticks Remember me and signs in on Login, then the refresh token is kept encrypted for 30 days and never in plain text.
  - *Check:* unit `RememberMeTests.TickedSignInKeepsTheTokenProtectedFor30Days` (file bytes hold no token or email; end date 30 days on; unlock key from the key protector) and `RememberMeTests.AnotherUsersKeyCannotOpenTheKeptSignIn`.

<a id="d-req-fn-100"></a>
- **REQ-FN-100** — With a kept sign-in, the next open signs in without asking. *BRD:* BRD-154 · *Mockup:* mockups/login.html
  - *Acceptance:* When the app opens on Login with a kept sign-in, then it signs in with the kept token and asks for no email or password.
  - *Check:* unit `RememberMeTests.SecondOpenSignsInWithoutAsking` (second engine on the same folder: refresh, no login call); headless `tests/verify/p3-remember-me.spec.ts` "ticked: a second open needs no sign-in" on the test host's stand-in AppManager.

<a id="d-req-fn-101"></a>
- **REQ-FN-101** — After 30 days, or when AppManager refuses or revokes the token, the user signs in again with a plain message. *BRD:* BRD-155 · *Mockup:* mockups/login.html
  - *Acceptance:* When a kept sign-in has ended or is refused and the app opens on Login, then a plain notice asks the user to sign in again.
  - *Check:* unit `RememberMeTests.After30DaysTheUserSignsInAgain`, `RememberMeTests.RefusedTokenAsksForSignInAgain` and `RememberMeTests.UnreachableServiceKeepsTheKeptSignIn`; headless `p3-remember-me.spec.ts` "refused kept sign-in: plain message and sign in again" (`data-testid="alert-kept-sign-in-ended"`).

<a id="d-req-ui-105"></a>
- **REQ-UI-105** — Without the tick nothing is kept, and the user signs in each time the app opens. *BRD:* BRD-156 · *Mockup:* mockups/login.html
  - *Acceptance:* When a user signs in on Login without Remember me, then nothing is kept and the next open shows Login.
  - *Check:* unit `RememberMeTests.UntickedSignInKeepsNothing`; headless `p3-remember-me.spec.ts` "not ticked: a second open asks for sign-in".

<a id="d-req-ui-106"></a>
- **REQ-UI-106** — Signing out always removes what was kept. *BRD:* BRD-157 · *Mockup:* mockups/login.html
  - *Acceptance:* When a signed-in user signs out and lands on Login, then the kept sign-in is removed and the next open shows Login.
  - *Check:* unit `RememberMeTests.SignOutRemovesTheKeptSignIn`; headless `p3-remember-me.spec.ts` "signed out: a second open asks for sign-in".

- <a id="d-req-fn-104"></a> **REQ-FN-104** (BRD-pending) Zoom keeps the Mac app's screens laid out to the window
  - *Acceptance:* When the Mac app opens Login at the saved zoom, then the card sits in the middle of the window and Cmd+= and Cmd+- change its size

<a id="d-req-fn-115"></a>
- **REQ-FN-115** — AppManager's Admin is TrStudio's Owner, Manager is Operator and User is Creator. *BRD:* BRD-177 · *Mockup:* mockups/login.html
  - *Acceptance:* When users whose AppManager role is Admin, Manager and User sign in on Login, then they are Owner, Operator and Creator.
  - *Check:* unit `AppManagerClientTests.RealAppManagerRoleNamesMapOnLogin` and `UserRoleMapperTests.AppManagerRolesMapToTrStudioRoles`; on the real app, test users 1 and 2.

<a id="d-req-ui-108"></a>
- **REQ-UI-108** — Login and Register show the approved logo with the name; in dark mode the white name. *BRD:* BRD-178 · *Mockup:* mockups/login.html
  - *Acceptance:* When a user opens Login, then the approved horizontal TrStudio logo shows, and in dark mode the tile with the white name.
  - *Check:* headless `tests/verify/p3-logo.spec.ts` (`data-testid="img-trstudio-logo"`, light and dark); on the real app, a screenshot of Login.

<a id="d-req-ui-109"></a>
- **REQ-UI-109** — In the Mac app, text grows with zoom exactly as the boxes around it do. *BRD:* BRD-181 · *Mockup:* mockups/login.html
  - *Acceptance:* When the owner presses Cmd+= twice on any screen of the Mac app, then every text run on screen grows by the same factor as the zoom level.

<a id="d-req-ui-110"></a>
- **REQ-UI-110** — At actual size no text is under 13 px, and body text, the left menu's entries included, is 15 px or more. *BRD:* BRD-182 · *Mockup:* mockups/login.html
  - *Acceptance:* When the owner opens Login or any screen at actual size, then no text is under 13 px and body text and menu entries are 15 px or more.

<a id="d-req-ui-111"></a>
- **REQ-UI-111** — On first open the Mac app picks a level that makes body text comfortable on this screen. *BRD:* BRD-183 · *Mockup:* mockups/login.html
  - *Acceptance:* When the Mac app opens for the first time on a 3840-point-wide screen, then it opens at 150%, and at 100% on a laptop's own screen.

<a id="d-req-ui-124"></a>
- **REQ-UI-124** — The Login card holds only Email, Password with Forgot password, Remember me, Sign in, one divider and "New to TrStudio? Create an account"; Register and Forgot password carry no text about how sign-in works inside and no setup link either. *BRD:* BRD-199 · *Mockup:* mockups/login.html
  - *Acceptance:* When a user opens Login, Register or Forgot password, then no text about how sign-in works inside and no setup link shows.

## Page: Register

<a id="d-req-fn-087"></a>
- **REQ-FN-087** — Register through AppManager with the same id and key. *BRD:* BRD-125 · *Mockup:* mockups/register.html
  - *Acceptance:* When a user registers on Register, then the AppManager request carries the application id and API key and no secret header.
  - *Check:* unit `DesktopSignInTests.RegisterSendsAppIdAndKeyAndNoSecret`.

## Page: Setup required

<a id="d-req-fn-089"></a>
- **REQ-FN-089** — First start creates the local database in the user's app data folder. *BRD:* BRD-129 · *Mockup:* mockups/setup-required.html
  - *Acceptance:* When a new user first lands on Setup required, then TrStudio.db exists in their data folder with every migration applied.
  - *Check:* unit `SqliteMigrationTests.FirstStartCreatesDatabaseAndAppliesEveryScript`.

<a id="d-req-fn-090"></a>
- **REQ-FN-090** — A later start applies only new migrations and keeps the data. *BRD:* BRD-130 · *Mockup:* mockups/setup-required.html
  - *Acceptance:* When a user reopens the app on Setup required after a migration was added, then only the new script ran and rows remain.
  - *Check:* unit `SqliteMigrationTests.LaterStartAppliesOnlyNewScriptsAndKeepsRows`.

<a id="d-req-ui-100"></a>
- **REQ-UI-100** — First run asks for no connection string, settings file or terminal. *BRD:* BRD-131 · *Mockup:* mockups/setup-required.html
  - *Acceptance:* When a new user installs, opens and signs in, then no screen asks for an address, connection string, file or command.
  - *Check:* unit `DesktopShapeRuleTests.DesktopReadsNoConnectionOrAddressSetting`; headless `p3-desktop.spec.ts` "first run asks nothing" on a fresh data folder.

<a id="d-req-ui-101"></a>
- **REQ-UI-101** — Setup required shows where the data lives. *BRD:* BRD-132 · *Mockup:* mockups/setup-required.html
  - *Acceptance:* When a user opens Setup required, then it shows the local data folder path.
  - *Check:* headless `p3-desktop.spec.ts` "setup shows data folder" (`data-testid="data-folder"`).

<a id="d-req-ui-102"></a>
- **REQ-UI-102** — A database that cannot be created or migrated is reported on screen. *BRD:* BRD-133 · *Mockup:* mockups/setup-required.html
  - *Acceptance:* When the database cannot be created or migrated and the app opens on Setup required, then it shows the folder and the reason.
  - *Check:* unit `LocalStoreStartupTests.UnusableFolderReportsFolderAndReason`.

<a id="d-req-fn-121"></a>
- **REQ-FN-121** — One user's models, provider keys and library never show for another user of this Mac: each signed-in user has a library of their own; the library that exists today stays with the owner (the first Owner sign-in). *BRD:* BRD-212 · *Mockup:* mockups/setup-required.html
  - *Acceptance:* When a second user signs in on this Mac after the owner, then none of the owner's models, keys, pictures or clips show.

## Page: Image studio

<a id="d-req-fn-091"></a>
- **REQ-FN-091** — A generation job is queued in the local database and runs inside the app. *BRD:* BRD-134 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator generates on Image studio, then the job is stored Queued in the local database and runs inside the app.
  - *Check:* unit `InAppJobQueueTests.SubmittedJobIsStoredQueuedAndRuns` (SQLite file, stub provider).

<a id="d-req-fn-092"></a>
- **REQ-FN-092** — No more than the set number of jobs run at once. *BRD:* BRD-135 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator submits three jobs on Image studio with two workers set, then at most two are Running at one time.
  - *Check:* unit `InAppJobQueueTests.NoMoreThanWorkerCountRunAtOnce`.

<a id="d-req-fn-093"></a>
- **REQ-FN-093** — A job still queued when the app closed runs on the next start. *BRD:* BRD-136 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When the app starts with a Queued job in its database, then that job runs to Succeeded or Failed.
  - *Check:* unit `JobRecoveryTests.QueuedJobRunsOnNextStart`.

<a id="d-req-fn-103"></a>
- **REQ-FN-103** — Local ONNX pictures run inside the Mac app. *BRD:* BRD-159 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When a creator generates with a local ONNX model on Image studio in the Mac app, then a picture is produced.

<a id="d-req-ui-119"></a>
- **REQ-UI-119** — A studio keeps waiting until its job has finished and then shows the result. *BRD:* BRD-194 · *Mockup:* mockups/image-studio.html
  - *Acceptance:* When the picture provider answers after 8 seconds on Image studio, then the studio keeps showing it is working and then shows the picture.

## Page: Video studio

<a id="d-req-fn-094"></a>
- **REQ-FN-094** — A job running when the app closed is picked up or failed with its reason. *BRD:* BRD-137 · *Mockup:* mockups/video-studio.html
  - *Acceptance:* When the app restarts with a Running job and a creator is on Video studio, then a Venice clip resumes and any other shows Failed, closed mid-job.
  - *Check:* unit `JobRecoveryTests.RunningVeniceClipResumesPolling` and `JobRecoveryTests.OtherRunningJobFailsWithReason`.

<a id="d-req-fn-095"></a>
- **REQ-FN-095** — Polling a provider runs inside the app. *BRD:* BRD-138 · *Mockup:* mockups/video-studio.html
  - *Acceptance:* When a Venice clip is queued on Video studio, then the app polls Venice until the clip is stored, with no Hangfire.
  - *Check:* unit `InAppJobQueueTests.VeniceClipIsPolledUntilStored` (fake Venice handler); `DesktopShapeRuleTests.NoHangfireReference`.

<a id="d-req-fn-055"></a>
- **REQ-FN-055** — Finished clips are joined end to end inside the app. *BRD:* BRD-173 · *Mockup:* mockups/video-studio.html
  - *Acceptance:* When a creator joins two finished clips on Video studio, then one new clip is stored whose length is the two lengths added together.
  - *Check:* unit `ClipStitchTests` "REQ-FN-055 TwoClipsJoinIntoOneOfTheirAddedLength" (two short clips made with ffmpeg on the test side); on the real Mac app the join runs through AVFoundation.

<a id="d-req-fn-114"></a>
- **REQ-FN-114** — A clip is extended through Venice. *BRD:* BRD-174 · *Mockup:* mockups/video-studio.html
  - *Acceptance:* When a creator extends a 2-second clip by 3 seconds on Video studio, then Venice gets one wan-3-0-reference-to-video job with that clip and a 5-second duration.
  - *Check:* unit `ClipStitchTests` "REQ-FN-114 ExtendQueuesOneWanReferenceJob"; live once at 480p (`Category=Live`).

<a id="d-req-ui-122"></a>
- **REQ-UI-122** — Image studio and Video studio show the finished result in their preview. *BRD:* BRD-197 · *Mockup:* mockups/video-studio.html
  - *Acceptance:* When a clip finishes on Video studio, then its preview shows that clip, ready to play.

## Page: Admin — Content policy (NSFW)

<a id="d-req-ui-107"></a>
- **REQ-UI-107** — Content policy has the twins switch, off on a fresh app. *BRD:* BRD-163 · *Mockup:* mockups/admin-policy.html
  - *Acceptance:* When the owner opens Content policy on a fresh app, then the Digital twins switch shows off.
  - *Check:* unit `DigitalTwinTests` "REQ-UI-107 ContentPolicyShowsTwinsOffOnAFreshApp"; screen check of `/admin/policy` (`data-testid="switch-digital-twins"`).

<a id="d-req-ui-134"></a>
- **REQ-UI-134** — Every Cancel in a confirm dialog or side panel is a real button that closes it and changes nothing. *BRD:* BRD-210 · *Mockup:* mockups/admin-policy.html
  - *Acceptance:* When the owner presses Cancel in a confirm dialog on Content policy, then the dialog closes and no setting changes.

## Page: Admin — RunPod & ops

<a id="d-req-ui-103"></a>
- **REQ-UI-103** — RunPod & ops shows the in-app queue. *BRD:* BRD-139 · *Mockup:* mockups/admin-ops.html
  - *Acceptance:* When an admin opens RunPod & ops, then queue depth shows the queued and running counts from the local database.
  - *Check:* unit `LocalJobQueueMonitorTests.CountsQueuedAndRunningFromTheDatabase`; headless `p3-desktop.spec.ts` "ops shows queue".

## Page: Admin — Model & Provider Registry

<a id="d-req-fn-096"></a>
- **REQ-FN-096** — HeyGen, closed-API and text-model keys are entered on Registry & providers; the RunPod key on RunPod & Ops. *BRD:* BRD-140 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin saves a RunPod key on Registry & providers, then RunPod is listed as configured with the key masked.
  - *Check:* unit `ProviderSettingsTests.SavedRunPodKeyIsConfiguredAndMasked`.

<a id="d-req-fn-097"></a>
- **REQ-FN-097** — Keys are protected by the operating system for the signed-in user. *BRD:* BRD-141 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin saves a key on Registry & providers, then the database holds only ciphertext whose unlock key the operating system keeps for that user.
  - *Check:* unit `OsKeyProtectionTests.DatabaseHoldsOnlyCiphertextAndUnlockKeyComesFromProtector`; the Keychain and DPAPI protectors themselves are checked on an unlocked machine.

<a id="d-req-fn-098"></a>
- **REQ-FN-098** — A saved key is used on the next call without a restart. *BRD:* BRD-142 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin saves a HeyGen key on Registry & providers, then the next Premium avatar job uses it without restarting.
  - *Check:* unit `ProviderSettingsTests.SavedHeyGenKeyIsUsedWithoutRestart`.

<a id="d-req-ui-104"></a>
- **REQ-UI-104** — Registry & providers carries no sentence about where keys are kept; the usage guide says it (changed 2026-11-27). *BRD:* BRD-144 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin opens Registry & providers, then no sentence about keys or the macOS Keychain shows; the usage guide's Keys section says where keys are kept.
  - *Check:* headless `p3-desktop.spec.ts` "registry key note" (`data-testid="key-protection-note"`).

<a id="d-req-fn-118"></a>
- **REQ-FN-118** — A provider is off until its key is saved and its connection test has passed (amended 2026-11-23: Connect on the provider's own screen is the only way on). *BRD:* BRD-188 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin with no HeyGen key looks on Registry & Providers, then HeyGen is not listed, and only Connect on Admin — Provider switches it on.

<a id="d-req-fn-119"></a>
- **REQ-FN-119** — On an existing library every provider without a key is switched off once, and nothing else changes. *BRD:* BRD-189 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When the app starts on a library where a provider with no key is switched on, then it is switched off and every other value stays the same.

<a id="d-req-ui-115"></a>
- **REQ-UI-115** — Test rows never show in the app a person uses. *BRD:* BRD-190 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When anyone opens Registry & providers or a studio in the Mac app, then no Stub Echo, Stub Voice or synthetic-text row shows.

<a id="d-req-ui-116"></a>
- **REQ-UI-116** — A model whose provider is not connected is not listed on Registry & Providers, and no studio offers it (amended 2026-11-23). *BRD:* BRD-191 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin opens Registry & Providers while HeyGen is not connected, then no HeyGen model is listed there and no studio offers one.

<a id="d-req-ui-117"></a>
- **REQ-UI-117** — Registry's model list has a switch "Only what I can use now", on by default. *BRD:* BRD-192 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin opens Registry & providers, then "Only what I can use now" is on and only models whose provider is connected are listed.

<a id="d-req-ui-118"></a>
- **REQ-UI-118** — Every page's title line and helper text say what it is for in plain words. *BRD:* BRD-193 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When anyone opens any screen, then its title line and helper text contain no developer words such as API, schema, node, spine or stub.

<a id="d-req-ui-128"></a>
- **REQ-UI-128** — Registry & Providers shows the connected online services, each with its models, and one button, Add provider; no switch, and no model whose provider is not connected; the computers' models are listed under them to look at only. *BRD:* BRD-204 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin opens Registry & Providers with Venice connected, then Venice shows with its models, one Add provider button shows, and no switch shows.

<a id="d-req-ui-133"></a>
- **REQ-UI-133** — The text model for scripts and captions is chosen in one place on Registry & Providers, from the chat models of connected providers only. A model shows as chosen only when it is saved; until then none is shown as chosen (changed 23 Dec 2026). *BRD:* BRD-209 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin opens the text model chooser on Registry & Providers, then it lists only chat models of connected providers.

<a id="d-req-fn-123"></a>
- **REQ-FN-123** — A model the app knows of enters a user's list only when that user adds or ticks it; nothing appears on its own when a key is saved. *BRD:* BRD-211 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin connects Venice and ticks no model on Admin — Provider, then Registry & Providers lists no Venice model.

## Page: Avatar studio

<a id="d-req-rag-006"></a>
- **REQ-RAG-006** — Script and caption writing use a text-model row from the registry. *BRD:* BRD-143 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator generates a script on Avatar studio, then the model, address and key come from the enabled text-chat registry row.
  - *Check:* unit `TextModelFromRegistryTests.ScriptUsesTheEnabledTextChatRow`.

<a id="d-req-fn-041"></a>
- **REQ-FN-041** — No twin without recorded consent from the person shown. *BRD:* BRD-161 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator creates a twin on Avatar studio without recorded consent from the person shown, then it is refused with a consent message and nothing goes to Venice.
  - *Check:* unit `DigitalTwinTests` "REQ-FN-041 TwinIsRefusedWithoutRecordedConsent" (stand-in Venice records no call).

<a id="d-req-fn-105"></a>
- **REQ-FN-105** — Twins are off until the owner turns them on. *BRD:* BRD-162 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator creates a twin on Avatar studio while the owner has not turned twins on, then it is refused saying twins are off.
  - *Check:* unit `DigitalTwinTests` "REQ-FN-105 TwinsAreOffByDefault".

<a id="d-req-fn-106"></a>
- **REQ-FN-106** — With consent and twins on, the twin is kept with its pictures, clip and voice. *BRD:* BRD-164 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator creates a twin on Avatar studio with recorded consent and twins on, then the twin is stored with its pictures, clip and the voice id Venice returned.
  - *Check:* unit `DigitalTwinTests` "REQ-FN-106 TwinIsStoredWithItsVoice"; live once at Venice's cheapest settings with the made-up character Nova (`Category=Live`).

<a id="d-req-fn-107"></a>
- **REQ-FN-107** — A twin clip says the creator's line in the twin's voice. *BRD:* BRD-165 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator makes a twin clip of a line on Avatar studio, then Venice gets one wan-3-0-reference-to-video job with the twin's pictures, clip and spoken line.
  - *Check:* unit `DigitalTwinTests` "REQ-FN-107 TwinClipQueuesOneWanReferenceJob" (the stand-in's recorded queue body).

<a id="d-req-fn-108"></a>
- **REQ-FN-108** — Consent is checked again for every twin clip. *BRD:* BRD-166 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When the person's consent is withdrawn and a creator makes a twin clip on Avatar studio, then it is refused and nothing goes to Venice.
  - *Check:* unit `DigitalTwinTests` "REQ-FN-108 WithdrawnConsentStopsATwinClip".

<a id="d-req-fn-109"></a>
- **REQ-FN-109** — A voice older than Venice's 7 days is made again from the kept sample. *BRD:* BRD-167 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a twin's voice is older than 7 days and a creator makes a twin clip on Avatar studio, then a new voice is made from the sample first.
  - *Check:* unit `DigitalTwinTests` "REQ-FN-109 OldVoiceIsMadeAgainFirst".

<a id="d-req-fn-042"></a>
- **REQ-FN-042** — Shots of one subject are made in order and joined into one video. *BRD:* BRD-168 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator assembles three shots for one character on Avatar studio, then one video is stored made of the three shots in order, all of that character.
  - *Check:* unit `MultiShotTests` "REQ-FN-042 ThreeShotsJoinIntoOneVideoOfOneCharacter"; live once with Nova at 480p, 2 s per shot.

<a id="d-req-fn-110"></a>
- **REQ-FN-110** — Each shot after the first starts on the last frame of the one before. *BRD:* BRD-169 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When the second shot of a sequence is queued from Avatar studio, then its start picture is the last frame of the first shot.
  - *Check:* unit `MultiShotTests` "REQ-FN-110 NextShotStartsOnTheLastFrame".

<a id="d-req-fn-111"></a>
- **REQ-FN-111** — A failed shot stops the sequence and names itself; earlier shots are kept. *BRD:* BRD-170 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a sequence's second shot fails on Avatar studio, then the sequence shows Failed naming shot 2 and Venice's reason, and shot 1 is kept.
  - *Check:* unit `MultiShotTests` "REQ-FN-111 FailedShotStopsTheSequenceAndKeepsEarlierShots".

<a id="d-req-fn-112"></a>
- **REQ-FN-112** — Venice's price for every shot shows before the sequence starts. *BRD:* BRD-171 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator prepares a three-shot sequence on Avatar studio, then the sum of Venice's quotes for the three shots shows before Start.
  - *Check:* unit `MultiShotTests` "REQ-FN-112 PriceOfAllShotsShowsBeforeStart".

<a id="d-req-fn-113"></a>
- **REQ-FN-113** — A twin can be the subject of a sequence. *BRD:* BRD-172 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator assembles two shots for a twin on Avatar studio, then each shot is a twin clip and the second carries the first's last frame.
  - *Check:* unit `MultiShotTests` "REQ-FN-113 TwinShotsCarryThePreviousLastFrame".

<a id="d-req-fn-117"></a>
- **REQ-FN-117** — Local voice, lip-sync and caption models run inside the Mac app. *BRD:* BRD-180 · *Mockup:* mockups/avatar-studio.html
  - *Acceptance:* When a creator renders a script with a character and a local voice on Avatar studio in the Mac app, then one narrated, lip-synced clip with timed captions is produced.

## Page: Character library

<a id="d-req-rag-007"></a>
- **REQ-RAG-007** — Character-bible search runs on the local store through TechieRag. *BRD:* BRD-145 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator searches a character's bible on Character library, then notes matching the words come back from the local SQLite store.
  - *Check:* unit `SqliteCharacterBibleTests.SearchRunsOnTheLocalStore` (word matching, owner decision 9A; meaning-based search is REQ-RAG-008).

<a id="d-req-ui-123"></a>
- **REQ-UI-123** — A character card shows the character's picture when one exists. *BRD:* BRD-198 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator opens a character with a saved picture on Character library, then its card shows that picture instead of initials.

## Non-functional

<a id="d-req-nfr-016"></a>
- **REQ-NFR-016** — The engine runs inside the desktop app: no API process, no web server, no open port. *BRD:* BRD-146
  - *Acceptance:* When the desktop project is built, then it references no ASP.NET Core host and the in-process handler answers without a socket.
  - *Check:* unit `DesktopShapeRuleTests.DesktopReferencesNoWebHost` and `InProcessEngineHandlerTests.HealthAnswersWithoutASocket`.

<a id="d-req-nfr-017"></a>
- **REQ-NFR-017** — Every route the screens call is answered in process. *BRD:* BRD-147
  - *Acceptance:* When the routes the screens call are compared with the in-process route table, then every one is present.
  - *Check:* unit `RouteParityTests.EveryRouteTheScreensCallIsAnsweredInProcess`.

<a id="d-req-nfr-018"></a>
- **REQ-NFR-018** — No key in appsettings, in code or in environment variables. *BRD:* BRD-148
  - *Acceptance:* When the source is searched, then no provider key is read from configuration and no environment variable is read.
  - *Check:* unit `KeySourceRuleTests.NoProviderKeyFromConfiguration` and `KeySourceRuleTests.NoEnvironmentVariableRead`.

<a id="d-req-nfr-019"></a>
- **REQ-NFR-019** — The AppManager id and key come from a settings file outside the repository, put into the build. *BRD:* BRD-149
  - *Acceptance:* When the desktop app is built with the git-ignored AppManager file, then the id and key are in the build and no committed file holds them.
  - *Check:* unit `SignInSettingsTests.BuildFileIsIgnoredAndEmbedded`.

<a id="d-req-nfr-020"></a>
- **REQ-NFR-020** — A test host serves the same screens and in-process engine on SQLite for headless checks only; it is never shipped. *BRD:* BRD-150
  - *Acceptance:* When the headless checks run, then they drive the test host, and the desktop project does not reference it.
  - *Check:* unit `DesktopShapeRuleTests.DesktopDoesNotReferenceTheTestHost`; headless `p3-desktop.spec.ts` runs against `tests/TrStudio.TestHost`.

<a id="d-req-nfr-021"></a>
- **REQ-NFR-021** — ComfyUI behaves exactly as before. *BRD:* BRD-151
  - *Acceptance:* When the unit tests run, then the 16 ComfyUI tests pass and no file under the ComfyUI test folder changed.
  - *Check:* `dotnet test --filter FullyQualifiedName~Comfy` (16 passed) and the sha256 of each file under `tests/unit/TrStudio.Tests.Unit/Comfy/` before and after.

<a id="d-req-nfr-022"></a>
- **REQ-NFR-022** — The desktop project builds and runs on Mac (amended 2026-11-14: Mac first). *BRD:* BRD-152
  - *Acceptance:* When the desktop project is built on a Mac, then the Mac app TrStudio.app is produced.
  - *Check:* unit `MacFirstBuildTests.DesktopProjectIsTrStudioAndTargetsMacCatalystOnAMac` and `MacFirstBuildTests.MacBuildProducesTrStudioApp` after `dotnet build TrStudio.slnx`; opening the app is one of the checks on the real app.

<a id="d-req-nfr-023"></a>
- **REQ-NFR-023** — Joining clips happens on this computer with Apple's AVFoundation; nothing is uploaded. *BRD:* BRD-175
  - *Acceptance:* When clips are joined, then no network request is made and the Mac app's joiner is AVFoundation.
  - *Check:* unit `ClipStitchTests` "REQ-NFR-023 JoiningMakesNoNetworkCallAndTheMacAppUsesAVFoundation".

<a id="d-req-nfr-024"></a>
- **REQ-NFR-024** — The app icon and the splash use the approved logo files unchanged. *BRD:* BRD-176
  - *Acceptance:* When the Mac app is built, then its icon and splash files match the approved logo files byte for byte.
  - *Check:* unit `BrandLogoTests` "REQ-NFR-024 IconAndSplashAreTheApprovedFiles" (sha256 of `src/TrStudio/Resources/AppIcon/*.svg`, `Resources/Splash/splash.svg` against `assets/brand/`); on the real app, the Dock icon.

<a id="d-req-nfr-025"></a>
- **REQ-NFR-025** — A check on the built Mac app measures real text on every screen it can reach, at the first-open level and after two Cmd+= steps (owner, 21 Nov 2026). *BRD:* BRD-184
  - *Acceptance:* When the owner runs the real-app check on Login and every screen it reaches, then it fails if text does not grow with the zoom or falls under 13 px.

<a id="d-req-nfr-026"></a>
- **REQ-NFR-026** — No check opens or changes the owner's own library: the real-app checks open the app on a named test library, and the test helpers refuse the owner's library (owner, 22 Nov 2026). *BRD:* BRD-213
  - *Acceptance:* When the owner runs the real-app checks on Login, then the app opens on a named test library and a test helper refuses the owner's library.

## Page: Other

<a id="d-req-fn-102"></a>
- **REQ-FN-102** — The desktop project builds and runs on Windows. *BRD:* BRD-158
  - *Acceptance:* When the desktop project is built on a Windows machine, then the Windows app is produced and opens on Login.
  - *Check:* deferred to the Windows version: `dotnet build src/TrStudio/TrStudio.csproj -f net10.0-windows10.0.19041.0` on a Windows machine.

## RAG / AI requirements

<a id="d-req-rag-008"></a>
- **REQ-RAG-008** — Character-bible search by meaning with an embedding model built into the app. *BRD:* BRD-160 · *Mockup:* mockups/character-library.html
  - *Acceptance:* When a creator searches a character's bible on Character library by meaning, then notes matching the meaning come back without Ollama.


## Registry & providers

<a id="d-req-fn-116"></a>
- **REQ-FN-116** — A stored provider key can be removed on Registry & providers. *BRD:* BRD-179 · *Mockup:* mockups/admin-registry.html
  - *Acceptance:* When an admin presses Remove key beside a configured provider on Registry & providers and confirms, then its stored key is deleted and the provider shows as not configured.
  - *Check:* unit `ProviderSettingsTests.RemovedKeyIsGoneAndOtherKeysStillUnlock`; browser `REQ-FN-116 a stored HeyGen key is removed on Registry & providers`.

## Page: Admin — Hardware & guided setup

<a id="d-req-ui-112"></a>
- **REQ-UI-112** — Hardware & Setup's header says what this Mac can do in plain words, with nothing about the app's inside. *BRD:* BRD-185 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When an admin opens Hardware & Setup with nothing connected, then no API pill shows and one pill says what this Mac can do, explained on hover.

<a id="d-req-ui-113"></a>
- **REQ-UI-113** — The name at the top right opens a small menu; nothing signs out on one click. *BRD:* BRD-186 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When a signed-in user clicks their first name at the top right, then a menu with Account and Sign out opens and the user stays signed in.

<a id="d-req-ui-114"></a>
- **REQ-UI-114** — The role shows beside the user's name, not beside the logo. *BRD:* BRD-187 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When a signed-in admin looks at any screen, then "admin" shows beside their first name at the top right and not beside the logo.

<a id="d-req-ui-125"></a>
- **REQ-UI-125** — Every screen's top bar shows the screen's name, or its group and the screen; never the app's name as a step. *BRD:* BRD-200 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When a signed-in user opens Hardware & Setup, then the top bar reads "Environment › Hardware & Setup" and the app's name is not a step in it.

<a id="d-req-fn-120"></a>
- **REQ-FN-120** — Once at least one provider is connected, sign-in opens Creator studio (an Operator: Registry & Providers); Hardware & Setup opens first only while nothing is connected, and then says in one plain line what to do next. *BRD:* BRD-201 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When an admin signs in with nothing connected, then Hardware & Setup opens with one plain line saying to connect a provider on Registry & Providers.

<a id="d-req-ui-126"></a>
- **REQ-UI-126** — A disk warning shows only when free space is under 20 GB, says it is too little to install a large local model, and links to nothing about cloud pods; a setup step with nothing behind it is not shown. *BRD:* BRD-202 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When an admin opens Hardware & Setup with 113 GB free, then no disk warning and no Network volume step show.

<a id="d-req-ui-127"></a>
- **REQ-UI-127** — The user menu and every list or menu opens fully inside the window at every zoom level; no screen ever scrolls sideways. *BRD:* BRD-203 · *Mockup:* mockups/admin-hardware.html
  - *Acceptance:* When a signed-in user opens the user menu at 200% zoom on Hardware & Setup, then the whole menu is inside the window and the page cannot scroll sideways.

## Page: Gallery

<a id="d-req-ui-120"></a>
- **REQ-UI-120** — Every picture shows a real thumbnail and every clip a real poster frame. *BRD:* BRD-195 · *Mockup:* mockups/gallery.html
  - *Acceptance:* When a creator opens Gallery, Projects or Comparison, then each picture shows its own thumbnail and each clip a frame taken from it.

<a id="d-req-ui-121"></a>
- **REQ-UI-121** — A clip plays and audio plays where the app shows one. *BRD:* BRD-196 · *Mockup:* mockups/gallery.html
  - *Acceptance:* When a creator opens a finished clip in Gallery, then it plays in the app.

## Page: Admin — Provider

<a id="d-req-ui-129"></a>
- **REQ-UI-129** — Add provider is a screen of its own listing Venice, HeyGen, fal.ai and, last, Custom; for a known provider the app fills in the address and the user enters only a key; only Custom asks for an address. *BRD:* BRD-205 · *Mockup:* mockups/admin-provider.html
  - *Acceptance:* When an admin picks Venice on Admin — Provider, then only a key field shows and no address field.

<a id="d-req-fn-122"></a>
- **REQ-FN-122** — One button, Connect, saves the key, tests the connection and, when the test passes, switches the provider on; a failed test says why in plain words and nothing is switched on. *BRD:* BRD-206 · *Mockup:* mockups/admin-provider.html
  - *Acceptance:* When an admin enters a wrong Venice key and presses Connect on Admin — Provider, then a plain line says why the test failed and Venice stays off.

<a id="d-req-ui-131"></a>
- **REQ-UI-131** — The provider screen then lists that provider's models: for Venice the app fetches its list and the user ticks the ones wanted; under it, Add model for one not listed, with the provider set and only plain fields (name, what it makes, the provider's model id); the settings table is filled by the app and editable only under a closed "Advanced". *BRD:* BRD-207 · *Mockup:* mockups/admin-provider.html
  - *Acceptance:* When an admin opens Add model on a connected Venice on Admin — Provider, then it asks only name, what it makes and provider model id, with Advanced closed.

<a id="d-req-ui-132"></a>
- **REQ-UI-132** — Opening a connected provider from Registry & Providers gives the same screen: change the key, test again, add or remove its models, disconnect. *BRD:* BRD-208 · *Mockup:* mockups/admin-provider.html
  - *Acceptance:* When an admin opens connected Venice from Registry & Providers, then Admin — Provider shows its key field, Connect, its models and Disconnect.
