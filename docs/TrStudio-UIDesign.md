# TrStudio — UI Design

| | |
|---|---|
| App | TrStudio |
| Kind | app |
| Size | Large |
| Phase | 1 of 2 |
| UI library | TrBlazeUI (.NET 10 Blazor, Tailwind v4, shadcn/ui design language) |
| Theme | both (dark by default, light by toggle) |

Each screen has a mockup in `docs/mockups/` styled like TrBlazeUI, and an entry below mapping every region to a TrBlazeUI control. The build reproduces the mockup; the verifier compares the built screen to it. Phase 2 (Venice) adds controls to five screens; they are described in those entries and marked `data-tf-phase="2"` in the mockups.

## Design system

- **Layout shell:** collapsible left `Sidebar` (`SidebarProvider`, `SidebarHeader`, `SidebarContent`, `SidebarFooter`) beside `SidebarInset` with a top header (sidebar trigger, breadcrumb, theme toggle, user menu). One role-gated app: creator and admin items share the shell; the auth screens and the setup gate have no sidebar.
- **Theme:** dark by default with a persisted light toggle; brand is a violet to fuchsia gradient, theme-tuned per canvas (full palette in the Branding guide).
- **Shared controls:** `Card`, `Button` (brand gradient for the one primary action; Outline and Ghost for the rest), `Badge`, `Tabs`, `Select`, `RadioGroup`, `Input`, `Textarea`, `Slider`, `Switch`, `Combobox`, `FileUpload`, `DataTable`, `Progress`, `Skeleton`, `Spinner`, `Alert`, `Dialog`, `Sheet`, `Toast`, `Empty`, `LucideIcon`.
- **Tier control:** a `RadioGroup` of Fast, High and Premium with a cost and time hint per option, on Avatar and Video studios.
- **Provider routing:** an Info `Alert` or `Badge` appears whenever a job goes to a cloud provider (HeyGen, the aggregator, and from phase 2 Venice).
- **Rules:** 12px radius, 14px body text, cards spaced on a 4px grid; below 860px the multi-column studios stack into one column and tables scroll inside their card, never the page.

## Screens

### Screen: Register (/register)

**Mockup:** [docs/mockups/register.html](./mockups/register.html) · **Role(s):** new user · **BRD:** BRD-83 · **REQ:** REQ-UI-002

**Layout (one line):** centered single `Card` (matches Login); name/email/password/confirm fields; **account-type selector (Creator / Admin)**; create-account button; "already have an account? Sign in" link, with no text about how sign-in works inside (23 Nov 2026, BRD-199). Creates the account via the AppManager API.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Brand | `LucideIcon` + heading | "Create your TrStudio account" | — |
| Name | `Field` + `Input` | `objName` | invalid → `FieldError` |
| Email | `Field` + `Input` (Email) | `objEmail` | duplicate → `Alert` (Danger) |
| Password / confirm | 2× `Field` + `Input` (Password) | `objPassword`, `objConfirm` (RSA-encrypted) | mismatch → `FieldError` |
| Account type | `RadioGroup` or segmented `Tabs` (Creator / Admin-Operator) | `objRole` — the AppManager role the account is provisioned with | hint text explains the difference |
| Submit | `Button` (brand gradient, Submit) | "Create account" (→ AppManager API) | loading → `Spinner` |
| Switch link | `Button` (Link) | "Already have an account? Sign in" → `/login` | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Account type | choice (Creator / Studio) | yes | one of the listed types |
| Full name | text | yes | 1 to 120 characters |
| Email | email | yes | valid email; must not already exist (EMAIL_EXISTS alert) |
| Password | password | yes | AppManager password policy |
| Confirm password | password | yes | must equal Password |

**Notes / interactions:** registration is a child-app call to the AppManager API; no local password store. The chosen **account type decides the role** and therefore the BRD-84 landing after sign-up — the mockup demonstrates it: Create account as Creator → `/avatar`, as Admin → the setup landing. **Empty/loading/error:** disabled until valid; `Alert` on AppManager error (e.g. email exists).

### Screen: Login (/login)

**Mockup:** [docs/mockups/login.html](./mockups/login.html) · **Role(s):** all · **BRD:** BRD-57 · **REQ:** REQ-UI-001

**Layout (one line):** centered single `Card` on a warm canvas; brand mark; email/password fields with Forgot password; Remember me; primary sign-in button; one divider, then "New to TrStudio? Create an account" (changed 23 Nov 2026, BRD-199: no text about how sign-in works inside and no setup link).

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Brand | `LucideIcon` + heading | "TrStudio" logo + tagline | — |
| Email | `Field` + `Input` (Email) | `objEmail` | invalid → `FieldError` |
| Password | `Field` + `Input` (Password) | `objPassword` (RSA-encrypted in transit) | invalid → `FieldError` |
| Submit | `Button` (primary, Submit) | sign in | loading → `Spinner` |
| Divider and register link (phase 3) | `Separator` + `Button` (Link) | one divider, then "New to TrStudio? Create an account" → `/register` | `divider-create-account` |
| Missing settings (phase 3) | `Alert` (Warning) | build has no AppManager id or key; Sign in disabled | `alert-missing-sign-in-settings` |
| Unreachable (phase 3) | `Alert` (Danger) | AppManager cannot be reached | `alert-sign-in-unreachable` |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Email | email | yes | valid email |
| Password | password | yes | not empty; Sign in disabled until both fields are valid |
| Remember me | checkbox | no | keeps the sign-in on this computer for 30 days |

**Notes / interactions:** no local password store; the generic superadmin `admin@appmanager.local` signs in here too. **Login has no role selector** — the role comes from the AppManager account; on success the user is routed to their **role-based default landing page (BRD-84)** (Owner/Creator → `/avatar`, Operator/Admin → `/admin/ops`, or into the first-run setup gate BRD-85). The mockup's Sign-in demonstrates the owner path (redirects to `/avatar`); the role-specific landings are demonstrated on the Register screen's account-type selector. "Forgot password?" links to the Forgot-password screen. **Empty/loading/error:** disabled button until both fields valid; `Alert` on auth failure.

### Screen: Forgot password (/forgot-password)

**Mockup:** [docs/mockups/forgot-password.html](./mockups/forgot-password.html) · **Role(s):** all · **BRD:** BRD-57 · **REQ:** REQ-UI-003

**Layout (one line):** centered single `Card` (matches Login); email field + "Send reset link"; back-to-login link (23 Nov 2026, BRD-199: no text about how sign-in works inside).

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Brand | `LucideIcon` + heading | "Reset your password" | — |
| Email | `Field` + `Input` (Email) | `objEmail` | invalid → `FieldError` |
| Submit | `Button` (primary, Submit) | "Send reset link" (→ AppManager API) | loading → `Spinner`; sent → `Alert` (Success) |
| Back link | `Button` (Link) | "← Back to sign in" → `/login` | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Email | email | yes | valid email; the reply never says whether the account exists |

**Notes / interactions:** the reset itself is an AppManager flow (child-app API); this screen only requests it and confirms. **Empty/loading/error:** disabled until a valid email; confirmation `Alert` after submit.

### Screen: Setup required (first-run gate) (/setup-required)

**Mockup:** [docs/mockups/setup-required.html](./mockups/setup-required.html) · **Role(s):** Creator (pre-setup) · **BRD:** BRD-85 · **REQ:** REQ-UI-004

**Layout (one line):** centered `Card` (no sidebar — the creator has no usable nav yet): headline "TrStudio isn't set up yet", ask-your-admin copy, sign-in-as-admin CTA + re-check button, 3-step admin hint.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Status | `Badge` | "Waiting for admin setup" | — |
| Message | heading + `TypographyMuted` | no model sources / models configured; ask your admin or sign in as an admin | — |
| Actions | `Button` (primary) + `Button` (outline) | "Sign in as admin" → `/login`; "Check again" re-runs the gate | checking → `Spinner` |
| Admin steps hint | `Card` + numbered list | enable a source → install a model → registry row | — |
| Local data (phase 3) | `Card` + monospace path + `Badge` | the user's data folder; library ready | problem → folder and reason |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| none — display only | — | — | "Check again" re-runs the setup check |

**Notes / interactions:** shown to Creators whenever the BRD-85 gate fails (no enabled source or no ready registry model); admins are never sent here — they are routed into guided setup instead. **Empty/loading/error:** this screen IS the empty state; "Check again" re-evaluates and forwards to `/avatar` once setup completes.

