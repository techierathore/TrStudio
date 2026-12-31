# TrStudio: your test, the short way

You test on the MacBook. TrStudio runs there; the mini does the heavy work.

## What works and what is stuck today

"Seen working" means a screenshot shows it, taken on the mini with a new, empty TrStudio. Nothing here has been tried on your MacBook yet.

| Part | State |
|---|---|
| Opening the new app and signing in (step 0) | Not yet tried |
| Adding the mini by its home address (step 1) | Seen working on the mini. From the MacBook: not yet tried |
| A picture made on the mini (step 2) | Seen working |
| Adding the mini with its helper (step 3) | Seen working |
| Adding Hugging Face and putting a model on the mini (step 4) | Seen working. The mini already had this file, so it finishes at once |
| A talking scene in Hindi (step 5) | Not yet tried since shots are made in ComfyUI on the Mac |
| The same scene in Bhojpuri (step 5, last part) | Not yet tried since that change |
| RunPod: connect, start, one picture, stop (step 6) | Seen working. It cost 0.19 USD |

Two words you will need: **your name** is the round button at the top right. Click it and choose **Switch to Management** (for set-up screens) or **Switch to Creator studio** (for making things).

## Step 0. Put in the new app and sign in

1. Quit TrStudio if it is open (TrStudio › Quit TrStudio).
2. Open Finder › **Downloads**. Drag **TrStudio** onto **Applications** in the Finder side bar. Click **Replace**.
3. Open Finder › **Applications** › **TrStudio**.
4. Email: `your sign-in address`. Password: your own. Tick **Remember me**. Click **Sign in**.
5. Quit TrStudio and open it again from Applications.

**You should see:** you are still signed in.
**If not:** if macOS says it cannot open TrStudio, right-click TrStudio › **Open** › **Open**. Anything else, send me a picture of the screen.

## Step 1. Add the mini by its home address

1. Click your name › **Switch to Management** › **Hardware & Setup**.
2. Under **ComfyUI servers** click **Add a server**.
3. Name: `Mini (home)`. ComfyUI address: `http://192.168.1.5:8188`. Leave the two helper boxes empty.
4. Click **Save and test**. If macOS asks to let TrStudio find devices on your local network, click **Allow**.

**You should see:** "Answers" beside Mini (home), "Connected" at the top of the box, and a line "Ready to pick in TrStudio" that names FLUX.2 klein.
**If not:** if the screen says macOS is blocking TrStudio, click **Open Local Network settings**, switch **TrStudio** on, come back and click **Test**. Anything else, send me a picture of the screen.

## Step 2. Make one picture on the mini

1. Click your name › **Switch to Creator studio** › **Image Studio**.
2. **ComfyUI server** should read **Mini (home)** and **Model** should read **FLUX.2 klein (Local)**.
3. In **Prompt** type `a steel kettle on a gas stove, evening light`.
4. Click **Generate** and wait about two minutes.

**You should see:** a picture of a kettle on the screen.
**If not:** send me a picture of the screen.

## Step 3. Add the mini with its helper

1. On the mini: Finder › Go › Go to Folder…, type `~/.trstudio-worker/settings.json`, press Return, open the file. Copy the long value after `"key":`, without the quotes.
2. On the MacBook: click your name › **Switch to Management** › **Hardware & Setup** › **Add a server**.
3. Name: `Mini`. ComfyUI address: `http://10.10.10.2:8188`. Helper address: `http://10.10.10.2:8192`. Helper key: paste.
4. Click **Save and test**, then **Make default** beside Mini.

**You should see:** "Helper" and "Answers" beside Mini, and "Apple M5 Pro · 64 GB" below.
**If not:** send me a picture of the screen.

## Step 4. Put a model on the mini

1. Open **Model Sources** › **Add source**.
2. Name: `Hugging Face`. The type and the address are already filled in. Click **Save and test**.
3. Open **Model Library**. Copy this and paste it into **Or paste a model's address**: `https://huggingface.co/Kim2091/UltraSharp/resolve/main/4x-UltraSharp.pth`
4. Click **Show its files**, then **Pick**.
5. Scroll down to **Destination**. ComfyUI server: **Mini**. Models folder: it fills in as **upscale_models**. Click **Install**.

**You should see:** after step 2, "Connected". After step 5, `4x-UltraSharp.pth` marked **completed** in the Install queue.
**If not:** send me a picture of the screen.

## Step 5. A talking scene, in Hindi, then in Bhojpuri (on the mini)

Every shot is now made on the Mac you are sitting at, so do this step on the mini.

1. Click your name › **Switch to Creator studio** › **Episodes**.
2. Click **Pick a file**, open **Downloads** and choose `Ghar-Lautal-Hindi-Bhojpuri-2shots.json`.
3. **Model**: pick the line that starts with **Local**.
4. Check these, which fill in by themselves: Picture model **FLUX.2 klein (Local)**, Voice **Local voice**, Talking shots **ComfyUI on this Mac: picture + voice line, its own lip movement**, Language **Hindi**.
5. Size of the shots: click **480 × 864**.
6. Read how long it will take, then click **Make episode** and wait. You can use other screens while it works.
7. When it is finished, change Language to **Bhojpuri** and click the same button, which now reads **Carry on**. If the screen was emptied because you went elsewhere, do steps 2 to 5 again first, with Bhojpuri.

**You should see:** a line that names **ComfyUI film shots (talking shots)**, then the shots being made one by one, and at the end a video you can play on the screen.
**If not:** send me a picture of the screen.

## Step 6. RunPod: connect, start, one picture, stop

This rents a computer and costs about 0.20 USD.

1. On the mini: Finder › Go › Go to Folder…, type `~/Library/Application Support/RaviRunPod/settings.json`, press Return, open the file. Copy the value after `"ApiKey":`, without the quotes.
2. On the MacBook: click your name › **Switch to Management** › **RunPod & Ops** › **Connect RunPod**. Paste the key into **RunPod key** and click **Connect**.
3. In **Graphics card** pick **NVIDIA GeForce RTX 4090**. Click **Start**. If it says none of that card is free, pick another and click **Start**.
4. Wait about 4 minutes for **Running · ComfyUI answers**.
5. Open **Model Library**. Paste into **Or paste a model's address**: `https://huggingface.co/Comfy-Org/stable-diffusion-v1-5-archive/resolve/main/v1-5-pruned-emaonly-fp16.safetensors`
6. Click **Show its files**, then **Pick**. Under **Destination** pick the server that starts with **RunPod**. Click **Install** and wait about 2 minutes for **completed**.
7. Click your name › **Switch to Creator studio** › **Image Studio**. ComfyUI server: the one that starts with **RunPod**. Model: **v1 5 (Local)**. Prompt: `a steel kettle on a gas stove, evening light`. Click **Generate**.
8. Click your name › **Switch to Management** › **RunPod & Ops**. Click **Stop**.

**You should see:** after step 2, "Connected" and your balance. After step 7, a picture. After step 8, "no computer running" and a line with the time it ran and what it cost.
**If not:** click **Stop** first if a computer is running, then send me a picture of the screen.

## Done for you before you start

- Your assistant puts the new TrStudio in the MacBook's Downloads folder, and the file `Ghar-Lautal-Hindi-Bhojpuri-2shots.json` in the mini's Downloads folder.
- ComfyUI and its helper are running on the mini.
