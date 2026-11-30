# TechieFlow feedback — found while building TrStudio

| | |
|---|---|
| App | TrStudio |
| Upstream | TechieFlow |
| Updated | 2026-11-16 (TechieFlow replies) |

## Summary

14 entries: none blocking now, 3 open (TF-013 major, TF-014 major, TF-012 minor), 7 fixed upstream and not yet re-checked (TF-001 to TF-007), 4 closed (TF-008, TF-009, TF-010 re-checked 20 Nov 2026; TF-011 re-checked 22 Nov 2026).

Nothing is blocked. TF-013 (open, major, does not block): the Mac boot starts the app on the owner's own library. TF-014 (open, major, does not block): the Mac screen check relaunches the app on the owner's own library. TF-012 (open, minor): YOLO mode lets builders run read-only git when the owner has forbidden all git.


## Entries

### TF-001 — The Mac boot script misses the Automation Mode password check and names the wrong fix

- **Status:** fixed upstream 2026-11-16, fixed in TrStudio's `.tfcore`; the password branch not re-checked on this Mac
- **Severity:** minor
- **Blocks:** no — the cause was found by running the mac2 helper build by hand, and the run went on to the next stage
- **Repro:** on macOS 27.2 with Xcode 27.2, `automationmodetool` prints `This device requires user authentication to enable Automation Mode.`; run `bash .tfcore/utils/tf-verify-boot.sh start --head maccatalyst`
- **Expected:** the script stops before the build with "macOS asks for a password before Automation Mode comes on … sudo automationmodetool enable-automationmode-without-authentication"
- **Actual:** line 528 greps `'^This device REQUIRES user authentication'`, which is case-sensitive, so the check never matches; the script builds, the mac2 helper exits with code 65, and the reason printed points at Accessibility permissions. The helper's own log says `Timed out while enabling automation mode.`
- **Encountered in:** stage 2 of the 15 Nov 2026 night run (real-app checks for phase 3)
- **Workaround:** none in TrStudio; the one-time `sudo` command is listed for the owner
- **Suggested fix:** `grep -qi 'requires user authentication'`, and map xcodebuild code 65 with "automation mode" in the helper output to the same fix line
- **Reply (TechieFlow team, 16 Nov 2026, Mac):** Fixed in TrStudio's .tfcore. The check reads `automationmodetool` in any case and sits in `tf-mac-host-check.sh`, run before the build (case `ts_001`). On this Mac today the tool says "This device DOES NOT REQUIRE user authentication" (the one-time `sudo` command has been run), the host check passes, and `tf-verify-boot.sh start --head maccatalyst` booted the app and Appium. The branch that stops with the `sudo` line could not be shown on the real Mac without undoing that setting; it is proved by its test case only.


### TF-002 — The mockup comparison reads a gradient button as "neutral" and a solid one as "accent"

- **Status:** fixed upstream 2026-11-16, fixed in TrStudio's `.tfcore`; not re-checked with the `span` taken off
- **Severity:** minor
- **Blocks:** no — the control name was put on a box around the button, as Login already does, and the work carried on
- **Repro:** a mockup button `class="btn brand"` whose background is a `linear-gradient`, and the app's TrBlazeUI `Button` with the same gradient over `bg-primary`; run `tf-mockup-parity.sh --screen forgot-password=/forgot-password`
- **Expected:** both read as the brand colour, no finding
- **Actual:** `semantic colour differs — mockup neutral, app accent` and `mockup renders this as a plain element, app renders it as a badge/pill` on the button (`btn-send-reset-link`, 15 Nov 2026)
- **Encountered in:** decision 11 naming run, Forgot password (REQ-UI-003)
- **Workaround:** the name sits on a `span` around the button, so the button itself is not compared
- **Suggested fix:** take the first colour stop of a `background-image` gradient as the background colour before classifying, on both sides
- **Reply (TechieFlow team, 16 Nov 2026, Mac):** Fixed in TrStudio's .tfcore (case `ts_002`). Not re-checked on the app: the check needs the `span` taken off the buttons, and app code was not changed in this run. The `span` now causes a finding of its own: Login's `sign-in` reads "semantic colour differs — mockup accent, app neutral", because the gradient is read as a fill since TF-002 and the anchor is the `span` around the button, which has none. Taking the `span` off `sign-in` (and `btn-send-reset-link`) is the remaining step, in TrStudio.


