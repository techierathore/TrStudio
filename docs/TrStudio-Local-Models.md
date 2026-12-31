# Local models tried on the Mac mini

## What works on the mini, 14 December 2026

**Start with four-step Klein for drafts.** `Try 06` made a portrait in 16 seconds, `Try 07` changed the scene in 16 seconds and `Try 08` made a cartoon in 14 seconds. I prefer **Klein Base (`Try 01`) for the original portrait** and **four-step Klein with the revised directions (`Try 17`) for a cartoon headshot**. For a recurring face, start with **two inputs (`Try 21` and `22`)**. For silent previews try LTXV (`Try 10`); for Hindi speech use the native H3 helper.

Open **ComfyUI → Workflows** on the mini. [Run one by hand and try it in TrStudio](TrStudio-ComfyUI-By-Hand.md). Samples are in `~/ComfyUI-Shared/output/Mini14/`. Start with `Compare-portraits.jpg`, `Compare-references.jpg`, `Compare-bookshop.jpg` and `Compare-cartoons.jpg`. The numbers match the saved recipes.

### Pictures: look at the mug before picking a winner

I asked for one 35-year-old Indian woman with short curls, round black glasses and a teal kurta, holding one **yellow mug** in both hands against a cream wall. Same words and seed 27, 576 × 832. Each model used its own settings. The café and cartoon edits used a separate synthetic adult, `~/ComfyUI-Shared/input/meera-s2v.png`. The bookshop edits used Try 01, uploaded back through the TrStudio client as `mini14-portrait-01.png`. No family photos or clips were used.

| Try | Model and job | Time on M5 Pro, 64 GB | What the output actually shows |
|---|---|---:|---|
| 01 | FLUX.2 Klein Base 4B, portrait | 52.1 s | Teal top, yellow mug, both hands, curls and glasses. Best match of the first four portrait models. |
| 02 | Klein Base, same woman in a café | 128.2 s | The street became a café. Bob, neckline, grey-blue kurta and closed mouth carried over. The angle and lighting changed. Useful resemblance, not proof of an exact replica. |
| 03 | Klein Base, 3D cartoon | 130.3 s | Rounded face, same bob and neckline, closed smile, blue background. Skin looks lighter; waist-up instead of head and shoulders. A draft, not a locked character. |
| 04 | Juggernaut XL v9 | 20.1 s | **Reversed the colours:** yellow clothes and teal mug. Added a bindi and earrings. |
| 05 | RealVisXL V5 | 16.0 s | Also reversed the colours and added a bindi. Fast, but missed the brief. |
| 06 | Klein distilled, portrait | 16.0 s | Correct hands-on-mug composition, colours and round glasses. Looks older than 01 and adds a small bindi. Good fast draft. |
| 07 | Klein distilled, café | 16.0 s | Good window light and clothing. Turns further left than requested. About eight times faster than 02. |
| 08 | Klein distilled, cartoon | 14.0 s | Cleaner, simpler cartoon than 03 but also younger and much lighter than the reference. I would keep 03 for this character. |
| 11 | FLUX 3 Image Klein, prompt helper bypassed | 30.1 s | Correct colours and composition. Looks noticeably older than the requested 35. |
| 12 | ACE-Step 1.5 Turbo, instrumental | 18.0 s | A 12.00 s stereo FLAC at 48 kHz. Mean level −16.1 dB, peak 0 dB. Not silent. Musical fit and absence of vocals need a listen. |
| 14 | Klein Base, bookshop | 134.2 s | Red kurta, closed blue book and shelves correct. Similar curls and glasses, but greenish skin and awkward fingers. |
| 15 | Klein distilled, bookshop | 16.0 s | Red clothes, blue book and shelves correct. Better colour than 14. My pick of the three edits, though the face appears older and the hands need checking. |
| 16 | PhotoMaker V1 with Juggernaut XL | 22.1 s | Right scene and colours, but different eyes, jaw and build. Looks like a different character. The adapter used its required trigger word and its own prompt. |
| 17 | Klein distilled, revised cartoon request | 24.1 s | Same input and seed as 08. Specifying deep warm brown skin, adult proportions, a black bob and only the head and shoulder tops gave a much closer crop and complexion. The eyes are still stylised. This is a better prompt, not a change of model. |

These are individual runs, not average speeds. Base used 20 steps and guidance 5, distilled 4 and 1, the SDXL pair 25 and 7, FLUX 3 used 16 and 1. Elapsed times include loading and a check every two seconds. The memory readings in ComfyUI cover the **whole mini**, not just a model. A smaller test is not a speed comparison with the larger December runs below.