### Screen: Avatar studio (/avatar)

**Phase 3 additions (17 Nov 2026, marked `data-tf-phase="3"`):** a **Digital twin** card (`card-digital-twin`: `badge-twins-off` while the owner has twins off, `alert-twin-consent` on a consent refusal, `input-twin-name`, `input-twin-person`, file pickers `file-twin-pictures` / `file-twin-clip` / `file-twin-voice`, `btn-create-twin`, `table-twins`, `input-twin-line`, `btn-make-twin-clip`) and a **Multi-shot** card (`card-multi-shot`: `select-shot-subject`, `list-shots`, `btn-add-shot`, `text-sequence-price`, `btn-start-sequence`, `badge-sequence-state`). Both are TrBlazeUI `Card`, `Input`, `Select`, `Button`, `Badge`, `Alert` and `Table`. Empty: no twins yet, one empty shot line. Error: the consent or "twins are off" alert; a failed shot names its number and Venice's reason.

**Mockup:** [docs/mockups/avatar-studio.html](./mockups/avatar-studio.html) · **Role(s):** Creator/Owner · **BRD:** BRD-27..33, BRD-30, BRD-53, BRD-55, BRD-63 · **REQ:** REQ-UI-010

**Layout (one line):** three-column working surface — left: character + voice pickers; center: script editor + preview player; right: tier selector + job/cost panel.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Sidebar nav | `Sidebar` + `SidebarMenu` | Avatar / Characters / Image / Video / Voice · Gallery / Projects / Account | active item highlighted |
| Character picker | `Card` + `Avatar` + `Button` ("Change") | selected Character thumbnail + name + realism `Badge` | empty → `Empty` "create a character" |
| Voice picker | `Select` + `Button` ("Generate voice") | chosen voice + language (EN/HI) | generating → `Spinner` |
| Script editor | `Textarea` + script-assist `Button` | `objScript` (EN/HI) | assist → TechieRag suggestion inline |
| Preview | video player `Card` | rendered clip / placeholder | loading → `Skeleton`; rendering → `Progress` |
| Tier selector | `RadioGroup` (Fast/High/Premium) | `objTier` + per-tier cost/eta hint | Premium → `Badge` "HeyGen" |
| Provider banner | `Alert` (Info) | "Routed to HeyGen (closed API)" when Premium | hidden for local |
| Job panel | `Card` + `Button` ("Render") + cost estimate | estimate before run | over cap → `Alert` (Warning) |
| Captions / export | `Switch` (captions) + `Select` (aspect) + `Button` ("Export MP4") | EN/HI captions, 9:16/1:1/16:9 | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Character | picker | yes | an existing character |
| Preset voice | select | yes | a preset or consented cloned voice |
| Script | textarea | yes | 1 to 5,000 characters, English or Hindi |
| Tier | radio (Fast / High / Premium) | yes | tier allowed by the licence |
| Captions | switch | no | — |
| Aspect ratio | select (9:16 / 1:1 / 16:9) | yes | one of the listed values |

**Notes / interactions:** the tier selector swaps the provider underneath (Fast=Mac, High=RunPod, Premium=HeyGen); cost estimate shown before render; provenance stamped on export. **Empty/loading/error:** character empty-state; render `Progress` with live eta; `Alert` on safety block.

#### This Mac (TechieRag) (owner, 29 Dec 2026; BRD-368)

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Where it runs | one more choice button `btn-techierag` "This Mac (TechieRag)" beside the existing choices, today Local and Paid (REQ-UI-159). The older Fast · High · Premium wording above (tier control, BRD-30) was replaced by Local and Paid on the owner's word of 27 Nov 2026 and is kept here as written; the owner's 29 Dec words "beside Fast, High and Premium" mean beside Local and Paid today | nothing is removed | picked → the model list holds only MiniMax H3 · This Mac (TechieRag) |
| Choice line | `text-tier-detail` | "Made on this Mac by TechieRag from the character's kept picture and kept voice. A script longer than 15 seconds is made in parts of whole sentences and joined in order. About 15 minutes for each part." | — |
| Progress line | `avatar-techierag-line` | which part is being made and its step, e.g. "Part 2 of 3: denoise 14 of 30", or "Waiting for the one before: …" | failure → TechieRag's plain line (BRD-370) |

### Screen: Character library (/avatar/characters)

**Mockup:** [docs/mockups/character-library.html](./mockups/character-library.html) · **Role(s):** Creator · **BRD:** BRD-27, BRD-55 · **REQ:** REQ-UI-011

**Layout (one line):** responsive grid of character `Card`s with a "New Character" action; each card shows the locked identity reference + realism badge.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Toolbar | `Button` ("New Character") + `Input` (search) | filter | — |
| Character grid | grid of `Card` + `Avatar` + `Badge` | name, photoreal/stylized badge, reference set | empty → `Empty` |
| New / edit | `Dialog` | image-gen prompt, realism `RadioGroup`, seed/LoRA lock | saving → `Spinner` |
| Character bible | `Sheet` (right) | RAG persona voice/wording notes (TechieRag/PgVector) | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Search | text | no | free text |
| Name | text | yes | 1 to 80 characters |
| Realism | select | yes | synthetic photoreal or stylized |
| Image prompt | textarea | yes | 1 to 2,000 characters |
| Seed lock | number | no | whole number |
| LoRA | select | no | an installed LoRA |

**Notes / interactions:** identity lock = reference set + seed/embedding (+ optional LoRA); realism flag scopes model + safety class. **Empty/loading/error:** empty-state CTA; skeleton cards while loading.

#### This Mac (TechieRag) (owner, 29 Dec 2026; BRD-365)

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| New Character · Picture model | one more `Select` item "SD-Turbo · This Mac (TechieRag)" | today's default model stays the default | — |
| Price line | `text-picture-techierag` | "The picture is made by SD-Turbo on this Mac (TechieRag). Nothing is paid and nothing leaves this Mac." | — |
| Progress line | `character-techierag-line` | TechieRag's fetch or drawing step, "Waiting for the one before: …", then "Made by SD-Turbo on this Mac in N seconds." | failure → TechieRag's plain line |

The picture is kept as the character's picture like any other; a kept picture is never replaced (BRD-337). A new picture that follows a kept picture is not yet given by TechieRag (TR-RAG-008).

### Screen: Image studio (/image)

**Mockup:** [docs/mockups/image-studio.html](./mockups/image-studio.html) · **Role(s):** Creator · **BRD:** BRD-16..21 · **REQ:** REQ-UI-020

**Layout (one line):** left prompt+params panel (dynamic from registry schema); center canvas (generate / I2I / inpaint mask); right results strip with seed grid.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Model + params | `Select` (model) + dynamic `Field`s (`Input`/`Slider`/`Switch`) | registry params schema | schema-driven render |
| Prompt composer | `Textarea` + `Button` ("Generate") | `objPrompt` | generating → `Progress` |
| Canvas | `Card` + tool `Toolbar` (mask/inpaint) | image + mask layer | empty → placeholder |
| Conditioning | `Tabs` (ControlNet: pose/depth/edges) + `FileUpload` | reference image | — |
| Upscale | `Button` ("Upscale 2K/4K") | face-restore | processing → `Spinner` |
| Results | grid of `Card` + seed `Badge` | batch/grid variations | reproduce via seed |
| Export | `Select` (1:1/4:5/9:16/16:9) + `Switch` (bg-remove) + `Button` | preset export | — |
| Venice models (phase 2) | `Select` items + `Badge` | "Cloud · Venice" rows (BRD-99..104) | hidden on mask |
| Cloud notice (phase 2) | `Alert` (Info) | prompt goes to Venice (BRD-117) | — |
| Venice failure (phase 2) | `Alert` (Danger) | Venice's reason (BRD-113) | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Model | select | yes | an enabled, ready registry row for the task |
| Prompt | textarea | yes | 1 to the model's prompt limit |
| Seed | number | no | whole number; empty means random |
| Sampler | select | no | values from the model's parameter schema |
| Aspect preset | select | yes | 1:1 / 4:5 / 9:16 / 16:9 |
| Mask / reference picture | file | no | PNG or JPEG, under 8 MB |
| Venice model (phase 2) | select entry | no | listed only for tasks its row allows |

**Notes / interactions:** params auto-render from the registry schema (NFR-09); seed shown for reproducibility. **Empty/loading/error:** canvas placeholder; per-tile skeletons.

