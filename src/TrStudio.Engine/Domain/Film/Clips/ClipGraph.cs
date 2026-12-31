using System.Text.Json;

namespace TrStudio.Engine.Domain.Film.Clips;

/// <summary>A picture or a sound already uploaded to ComfyUI for one shot.</summary>
/// <param name="Pictures">The people, the place and the prop, in the order the words name them.</param>
/// <param name="Turns">The spoken lines in order: the speaker's picture (null when only heard), the sound and its seconds.</param>
/// <param name="Place">The picture of the place, or null.</param>
internal sealed record ClipInputs(IReadOnlyList<string> Pictures, string? Place, IReadOnlyList<(string? Picture, string Sound, double Seconds)> Turns);

/// <summary>
/// The one ComfyUI workflow behind every shot of Cartoon reels and Episodes. FLUX.2 klein draws the first picture of the shot from the
/// sheets, so each shot starts with the same people in the same place. A silent shot also gets the picture its action ends with and a small last
/// reaction, each an edit of the one before, and LTXV moves from one to the next: the action is the asked one and the camera cannot wander off. A talking shot gives the first
/// picture and the recorded line to the talkinghead node, which moves the head and the lips with the words. The sound is the line itself.
/// </summary>
internal static class ClipGraph
{
    internal const string Mover = "ltxv-2b-0.9.8-distilled.safetensors";
    internal const string MoverText = "t5xxl_fp16.safetensors";
    internal const string AvatarNode = "TalkingheadLoadAvatar";
    internal const string SpeakNode = "TalkingheadSpeak";

    /// <summary>The rate the talkinghead node draws at.</summary>
    internal const int TalkingRate = 25;

    // The steps the distilled LTXV 0.9.8 was trained for.
    private const string Sigmas = "1.0, 0.9937, 0.9875, 0.9812, 0.9750, 0.9094, 0.7250, 0.4219, 0.0";

    // LTXV takes sizes in steps of 32; both sizes are 9:16, 16:9 or square, so a clip is only enlarged and never cropped.
    private static (int Width, int Height) Moving(int aWidth, int aHeight)
        => aWidth == aHeight ? (768, 768) : aHeight > aWidth ? (576, 1024) : (1024, 576);

    /// <summary>The size a shot is drawn and kept at.</summary>
    internal static (int Width, int Height) Size(int aWidth, int aHeight)
        => aWidth == aHeight ? (960, 960) : aHeight > aWidth ? (720, 1280) : (1280, 720);

    /// <summary>LTXV's next legal frame count, 8n + 1.</summary>
    internal static int MovingFrames(double aSeconds, int aRate) => Math.Clamp(((int)Math.Ceiling(aSeconds * aRate) + 6) / 8 * 8 + 1, 25, 257);

    // A movement longer than this gives LTXV time to invent a second person, and one that ends where it began stands still.
    // So a longer shot is a chain of short movements, each between two different pictures.
    private const int Longest = 64;

    /// <summary>The frames of each movement of a silent stretch, all multiples of 8.</summary>
    internal static List<int> Parts(ClipRequest aRequest, double aSeconds, int aRate)
    {
        var vSteps = (MovingFrames(aSeconds, aRate) - 1) / 8;
        var vParts = aRequest.Closing.Length == 0 || aRequest.Settling.Length == 0 ? 1 : (vSteps * 8 + Longest - 1) / Longest;
        return Enumerable.Range(0, vParts).Select(aPart => (vSteps * (aPart + 1) / vParts - vSteps * aPart / vParts) * 8).ToList();
    }