### Keeping the same face: what worked and what I missed

My first comparison asked an editor to change the whole scene in one pass. It tested two made-up adults and one seed. That was too narrow to answer whether the mini can keep a particular person recognisable. I ran five more workflows. Open `Compare-identity.jpg` and `Compare-BFS.jpg` in the results folder.

**Same pose, original face.** `Try 18` places a selected area from 01 over 15, which already has the new bookshop, kurta and book. A soft edge blends the join. I compared the PNGs: all 21,977 pixels in the fully selected area matched 01 exactly; all 424,186 pixels outside the blend and selection matched 15. The composite took 2 seconds with the scene and hand-prepared mask already available. This works because the eyes and mouth already line up. It copies part of a picture; it cannot turn a head or animate speech.

**Different pose or expression.** First make the scene. Then give Klein two images: the scene for the pose and a close crop of the original face. I tested the [BFS 4B head-transfer adapter](https://huggingface.co/Alissonerdx/BFS-Best-Face-Swap/blob/main/docs/flux-2-klein.md) at strength 1 and repeated each test with the adapter removed. The paired runs used the same two inputs, directions, 576 × 832 size, four steps, LCM sampler and seed 27.

| Scene | With BFS | Without BFS | Visual judgement |
|---|---|---|---|
| Bookshop, front-facing | 19 · 24.1 s | 21 · 12.0 s | I prefer 21. The glasses, curls, face shape and light on the cheek look closer to 01. The red kurta and blue book stayed in place. 19 retained more of 15’s face. |
| Café, angled towards the window | 20 · 12.0 s | 22 · 12.0 s | Both replaced the straight bob with curls and added the glasses while keeping the angle. Neither clearly wins. There is no matching side photo of the reference to compare with. |

**Recommendation:** use 21 or 22 before adding another model. These are visual comparisons, not a likeness score or a test of Ravi’s own face. A digital twin needs the same person recognisable across angles, expressions and consecutive video frames. I did not establish that here.

**TrStudio gap:** I tested its **Keep-the-face picture** mapping. For 18–22 it exposed only the first image, the scene. The second picture stays fixed in the saved recipe. To make this reusable in Episodes, the scene and character need separate picture controls. Use ComfyUI itself to change both today.

Other leads, not counted as mini tests: [Civitai’s Qwen two-pose example](https://civitai.com/models/3036498), [IP-Adapter FaceID](https://github.com/cubiq/ComfyUI_IPAdapter_plus) and [PuLID workflows](https://civitai.com/models/929131/flux-pulid-face-swap-inpainting-consistent-character-workflow). The mini’s node list did not include FaceID, PuLID or InstantID. This says what was installed, not what Apple Silicon can run.

### Silent video: speed or a steadier scene?

Same synthetic woman, prompt, seed 1, 384 × 544, 49 frames, 24 fps. I asked for a gentle turn to her left and a smile with the camera steady. Both clips decoded to **2.042 seconds**, H.264, no sound and zero black frames. See `Compare-motion.jpg`.

| Try | Render time | Peak sampled system RAM | Result |
|---|---:|---:|---|
| 09 · Wan 2.2 5B, 20 steps | 120.3 s | 53.5 GB | A small turn and slight smile. The stall stays fairly stable, but the face darkens and softens. Better of the two for this direction. |
| 10 · LTXV 2B distilled, eight steps | 14.0 s | 42.6 GB | Clear smile, little head turn. The street and stall shift around her despite the fixed-camera request. Good for checking an idea quickly. |

LTXV was about **8.6 times faster** here. Neither result shows that a longer, full-size shot will work, or that the model can speak. Wan’s automatic TrStudio graph starts at 1280 × 704 and 121 frames. To reproduce this small test use the saved `Try 09` instead.

### Talking video: picture and sound need separate checks

**Fresh test: `13-cartoon-Hindi.mp4` in the Mini14 folder.** The mini’s TrStudio helper took the adult cartoon from Try 03 and the 5.86 s Meera voice sample. Native H3 returned **5.875 s in 14 min 9 s** (480 × 864, 141 frames, 24 fps, 20 steps, seed 27). H.264 video and AAC audio both ran the full length. No black frames. The speech checker returned all the requested words: “बाबा मैं वापस आ गई हूँ दस साल बाद आपकी चाय की खुश्बू वैसी ही है”.

The character, hair and background stayed recognisable in the samples. The camera moved much closer despite the steady framing request. I inspected the first 24 frames: the lips close before the voice starts at about 0.22 s, open, close again at 0.375 s, then open again. That fits the two syllables of “बाबा”. It does not prove every word lines up. The clip is quiet (peak −17.9 dB). **Good enough for a one-speaker draft**, not evidence of correct two-person dialogue. See `Compare-Hindi.jpg` beside the clip. There is no `Try 13` in ComfyUI: this ran through the helper.

I decoded seven earlier Meera clips in `~/ComfyUI-Shared/output/video/`, sampled frames across each and compared their audio with the same local speech check on `meera-s2v.wav`. **All seven transcripts matched the reference transcript 100%.** InfiniteTalk’s Meera file still had 145 black frames. LTX 2.3 changed from a yellow top to a different scene with two people. The three native H3 sizes, LTX 2.5 MLX and Wan S2V showed movement. The later InfiniteTalk twin clip also contains visible frames, so the earlier failure is specific to that run. A match does not tell us whether the voice was regenerated, the right mouth moved or the lips matched Hindi.

**The H3 result depends on the program.** Native `h3.c` through TrStudio’s helper is the first route to try for speech. The two memory failures were in the ComfyUI int8 workflow. A saved ComfyUI graph does not contain its weights: the older H3, LTX 2.3, Wan S2V and both InfiniteTalk recipes were missing required files at the start of this check. For example, the GGUF and model-patch lists were empty. “Kept” in an older row is not an inventory.

### How to tell the files apart

The TrStudio helper downloaded **seven files, 46.55 GB** into `~/ComfyUI-Shared/models/`: distilled Klein, PhotoMaker, Wan 5B, UMT5, LTXV, T5 and BFS. I verified every file against the publisher’s full SHA-256 hash, including the resumed downloads. The remaining files were already installed.

| Recipe | Files used together |
|---|---|
| Klein Base | `diffusion_models/flux-2-klein-base-4b.safetensors`, `text_encoders/qwen_3_4b.safetensors`, `vae/flux2-vae.safetensors`. |
| [Klein 4B distilled](https://huggingface.co/black-forest-labs/FLUX.2-klein-4B) | The publisher’s `flux-2-klein-4b.safetensors` is named `diffusion_models/klein4b-distilled.safetensors` here. Same encoder and VAE. [Four steps](https://docs.comfy.org/tutorials/flux/flux-2-klein), guidance 1. TrStudio looks for `flux-2-klein` and builds a 20-step graph. The different name keeps that automatic choice on Base. Use the saved workflow for distilled. |
| [PhotoMaker V1](https://huggingface.co/TencentARC/PhotoMaker) | `photomaker/photomaker-v1.bin` plus the Juggernaut XL checkpoint. The built-in PhotoMaker encoder looks for the standalone word `photomaker` after the subject. This is the V1 adapter, not V2. |
| [BFS head V1](https://huggingface.co/Alissonerdx/BFS-Best-Face-Swap) | `loras/bfs_head_v1_flux-klein_4b.safetensors` with four-step Klein. 19 and 20 use it; 21 and 22 do not. |
| [Wan 2.2 TI2V 5B](https://huggingface.co/Comfy-Org/Wan_2.2_ComfyUI_Repackaged) | `diffusion_models/wan2.2_ti2v_5B_fp16.safetensors`, `text_encoders/umt5_xxl_fp16.safetensors`, `vae/wan2.2_vae.safetensors`. The mini uses FP16 for the text encoder. [ComfyUI example](https://docs.comfy.org/tutorials/video/wan/wan2_2). |
| [LTX-Video 2B distilled](https://huggingface.co/Lightricks/LTX-Video) | `checkpoints/ltxv-2b-0.9.8-distilled.safetensors` and [the T5 encoder](https://huggingface.co/comfyanonymous/flux_text_encoders) as `text_encoders/t5xxl_fp16.safetensors`. A small single-pass test with eight sampling intervals, adapted from the [two-pass recipe](https://github.com/Lightricks/LTX-Video/blob/main/configs/ltxv-2b-0.9.8-distilled.yaml). This is a silent model, separate from LTX 2.3 and 2.5. |

### What TrStudio actually used

I compiled a small test against the current [TrStudio engine](../src/TrStudio.Engine/Domain/Comfy/ServerModels.cs) on the mini. Its ComfyUI client submitted jobs to `10.10.10.2:8188`. All **21 saved workflows** (01–12 and 14–22) converted with zero warnings. The mapped graphs retained the tested inputs and connections. The 21 downloaded results matched the files on disk byte for byte. For 17 I actually ran the graph rebuilt from the saved workflow through TrStudio’s test mapping. That tests the engine and server, not the installed MacBook app or a saved registry entry.

**Automatic list:** Klein Base, its face edit, Juggernaut, RealVis, Wan 5B and ACE-Step music. Import the other recipes individually. [TrStudio’s mapping](../src/TrStudio.Engine/Domain/Comfy/ComfyPurpose.cs) found the input picture, prompt, seed and frame count for LTXV but missed its width and height. The saved size still works. Klein exposes the size of the blank image but its scheduler also carries a size. Keep both in step if changing resolution.

The mini answered at `127.0.0.1:8188`, `10.10.10.2:8188` (cable) and `192.168.1.5:8188` (home). After restarting the helper and starting local voice services, both network addresses on port `8192` reported H3, Indic Parler and the speech checker ready. These requests originated on the mini. [MacBook test](TrStudio-Owner-Test-Simple.md). A shared server gives both clients the same models and compute; it does not merge project histories.

## Earlier tests, 1–5 December

The states below describe those tests at the time. The dated results above take precedence for current recommendations.

| Model | Job | Tried | What we found | State |
|---|---|---|---|---|
| FLUX.2 klein 4B (`flux-2-klein-base-4b`, bf16) | Character and shot pictures | 1 Dec (owner), 1–2 Dec (Local run) | A woman asked for at 30 looks about 28; some AI-looking mistakes in the background (faceless people, a changing sign). About 85 to 95 s a picture | **Kept, first choice** |
| FLUX 3 Image Klein (`flux3-image-klein-bf16`, with its 9B prompt helper) | Character pictures | 1 Dec (owner), 1–2 Dec (Local run) | Cleaner and sharper, but ages people: asked for 30, came out 35 to 40, with the prompt helper on and off, on three seeds. 39 GB of files | Kept as second choice; drop if it never wins |
| Juggernaut XL v9 (`Juggernaut-XL_v9_RunDiffusionPhoto_v2`, 7 GB) and RealVisXL V5 (`RealVisXL_V5.0_fp16`, 7 GB), SDXL family | Better-looking character faces | 4 Dec (test by Jarvis, owner's look) | Eleven pictures at 768 × 1344, 30 steps. Juggernaut: better-looking Indian faces than FLUX, but adds bridal make-up by habit (lips with a hard outline, bindi, sindoor, gold); with those forbidden it gave close-ups when asked for waist-up, and wrong clothes. It reads only about the first 75 words. RealVisXL made a 28-year-old in a kurta into an older married woman in a saree. Times were measured while H3 used the chip (1½ to 14 minutes a picture), so the free-chip time is not known | **On trial** for faces only; not for whole shots |
| Wan 2.2 5B image to video (`wan2.2_ti2v_5B_fp16`) | Shots | 1–2 Dec (Local run), 2 Dec (owner's look) | No sound, so no lip sync; faces drift inside each clip; 17.5 minutes for a 2-second clip, 84 minutes for 5 seconds; owner: "completely unusable" | **On trial** until a model with lip sync is compared; then dropped if that one wins |
| Wan 2.2 S2V 14B, speech to video (GGUF Q5_K_M, 15 GB) | Talking shots: lips follow a voice track | 2 Dec (test by Jarvis) | One 5.8 s clip at 640 × 640 with the 4-step LoRA: 44½ minutes; the face holds from first frame to last, the mouth moves through the Hindi line, a natural hand gesture. Owner, 2 Dec: better than Wan 5B, but plainly AI: teeth show oddly when the mouth opens and the lips do not match the Hindi words. [Likely] causes: its audio encoder is English-trained (wav2vec2 large English), and the 4-step speed-up and Q5 file cost detail | **On trial, ahead of Wan 2.2 5B** |
| InfiniteTalk (Wan 2.1 I2V 14B 480p GGUF Q5_K_M + InfiniteTalk single patch + wav2vec2 Chinese base, 19 GB) | Talking shots, lip sync from a voice | 2 Dec (test by Jarvis) | One 5.8 s clip at 640 × 640, 6 steps with its speed-up LoRA: 2 h 40 min, and every frame came out black. [Likely] numbers overflow in half precision on the Mac's graphics chip; one retry with full precision is possible | **Failed on the Mac**; files kept until you decide |
| MiniMax H3 reference to video (int8 model 21 GB + int8 32B text encoder 27 GB, Mac add-on ComfyUI-AppleSilicon-FP8) | Talking shots with its own voice or a given voice | 2 Dec (test by Jarvis) | Ran out of memory twice: at 640 × 640 for 5.9 s (48 GB in use, 4 GB more wanted) and at 480 × 480 for 3 s (51.4 of 51.8 GB). The model and its encoder alone fill what macOS gives ComfyUI | **Dropped on the mini** (files trashed 2 Dec); for the RunPod test (80 GB card) |
| MiniMax H3 reference to video, through antirez's native Mac program `~/AI-Tools/h3.c/h3` (not ComfyUI), official bf16 model `MiniMaxAI/MiniMax-H3`, folder `Ref2VA` (134 GB), in `~/AI-Tools/h3.c/MiniMax-H3` | Talking shots from one picture and a voice clip, with its own sound | 3 Dec (test by Jarvis) | Meera's 5.9 s line at 640 × 640, 20 steps: 13½ minutes, 23 GB at the worst moment, no swapping (one second at 512 × 512: 2 minutes, 10.6 GB with `--ssd-streaming`); the same line vertical at 480 × 864: 13 minutes 47 seconds, 23 GB, framed as a close-up. Face holds, mouth and a hand move, clean background. The voice clip is a reference, not a locked track: whether the lips and the words match her Hindi line is for the owner's look. The program wants an `FL2VA` folder too; a link to `Ref2VA` satisfies it for reference runs. Licence: India allowed, commercial allowed, outputs not to be shown in the US, EU, UK or South Korea **4 Dec, publishing size:** the same line at 768 × 1344 (141 frames, 20 steps): 62 minutes, 28 GB at the worst moment, no swapping; about 10½ minutes for each second of video, against about 2⅓ at 480 × 864 or 640 × 640 | **On trial, ahead of S2V on speed (3 times faster) and memory**; `~/ComfyUI-Shared/output/video/H3-native-test-Meera_00001_.mp4` |
| LTX 2.5 through the MLX program `ltx-2-mlx` (not ComfyUI), model `dgrauet/ltx-2.5-mlx-q8` (70 GB, needs the owner's Hugging Face sign-in), in `~/AI-Tools/ltx-2-mlx` and `~/AI-Tools/ltx-2.5-mlx-q8` | Talking shots from one picture and a voice clip; the given voice stays as the clip's sound | 4 Dec (test by Jarvis) | Meera's 5.7 s line at 640 × 640 (137 frames, the `a2v` command with `--image` and `--audio`): 10 minutes, 41 GB at the worst moment, no swapping. Face holds, mouth and both hands move, clean background. Frame counts are 8n + 1 and the clip may not be longer than the voice file. Licence: free under 10 million USD of yearly revenue, outputs may be shown anywhere, AI-made content must be disclosed | **Second to H3.** Owner, 4 Dec: hands move but the lips do not match the words, not liked; `~/ComfyUI-Shared/output/video/LTX25-mlx-test-Meera_00001_.mp4` |
| LTX 2.3 image + audio to video (22B fp8 checkpoint 29 GB + Gemma 3 12B fp4 text encoder 9.5 GB, Mac add-on) | Talking shots: lips follow a given voice | 2 Dec (set up by Jarvis; owner runs it) | Picked from a report of LTX on a 64 GB M4 Max: 38 s of video in about an hour at 576 × 1024, 12 steps. Owner ran it 2 Dec: worse than S2V, it collages and mixes pictures instead of making her speak | **Dropped** (files kept until the owner says trash) |
| Wan 3.0 (the paid video model used before) | Shots with sound | Paid, on Venice | Sound and video together; its weights are not open, so it cannot run on the mini | Paid only |
| Indic Parler-TTS (re-upload `RXD03/indic-parler-tts`, Apache 2.0) | Hindi voice | 1–2 Dec (Local run) | Right words on three test lines; a young woman's voice comes out low; 7 to 12 s a line | **Kept** |
| Chatterbox Multilingual (MIT) | Hindi voice | 1–2 Dec (Local run) | As accurate, but 3 to 5 times slower and cut 3 of 4 lines short | **Dropped** |
| Any `fp8`, `int8` or `nvfp4` file (for example `umt5_xxl_fp8_e4m3fn_scaled`) | — | 1–2 Dec | Fails on a Mac's graphics chip without an add-on; ComfyUI's templates offer these first | **Dropped**: take bf16 or fp16, or GGUF |