**Phase 2 (Venice, BRD-93 to BRD-117):** Venice rows in the model list, offered only where their row allows; cloud notice; Venice's reason on failure.

#### This Mac (TechieRag) (owner, 29 Dec 2026; BRD-364, BRD-370, BRD-371)

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Model | one more `Select` item "SD-Turbo · This Mac (TechieRag)" | today's default model stays the default | — |
| Where it is made | plain line `image-techierag-where` in place of the ComfyUI server picker | "Made inside TrStudio on this Mac by TechieRag; no ComfyUI server is used." | shown only while SD-Turbo is picked |
| Progress | line `image-techierag-line` + `Button` `btn-techierag-cancel` | the fetch, then the drawing steps, or "Waiting for the one before: …"; at the end "Made by SD-Turbo on this Mac in N seconds." | Cancel stops a fetch at once; a picture already being drawn finishes (about ten seconds) |
| Result tile | `result-server` | "Made on This Mac (TechieRag)" | — |

Size is a multiple of 64 (512 × 512 at first); steps 4 at first. A refusal names what is wrong, in one line (BRD-370).

### Screen: Voice studio (/voice)

**Mockup:** [docs/mockups/voice-studio.html](./mockups/voice-studio.html) · **Role(s):** Creator · **BRD:** BRD-22..26, BRD-62 · **REQ:** REQ-UI-030

**Layout (one line):** top text+language controls; center voice list + waveform player; a clone panel with a consent gate for real people.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Text + language | `Textarea` + `Select` (EN/HI/Hinglish) | `objText`, `objLang` | — |
| Voice picker | `Combobox` (preset voices) | routed model hidden behind one control | — |
| Controls | `Slider` (speed) + `Select` (emotion/style) | emotion/speed | disabled if unsupported |
| Player | `Card` + waveform + `Button` ("Play") | generated audio | generating → `Progress` |
| Clone panel | `Dialog` + `FileUpload` (sample) | clone from sample | real-person → consent gate |
| Consent gate | `AlertDialog` + `Checkbox` | recorded consent (evidence) | blocks until confirmed |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Text | textarea | yes | 1 to 5,000 characters |
| Language | select | yes | English / Hindi / Hinglish |
| Voice | select | yes | a preset or consented clone |
| Emotion | select | no | disabled when the voice does not support it |
| Clone sample | file | no | audio file; real person needs consent |
| Synthetic character / consent | checkbox | yes for a real person | must be ticked before cloning |

**Notes / interactions:** synthetic/preset voices need no gate; real-person clone requires recorded consent (BRD-62). **Empty/loading/error:** `Alert` if consent missing; spinner while synthesizing.

### Screen: Video studio (/video)

**Phase 3 (`data-tf-phase="3"`):** **Make a clip longer** (`card-join-extend`): join clips on this Mac (`select-join-clips`, `btn-join-clips`, `text-joined-length`) or extend one with Venice (`select-extend-clip`, `select-extend-seconds`, `btn-extend-clip`). Fewer than two clips, or extending one over 15 s, is refused.

**Mockup:** [docs/mockups/video-studio.html](./mockups/video-studio.html) · **Role(s):** Creator · **BRD:** BRD-42..46, BRD-30 · **REQ:** REQ-UI-040

**Layout (one line):** left I2V/T2V controls + tier selector; center timeline/editor; right export panel.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Mode | `Tabs` (Image→Video / Text→Video) | `objMode` | — |
| Controls | `Slider` (duration/motion) + `Select` (aspect) + `FileUpload` (first/last frame) | conditioning | — |
| Tier selector | `RadioGroup` (Fast/High/Premium) | `objTier` | closed-API → `Alert` |
| Timeline / editor | `Card` + `Toolbar` (trim/join/reframe) | clip segments + audio track | empty → placeholder |
| Post | `Switch` (interpolate) + `Button` ("Upscale") | RIFE/FILM + upscale | processing → `Progress` |
| Export | `Button` ("Export MP4") | platform format | — |
| Model picker (phase 2) | `Select` + `Badge` | rows for mode and character (BRD-105..108) | — |
| Model limits (phase 2) | `Select`s | row's allowed values (BRD-109) | — |
| Venice render (phase 2) | `Progress` | progress (BRD-106) | failure → `Alert` |
| RunPod computer, Image→Video (BRD-327) | `Select` + 2× `Textarea` | `field-video-model`: complete sets; `rented-video-prompt`; `rented-spoken-line` (H3); hides frames, controls, post-processing | `render-progress`; no set → `retry-video-models` |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Mode | tabs | yes | — |
| Prompt | textarea | yes | 1 to 2,000 characters |
| Spoken line | textarea | H3 on RunPod | not empty |
| First / last frame | file | Image to video, except on RunPod | PNG or JPEG |
| Duration | select | yes | values the model allows |
| Aspect | select | yes | values the model allows |
| Tier | radio | yes | allowed by the licence |
| Model (phase 2) | select | yes | rows for the mode |
| Character (phase 2) | select | no | existing |
| Resolution (phase 2) | select | yes | values the picked row allows |

**Notes / interactions:** add audio from Voice studio. **Empty/loading/error:** timeline placeholder; render progress with eta.

#### This Mac (TechieRag) (owner, 29 Dec 2026; BRD-366, BRD-367, BRD-370, BRD-371)

**Model list:** one more item "MiniMax H3 · This Mac (TechieRag)"; the other models stay. It is picked at first for a talking shot (a character with a kept voice sample is picked); another can still be picked. Picking it shows the panel `techierag-shot` in place of the prompt:

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Direction | `Textarea` `techierag-direction` | placeholder "Scene, action, camera. Put the spoken line in quotes, and name the people Picture 1, Picture 2." | Make is off while it is empty |
| Pictures of the people | a tick per character with saved pictures (`techierag-picture-…`) | up to 9 pictures; the first and last frame picked on the left come first | — |
| Voice samples (none to three) | a tick per character's kept voice (`techierag-voice-…`) + file pick `techierag-voice-file` | "Each 2 to 15 seconds, 15 seconds together. Without one, TechieRag makes the sound itself." | at most three |
| Seconds (up to 15) | number `techierag-seconds` | the shot's length | — |
| Width × height (multiples of 32) | two numbers `techierag-width`, `techierag-height` | 480 × 864 at first | — |
| Make | `Button` `generate-btn` reads "Make" | starts the shot | — |
| Status | line `techierag-line` + `Button` `btn-techierag-cancel` | each stage TechieRag reports (fetch, text encoder, denoise, video VAE, FFmpeg) with its count; while another heavy job runs: "Waiting for the one before: Cartoon "<title>", scene <n>. It starts by itself when that one is finished." | Cancel stops the shot at TechieRag's next step; a refusal or engine failure is one plain line (BRD-370) |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Direction | textarea | yes | not empty |
| Pictures of the people | ticks | no | up to 9 |
| Voice samples | ticks + file | no | up to 3; each 2 to 15 s, 15 s together |
| Seconds | number | yes | 1 to 15 |
| Width × height | two numbers | yes | multiples of 32 |

The MP4 plays in the app's player. The pictures guide the look; they are not the exact first and last frame (TR-RAG-010).

### Screen: Prompt studio (/prompt-studio)

**Mockup:** [docs/mockups/prompt-studio.html](./mockups/prompt-studio.html) · **Role(s):** Creator · **BRD:** BRD-88, BRD-89, BRD-90, BRD-91, BRD-92 · **REQ:** REQ-UI-081, REQ-UI-082

**Layout (one line):** left session rail; right chat `Card` with LLM picker, thread and composer.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Session rail | `Button` (brand, "New chat") + list of `Card`s (title, model, date, delete icon) | per-user `PromptChatSession` list (BRD-81, BRD-91) | active session highlighted (`--brand-soft`); empty → `Empty` with "New chat" CTA |
| LLM picker | `Select`/`Combobox` over registry `text-chat` rows | picked LLM (BRD-89) | vision-capable → ok `Badge`; text-only → warn `Badge` |
| Vision gate | `Badge` (ok/warn) + attach `Button` (Icon) enable/disable | `visionCapable` from the registry row (BRD-90) | non-vision → attach disabled + hint text |
| Thread | chat bubbles (user = brand gradient, assistant = muted `Card`) | session message history | assistant pending → typing `Spinner`/dots; API down → `Alert` (Danger) |
| Attachment chip | thumbnail chip inside the user bubble | attached image name/size | — |
| Crafted-prompt block | bordered monospace block inside the assistant bubble | the reusable prompt text | — |
| Prompt-use actions | `Button` (Outline "Copy", Outline "Save to Library", brand "Send to Image/Avatar/Video Studio") | copy / BRD-50 preset save / studio prompt-field handoff (BRD-92) | save/send → `Toast` confirmation |
| Composer | `Textarea` + attach `Button` (Icon) + `Button` (brand, "Send") | new message | send disabled while empty/pending |
| Token usage | `Badge` (topbar month total + chat-header session total) | BRD-56 token tracking | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Language model | select | yes | an enabled text-chat registry row |
| Message | textarea | yes | not empty |
| Attached picture | file | no | vision models only; PNG or JPEG |

