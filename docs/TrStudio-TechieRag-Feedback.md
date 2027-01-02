# TechieRag feedback — found while building TrStudio

| | |
|---|---|
| App | TrStudio |
| Upstream | TechieRag |
| Updated | 2027-01-01 |

## Summary

14 entries: 0 blocking now, 8 open and not blocking (TR-RAG-007 to TR-RAG-014), 5 fixed upstream and not yet checked again here (TR-RAG-002 to TR-RAG-006, answered on 19 Nov 2026), 1 closed (TR-RAG-001).

Nothing is blocked. Since 29 Dec 2026 TrStudio uses the published TechieRag and TechieRag.Media 1.2.3, which make pictures and talking shots on the Mac itself. TR-RAG-008 to TR-RAG-011 (25 Dec 2026) are what the published `TechieRag.Media` does not yet give for TrStudio's picture and shot screens; each one is written into the requirement that needs it. TR-RAG-007 (provider balance) is still open. TR-RAG-012 (29 Dec 2026): the talking shot refuses to run inside a Mac Catalyst app; TrStudio works around it and nothing is blocked. TR-RAG-013 (30 Dec 2026): every picture and shot first asks huggingface.co for the model's file list, so nothing can be made with no network; nothing is blocked. TR-RAG-014 (1 Jan 2027): a failed text call is sent again by itself, also to a provider that charges; TrStudio switches it off.

## Entries

### TR-RAG-001 — No way to send a picture to a language model through `ILlmProvider`

Fixed upstream: closed 2026-10-18, fixed in TechieRag 1.1.7 (`ChatMessage.UserWithImages(text, images)` with `ChatContentPart` / `ChatImage`; every built-in vision provider encodes the parts in its own wire format).

- **Severity:** major
- **Blocks:** no — text chat worked; the picture case posted directly to the model, and the work carried on
- **Repro:** configure a vision-capable OpenAI-compatible model and look for a way to attach image bytes: `ChatMessage.Content` is one `string`, `LlmCompletionOptions` has no image field, `ILlmProvider` has no image overload (checked by reflection over `TechieRag.dll` 1.0.5)
- **Expected:** a way to pass an image (bytes and media type, or a data or web address) with the text of a user turn, so vision models work through `ChatAsync`
- **Actual:** only text turns can be sent
- **Encountered in:** REQ-RAG-005 (Prompt studio, BRD-90)
- **Workaround:** for an OpenAI-compatible vision endpoint, `PromptChatService` posts a multimodal chat-completion directly over `HttpClient` (a `content` array with an `image_url` data address); Anthropic and Gemini rows degrade with a clear message; non-vision rows are refused up front
- **Suggested fix:** content parts (text plus image address or bytes) on `ChatMessage` and `ILlmProvider.ChatAsync`, mirroring the OpenAI and Anthropic multimodal message shape

### TR-RAG-002 — `IngestTextAsync` metadata type differs from the reference document

Fixed upstream: answered by TechieRag on 2026-11-19 and published in the TechieRag the owner announced on 25 Dec 2026; not yet checked again here, because TrStudio still builds against the older TechieRag. Check it again after the package reference moves.

- **Severity:** minor
- **Blocks:** no — the dictionary value type was changed to `object` and the work carried on
- **Repro:** call `IngestTextAsync(text, documentId, metadata, ct)` with a `Dictionary<string, string>` as `.techierag/TechieRag-AI-Reference.md` (written for v2.0) documents
- **Expected:** the shipped signature matches the reference: `Dictionary<string, string>?`
- **Actual:** 1.0.5 takes `Dictionary<string, object>?`; compile error, and `SearchResult.Chunk.Metadata` values come back as `object`, so callers must call `?.ToString()` before parsing (for example `Guid.TryParse`)
- **Encountered in:** REQ-RAG-004 character bible, `CharacterBibleService`
- **Workaround:** values typed as `object` and converted to text on read
- **Suggested fix:** align the reference document with the shipped signature, or standardise on `Dictionary<string, string>` for metadata

### TR-RAG-003 — `SearchAsync` cannot filter by metadata such as owner or character