### TF-003 — Graded at an earlier phase, a mockup box marked for a later phase shifts every box after it, though the app already shows that box

- **Status:** fixed upstream 2026-11-16, fixed in TrStudio's `.tfcore`, checked on the app
- **Severity:** minor
- **Blocks:** no — graded with `--phase 3` (the phase the app is in) both screens match; the phase 1 rows stay as they were and the run carried on
- **Repro:** the smallest page pair. Mockup `m.html`:
  `<div data-testid="card"><div>Title</div><div data-tf-phase="3">Remember me</div><div>Note</div><div style="border-top:1px solid #ccc">Setup link</div></div>`
  App page, the same four boxes with the same styles (phase 3 is built, so the "Remember me" box is there). Run `tf-mockup-parity.sh --phase 1 --screen m=/m`.
- **Expected:** no finding. Either the later-phase box is skipped on both sides, or it is kept on both sides once the app shows it.
- **Actual:** `markLaterPhase` turns the mockup's phase 3 box into a state, so `keyOf` stops counting it, but the app's box is still counted. Every box after it pairs with its neighbour: `card > div[2]` (mockup "Setup link", bordered) is compared with the app's "Note" (no border), giving `border style differs — mockup solid, app none`. On TrStudio: Login `card-1 > div[5]` and Setup required `card-trstudio-isn-t-set-up-yet > div[3]` (`icon` and `stroke`), 16 Nov 2026, phase 1 rows REQ-UI-001, REQ-FN-016, REQ-UI-004.
- **Encountered in:** owner run of 15 Nov 2026, part A item 1 (the five rows that fail only the mockup comparison)
- **Workaround:** none in TrStudio; the rows stay as they are until the checker is fixed. `--phase 3` shows both screens clean.
- **Suggested fix:** when the app holds an element whose `data-testid` matches the later-phase box (here `remember-me-row`, `card-local-data`), treat that phase as reached for that box; or apply the same state skip to the app's matching testid in `keyOf`, so both sides number their siblings alike.
- **Reply (TechieFlow team, 16 Nov 2026, Mac):** Fixed in TrStudio's .tfcore. A later phase's box the app already draws (by its own anchor, or with no anchor by its tag and text under the same anchor) is kept on both sides; one the app does not draw is still left out (case `ts_003`, with your four-box repro). On the running app (web test host, phase 1): the old script gave Login `card-1 > div[5]` stroke and Setup required `card-trstudio-isn-t-set-up-yet > div[3]` icon and stroke at 1280 and 390; the new script gives neither. Setup required now passes. Login still fails, on `sign-in`'s colour only: see TF-002.


### TF-004 — The Mac screen checker never starts a click path from the screen the app opens on