**Notes / interactions:** the picker lists ONLY registry rows with `task: "text-chat"` (managed on Admin — Registry, REQ-FN-074); switching to a non-vision model disables the attach control with a hint rather than failing on send; sessions are owner-scoped server-side (BRD-81); "Send to Studio" pre-fills the studio prompt (BRD-92). **Empty/loading/error:** new-session empty thread shows a "what to ask" hint; assistant typing indicator while awaiting the LLM; "LLM not configured / unreachable" renders as a clean `Alert` in-thread (mirrors REQ-RAG-001 degradation).

### Screen: Gallery (/gallery)

**Mockup:** [docs/mockups/gallery.html](./mockups/gallery.html) · **Role(s):** Creator · **BRD:** BRD-47, BRD-48, BRD-49, BRD-51, BRD-81 · **REQ:** REQ-UI-050

**Layout (one line):** filter bar; masonry/grid of asset `Card`s; detail `Sheet` with full params + reproduce; bulk-export toolbar.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Filter bar | `Input` (search) + `Select` (type/model/project) + `Badge`s | filters | — |
| Asset grid | grid of `Card` (image/video thumb) + provenance `Badge` | every output, reusable as input | empty → `Empty` |
| Detail | `Sheet` (right) | full params + one-click reproduce `Button` | — |
| Compare | `Button` → comparison view | side-by-side across seeds/providers | — |
| Bulk export | `Toolbar` + `Button` ("Export selected") | provenance metadata included | selection count `Badge` |
| Detail price (phase 2) | `Badge` + text | Venice, price (BRD-112) | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Search | text | no | free text over prompts, seeds, titles |
| Type | select | no | image / video / voice / avatar |
| Model | select | no | a registry model |
| Project | select | no | one of the user's projects |
| none new (phase 2) | — | — | provider and Venice price are display only |

**Notes / interactions:** **per-user only (BRD-81)** — the gallery shows only the signed-in user's own assets (server-side owner filter on `userId`); the header reads "My Library" to make ownership explicit. Any asset reusable as a new input; one-click reproduce from history. **Empty/loading/error:** empty-state; skeleton tiles. **Tile art (corrected 18 Nov 2026):** each tile's coloured art stands for the user's own picture, so its colour is the user's data, not part of the design; the mockup marks it as sample data.

**Phase 2 (Venice, BRD-93 to BRD-117):** provider and Venice price in the detail sheet.

### Screen: Projects (/projects)

**Mockup:** [docs/mockups/projects.html](./mockups/projects.html) · **Role(s):** Creator · **BRD:** BRD-48, BRD-81 · **REQ:** REQ-UI-051

**Layout (one line):** left: searchable project list (`Card`s with asset counts + updated dates) with a create CTA; right: selected-project detail — generation-history table with per-row one-click reproduce, plus a full run-parameters panel.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Project list | `Card` list + `Input` (search) + `Button` ("New project") | name, asset count, updated date | empty → `Empty` "create a project" |
| Project header | `Card` + `Badge`s + `Button`s (Open in Gallery / Rename / Archive) | selected project meta | — |
| Generation history | `DataTable` + `Tabs` (All/Images/Video/Voice) | asset, model, provider·tier, seed, date, per-row "Reproduce" `Button` | empty → message |
| Run parameters | `Card` + `Badge` (run id) | full parameter set of the selected run (prompt, character, model, tier, seed, resolution, voice, cost, C2PA provenance) + "Reproduce with these params" `Button` | — |
| Run provider and price (phase 2) | `Badge` + text | Venice, price (BRD-111) | — |
| Run failure (phase 2) | `Alert` (Danger) | "Venice said: …" (BRD-113) | failed runs |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Search projects | text | no | free text |
| Project name (New / Rename) | text | yes | 1 to 80 characters, unique per user |
| none new (phase 2) | — | — | provider, Venice price and Venice's reason are display only |

**Notes / interactions:** every run stores its complete parameter set, so any result reproduces in one click even after prompt tweaks (BRD-48); per-user scoped like the gallery (BRD-81). **Empty/loading/error:** empty project list CTA; history empty message.

**Phase 2 (Venice, BRD-93 to BRD-117):** provider, Venice price and Venice's failure reason in Run parameters.

### Screen: Comparison (/compare)

**Mockup:** [docs/mockups/compare.html](./mockups/compare.html) · **Role(s):** Creator · **BRD:** BRD-49 · **REQ:** REQ-UI-052

**Layout (one line):** slot toolbar (A/B asset pickers, "Add third", side-by-side/overlay toggle, sync-playback switch); two result panes side-by-side (preview + provider/tier/seed badges + cost/duration/resolution); a parameter table below with **differing rows highlighted** and identical rows collapsible. No sidebar item — reached from the Gallery's Compare action; breadcrumb `Gallery / Compare`.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Slot pickers | 2× `Select`/`Combobox` + `Button` (outline, "Add third") | the assets under comparison (from Gallery selection or picked here) | <2 picked → `Empty` state |
| View mode | segmented `Tabs` (Side-by-side / Overlay) + `Switch` (sync playback) | `objViewMode`, synced scrub for videos | — |
| Result panes | 2..3× `Card` + media preview + `Badge`s (model, provider·tier, seed, provenance) | per-asset cost / render duration / resolution rows | video → play control |
| Pane actions | `Button` (Ghost): Reproduce / Export / Open in Gallery | per-asset actions | reproduce → job submit |
| Parameter diff | `DataTable` — one row per param, differing rows highlighted (`--accent` selected style) + "N differ" `Badge` | model, provider·tier, seed, prompt/script, resolution, cost…; identical rows span both columns | `Switch` "show identical rows" |
| Verdict hint | `Alert` (Info, on-brand) | what differs in one sentence | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Asset A | select | yes | one of the user's assets |
| Asset B | select | yes | one of the user's assets |
| View | tabs (side by side / overlay) | yes | — |

**Notes / interactions:** comparison is across models/seeds/providers of the *same* creative intent (BRD-49) — same-seed different-model is the headline case; per-user scoped (BRD-81). **Empty/loading/error:** empty state ("select two assets in the Gallery") with a Go-to-Gallery CTA; per-pane skeleton while assets load.

### Screen: Library (/library)

**Mockup:** [docs/mockups/library.html](./mockups/library.html) · **Role(s):** Creator · **BRD:** BRD-50, BRD-81 · **REQ:** REQ-UI-053

**Layout (one line):** toolbar (search + type segmented `Tabs`: All / Prompts / Scripts / Style presets / Voice presets + "New preset" CTA); responsive grid of preset `Card`s — type tag, title, snippet/param summary, tag badges, "Use in {Studio}" + Edit actions and a use-count; empty state.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Toolbar | `Input` (search) + segmented `Tabs` (type filter) + `Button` (brand, "New preset") | filter + create | — |
| Preset grid | grid of `Card` + type `Badge` (PROMPT/SCRIPT/STYLE/VOICE) + tag `Badge`s | title, clamped snippet or param summary, use-count | empty → `Empty` |
| Prompt/script snippet | quoted text block (muted) | the reusable text, 3-line clamp | — |
| Style preset summary | text row | model + key params (guidance/steps/aspect/LUT) it locks | — |
| Voice preset row | waveform glyph + `Badge`s (language, preset-voice, consent state) | routed voice + speed/emotion | preset voices → "no consent needed" `Badge` |
| Card actions | `Button` (Ghost): "Use in {Image/Avatar/Voice} Studio" / Edit | inserts the preset into the owning studio's composer | — |
| New / edit | `Sheet` (right) | name, type `Select`, content `Textarea`/params, tags | saving → `Spinner` |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Search | text | no | free text |
| Type | tabs | no | All / Prompts / Scripts / Style / Voice |
| Preset name | text | yes | 1 to 80 characters |
| Preset text | textarea | yes | 1 to 5,000 characters |