Fixed upstream: answered by TechieRag on 2026-11-19 and published in the TechieRag the owner announced on 25 Dec 2026; not yet checked again here, because TrStudio still builds against the older TechieRag. Check it again after the package reference moves.

- **Severity:** minor
- **Blocks:** no — results are over-fetched and filtered in memory, and the work carried on
- **Repro:** call `SearchAsync(query, topK, documentFilter, ct)` and try to limit results to one `characterId` or `userId`
- **Expected:** a metadata equality filter, or a per-collection scope, applied inside the vector store
- **Actual:** only `documentFilter` (document id) exists
- **Encountered in:** REQ-RAG-004 character bible (owner and character scoping, BRD-81)
- **Workaround:** fetch more results and re-apply the owner and character filter against the stored rows
- **Suggested fix:** a metadata filter on `SearchAsync`, so a multi-user vector search is scoped on the server

### TR-RAG-004 — An embedding-service outage surfaces as a raw network exception

Fixed upstream: answered by TechieRag on 2026-11-19 and published in the TechieRag the owner announced on 25 Dec 2026; not yet checked again here, because TrStudio still builds against the older TechieRag. Check it again after the package reference moves.

- **Severity:** minor
- **Blocks:** no — every TechieRag call is wrapped and falls back to keyword matching, and the work carried on
- **Repro:** stop the default Ollama embedding endpoint (`localhost:11434` refused) and call `InitializeAsync`, `SearchAsync` or `IngestTextAsync`
- **Expected:** a typed signal that embeddings are unavailable
- **Actual:** the raw `HttpRequestException` / `SocketException` from `OllamaEmbeddingProvider.EmbedAsync` reaches the caller
- **Encountered in:** REQ-RAG-004 character bible ("degrades without an embedding model" path)
- **Workaround:** broad try/catch around every TechieRag call and a keyword match over the stored entries
- **Suggested fix:** a typed `TechieRagEmbeddingUnavailableException`, or a health check or `TryX` method

#### Detail