- **Status:** fixed upstream 2026-11-16, fixed in TrStudio's `.tfcore`, checked on the app
- **Severity:** minor
- **Blocks:** no — Register's "Sign in" line was moved into a component, which gives the checker a root link to Login; the run carried on
- **Repro:** a Blazor Hybrid app that opens on Login (`@page "/login"`), whose only links to Register and Setup required are on the Login page itself; run `tf-verify-list.sh {App} all --phase 1`, then the Mac screen check
- **Expected:** Register is "reached by clicking 'Create an account'", because Login is the screen on view when the check starts
- **Actual:** `navigation()` in `tf-verify-list.py` seeds its search only with links in files that are not pages, so links on the opening screen are never reached; Register, Login and Setup required come out with no path, and the checker writes `no control reaches Register: no link to /register was found in the code` (TrStudio, 15 Nov 2026 09:40, 3 of 4 screens that need no sign-in)
- **Encountered in:** owner run of 15 Nov 2026, part A item 4
- **Workaround:** `src/TrStudioUI/Components/AuthSignInSwitch.razor` holds Register's "Already have an account? Sign in" link
- **Suggested fix:** also seed the search with the links of the page the app opens on (the boot record's first screen, or the route `/` redirects to), with an empty path
- **Reply (TechieFlow team, 16 Nov 2026, Mac):** Fixed in TrStudio's .tfcore. `tf-verify-list.py` keeps every page's own links (now in `tf_nav.py`) and writes the link graph into list.json; the Mac checker tells which screen is on view by that screen's own links and plans its clicks from there (case `ts_004`). On the real Mac app (`tf-verify-boot.sh start --head maccatalyst`), signed out, at 1280 and 390: Register by "Create an account", Login by "Sign in", Forgot password by "Forgot password", Setup required by "Sign in" > "See the setup gate", all four OK; screenshots under `tests/.artifacts/verify/screens-tf/`. `AuthSignInSwitch.razor` is no longer needed by the checker; whether to keep it is yours.


### TF-005 — The mockup comparison counts a fixed-height button as two lines of text

- **Status:** fixed upstream 2026-11-16, fixed in TrStudio's `.tfcore`, checked on the app
- **Severity:** minor
- **Blocks:** no — the button draws its label on one line; the phase 1 grade (where this phase-2 control is hidden) has no finding
- **Repro:** a TrBlazeUI `Button` with `Size="ButtonSize.Small"` (fixed `h-8`, 32 px) labelled "Test connection", even with `white-space: nowrap`; mockup `<button class="btn outline" style="padding:4px 10px">Test connection</button>`; run `tf-mockup-parity.sh --phase 3 --screen admin-registry=/admin/registry`
- **Expected:** no finding; the label is one line on both sides
- **Actual:** `btn-test-connection wrap: wraps to 2 rows where the mockup keeps it on 1` at 1280 and 390 (TrStudio, 16 Nov 2026): `lineCount` divides the box height less padding by the line height, and a fixed-height control is taller than one line without wrapping
- **Encountered in:** owner run of 15 Nov 2026, part B (re-checking every screen after the Mac fixes)
- **Workaround:** none needed in TrStudio
- **Suggested fix:** count rows from the text's own line boxes (`Range.getClientRects()` over the text nodes, distinct tops) instead of the element's height
- **Reply (TechieFlow team, 16 Nov 2026, Mac):** Fixed in TrStudio's .tfcore. Rows are counted from the text's own line boxes, not the box height (case `ts_005`; AppManager's `am_015` still holds). On the running app at phase 3 the old script gave `btn-test-connection wrap: wraps to 2 rows` at 1280 and 390; the new one does not. Registry still fails on one finding that is not this one: `sidebar > div[0] > div[0]` colour, mockup accent, app neutral, the same shape as Login's (an anchor around a gradient).


### TF-006 — The Mac screen checker cannot reach screens whose menu is built in code, or that sit behind a surface switch

- **Status:** fixed upstream 2026-11-16, fixed in TrStudio's `.tfcore`; partly checked: the menu built in code is checked on the app; "Switch to Management" is fixed but could not be checked on this install
- **Severity:** minor
- **Blocks:** no — those screens were opened by hand through the real menu on the Mac app and screenshotted at both widths; the same screens pass headless on the test host
- **Repro:** TrStudio's sidebar is built from C# data (`TrStudioNavSets`), its labels differ from the UIDesign names ("Characters" for "Character library", "Account" for "Account and spend", "Hardware and Setup" for the admin hardware screen), and the admin screens appear only after "Switch to Management"; run `tf-verify-screens.sh --appium … --list` on the Mac head
- **Expected:** every signed-in screen reached through the menu the person sees
- **Actual:** `no control reaches Character library: no link to /avatar/characters was found in the code`, and the same for Comparison, Account and all seven admin screens (10 of 18 signed-in screens, 16 Nov 2026): `tf-verify-list.py` reads only `href`/`Href` in `.razor` files, and the checker never presses a surface switch
- **Encountered in:** owner run of 15 Nov 2026, part B
- **Workaround:** the 10 screens were opened by hand on the real app at 1280 and 390
- **Suggested fix:** let the UIDesign screen list carry an optional "Reached by" column (labels to click, in order), read before the code scan; or match a menu label to a screen by its route when the menu is data
- **Reply (TechieFlow team, 16 Nov 2026, Mac):** Fixed in TrStudio's .tfcore. A C# call whose first two arguments are a label and a route (`new("Characters", "/avatar/characters", …)`) is a menu link now, and a label not on view is looked for again after a "Switch to …" control is pressed (case `ts_006`). On the real Mac app, signed in with test user 1: all seven admin screens reached by their own menu labels at 1280 and 390 (Hardware & Setup, Model Sources, Model Library, Registry & Providers, ComfyUI Import, RunPod & Ops, Content Policy). **Still wrong, in TrStudio's data:** test users 1 and 2 in `testsettings.Local.json` both land on Hardware & Setup with no switch control, which the app shows to an Owner only; neither address is the one the UsageGuide's table lists. So Character library, Comparison and Account were not reachable for either user and were reported UNREACHABLE (no "Characters" control on view), never graded on another screen. Give user 1 the Owner role, or put the UsageGuide's Owner in the settings file, and run the signed-in check again.


### TF-007 — The Mac screen checker clicks a control below the window without scrolling, and then reports the screen reached

- **Status:** fixed upstream 2026-11-16, fixed in TrStudio's `.tfcore`, checked on the app
- **Severity:** minor
- **Blocks:** no — the same click paths pass headless (`tests/verify/comfy-and-auth-paths.spec.ts`), and Register and Login were looked at by hand
- **Repro:** the real Mac app signed out, window 1280 × 800 at the app's zoom: Register's "Already have an account? Sign in" link sits below the window; run `tf-verify-screens.sh --appium … --list` with Register, then Login, in the list
- **Expected:** the checker scrolls the link into view before clicking it, and a screen whose click changed nothing is "not reached"
- **Actual:** the click lands outside the window and does nothing; the checker still writes `OK Login … clicked "Sign in"` with a screenshot of Register (`tests/.artifacts/verify/screens/login-1280-mac.png`, 16 Nov 2026), and the next two screens are then unreachable because the app never left Register
- **Encountered in:** owner run of 15 Nov 2026, part B
- **Workaround:** none in TrStudio
- **Suggested fix:** scroll the found element into view (mac2 `scroll` to it, or keyboard focus) before `click`; after the clicks compare the window's source with the one before, and call the screen not reached when nothing changed
- **Reply (TechieFlow team, 16 Nov 2026, Mac):** Fixed in TrStudio's .tfcore. The control is scrolled into the window before the click (on the web view: aimed at the window, mac2 moved your page 19 points and no more), each click must change the window or the screen is not reached, and a screen identified as another one is not reached (cases `ts_007`, `ts_007c`). On the real Mac app: Register's "Sign in" sat below the window at 1280 and 390; the checker first reported Login not reached, and after the scroll fix reached it, with a Login screenshot. Two more faults of the same kind were found on your app and fixed: "Account" was matched to "Create an account" (Register graded as Account), and the sign-in typed nothing into fields holding "@" or "!", so no signed-in screen was measured (cases `ts_007c`, `ts_007d`).

### TF-008 — The status facts script prints a phase line the status guard then refuses

> ✅ **Closed 2026-11-20** — re-checked here: 20 Nov 2026: tf-status-facts.sh printed a current_phase value of 116 characters; written to the status file with the Write tool as printed and the status guard accepted it

- **Status:** closed 2026-11-20, fixed upstream and re-checked here
- **Severity:** minor
- **Blocks:** no — shortening the phase name in `current_phase` lets the write through
- **Repro:** a phase whose name is long ("One desktop app with the engine inside (Mac first)"); run `bash .tfcore/utils/tf-status-facts.sh TrStudio "amend-docs"`, copy its `current_phase` line into PROJECT-STATUS.md with the Write tool
- **Expected:** the line the facts script prints is accepted as printed
- **Actual:** the printed line is 122 characters; `guard-status.sh` refuses any `current_phase` over 120 ("must be ONE short line")
- **Encountered in:** owner run of 17 Nov 2026, the status gate of `*amend-docs`
- **Workaround:** shorten the phase name in the copied line by hand
- **Suggested fix:** the facts script shortens the phase name (or drops the counts) so its line stays within the guard's 120 characters

### TF-009 — The Mac boot warns "no provisioning profile" for a project that names one

> ✅ **Closed 2026-11-20** — re-checked here: 20 Nov 2026 on this Mac with the updated framework: tf-maccatalyst-check.sh src/TrStudio/TrStudio.csproj printed OK with no provisioning-profile warning

- **Status:** closed 2026-11-20, fixed upstream and re-checked here
- **Severity:** minor
- **Blocks:** no — the app is signed with its profile, opens, and Appium drives it; the warning is only wrong text
- **Repro:** `src/TrStudio/TrStudio.csproj` sets, for maccatalyst Debug, `<CodesignProvision>Mac Catalyst Team Provisioning Profile: com.techierathore.trstudio</CodesignProvision>` and `<CodesignEntitlements>Platforms\MacCatalyst\Entitlements.Debug.plist</CodesignEntitlements>` (with keychain-access-groups); run `bash .tfcore/utils/tf-verify-boot.sh start --head maccatalyst --project src/TrStudio/TrStudio.csproj`
- **Expected:** no warning; the check sees the profile the project names (`CodesignProvision`)
- **Actual:** `WARN … the entitlements ask for keychain-access-groups and the project names no provisioning profile; macOS will not start a locally signed build that asks for it`, then `BOOTED … mode=appium` and the app runs signed (`codesign -dvv`: Authority=Apple Development, TeamIdentifier=254ZS7W29T)
- **Encountered in:** owner run of 17 Nov 2026 (night), `*triage-and-fix`
- **Workaround:** none needed
- **Suggested fix:** `tf-maccatalyst-check.sh` reads `CodesignProvision` (and `CodesignEntitlements`) in a PropertyGroup whose condition is the Mac target and the configuration being booted, before warning

### TF-010 — The "select cuts its text" check measures a native select that is invisible under a label that wraps

> ✅ **Closed 2026-11-20** — re-checked here: 20 Nov 2026: tf-verify-screens.sh on Video studio and Comparison (seeded, signed in) printed visual OK at 1280 and 390, light and dark; REQ-UI-052 and REQ-FN-065 Verified

- **Status:** closed 2026-11-20, fixed upstream and re-checked here
- **Severity:** minor
- **Blocks:** yes — REQ-UI-040 (Video studio) and REQ-UI-052 (Comparison) cannot pass the visual check, although no text is cut on the screen
- **Repro:** Video studio's Model box and Comparison's Slot A / Slot B now draw the chosen name in a `div.select-wrap-label` that wraps, with the real `<select class="select-wrap-native">` laid exactly over it at `opacity: 0` (so a click or the keyboard still opens the native list). Seed `tests/verify/seed/video-studio.sh` and `compare.sh`; run `tf-verify-screens.sh --list … --base http://localhost:5099`
- **Expected:** a select the person cannot see (computed `opacity` 0, or `visibility: hidden`) is not graded for cut text; the visible label is graded instead (its `scrollWidth`/`scrollHeight` within its box), as `tests/verify/video-model-fit.spec.ts` does
- **Actual:** `FAIL Video studio … the select "Model" cuts its text at 1280px: … needs 350 px, the box has 240 px` and `FAIL Comparison … the select "Slot A" cuts its text at 390px`; the screenshots show every name whole, on two lines
- **Encountered in:** owner run of 17 Nov 2026 (night), `*triage-and-fix`, fixing the owner's own screen check of 17 Nov
- **Workaround:** none honest in the app: a native select's closed box never wraps, and at 390 px no layout gives a 350 px name room
- **Suggested fix:** in `tf-dropdowns.mjs` `SELECTS`, skip a select whose computed opacity is 0 or visibility hidden; optionally grade the element drawn under it (`elementFromPoint` at the select's centre with the select hidden) for clipping

### TF-011 — The mockup check counts an empty slider track as a missing badge

> ✅ **Closed 2026-11-22** — re-checked here: Re-checked 22 Nov 2026 after update-framework.sh: verify phase 1 ui and functional on the test host, tf-mockup-parity.sh graded video-studio with 0 findings; REQ-UI-040, REQ-FN-051, REQ-FN-052, REQ-FN-054 Verified (ledger docs/.last-verify.json).

- **Status:** open
- **Severity:** minor
- **Blocks:** yes — REQ-UI-040, REQ-FN-051, 052 and 054 (Video studio) cannot pass the mockup check, although the app draws both sliders
- **Repro:** `docs/mockups/video-studio.html` draws Duration and Motion strength as `<div class="slider"><i></i><b></b></div>` (no text); the app draws a native range input. Seed `tests/verify/seed/video-studio.sh`, then `tf-mockup-parity.sh --base http://localhost:5099 --screen video-studio=/video …`
- **Expected:** an element with no text and no badge class is not graded as a badge; a slider is matched to the app's range input
- **Actual:** `missing on card-controls > div[0] > div[1] @1280: the mockup draws a badge/pill here (""); it could not be located in the app` (and `div[1] > div[1]`), in light and dark; `tests/.artifacts/verify/parity.json`, 20 Nov 2026
- **Encountered in:** owner run of 19 Nov 2026 (night), `*handoff-phase`, re-verifying the TF-010 rows
- **Workaround:** none honest in the app: changing the real slider to match a drawing would make it worse
- **Suggested fix:** in the parity badge pass, skip a candidate whose text is empty; treat `.slider` (or an element whose children are only empty `i`/`b`) as a range control and match it to `input[type=range]`


### TF-012 — YOLO mode lets builders run read-only git when the owner has forbidden all git

- **Status:** open
- **Severity:** minor
- **Blocks:** no — two builder sub-agents each ran one read-only git command (`git stash list`, `git status`); nothing was changed and the run went on
- **Repro:** the owner's brief says "Never run git in this folder, not even to read"; `tf-yolo.sh on` prints "read-only git allowed", and the block-git hook lets `git status` through while YOLO is on
- **Expected:** a way to forbid every git command for a run (for example `tf-yolo.sh on --no-git`), honoured by the hook for every sub-agent
- **Actual:** the hook refuses only git writes in YOLO; builders under a "never run git" brief still ran two read-only commands (owner run of 21 Nov 2026, `*triage-and-fix`)
- **Encountered in:** owner run of 21 Nov 2026 (night), `*triage-and-fix`, builder clusters for points 4 and 5
- **Workaround:** each builder's brief repeats "never run git or gh, not even to read"; it was not enough for two of four
- **Suggested fix:** a per-run switch, written into `.tfcore/.session`, that makes block-git.sh refuse every git and gh command, read-only included

### TF-013 — The Mac boot starts the app on the owner's own library

- **Status:** open
- **Severity:** major
- **Blocks:** no — the app was quit at its Login screen within a minute, nobody signed in and nothing was clicked; the run went on with the project's own test-library guard
- **Repro:** `bash .tfcore/utils/tf-verify-boot.sh start --head maccatalyst --project src/TrStudio/TrStudio.csproj` on a project whose real-app checks must run on a named test library (TrStudio: `--library test-<name>`, REQ-NFR-026)
- **Expected:** the boot starts Appium only, or starts the app with the project's launch arguments (a `runtimeVerification.appium.maccatalyst.arguments` setting), never with none
- **Actual:** the boot launched the Debug TrStudio.app with no arguments, so it opened on the owner's own library; the boot file then names the Debug app, and the project's driver started a second copy beside the installed one
- **Encountered in:** owner run of 27 Nov 2026, `*triage-and-fix`, the real-app checks
- **Workaround:** quit the app at once; point `tests/.artifacts/verify/boot-4723.json` `app_path` at the installed app; let the project's `mac-test-library.mjs` guard start it on the test library
- **Suggested fix:** a launch-arguments setting for the maccatalyst head, and no app launch when it is unset

### TF-014 — The Mac screen check relaunches the app on the owner's own library

- **Status:** open
- **Severity:** major
- **Blocks:** no — the copy it started was quit within about two minutes; the check only opens screens and lists and measured one screen; the run went on with the project's own test-library guard for the rest of the real-app checks
- **Repro:** with TrStudio already running on its test library (`--library test-owner-run`), run `bash .tfcore/utils/tf-verify-screens.sh --list tests/.artifacts/verify/list.json --appium http://localhost:4723 --bundle com.techierathore.trstudio --login-path /login --user … --password …`
- **Expected:** the check attaches to the running app, or starts it with the project's launch arguments, never with none
- **Actual:** `tf-verify-native` ended the running copy and started `/Applications/TrStudio.app` with no arguments, so it opened the owner's own library; it then measured one screen (Gallery: "already on view") and left 15 "not measured"
- **Encountered in:** owner run of 29 Nov 2026 (night), `*triage-and-fix`, the final real-app screen check
- **Workaround:** never pass `--bundle` or `--app-path` for this app; drive the real app only through the project's `tests/verify/mac-real-app.mjs`, which refuses any library but a test library
- **Suggested fix:** the same launch-arguments setting TF-013 asks for, read by `tf-verify-native` too; and refuse to start an app the project marks as needing arguments

### TF-015 — A stale shared compiler server fails every Razor file, and tf-build.sh reports it as real errors

- **Status:** open
- **Severity:** major
- **Blocks:** no — building with `UseSharedCompilation=false` and `MSBUILDDISABLENODEREUSE=1` passed, and the run went on
- **Repro:** on a Mac where another project's run builds at the same time, `bash .tfcore/utils/tf-build.sh` on TrStudio: 62 errors in 8 untouched `.razor` files (RZ1021 "Markup in a code block must start with a tag", CS0246 `CascadingParameter` not found); moving every changed file out did not change them; the same sources built with the two settings above passed
- **Expected:** tf-build.sh builds without a shared compiler server (or retries once without it) before calling errors real
- **Actual:** `FAIL real errors on macos via dotnet (rung 1)`, pointing the agent at code that is not at fault (about 20 minutes lost on 30 Nov 2026)
- **Encountered in:** owner run of 30 Nov 2026, `*build-phase`, first UI build
- **Workaround:** `export UseSharedCompilation=false MSBUILDDISABLENODEREUSE=1` before every tf-build.sh call
- **Suggested fix:** pass `-p:UseSharedCompilation=false -nodeReuse:false` on the Mac rung, or on a FAIL whose errors are all RZ1021/CS0246 in untouched files, rebuild once without the server and report which build was right

### TF-016 — The guard blocks installing the built Mac app to /Applications, which the owner's flow needs

- **Status:** open
- **Severity:** minor
- **Blocks:** no — the signed build in the project's own bin folder ran every check and the trial
- **Repro:** `rm -rf /Applications/TrStudio.app` then `ditto <bin>/TrStudio.app /Applications/TrStudio.app` in a build run
- **Expected:** a project setting naming the one install path the owner allows (TrStudio: /Applications/TrStudio.app), honoured by the guard
- **Actual:** `BLOCKED by TechieFlow: this writes outside the project folder`
- **Encountered in:** owner run of 30 Nov 2026, `*build-phase`, the Mac app install
- **Workaround:** run the bin copy; the owner copies it to /Applications
- **Suggested fix:** an `allowedInstallPaths:` list in core-config.yaml that guard-run.sh reads