**Notes / interactions:** "Use in Studio" routes to the studio whose composer the preset targets and pre-fills it (BRD-50); presets are per-user (BRD-81); voice presets reference Voice-studio voices — real-person cloned voices keep their consent linkage (BRD-62). **Empty/loading/error:** empty-state CTA pointing at the studio composers; skeleton cards while loading.

### Screen: Account & spend (/account)

**Mockup:** [docs/mockups/account.html](./mockups/account.html) · **Role(s):** Creator · **BRD:** BRD-52, BRD-58, BRD-59, BRD-75, BRD-249 · **REQ:** REQ-UI-060, REQ-UI-157

**Layout (one line):** profile card (from AppManager); spend KPI cards (RunPod / closed-API / total vs cap); license/tier card; usage table.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Profile | `Card` + `Avatar` | name/email (AppManager `userId`) | — |
| Library size | Profile text | Current user's library size in MB on this Mac | Omit if unavailable |
| Spend KPIs | 3× `Card` + `Progress` | RunPod $, closed-API $, total vs monthly cap | over cap → `Progress` danger |
| License | `Card` + `Badge` | subscription/tier from AppManager LicenseSvc | gated → upgrade `Button` |
| Usage table | `DataTable` | recent jobs (model/cost/duration/outcome) | empty → message |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| none — display only | — | — | profile, spend and licence are read-only |

**Notes / interactions:** license/billing read-only from AppManager; spend tracks RunPod + closed APIs against the cap. **Empty/loading/error:** skeleton KPIs; empty usage message.

### Screen: Admin — Hardware & setup (/admin/setup/hardware)

**Mockup:** [docs/mockups/admin-hardware.html](./mockups/admin-hardware.html) · **Role(s):** Operator/Admin · **BRD:** BRD-8, BRD-9, BRD-10 · **REQ:** REQ-UI-070

**Layout (one line):** top bar "Environment › Hardware & Setup"; while nothing is connected, one plain line pointing to Registry & Providers; readiness summary cards (GPU cores / unified memory / MPS-CoreML / disk); a guided-setup stepper; a disk warning only under 20 GB free.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Admin sidebar | `Sidebar` | Hardware & Setup / RunPod & Ops · Model Sources / Model Library / Registry & Providers / ComfyUI Import · Content Policy | active highlighted |
| Readiness | 4× `Card` + `Badge` (ready/warn) | detected capabilities | detecting → `Skeleton` |
| Guided setup | `Card` + steps + `Button`s | ONNX install (on Mac no Python or ComfyUI download step, decision 17B; no Network volume step, BRD-202) | running → `Progress` |
| ComfyUI (`card-comfyui-address`) | `Card` + `Input` + `Button` + `Badge` | address of a ComfyUI that runs on its own; Connect checks it and keeps it | Connected (version) / Not connected with the reason |
| Top bar (phase 3) | `Breadcrumb` | the screen's group and name, never the app's name (BRD-200) | `crumb-group`, `crumb-screen` |
| Nothing connected (phase 3) | `Alert` + link | "Nothing is connected yet" with a link to Registry & Providers (BRD-201) | `alert-nothing-connected`, only while no provider is connected |
| Disk warning | `Alert` (Warning) | under 20 GB free: too little to install a large local model; no link (BRD-202) | `alert-warn`, only under 20 GB free |
| User menu (phase 3) | `DropdownMenu` | Account, Sign out; opens inward, inside the window at every zoom level (BRD-203) | `user-menu-popup` |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| ComfyUI address | text (URL) | no | must answer `/system_stats`; a silent address keeps nothing |

**Notes / interactions:** isolated env never collides with system Python. Sign-in opens this screen first only while nothing is connected; otherwise a Creator lands on Creator studio and an Operator on Registry & Providers (BRD-201). **Empty/loading/error:** skeletons while detecting; `Alert` on install failure.

### Screen: Admin — Model Sources (/admin/sources)

**Mockup:** [docs/mockups/admin-sources.html](./mockups/admin-sources.html) · **Role(s):** Operator/Admin · **BRD:** BRD-82 · **REQ:** REQ-UI-074

**Layout (one line):** a sources-list card whose header row carries the search input and the **"＋ Add source"** button (the topbar holds only crumbs + theme toggle + user chip); clicking Add source slides in the add/edit panel beside the list; this is what the Model Library browses/installs from.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Sources list | `DataTable` or `Card` list — header row: title + `Input` (search) + `Button` ("＋ Add source") | name, type (HuggingFace/Civitai/Custom), base URL, enabled `Switch`, status `Badge` | empty → `Empty` "add a source" |
| Add / edit source | `Sheet` (opened by "＋ Add source"; hidden until then; Cancel closes) | name, type `Select`, base URL `Input`, API token `Input` (Password), `Switch` (enabled) | testing → `Spinner`; bad URL/token → `Alert` |
| Test connection | `Button` ("Test") | validates the source reachable/authorized | ok → `Badge` (ok); fail → `Alert` |
| Note | `Alert` (Info) | "Sources supply open model *files*; closed-API generation keys live under Providers" | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Search sources | text | no | free text |
| Name | text | yes | 1 to 80 characters |
| Type | select | yes | Hugging Face / Civitai / custom |
| Base URL | url | yes | starts with https:// |
| API token | password | no | write-only; shown masked after save |

**Notes / interactions:** distinct from Provider config (which holds HeyGen/aggregator *generation* keys). Tokens stored encrypted; never logged. **Empty/loading/error:** empty-state CTA; `Alert` on unreachable source.

### Screen: Admin — Model Library (/admin/models)

**Mockup:** [docs/mockups/admin-models.html](./mockups/admin-models.html) · **Role(s):** Operator/Admin · **BRD:** BRD-11, BRD-82 · **REQ:** REQ-UI-076

**Layout (one line):** search + task/source filters over a model results table (size/VRAM/license per row, one-click install); right rail with the resumable install queue and a destination (local vs RunPod network volume) card.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Filters | `Input` (search) + `Tabs` (All/Image/Video/Avatar/Voice) + `Select` (source) | browse the ENABLED sources (Hugging Face, Civitai) | no sources enabled → `Empty` → link to Model Sources |
| Results table | `DataTable` + license `Badge` + `Button` ("Install") | name, source, task, size, min VRAM, license (restrictive → warn badge) | installed → ok `Badge` |
| Pagination | `Pagination` (footer under the table) | "Showing 1–8 of 42 models" + Prev / page numbers / Next | active page highlighted |
| Install queue | `Card` + `Progress` + `Button`s (Pause/Resume/Cancel) | resumable downloads with speed + destination | paused → warn `Badge`; done → ok |
| Destination | `Card` + note | local disk vs RunPod network volume free space; >10 GB defaults to volume | over free disk → `Alert` (Warning) |
| Video set (BRD-324) | `Button` in Destination | `btn-install-video-models`: H3, Wan and start-picture files, one at a time | only with a RunPod computer picked; off while the set installs |
| Registry hand-off | `Alert` (Info) | installed models still need a Registry row before creators see them | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Search models | text | no | free text |
| Task | tabs | no | a generation task |
| Source | select | no | an enabled source |
| Destination | select | yes | a folder with enough free disk |

**Notes / interactions:** browses/installs only from sources enabled on the **Model Sources** screen (BRD-82); downloads are resumable with size/VRAM/licence shown before install (BRD-11); big models default to the RunPod network volume. **Empty/loading/error:** no-sources empty state; per-row install progress; disk-exceeded alert.

#### This Mac (TechieRag) (owner, 29 Dec 2026; BRD-363)

A card `card-techierag-models`, headed "This Mac (TechieRag)" with a "2 models" badge, sits above the model sources (Find a model and the results), shown with or without an enabled source.

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Picture row `row-techierag-picture` | name, `Button` Get / Cancel | "Picture model · SD-Turbo" | fetching → Cancel |
| Talking-shot row `row-techierag-shot` | name, `Button` Get / Cancel | "Talking-shot model · MiniMax H3" | fetching → Cancel |
| Each row | `Progress` + line `text-techierag-…-line` | the file being fetched and its MB so far; "Ready" when the files are in place | a stopped fetch carries on next time; failure → the plain line |
| Each row | line `text-techierag-…-folder` | "Folder: ~/Library/Application Support/TechieRag/models/media/sd-turbo" or "…/media/MiniMax-H3" | always shown |

