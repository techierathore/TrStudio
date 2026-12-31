# TrStudio — decisions I need from you

| | |
|---|---|
| App | TrStudio |
| Written | 2026-12-25 |
| Closed | 2026-12-29 |
| Waiting on | Nothing. You answered all five on 29 December 2026. |

## What you decided

You took option A on all five, on 29 December 2026.

1. **Talking scenes on Cartoon reels and Episodes.** "Shots made on" gets a third choice, This Mac (TechieRag). It is picked at first for a new cartoon, and with it the talking scenes are made by TechieRag. ComfyUI on this Mac and the rented computer stay as choices.
2. **Pictures on Image studio and Character library.** SD-Turbo from TechieRag is one more model in the list. Today's default stays.
3. **Shots on Video studio.** TechieRag is one more model. When you give a voice sample, it is picked at first.
4. **The talking avatar on Avatar studio.** A fourth choice, This Mac (TechieRag). Nothing is removed.
5. **Which Mac does the work.** TrStudio runs on the Mac mini for TechieRag pictures and shots. No helper is built.

You also said such choices should have been taken for you. From now on, when a choice of this kind comes up, I take the option that adds and removes nothing, write it below with one reason, and go on.

## Decided

| Date | Choice | Taken | Why |
|---|---|---|---|
| 2026-12-29 | The Mac app is closed off from the rest of the Mac. It must read TechieRag's model folder (`~/Library/Application Support/TechieRag/models/`) to make a picture or a shot. | The app may read and write that one folder. | It reuses the 139 GB already on the mini and lets a stopped fetch carry on; nothing else of the Mac opens. |
| 2026-12-29 | TechieRag's talking-shot engine needs FFmpeg, which is installed in `/opt/homebrew`. | The app may read that folder, never write to it. | Without it no shot can be made; it adds a permission and removes nothing. |
| 2026-12-29 | Compare video, Compare pictures and the Episodes video-model list could also offer TechieRag. | They do not list it; Episodes reaches TechieRag through its own "This Mac (TechieRag)" talking choice. | The answers named only the five screens; leaving the others as they are adds and removes nothing there. |
| 2026-12-29 | TechieRag and ComfyUI could both hold a large model at the same time. | A TechieRag picture or shot waits while ComfyUI is making one, and the other way round, and says so. | Only one heavy model fits in the mini's memory at a time; nothing is taken away, a job only waits its turn. |
| 2026-12-29 | How many times a cartoon talking scene is made on TechieRag before the best one is kept. | Two tries, the better one kept (setting Film:TechieRagTries). | A try takes about a quarter of an hour; the ComfyUI path keeps its own number of tries. |
| 2026-12-29 | The writing model for Cartoon reels when none is chosen. | TrStudio uses the model loaded in LM Studio, as before; on this run qwen/qwen3.6-35b-a3b was loaded by hand. | No new setting; the paid Venice model stays unused. |
