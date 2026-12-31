# Try a ComfyUI workflow by hand

**Start with `Try 01 - Portrait - Klein Base`.** You should get a woman in a teal kurta holding a yellow mug. The first run took 52 seconds on the mini. You can do this from the MacBook without installing a model there.

## Make the first picture

1. **Open the mini’s ComfyUI.** On the mini, open [ComfyUI here](http://127.0.0.1:8188). From the MacBook, use [the cable](http://10.10.10.2:8188) or [home Wi-Fi](http://192.168.1.5:8188). Open just one. `127.0.0.1` always means the machine you are sitting at.
2. **Find the example.** On the left click **Workflows**. Click its refresh arrow, search for `Try 01` and click the name. **Templates** is a different list. A workflow is a saved recipe: boxes joined by lines. Leave the lines alone.
3. **Run once.** Leave the words and numbers as they are. Click **Run** once at the top. Watch the queue. An identical repeat can come back immediately because ComfyUI remembers earlier work.
4. **Look at the result.** Find **Result - Try 01** at the right of the recipe. To open the full file on the mini, in Finder press **⌘⇧G**, enter `~/ComfyUI-Shared/output/Mini14/` and press Return. Select the newest file beginning `01_` and press Space. From the MacBook with the mini’s drive mounted, use `/Volumes/Macintosh HD-1/Users/techierathore/ComfyUI-Shared/output/Mini14/`.
5. **Judge the picture.** One adult, short curls, round glasses, teal kurta, one yellow mug held in two hands. Zoom in on the fingers and mug handle. A beautiful picture with the colours reversed fails this job.

## Change one thing

1. In **Workflows**, clear the search if needed. Right-click the saved recipe, choose **Duplicate**, then open the copy. Give it a name such as `My red mug` using **Rename**.
2. In the green **Prompt - change this text** box, replace `yellow mug` with `red mug`. Leave **Avoid - leave as is** alone. Keep the **seed** at `27` and `fixed`. A seed is the starting number for the picture; keeping it makes comparisons easier.
3. Click **Run**. Did the mug change without the shirt changing too? Compare the newest two `01_` files. A copy keeps the original output prefix. **⌘S** saves your recipe. ComfyUI saves each result separately.
4. To try another composition, change just `noise_seed` in **RandomNoise** (or `seed` in **KSampler**) from `27` to `28`. Run once more. Keep a note of the recipe, words, seed, time and which result you preferred.

## Keep the person and change the scene

Open **Try 02**. **Start picture - choose a file** already points to `meera-s2v.png`, a made-up adult. Click **Run**. The street should become a café. Check the jaw, hairline, skin tone, kurta and closed mouth beside the original. Same haircut alone is a weak match.

Now open **Try 03** and click **Run**. Look for one adult cartoon character, a pale blue background and a closed-mouth smile. The first run kept the bob and neckline but lightened the skin and showed more of the body than requested. Decide whether that is acceptable before using the result as a reference.

**For the better close-up, open `Try 17 - Close cartoon - Klein 4 steps`.** Compare its green text box with `Try 08`. Both use the same picture, model and seed. The new words describe the complexion, age and crop explicitly. See all three versions in `Compare-cartoons.jpg`.

To try another picture, use the upload control in **Start picture** on a duplicate, then run. Choose a clear, well-lit picture of one adult. For a fair model comparison, give both recipes the same starting file, words and size.

## Keep a familiar face in a new picture

1. In **Workflows** open **Try 21 - Two references without BFS - bookshop**. Leave both pictures in place. **1 - Target scene and pose** supplies the red kurta, blue book and bookshelves. **2 - Face reference** supplies the woman from Try 01. Click **Run**. The test took 12 seconds.
2. Open **Try 22** and run it. Now the target is another person looking towards a café window. Compare the glasses, hairline, nose and mouth to 01. Check that the gaze and position still match the scene.
3. Open `Compare-BFS.jpg`. The last two columns show the effect of an extra model called BFS. **Try 19** and **20** use it. For the bookshop I prefer the simpler version, **21**.
4. To use your own reference, duplicate the recipe first. Change the **second** picture. The crop box starts at `x 120`, `y 16` and takes a 352 × 352 square from the original portrait. Adjust those numbers to frame the new head and hair. Keep the first picture as the scene. Use ComfyUI for this: TrStudio’s automatic controls currently let you change only the first picture.

**If the face is already in the right position**, **Try 18** shows how to keep the original pixels. Its prepared mask fits this particular pair only. It will put the face in the wrong place on a different pose. See `Compare-identity.jpg`.

## Which saved example should I open?

| Search for | What to compare |
|---|---|
| `Try 01`, `06`, `11`, `04`, `05` | Same photo request on Klein Base, fast Klein, FLUX 3, Juggernaut and RealVis. Open `Compare-portraits.jpg` to see all five. |
| `Try 02` and `07` | Same café edit. Base took 128 seconds, fast Klein took 16. |
| `Try 03` and `08` | Same cartoon request. Base took 130 seconds, fast Klein took 14. Look at `Compare-references.jpg` for the change in skin tone and age. |
| `Try 09` and `10` | Silent video from one picture. Wan took two minutes and LTXV 14 seconds. Look at the head turn and the moving background in `Compare-motion.jpg`. |
| `Try 12` | Twelve seconds of music. Play the `.flac` in Finder. Check for singing, harsh peaks and whether it would compete with dialogue. |
| `Try 14`, `15`, `16` | Same person as 01, now in red with a blue book. See `Compare-bookshop.jpg`. In 16, keep the word `photomaker` after `woman` or the model ignores the reference. |

## Make a two-second silent clip

1. Open **Try 10 - Silent motion - LTX 2B**. Leave the reference picture and the saved `384 × 544`, `49` frames and `24` frames per second in place. Click **Run**.
2. Open the newest `10_` MP4 in the Mini14 folder. Watch the smile, then the background. The shop should stay still. In my test it moved.
3. Run **Try 09 - Silent motion - Wan 5B** with the same input. Open the newest `09_` MP4. The turn was small but the shop stayed steadier. Both recipes are silent by design.

**Video check:** play the full clip, then drag to the start, middle and end. Did the requested movement happen? Did the face change, a hand melt or the frame go black? For a talking clip, watch the mouth with sound on, count the words and check the listener stays quiet. A transcript can pass even when every frame is black.

**For a Hindi example**, open `13-cartoon-Hindi.mp4` in the Mini14 folder. Say “बाबा” as the clip starts and watch the two lip closures. Compare it with `Compare-Hindi.jpg`. This one used TrStudio’s native H3 helper, so it has no ComfyUI recipe. `Compare-older-speech.jpg` shows how seven older clips with the same spoken words turned out.

## Try the same recipe in TrStudio

For a quick picture using the built-in model, follow [the owner test, steps 1 and 2](TrStudio-Owner-Test-Simple.md). To use a specific saved recipe instead:

1. In TrStudio click your name → **Switch to Management** → **Hardware & Setup**. Select the mini’s server. If it is missing, **Add a server**, enter the ComfyUI address from step 1 above, then **Save and test**. Look for **Answers**. For the Local voice on the mini, add the helper as in [step 3 of the owner test](TrStudio-Owner-Test-Simple.md).
2. Open **ComfyUI Import**. Choose that same server. Click **Show what ComfyUI has** or **Refresh the list**. Search `Try 01`, select the row and click **Import from ComfyUI**.
3. Under **Save / version**, choose **Character picture (text to image)**. For a reference edit choose **Keep-the-face picture** instead; for a silent clip choose **Local video (image to video)**. If asked for a picture, choose the same input you used in ComfyUI. In `~/ComfyUI-Shared/input/` on the mini, use `mini14-portrait-01.png` for the bookshop and `meera-s2v.png` for the café, cartoon or silent clips.
4. Under **Run / debug** click **Run**. Compare with the result in ComfyUI. For a recipe you want to reuse, enter a distinct model name and click **Save as model** after it passes. A successful test shows the recipe ran. You still decide whether the output is good.

**For fast Klein in TrStudio:** import `Try 06` for pictures, `Try 07` or `17` for edits. The automatic **FLUX.2 klein (Local)** entry still uses Base. Leave the two sizes in a Klein recipe at their saved values for the first comparison. For LTXV, TrStudio picks up the frame count but not the size controls. The saved 384 × 544 still works.

## If it stops

| What you see | What to do |
|---|---|
| No page | Check Comfy Desktop is running on the mini. Try the mini’s own link there first. If only the MacBook fails, check the cable or Wi-Fi and TrStudio’s Local Network permission. |
| No `Try` entries | Check the address, then refresh **Workflows**. A different server has a different list. |
| A red box or missing file | Read the file name. A saved recipe does not include its models. Use [the model list](TrStudio-Local-Models.md) to check which files belong together. The older talking tests have missing files. |
| The queue is busy | Let the current job finish. Another program on the mini can be busy even with an empty ComfyUI queue. |
| The helper does not answer but pictures work | Test the server and helper separately under **Hardware & Setup**. The helper on port `8192` is separate from ComfyUI on `8188`. |

**What was checked on 14 December 2026:** the mini served the saved recipes to TrStudio’s engine, which converted them and fetched the output files. The screen labels come from the [ComfyUI sidebar instructions](https://docs.comfy.org/interface/workflows) and [TrStudio’s import screen](../src/TrStudioUI/Pages/Admin/AdminComfy.razor). The MacBook app still needs its own test.