Get uses the Hugging Face key saved on RunPod & Ops, if any; TechieRag sends it only to Hugging Face. SD-Turbo is about 4.9 GB and MiniMax H3 about 134 GB; the row shows their MB only once Get is pressed, because TechieRag does not yet say beforehand what is in place (TR-RAG-011).

### Screen: Admin — Model & Provider Registry (/admin/registry)

**Mockup:** [docs/mockups/admin-registry.html](./mockups/admin-registry.html) · **Role(s):** Operator/Admin · **BRD:** BRD-6, BRD-7, BRD-77, BRD-204, BRD-209, BRD-211 · **REQ:** REQ-UI-071

**Layout (one line):** changed 23 Nov 2026 (marked `data-tf-phase="3"`): top bar "Models › Registry & Providers" with one **Add provider** button; the key protection note; the text-model card; one card per connected provider listing the models the user added or ticked.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Add provider | `Button` (brand) | opens `/admin/registry/provider/new` | `btn-add-provider` |
| Key protection note | `Alert` | keys stay on this computer, protected for this user | `key-protection-note` |
| Text model | `Card` + `Select` | the model for scripts and captions, from the chat models of connected providers only (BRD-209) | `card-text-model` |
| Provider cards | `Card` + `Table` per connected provider | its added models and what each makes; Open → its Provider screen | `provider-cards`; none connected → `empty-no-provider` |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Text model for scripts and captions | select | no | a chat model of a connected provider |

**Notes:** no "Only what I can use now" switch, no key column and no Add model sheet. A model whose provider is not connected is not listed (BRD-191), and a model enters the list only when the user adds or ticks it (BRD-211). Phase 1's registry table, edit sheet and params editor and phase 2's Venice card, model row and Fill from Venice moved to Admin — Provider on 23 Nov 2026; the params editor is its closed Advanced. **States:** empty: `Empty` with Add provider · loading: skeleton cards · error: `Alert`; keys never shown.

### Screen: Admin — Provider (/admin/registry/provider/{provider})

**Mockup:** [docs/mockups/admin-provider.html](./mockups/admin-provider.html) · **Role(s):** Operator/Admin · **BRD:** BRD-205, BRD-206, BRD-207, BRD-208 · **REQ:** REQ-UI-129, REQ-FN-122, REQ-UI-131, REQ-UI-132

**Layout (one line):** new 23 Nov 2026. Left, the provider list (`/admin/registry/provider/new`); right, the selected provider (`/admin/registry/provider/{provider}`): only the fields it needs, Connect and its result, its models to tick, Add model with a closed Advanced, Disconnect. The mockup draws both states on one page.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Provider list | `Card` + links | Venice, HeyGen, fal.ai, RunPod, ComfyUI, last Custom | `provider-list` |
| What it needs | `Field` + `Input` | a key; RunPod endpoint id and key; ComfyUI its address; Custom address and key. The app fills in a known provider's address | `fields-runpod`, `fields-comfyui`, `fields-custom` |
| Connect | `Button` (brand) + result line | saves the key, tests, switches on when the test passes | `text-connect-result`; failed → `text-connect-error` |
| Provider's models | `Card` + `Checkbox` list | the provider's list (Venice fetched); ticked ones enter the user's list | `list-provider-models` |
| Add model | `Card` + `Input`, `Select` | name, what it makes, provider model id; provider set | `card-add-model` |
| Advanced | `Collapsible` (closed) + `Field` rows | settings table filled by the app | `details-advanced` |
| Disconnect | `Button` (Outline) | removes the key | asks to confirm |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Key | password | yes, except ComfyUI | masked |
| RunPod endpoint id | text | RunPod | not empty |
| ComfyUI or Custom address | url | ComfyUI, Custom | must answer the test |
| Name | text | Add model | 1 to 120 characters |
| What it makes | select | Add model | pictures, clips, voice or text |
| Provider model id | text | Add model | not empty |

**Notes / interactions:** opening a connected provider from Registry & Providers gives this screen to change the key, test again, add or remove models and disconnect (BRD-208). **Empty/loading/error:** a failed test says why in plain words; a spinner while the provider's list loads.

### Screen: Admin — ComfyUI import & debug (/admin/comfy/import)

**Mockup:** [docs/mockups/admin-comfy.html](./mockups/admin-comfy.html) · **Role(s):** Operator/Admin · **BRD:** BRD-34..41 · **REQ:** REQ-UI-072

**Layout (one line):** left: workflow drop-zone + parsed node/param list; center: input→registry-param mapping; right: run/debug panel with per-node status + WebSocket previews.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Import | `FileUpload` (drag-drop) + `Textarea` (paste JSON) | API-format workflow | parse error → `Alert` |
| Parsed inputs | `DataTable` | nodes + parameterizable inputs | — |
| Mapping | rows of `Field` (`Select` type, `Switch` required, `Input` default) | input → registry param | — |
| Run / debug | `Card` + `Button` ("Run") + per-node status list | per-node status, errors, exact JSON sent | running → `Progress` + previews |
| Missing deps | `Alert` (Warning) + `Button` ("Install") | missing custom nodes / models + hints | — |
| Save / version | `Button` ("Save as model") + `Select` (version) + `Badge` ("known-good") | register + pin | smoke → `Spinner` |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Workflow JSON | textarea / file | yes | valid ComfyUI API-format JSON |
| Parameter mapping | select per input | yes | each exposed input mapped to a parameter |
| Model name | text | yes | e.g. sdxl-portrait; unique in the registry |
| Task | select | yes | a generation task |

**Notes / interactions:** saved workflow becomes a registry model (graph hidden from end users); smoke-test before live. **Empty/loading/error:** `Alert` on parse/run errors; live WebSocket previews.

### Screen: Admin — RunPod & ops (/admin/ops)

**Mockup:** [docs/mockups/admin-ops.html](./mockups/admin-ops.html) · **Role(s):** Operator/Admin · **BRD:** BRD-12, BRD-13, BRD-14, BRD-15, BRD-75 · **REQ:** REQ-UI-073

**Layout (one line):** top spend/guardrail cards (RunPod / closed-API / cap with progress); worker health + queue depth cards; generation log table.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Spend guardrails | 3× `Card` + `Progress` | RunPod $, closed-API $, total vs monthly cap | near cap → danger + `Alert` |
| RunPod control | `Card` + `Switch` (auto-idle-stop) + `Button` (start/stop) | endpoint state (scale-to-zero) | cold-start → `Badge` "starting" |
| ComfyUI computer (BRD-321) | `Card` + `Input` + `Select` + `Button`s | key, `btn-runpod-check-account`, card, idle minutes, Start, Stop | `text-runpod-account`: result or failure; `text-runpod-stop-problem`: removal not confirmed |
| Worker health | `Card` + `Badge`s | worker status, queue depth, error rate | — |
| Generation log | `DataTable` | who/model/params/cost/duration/outcome | filter; reproduce action |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Filter by user / model | text | no | free text |
| Idle stop | switch | no | — |
| Monthly cap | number | yes | dollars, 0 or more |

**Notes / interactions:** monthly cap spans RunPod **and** closed APIs (incl. HeyGen); per-job estimate enforced before run. **Empty/loading/error:** empty log message; skeleton KPIs.

### Screen: Admin — Content policy (NSFW) (/admin/policy)

**Phase 3 addition (17 Nov 2026, marked `data-tf-phase="3"`):** a **Digital twins** card (`card-digital-twins`) with one `Switch` (`switch-digital-twins`), off on a fresh app.

**Mockup:** [docs/mockups/admin-policy.html](./mockups/admin-policy.html) · **Role(s):** Owner (personal mode only) · **BRD:** BRD-79, BRD-80 · **REQ:** REQ-UI-075

**Layout (one line):** a single content-policy `Card` — an "Unrestricted (NSFW) content mode" `Switch` (off by default) with a confirmation gate, beneath a clearly-labelled list of the floors that stay locked regardless.

**Component map:**