    /// <summary>Writes the workflow of one shot.</summary>
    /// <param name="aAgain">The movement's own seed: a movement made again keeps the pictures, which ComfyUI still holds.</param>
    /// <param name="aOpeningOnly">Only the first picture of the shot, saved as a PNG: no video model is loaded.</param>
    internal static string Write(ClipRequest aRequest, ClipInputs aInputs, int aAgain = 0, bool aOpeningOnly = false)
    {
        var vNodes = new Dictionary<string, object>();
        object[] Add(string aId, string aType, object aValues, int aPort = 0)
        {
            vNodes.Add(aId, new { class_type = aType, inputs = aValues });
            return [aId, aPort];
        }
        object[] Port(object[] aLink, int aPort) => [aLink[0], aPort];

        var (vWidth, vHeight) = Size(aRequest.Width, aRequest.Height);
        var vTalks = aInputs.Turns.Count > 0;
        var vRate = vTalks ? TalkingRate : ClipPlan.FramesPerSecond;
        var vModel = Add("klein", "UNETLoader", new { unet_name = FilmPictures.Klein, weight_dtype = "default" });
        var vText = Add("klein-text", "CLIPLoader", new { clip_name = FilmPictures.Encoder, type = "flux2", device = "default" });
        var vVae = Add("klein-vae", "VAELoader", new { vae_name = FilmPictures.Vae });

        object[] Draw(string aId, string aWords, IEnumerable<object[]> aPictures, long aSeed)
        {
            var vYes = Add(aId + "-yes", "CLIPTextEncode", new { clip = vText, text = aWords });
            var vNo = Add(aId + "-no", "CLIPTextEncode", new { clip = vText, text = string.Empty });
            foreach (var (vIndex, vPicture) in aPictures.Index())
            {
                var vFit = Add($"{aId}-fit{vIndex}", "ImageScaleToTotalPixels", new { image = vPicture, upscale_method = "lanczos", megapixels = 0.6, resolution_steps = 16 });
                var vSeen = Add($"{aId}-seen{vIndex}", "VAEEncode", new { pixels = vFit, vae = vVae });
                vYes = Add($"{aId}-yes{vIndex}", "ReferenceLatent", new { conditioning = vYes, latent = vSeen });
                vNo = Add($"{aId}-no{vIndex}", "ReferenceLatent", new { conditioning = vNo, latent = vSeen });
            }

            var vGuide = Add(aId + "-guide", "CFGGuider", new { model = vModel, positive = vYes, negative = vNo, cfg = 1.0 });
            var vDrawn = Add(aId + "-draw", "SamplerCustomAdvanced", new
            {
                noise = Add(aId + "-noise", "RandomNoise", new { noise_seed = aSeed }),
                guider = vGuide,
                sampler = Add(aId + "-way", "KSamplerSelect", new { sampler_name = "euler" }),
                sigmas = Add(aId + "-steps", "Flux2Scheduler", new { steps = 4, width = vWidth, height = vHeight }),
                latent_image = Add(aId + "-blank", "EmptyFlux2LatentImage", new { width = vWidth, height = vHeight, batch_size = 1 })
            });
            return Add(aId, "VAEDecode", new { samples = vDrawn, vae = vVae });
        }

        var vPictures = aInputs.Pictures.Select((aFile, aIndex) => Add($"picture{aIndex}", "LoadImage", new { image = aFile })).ToList();
        object[] Load(string aFile)
        {
            var vAt = aInputs.Pictures.ToList().IndexOf(aFile);
            return vAt >= 0 ? vPictures[vAt] : vNodes.ContainsKey(aFile) ? [aFile, 0] : Add(aFile, "LoadImage", new { image = aFile });
        }

        var vOpening = aRequest.Opening.Length > 0 ? aRequest.Opening : aRequest.Prompt;

        if (aOpeningOnly)
        {
            Add("first", "SaveImage", new { images = Draw("opening", vOpening, vPictures, aRequest.Seed), filename_prefix = "TrStudio-first" });
            return JsonSerializer.Serialize(vNodes);
        }

        object[] Move(string aId, object[] aFirst, double aSeconds, long aSeed)
        {
            // The two pictures say what happens. Words about the action on top of them made the camera slide (measured 23 Dec 2026).
            const string Between = "The person slowly and calmly changes from one pose to the other. The rest of the body and the hands stay still.";
            const string Still = " The camera is fixed on a tripod. Lips closed. Natural, smooth movement.";
            var vMotion = (aRequest.Motion.Length > 0 ? aRequest.Motion : aRequest.Prompt) + Still;
            var vParts = Parts(aRequest, aSeconds, vRate);
            if (aRequest.Closing.Length == 0)
            {
                return Stretch(aId, aFirst, null, vParts[0] + 1, vMotion, aSeed + (aAgain * 1000));
            }

            var vClosing = Draw(aId + "-end", aRequest.Closing, vPictures.Take(1).Prepend(aFirst), aSeed + 1);
            var vSettling = vParts.Count > 1 ? Draw(aId + "-after", aRequest.Settling, vPictures.Take(1).Prepend(vClosing), aSeed + 2) : null;
            object[]? vWhole = null;
            var vFrom = aFirst;
            for (var vPart = 0; vPart < vParts.Count; vPart++)
            {
                var vTo = vPart % 2 == 0 ? vClosing : vSettling!;
                var vLength = vParts[vPart];
                var vPiece = Stretch($"{aId}-part{vPart}", vFrom, vTo, vLength + 1, Between + Still, aSeed + vPart + (aAgain * 1000));
                // A part starts on the picture the part before it ended with: that one frame is not shown twice.
                vWhole = vWhole is null ? vPiece : Add($"{aId}-join{vPart}", "ImageBatch", new
                {
                    image1 = vWhole,
                    image2 = Add($"{aId}-cut{vPart}", "ImageFromBatch", new { image = vPiece, batch_index = 1, length = vLength })
                });
                vFrom = vTo;
            }

            return vWhole!;
        }

        object[] Stretch(string aId, object[] aFirst, object[]? aLast, int aFrames, string aMotion, long aSeed)
        {
            if (!vNodes.ContainsKey("mover"))
            {
                Add("mover", "CheckpointLoaderSimple", new { ckpt_name = Mover });
                Add("mover-text", "CLIPLoader", new { clip_name = MoverText, type = "ltxv", device = "default" });
            }

            object[] vVideoVae = ["mover", 2];
            object[] vWords = ["mover-text", 0];
            var (vMoveWidth, vMoveHeight) = Moving(aRequest.Width, aRequest.Height);
            var vCondition = Add(aId + "-rate", "LTXVConditioning", new
            {
                positive = Add(aId + "-yes", "CLIPTextEncode", new { clip = vWords, text = aMotion }),
                negative = Add(aId + "-no", "CLIPTextEncode", new { clip = vWords, text = string.Empty }),
                frame_rate = (double)vRate
            });
            var vLatent = Add(aId + "-blank", "EmptyLTXVLatentVideo", new { width = vMoveWidth, height = vMoveHeight, length = aFrames, batch_size = 1 });
            object[] Pin(string aName, object[] aPicture, object[] aBefore, object[] aLatent, int aFrame) => Add(aId + aName, "LTXVAddGuide", new
            {
                positive = aBefore, negative = Port(aBefore, 1), vae = vVideoVae, latent = aLatent, frame_idx = aFrame, strength = 1.0,
                image = Add(aId + aName + "-in", "LTXVPreprocess", new { image = aPicture, img_compression = 29 })
            });
            var vPinned = Pin("-first", aFirst, vCondition, vLatent, 0);
            if (aLast is not null)
            {
                vPinned = Pin("-last", aLast, vPinned, Port(vPinned, 2), -1);
            }

            var vMoved = Add(aId + "-move", "SamplerCustom", new
            {
                model = new object[] { "mover", 0 }, add_noise = true, noise_seed = aSeed, cfg = 1.0, positive = vPinned, negative = Port(vPinned, 1),
                sampler = Add(aId + "-way", "KSamplerSelect", new { sampler_name = "euler" }),
                sigmas = Add(aId + "-steps", "ManualSigmas", new { sigmas = Sigmas }), latent_image = Port(vPinned, 2)
            });
            // The pinned pictures ride along as extra frames; they are taken off before the frames are read.
            var vClean = Add(aId + "-clean", "LTXVCropGuides", new { positive = vPinned, negative = Port(vPinned, 1), latent = vMoved });
            var vFrames = Add(aId + "-frames", "VAEDecode", new { samples = Port(vClean, 2), vae = vVideoVae });
            return Add(aId, "ImageScale", new { image = vFrames, upscale_method = "lanczos", width = vWidth, height = vHeight, crop = "disabled" });
        }

        object[] vShot;
        object[]? vSound = null;
        if (!vTalks)
        {
            vShot = Move("silent", Draw("opening", vOpening, vPictures, aRequest.Seed), ClipPlan.Seconds(aRequest.Frames), aRequest.Seed);
            if (aRequest.Closing.Length > 0)
            {
                // Small copies for ClipWatch.
                Add("watch", "PreviewImage", new { images = Add("watch-small", "ImageScale", new { image = vShot, upscale_method = "area", width = ClipWatch.Width, height = ClipWatch.Height, crop = "disabled" }) });
            }
        }
        else
        {
            var vAvatars = new Dictionary<string, object[]>();
            object[]? vFrames = null;
            foreach (var (vIndex, vTurn) in aInputs.Turns.Index())
            {
                var vHeard = Add($"line{vIndex}", "LoadAudio", new { audio = vTurn.Sound });
                object[] vPart;
                if (vTurn.Picture is { } vFace)
                {
                    if (!vAvatars.TryGetValue(vFace, out var vAvatar))
                    {
                        // Someone alone in the shot keeps it as directed. Among several, each speaker gets a picture of their own, cut one
                        // after the other: the talking node moves one face, and it must be the right one.
                        var vName = aRequest.Turns.ElementAtOrDefault(vIndex)?.Name ?? "the speaker";
                        var vStill = aRequest.People <= 1
                            ? Draw("opening", vOpening, vPictures, aRequest.Seed)
                            : Draw($"speaker{vIndex}", $"Medium close-up of {vName} alone. Image 1 is {vName}. {(aInputs.Place is null ? "" : "Image 2 is the setting only. ")}Nobody else is in the picture. " +
                                "Facing the camera, looking a little off camera towards the person they speak to, lips closed. " + (aRequest.Alone.Length > 0 ? aRequest.Alone : vOpening),
                                aInputs.Place is { } vPlace ? [Load(vFace), Load(vPlace)] : [Load(vFace)], aRequest.Seed + vIndex);
                        vAvatar = vAvatars[vFace] = Add($"avatar{vIndex}", AvatarNode, new { image = vStill, renderer = "realtime" });
                    }

                    vPart = Add($"speak{vIndex}", SpeakNode, new { avatar = vAvatar, audio = vHeard, emotion = "default", head_motion = 1.0, gestures = "auto", seed = aRequest.Seed + vIndex });
                }
                else
                {
                    vPart = Move($"listen{vIndex}", Draw($"listener{vIndex}", vOpening, vPictures, aRequest.Seed + vIndex), vTurn.Seconds, aRequest.Seed + vIndex);
                }

                vFrames = vFrames is null ? vPart : Add($"cut{vIndex}", "ImageBatch", new { image1 = vFrames, image2 = vPart });
                vSound = vSound is null ? vHeard : Add($"then{vIndex}", "AudioConcat", new { audio1 = vSound, audio2 = vHeard, direction = "after" });
            }

            vShot = vFrames!;
        }

        var vVideo = vSound is null
            ? Add("clip", "CreateVideo", new { images = vShot, fps = (double)vRate })
            : Add("clip", "CreateVideo", new { images = vShot, audio = vSound, fps = (double)vRate });
        Add("save", "SaveVideo", new { video = vVideo, filename_prefix = "video/TrStudio-shot", format = "auto", codec = "auto" });
        return JsonSerializer.Serialize(vNodes);
    }
}