The character bible keeps per-character notes in Postgres (`"CharacterBibleEntry"`, owner and character scoped) and also indexes them into PgVector through TechieRag (`UsePgVector` on the app's Postgres connection, `RagModule`) for script-assist search. Prompt Studio (ADR-013) builds a fresh `TechieRagBuilder` client per call from the picked registry row's endpoint, key and model, because 1.0.5's shared client has no per-call endpoint override; a temporary `UseSqliteVec` store satisfies `Build()` and is never used. `ILlmProvider.ChatAsync` for multi-turn text is present at 1.0.5 and matches the reference.

### TR-RAG-005 — The reference says `UseSqliteVec` takes a connection string, but 1.1.5 takes a file path

Fixed upstream: answered by TechieRag on 2026-11-19 and published in the TechieRag the owner announced on 25 Dec 2026; not yet checked again here, because TrStudio still builds against the older TechieRag. Check it again after the package reference moves.

Rewritten 2026-11-15 against 1.1.5. Most of the July entry is answered by the XML notes that ship in the package (`TechieRag.xml`): the store needs no native extension (an exact cosine scan in managed code, the same on Mac Catalyst), and it creates two tables, `Documents` and `Chunks`. What is still wrong is the reference document.

- **Severity:** minor
- **Blocks:** no — TrStudio passes a bare file path, which works, and the work carried on
- **Repro:** a `net10.0` console app referencing only TechieRag 1.1.5: `new TechieRagBuilder().UseOllama().UseSqliteVec("Data Source=" + path).Build().ListDocumentsAsync()`, then the same with the bare `path`
- **Expected:** the form the reference shows works: `.UseSqliteVec("Data Source=app.db")` (TechieRag-AI-Reference.md §9 example) and the table row "`UseSqliteVec(connectionString)` — SQLite with vec extension"
- **Actual:** the `Data Source=` form throws `SqliteException: SQLite Error 14: 'unable to open database file'`; the bare path works and creates `Documents` and `Chunks`. The XML note names the argument `databasePath`, "used exactly as given", and no vec extension is loaded
- **Encountered in:** REQ-RAG-007 (character-bible search on the local store), re-check of 15 Nov 2026
- **Workaround:** none needed; TrStudio passes `TrStudio.vectors.db`'s path
- **Suggested fix:** in the reference, name the argument a file path, drop "with vec extension", fix the §9 example, and add the two table names; or accept both forms

### TR-RAG-006 — A SQLite-only desktop app still carries the PostgreSQL, Qdrant and Azure client packages

Fixed upstream: answered by TechieRag on 2026-11-19 and published in the TechieRag the owner announced on 25 Dec 2026; not yet checked again here, because TrStudio still builds against the older TechieRag. Check it again after the package reference moves.

Rewritten 2026-11-15 against 1.1.5: unchanged.

- **Severity:** minor
- **Blocks:** no — the packages are unused at run time, and the work carried on
- **Repro:** a `net10.0` console app whose only package is TechieRag 1.1.5, then `dotnet list package --include-transitive`
- **Expected:** a project that uses only the SQLite store and an OpenAI-compatible model brings in neither PostgreSQL, Qdrant nor Azure clients
- **Actual:** `Npgsql` 10.0.1, `Pgvector` 0.3.2, `Qdrant.Client` 1.16.1 (with `Grpc.Net.Client`, `Grpc.Core.Api`, `Grpc.Net.Common` 2.71.0) and `Azure.AI.OpenAI` 2.1.0 come in as hard dependencies of `techierag.nuspec` 1.1.5; 8 files, about 4 MB, land in the output folder
- **Encountered in:** REQ-NFR-016 (one desktop app), re-check of 15 Nov 2026
- **Workaround:** none needed; the app is larger than it has to be
- **Suggested fix:** move the stores and clients into `TechieRag.PgVector`, `TechieRag.Qdrant` and `TechieRag.Azure`, as `TechieRag.Embedded` and `TechieRag.Local` already are

### TR-RAG-007 — The usage record has no provider balance, and nothing refuses a call the balance cannot pay

- **Severity:** major
- **Blocks:** no — TrStudio reads Venice's balance itself (`GET /api_keys/rate_limits`) around its chat calls, and the work carried on
- **Repro:** make a chat call through `ILlmProvider.ChatAsync` or `CompleteAsync` on a paid provider (Venice, OpenAI, Anthropic, Gemini) and read `LlmResponse.Usage`: it carries tokens, model name and an estimated cost, but no balance before or after the call, no moment the request went or the answer came, and no way to stop a call the account cannot pay
- **Expected:** for every provider TechieRag talks to, the usage record carries the provider's balance just before and just after the call (with its unit and where it came from), the sent and received moments, and the time taken; where a provider gives no balance, the record says "not given by the provider", never zero. Before sending, a call whose expected price is above the balance is refused with a plain message saying how much is missing
- **Actual:** only token counts and an estimated cost; a short balance shows up only as the provider's own error (Venice: 402 `INSUFFICIENT_BALANCE`) after the request has gone
- **Encountered in:** REQ-FN-147 and REQ-UI-172 (owner brief of 30 Nov 2026, BRD-272 and BRD-275)
- **Workaround:** TrStudio wraps each chat call: it reads Venice's balance before and after, times the call, and stores both in its own `LlmUsage` row; other chat providers record no balance
- **Suggested fix:** an optional `IProviderBalanceSource` per provider (Venice `GET /api_keys/rate_limits` → `USD`, `DIEM`, `BUNDLED_CREDITS`, each one dollar a unit; OpenAI, Anthropic and Gemini → "not given" until they publish one), `Usage.BalanceBefore`, `Usage.BalanceAfter`, `Usage.RequestSentUtc`, `Usage.AnswerReceivedUtc`, and an `LlmCompletionOptions.RefuseAbove` (or a `BalanceShortException`) checked before sending

### TR-RAG-008 — A picture cannot be made from kept pictures, only from a line of text

- **Severity:** major
- **Blocks:** no — the rows that need it say so and keep today's way of drawing a scene's first picture; the work carried on
- **Repro:** `new PictureRequest { Prompt = "...", OutputPath = "a.png" }` has no property for a reference picture; `GeneratePictureAsync` passes only the prompt, size, steps, guidance and seed to stable-diffusion.cpp
- **Expected:** a picture request can take one or more pictures (a character's kept picture, a place sheet) that the new picture follows, so the same face and clothes come back in every scene
- **Actual:** only text in; each picture is a new face
- **Encountered in:** BRD-365 (Characters) and BRD-369 (a scene's first picture on Cartoon reels and Episodes), amend-docs of 25 Dec 2026
- **Workaround:** scene first pictures stay drawn from the sheets by FLUX.2 klein in ComfyUI, as BRD-340 and BRD-352 say
- **Suggested fix:** `PictureRequest.Pictures` (paths, in order) with a strength value, carried to stable-diffusion.cpp's image-to-image or reference-image input, and a picture model that supports it
- **One look through a whole reel (owner, 30 Dec 2026; a TrStudio job, not started):** rooms, style, clothes and ages change because each scene's first picture is drawn fresh from text, with its own seed, and the shot model re-imagines it. Holding them: one kept picture per place, one fixed style and seed, each person's kept pictures in every scene, an ages-and-clothes sheet checked per scene, and a first picture that follows the last (needs this entry).

### TR-RAG-009 — Only one picture model can be named, and FLUX.2 klein cannot be

- **Severity:** minor
- **Blocks:** no — Image studio's TechieRag choice offers SD-Turbo only; the work carried on
- **Repro:** `MediaModel` lists `SdTurbo` and `MiniMaxH3Talking`; `GeneratePictureAsync` loads `Folders[0]` as one model file, so a model whose text encoder and picture decoder are separate files (FLUX.2 klein: `klein4b-distilled`, `qwen_3_4b`, `flux2-vae`) cannot be run
- **Expected:** the picture models TrStudio already uses on this Mac can be named, each with its separate files
- **Actual:** SD-Turbo only, best at 512 x 512
- **Encountered in:** BRD-364 (Image studio), amend-docs of 25 Dec 2026
- **Workaround:** none needed; the row states the one model
- **Suggested fix:** a `MediaModel` for FLUX.2 klein whose request passes the encoder and decoder files to stable-diffusion.cpp

### TR-RAG-010 — No silent shot that moves from a first picture to a last picture

- **Severity:** major
- **Blocks:** no — silent shots stay on today's way (LTXV in ComfyUI, BRD-349); the work carried on
- **Repro:** `MediaModel.MiniMaxH3Talking` fetches the Ref2VA form only ("the FL2VA transformer is not fetched"); `VideoRequest.Pictures` are references, not the first and last frame
- **Expected:** a video request can give the exact first picture and last picture of a shot and get the movement between them, with no speech
- **Actual:** only the talking form: the pictures guide the look, and the engine always writes a clip with sound
- **Encountered in:** BRD-366 (Video studio) and BRD-369 (Cartoon reels and Episodes silent shots), amend-docs of 25 Dec 2026
- **Workaround:** none in TechieRag; the rows say silent shots are not made through it yet
- **Suggested fix:** a `MediaModel` for H3's FL2VA form and `VideoRequest.FirstPicture` / `LastPicture`, with a way to ask for no sound

### TR-RAG-011 — Nothing says whether a model's files are all in place, or how big they are, without downloading

- **Severity:** minor
- **Blocks:** no — the Model Library row shows only the download's own progress; the work carried on
- **Repro:** the only public calls are `GetModelDirectory` (a folder name) and `EnsureModelAsync` (downloads whatever is missing); `HuggingFaceDownloader.ListAsync`, which knows each file's size, is internal
- **Expected:** a call that returns, without downloading, each file of a model with its size and whether it is already in place and checked
- **Actual:** a screen cannot say "installed" or "144 GB to download" before pressing a button that starts a 144 GB download
- **Encountered in:** BRD-363 (Model Library), amend-docs of 25 Dec 2026
- **Workaround:** the row shows progress only after Get is pressed
- **Suggested fix:** `MediaGenerator.GetModelStatusAsync(MediaModel)` returning each file's path, size and in-place flag


### TR-RAG-012 — The talking shot refuses to run in a Mac Catalyst app

- **Severity:** major
- **Blocks:** no — TrStudio calls the shot engine's own entry point `trh3_generate` directly (TechieRagNative); the work carried on
- **Repro:** in TrStudio's Mac app (Mac Catalyst, .NET 10) `MediaGenerator.GenerateVideoAsync` with `MediaModel.MiniMaxH3Talking`
- **Expected:** the talking shot runs on any Apple-silicon Mac app, as `GeneratePictureAsync` does
- **Actual:** it refuses at once because it checks `OperatingSystem.IsMacOS()`, which is false inside a Mac Catalyst app although the same Mac and the same `libtechierag_h3.dylib` are used
- **Encountered in:** REQ-RAG-011 and REQ-RAG-013 (Video studio and Cartoon reels talking shots), owner-findings of 29 Dec 2026
- **Workaround:** TrStudio loads `libtechierag_h3.dylib` from the app bundle and calls `trh3_generate` with the same settings; the result is the same MP4
- **Suggested fix:** check `OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst()` in `GenerateVideoAsync` (and wherever the Mac check is repeated)

### TR-RAG-013 — Every picture and shot asks Hugging Face for the model's file list, even when every file is on the Mac

- **Severity:** major
- **Blocks:** no — with the network on, the ask is answered and the picture or shot is made on the Mac; the work carried on
- **Repro:** in TrStudio with SD-Turbo already in `~/Library/Application Support/TechieRag/models`, call `MediaGenerator.GeneratePictureAsync` (or `EnsureModelAsync(MediaModel.MiniMaxH3Talking)` before a talking shot) and watch the program's web requests: test `REQ-NFR-037 a picture with its model on this Mac sends out only TechieRag's ask for the model's file list on huggingface.co, nothing of the picture` (30 Dec 2026)
- **Expected:** a model whose files are all in place is used as it is, with nothing sent out; the hub is asked only when a file is missing or when the app asks for a fetch
- **Actual:** `StableDiffusionPictureGenerator` and `H3VideoGenerator` call `HuggingFaceDownloader.DownloadAsync` before every run, and it always lists `api/models/{repository}/tree/{revision}` on huggingface.co first, with the saved key when there is one. With no network the picture or shot fails with "The model could not be fetched from Hugging Face", although every file is on the Mac
- **Encountered in:** REQ-NFR-037 (BRD-372) and REQ-RAG-010 to REQ-RAG-014, owner-findings of 30 Dec 2026 (Codex review, finding 9)
- **Workaround:** none needed while the network is on; TrStudio's test records that this one ask, on huggingface.co, is all that goes out, and nothing of the picture
- **Suggested fix:** in `DownloadAsync`, check the files already on disk against a kept file list (or the sizes TR-RAG-011 asks for) and return without asking the hub when all are complete; ask only on a fetch or a missing file

### TR-RAG-014 — A failed text call is sent again by itself, also to a provider that charges

- **Severity:** major
- **Blocks:** no — TrStudio sets `WithResilience(c => c.MaxRetries = 0)` for every address outside the user's own machines, and the work carried on
- **Repro:** build a text client for an online address without naming a resilience setting, let the address answer with an error, and count the requests for one `ChatAsync`
- **Expected:** one request for one call, or a repeat only when the request surely did not arrive
- **Actual:** `RetryHandler` repeats after every `HttpRequestException`, three times by default (`ResilienceConfig.MaxRetries = 3`), also when the connection broke after the request had arrived. The provider may charge each time. The caller is not told how many were sent
- **Encountered in:** REQ-FN-203 (BRD-398), the check of 1 January 2027
- **Workaround:** the setting above, in `TextCalls.AskOnceOnline`
- **Suggested fix:** no repeat by default, or only for answers that say the request was not taken (429 and 503 with `Retry-After`); a setting for one single call; the number of requests sent in the answer