| Region | TrBlazeUI control | Shows / binds | States |
|--------|-------------------|---------------|--------|
| Mode toggle | `Card` + `Switch` ("Unrestricted / NSFW mode") | `objNsfwEnabled` (off by default) | disabled + note when multi-user/SaaS (auto-off) |
| Confirm gate | `AlertDialog` | "Synthetic adult (18+) personas only — confirm"; an outline **Cancel** button beside the action, with a gap, closes it and changes nothing (BRD-210) | `dialog-confirm-nsfw`, `btn-dialog-cancel` |
| Log retention (`card-log-retention`) | `Card` + `Input` (number) + `Button` | "Keep log rows for N days" (0 = for ever); Save reports rows removed; pictures and clips never removed (decision 19A) | saved / error |
| Always-locked floors | `Alert` (Warning) + list | CSAM · real-person/NCII · minors · public-figure · provenance · audit — "cannot be disabled" | static |
| Scope note | `TypographyMuted` | "Applies only to characters flagged synthetic + adult; personal mode only" | — |

**Fields:**

| Field | Type | Required | Validation |
|---|---|---|---|
| Unrestricted mode | switch | no | owner only; needs the confirmation dialog; locked off in multi-user mode |
| Keep log rows for N days | number | no | whole number 0 to 3650; 0 keeps every row |

**Notes / interactions:** toggling on requires explicit confirmation; the screen makes the non-disableable floors visible so the boundary is unambiguous; the toggle is hidden/disabled in multi-user/SaaS mode (FeatureSvc). **Empty/loading/error:** disabled state with an explanatory note when not in personal mode.

## Left out, and why

| Screen | Left out | Why |
|---|---|---|
| / | the landing page (src/TrStudioUI/Pages/Home.razor) | A welcome line and one card per sidebar group, each linking to screens that have mockups; it has no fields or controls of its own |
| /admin/setup | Name, for example Mini | The server form's placeholder wording; the mockup draws the Server name field (10 Dec 2026) |
| /admin/setup | Address, as typed | The server form's placeholder wording; the mockup draws the ComfyUI address field (10 Dec 2026) |
| /admin/setup | Speech check address (optional) | Shown only when no server with a helper is picked; the mockup draws the Local voice card with a helper (10 Dec 2026) |
| /admin/ops | Address of a port on a RunPod computer | Settings of the RunPod computer card, filled once; the mockup draws the card running (10 Dec 2026) |
| /admin/ops | Cards to try (RunPod's ids, comma between) | Shown only when the key may not read RunPod's lists; the mockup draws the list read from RunPod (10 Dec 2026) |
| /admin/ops | ComfyUI image | Shown only when the key may not read RunPod's lists; the mockup draws the list read from RunPod (10 Dec 2026) |
| /compare/versions | the Compare two versions page (src/TrStudioUI/Pages/Compare/CompareVersions.razor) | Built on 1 Jan 2027 without a mockup of its own (REQ-UI-217); it has the parts of the picture and video comparisons: two versions, the same words, two results side by side, what differs |
| /avatar/characters | Realistic or cartoon | The label above the two choices, Realistic person and Cartoon, in the New Character form; not drawn in the mockup yet (1 Jan 2027) |
| /chat | Name | The persona's name, shown only in the panel where a persona is made or changed (1 Jan 2027) |
| /chat | Something to remember | Shown only in the memory panel; while a line is added (1 Jan 2027) |
| /chat | The question for both | Shown only when two models are compared; the mockup draws one model answering (1 Jan 2027) |
| /image | Whose face or voice is in the file you added? | Shown only after a file was added for a version on this Mac; the mockup draws the form without one (1 Jan 2027) |

## Click-through flow

```mermaid
flowchart LR
  L["Login"] --> AV["Avatar studio"]
  L --> R["Register"]
  L --> FP["Forgot password"]
  R --> L
  FP --> L
  L --> SR["Setup required (first-run gate)"]
  SR --> L
  AV --> CL["Character library"]
  AV --> IS["Image studio"]
  AV --> VS["Video studio"]
  AV --> VO["Voice studio"]
  AV --> PS["Prompt studio"]
  AV --> G["Gallery"]
  AV --> PR["Projects"]
  AV --> LB["Library"]
  AV --> CR["Films"]
  RP["Realistic people"] --> CR
  AV --> RP
  AV --> AC["Account & spend"]
  G --> CMP["Comparison"]
  CMP --> G
  AV --> AH["Admin — Hardware & setup"]
  AH --> AO["Admin — RunPod & ops"]
  AH --> AS["Admin — Model Sources"]
  AH --> AM["Admin — Model Library"]
  AH --> AR["Admin — Model & Provider Registry"]
  AR --> APV["Admin — Provider"]
  APV --> AR
  AH --> ACI["Admin — ComfyUI import & debug"]
  AH --> AP["Admin — Content policy (NSFW)"]
  AC --> L
```

Sign-in lands on the role's home: Avatar studio for a Creator, Admin — Hardware & setup for an Owner or Operator while setup is incomplete, and Setup required (first-run gate) for a Creator then. Every sidebar item opens its screen; admin items appear only for Owner and Operator. Comparison is reached from Gallery's Compare action. Sign out, in every sidebar footer, returns to Login.

## Branding guide

The single source of truth for TrStudio's look. The build implements it as **one custom OKLCH theme** in the `TrStudioUI` RCL (shadcn/tweakcn-style CSS variables, which is exactly how TrBlazeUI is themed — see reference §2), so every TrBlazeUI control picks the brand up automatically; no per-component color overrides.

### Brand palette

| Token (mockups) | Light | Dark | TrBlazeUI variable it themes | Used for |
|-----------------|-------|------|------------------------------|----------|
| `--brand` | `#7c3aed` (violet-600) | `#8b5cf6` (violet-400) | `--primary` (+ `--ring`, `--sidebar-primary`) | gradient start, focus ring, accents, progress |
| `--brand-2` | `#c026d3` (fuchsia-600) | `#d946ef` (fuchsia-400) | (gradient end — utility class, see below) | gradient end |
| `--brand-soft` | `#f1ecfe` | `#251b52` | `--accent` / `--secondary` | selected rows, seg-active, info alerts |
| `--brand-ink` | `#5b21b6` | `#c4b5fd` | `--accent-foreground` | text/links on brand-soft |
| `--brand-bd` | `#ddd0fb` | `#4c3ba8` | (border of brand badges) | brand badge borders |
| `--bg` | `#f6f6fa` | `#0b0b12` | `--background` | page canvas (plus `--wash`) |
| `--card` | `#ffffff` | `#14141d` | `--card` / `--popover` | cards, topbar, inputs |
| `--ink` | `#17171f` | `#f2f2f8` | `--foreground` | body text |
| `--muted` | `#6f6f83` | `#9d9db0` | `--muted-foreground` | secondary text, idle icons |
| `--border` | `#e5e5ef` | `#262636` | `--border` / `--input` | hairlines, control borders |
| `--sidebar` | `#f9f9fd` | `#0e0e16` | `--sidebar` | app sidebar |
| `--ok` family | `#16a34a` on `#f0fdf4` | `#4ade80` on `#0a2e1a` | `--alert-success` | success badges/alerts/dots |
| `--warn` family | `#d97706` on `#fffbeb` | `#fbbf24` on `#33210a` | `--alert-warning` | warnings, restrictive licenses, near-cap |
| `--danger` family | `#dc2626` on `#fef2f2` | `#f87171` on `#391111` | `--destructive` / `--alert-danger` | failures, over-cap, validation |
| `--info` (on-brand) | `--brand-ink` on `--brand-soft` | `--brand-ink` on `--brand-soft` | `--accent` (**overrides** TrBlazeUI's default blue `--alert-info`) | info alerts/banners kept on-brand (e.g. provider-routing notice NFR-06) |

**The brand gradient** is `linear-gradient(135deg, var(--brand), var(--brand-2))` — because the stops are theme-tuned, light mode gets a refined, luminous violet→fuchsia (brighter than the buttons' old deep magenta, which read heavy on white) and dark mode a luminous violet→fuchsia from the same rule. Glow shadow accompanies it: `0 4px 14px rgba(124,58,237,.16)` light / `0 4px 22px rgba(139,92,246,.38)` dark. In the build this is one utility class in the `TrStudioUI` theme CSS (e.g. `.brand-gradient`), passed to `Button`/elements via the `Class` parameter — never inline styles.

**Solid buttons are brand by default.** The theme's base solid `Button` IS the brand gradient — there is no monochrome (black/white) solid variant. Secondary actions are `Outline`, tertiary are `Ghost`, destructive is `--destructive`. This is enforced at the theme level so a `Button` that omits its variant degrades to the brand gradient, never to a raw `--primary` black/white slab. (`--primary`'s dark ink is reserved for the neutral `primary` **badge** only, never buttons.)

### Gradient & glow usage rules

- **Use on:** the logo mark and user chip; the ACTIVE sidebar item (white text/icon on the pill); ONE primary CTA per card/panel; `Progress` fills; the active pagination page; persona/preview placeholder art.
- **Never on:** body text, table rows, borders, more than one button in the same action row, or disabled-state emphasis (disabled primaries keep the gradient at reduced opacity).
- **Canvas wash:** the page background layers `--wash` (a faint brand-tinted radial, top-right) over `--bg` — ambience only, never behind text at readable contrast cost.

### Control state colors (TrBlazeUI mapping)

Interactive states resolve to theme tokens — never hand-picked per control — so every TrBlazeUI control (`Button`, `Input`, `Select`, `Switch`, `Tabs`, `DataTable`, `RadioGroup`…) reacts identically:

| State | Color token | TrBlazeUI variable | Applies to |
|-------|-------------|--------------------|------------|
| Focus ring | `--brand` | `--ring` | inputs, selects, textareas, buttons (2px outline) |
| Selected / active | `--brand-soft` bg + `--brand-ink` text | `--accent` / `--accent-foreground` | active segmented tab, selected table row, active nav pill (nav pill uses the full gradient) |
| Hover (neutral) | `--hover` | `--accent` (subtle) | rows, ghost/outline buttons, nav items |
| Idle icon / placeholder | `--muted` | `--muted-foreground` | idle `LucideIcon`, input placeholders, secondary text |
| On (toggle/switch) | `--brand` | `--primary` | `Switch` track when on |
| Disabled | reduced opacity of its own token | — | disabled primaries keep the gradient at reduced opacity (never a grey slab) |

### Typography & shape

- **Face:** `"Inter", ui-sans-serif, system-ui, …` (system fallback); antialiased.
- **Scale:** page title 22px/700/-0.3px · card title 14px/625 · body 14px · secondary 12.5px · overline labels 11px/600 uppercase +0.6px.
- **Radius:** `--radius: 12px` (`0.75rem` for TrBlazeUI's `--radius`); pills/badges 999px.
- **Elevation:** cards `--shadow` (1–3px soft); brand CTAs add `--glow`; no other drop shadows.

### Iconography (LucideIcon map)

All icons are **TrBlazeUI `LucideIcon`**, `Size="16"` (15 in the sidebar footer), `StrokeWidth="2"`, `Color="currentColor"` — so they inherit text color: `--muted-foreground` when idle, white inside the active gradient pill, `--foreground` on hover.

| Where | Item | `LucideIcon Name` |
|-------|------|-------------------|
| Creator nav | Avatar Studio | `user` |
| Creator nav | Characters | `users` |
| Creator nav | Image Studio | `image` |
| Creator nav | Video Studio | `video` |
| Creator nav | Voice Studio | `mic` |
| Creator nav | Prompt Studio | `message-square-text` |
| Creator nav | Gallery | `layout-grid` |
| Creator nav | Projects | `folder` |
| Creator nav | Library | `book-open` |
| Creator nav | Account | `circle-user` |
| Admin nav | Hardware & Setup | `cpu` |
| Admin nav | RunPod & Ops | `cloud` |
| Admin nav | Model Sources | `link` |
| Admin nav | Model Library | `package` |
| Admin nav | Registry & Providers | `database` |
| Admin nav | ComfyUI Import | `workflow` |
| Admin nav | Content Policy | `shield` |
| Shell | Theme toggle | `moon` / `sun` |
| Shell | Switch app (sidebar footer) | `arrow-left-right` |
| Common actions | Add / new | `plus` |
| Common actions | Search | `search` |
| Common actions | Sign in / register | `log-in` / `user-plus` |
| Media | Play / export / locked | `play` / `download` / `lock` |

Status dots/badges never carry icons of their own color scheme — they use the ok/warn/danger families above; `LucideIcon` inside them inherits the badge ink.

### Design system detail (July 2026)

- **Source:** TrBlazeUI component library (`.trblazeui/TrBlazeUI-AI-Reference.md`) — .NET 10 Blazor + Tailwind v4 + shadcn/ui design language (OKLCH tokens, `--radius` rounded corners, `Card`/`Button`/`Badge` shapes).
- **Layout shell:** **collapsible left `Sidebar`** (`SidebarProvider` → `Sidebar` → `SidebarHeader`/`SidebarContent`/`SidebarFooter`) + `SidebarInset` with a top `header` (`SidebarTrigger`, breadcrumb, theme toggle, user menu). The creator app (`TrStudio`) and management app (`TrStudioAdmin`) share this shell via the `TrStudioUI` RCL; the nav items differ.
- **Theme:** **dark by default** (cinematic, in line with the competitor set — HeyGen/Higgsfield) with light available via a persisted toggle; TrBlazeUI applies dark via `class="dark"` on `<html>` (custom OKLCH theme via tweakcn). The brand is a **violet→fuchsia gradient**, theme-tuned so it reads elegant on both canvases: refined `#7c3aed→#c026d3` (violet-600→fuchsia-600) in light — brighter, cleaner mid-tone so it stays luminous rather than muddy on the white canvas — and `#8b5cf6→#d946ef` (violet-400→fuchsia-400) in dark (see the [Branding guide](#branding-guide-trblazeui-theming) for the full palette and usage rules). The toggle is an icon button **inside the topbar** (second-to-last, before the user chip) on app screens, and a fixed top-right button only on the auth screens (which have no topbar) — never a floating button over topbar actions. Every surface color is a CSS token with light+dark values, so both themes are fully covered on every screen. The mockups ship a working theme toggle and interactive controls (segmented tier selectors, tabs, buttons, the character dialog/bible sheet, the login/register landing redirects, the sources add-panel toggle, model-library pagination) so reviewers can click through them.
- **One primary button style everywhere:** every solid call-to-action is `Button` themed with the brand gradient (`.btn brand` in the mockups) — Sign in, Create account, ＋ Add model, ＋ Add source, Install, Render, Generate, Save, Export. Secondary actions are `Button` (Outline); tertiary are `Button` (Ghost). No screen uses a plain monochrome solid button.
- **Navigation is fully wired:** every sidebar item on every mockup links to a real mockup page (creator: Avatar / Characters / Image / Video / Voice / **Prompt Studio** (added 2026-07-07, F-PROMPT) / Gallery / Projects / Library / Account; admin: Hardware & Setup / RunPod & Ops / Model Sources / Model Library / Registry & Providers / ComfyUI Import / Content Policy), plus a footer cross-link between the two app shells. There is no separate "Providers" nav item — provider keys live on the **Registry & Providers** screen (route `/admin/providers` renders as that screen's panel). **Comparison** (`/compare`) has no sidebar item either — it is reached from the Gallery's Compare action (and breadcrumbs back to Gallery), since a comparison always starts from selected assets.
- **Controls inventory used:** `SidebarProvider`/`Sidebar`/`SidebarMenu`/`SidebarMenuButton`, `Card`/`CardHeader`/`CardTitle`/`CardContent`/`CardFooter`, `Button`, `Badge`, `Tabs`, `Select`, `RadioGroup`, `Input`, `Textarea`, `Field`/`FieldLabel`, `Slider`, `Switch`, `Combobox`, `FileUpload`, `DataTable`, `Progress`, `Skeleton`, `Spinner`, `Avatar`, `Alert`, `Dialog`/`Sheet`, `Tooltip`, `Breadcrumb`, `Empty`, `LucideIcon`, `Toast` (via `ToastService`), `Toolbar` (desktop/hybrid).
- **Tier control (AV-04):** a `RadioGroup` or segmented `Tabs` rendering **Fast · High · Premium** with a per-option cost/eta hint and a `Badge` for the active provider — the single most important shared control; appears in Avatar, Image, Video studios.
- **Provider-routing transparency (NFR-06):** an `Alert`/`Badge` banner appears when a job is routed to a closed API (HeyGen/aggregator).

### Changing a screen

- Every screen below links to its rendered mockup in `docs/mockups/`. Open those `.html` files in a browser to see the intended layout.
- The **Component map** is the build contract: `region → TrBlazeUI control`. Only controls that actually ship in TrBlazeUI are used (the catalog `.trblazeui/TrBlazeUI-AI-Reference.md` was read first). If a screen needs something the library lacks, it is flagged here and logged to `docs/TrStudio-TrBlazeUI-Feedback.md`.
- To change a screen after approval: run `*mockups TrStudio --update` (or `*amend-docs` for a requirement change that adds screens).
