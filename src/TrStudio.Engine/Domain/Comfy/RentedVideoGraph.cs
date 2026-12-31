using System.Text.Json;
using TrStudio.Models.Contracts;
using static TrStudio.Models.Contracts.RentedVideoModels;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>Stock ComfyUI nodes. The start picture stays on the selected computer, inside one prompt.</summary>
public static class RentedVideoGraph
{
    /// <summary>The graph input a cartoon shot's first picture is uploaded into.</summary>
    public const string FirstPictureKey = "40.image";

    /// <summary>The fewest frames of a cartoon shot: 56 (a little over 2 seconds).</summary>
    public const int H3ShortestFrames = 56;

    /// <summary>The most frames of a shot: 243, ten seconds, the same as Video Studio's clip.</summary>
    public const int H3MostFrames = 243;

    /// <summary>
    /// The frames for some seconds on MiniMax H3's own grid of 17 × k + 5 frames at 24 a second (its node rounds any other number up, so the
    /// clip would be longer than asked; ComfyUI's blueprint "Image to Video (MiniMax H3)" rounds the same way).
    /// </summary>
    /// <param name="aSeconds">The seconds.</param>
    /// <returns>The frames.</returns>
    public static int H3Frames(double aSeconds)
    {
        var vFrames = Math.Max(5, (int)Math.Ceiling(aSeconds * 24));
        vFrames += (5 - (vFrames % 17) + 17) % 17;
        return Math.Clamp(vFrames, H3ShortestFrames, H3MostFrames);
    }

    /// <summary>
    /// Build an image-to-video workflow from typed text and the public weights. With <paramref name="aShot"/> (Cartoon reels, BRD-356) the
    /// MiniMax H3 clip starts on that picture instead of drawing one, and no spoken line means a shot without speech.
    /// </summary>
    public static ComfyTestRunRequest Create(RentedVideoRequest aRequest, RentedShot? aShot = null)
    {
        var vH3 = aRequest.Model == "h3";
        if ((!vH3 && aRequest.Model != "wan") || string.IsNullOrWhiteSpace(aRequest.Prompt)
            || (vH3 && aShot is null && string.IsNullOrWhiteSpace(aRequest.SpokenLine)) || (!vH3 && aShot is not null))
        {
            throw new ArgumentException("Choose a model and enter a prompt. MiniMax H3 also needs a spoken line.");
        }

        var vGraph = new Dictionary<string, object>();
        void Node(string aId, string aType, object aInputs) => vGraph.Add(aId, new { class_type = aType, inputs = aInputs });
        static object[] Link(string aId, int aPort = 0) => [aId, aPort];
        var vSeed = Random.Shared.NextInt64(1, 1L << 40);
        var vPrompt = aRequest.Prompt.Trim();
        if (aShot is null)
        {
            Node("1", "CheckpointLoaderSimple", new { ckpt_name = Picture.FileName });
            Node("2", "CLIPTextEncode", new { clip = Link("1", 1), text = "Live action film still, natural skin, documentary photography, medium shot, first moment of this scene, fictional subjects: " + vPrompt });
            Node("3", "CLIPTextEncode", new { clip = Link("1", 1), text = "cartoon, illustration, CGI, text, watermark, distorted hands, extra fingers" });
            Node("4", "EmptyLatentImage", new { width = 1024, height = 576, batch_size = 1 });
            Node("5", "KSampler", new { model = Link("1"), positive = Link("2"), negative = Link("3"), latent_image = Link("4"), seed = vSeed, steps = 24, cfg = 5.0, sampler_name = "dpmpp_2m", scheduler = "karras", denoise = 1.0 });
            Node("6", "VAEDecode", new { samples = Link("5"), vae = Link("1", 2) });
        }
        else
        {
            Node("40", "LoadImage", new { image = "trstudio-first.png" });
        }

        if (vH3)
        {
            Node("10", "UNETLoader", new { unet_name = H3Model.FileName, weight_dtype = "default" });
            Node("11", "CLIPLoader", new { clip_name = H3Text.FileName, type = "minimax" });
            Node("12", "VAELoader", new { vae_name = H3Video.FileName });
            Node("13", "VAELoader", new { vae_name = H3Audio.FileName });
            var vSpeech = $"<Picture 1> {vPrompt} Continuous shot. Keep the speaker's face and lips in frame. Natural synchronized speech, spoken once in the original language, exactly: “{aRequest.SpokenLine.Trim()}” Quiet room ambience. No other voices, subtitles or music.";
            if (aShot is not null)
            {
                var vSays = string.IsNullOrWhiteSpace(aRequest.SpokenLine) ? "No speech, only the soft sound of the room." : aRequest.SpokenLine.Trim();
                vSpeech = $"<Picture 1> {vPrompt} Continuous shot, keep the {(aShot.Cartoon ? "2D/3D cartoon " : "")}look, faces, hair and clothes exactly as in the picture; steady camera; every face visible. {vSays}";
            }

            Node("14", "MiniMaxH3ImageToVideo", new
            {
                clip = Link("11"), vae = Link("12"), prompt = vSpeech, first_frame = Link(aShot is null ? "6" : "40"),
                width = aShot?.Width ?? 1024, height = aShot?.Height ?? 576, length = aShot?.Frames ?? 243
            });
            Node("15", "BasicGuider", new { model = Link("10"), conditioning = Link("14") });
            Node("16", "BasicScheduler", new { model = Link("10"), scheduler = "simple", steps = 20, denoise = 1.0 });
            Node("17", "KSamplerSelect", new { sampler_name = "res_multistep" });
            Node("18", "RandomNoise", new { noise_seed = vSeed });
            Node("19", "SamplerCustomAdvanced", new { noise = Link("18"), guider = Link("15"), sampler = Link("17"), sigmas = Link("16"), latent_image = Link("14", 1) });
            Node("20", "VAEDecode", new { samples = Link("19"), vae = Link("12") });
            Node("21", "VAEDecodeAudio", new { samples = Link("19"), vae = Link("13") });
            Node("30", "CreateVideo", new { images = Link("20"), audio = Link("21"), fps = 24.0 });
        }
        else
        {
            Node("10", "CLIPLoader", new { clip_name = WanText.FileName, type = "wan" });
            Node("11", "VAELoader", new { vae_name = WanVae.FileName });
            Node("12", "CLIPTextEncode", new { clip = Link("10"), text = vPrompt });
            Node("13", "CLIPTextEncode", new { clip = Link("10"), text = "blurry, distorted, subtitles, static frame" });
            Node("14", "WanImageToVideo", new { positive = Link("12"), negative = Link("13"), vae = Link("11"), start_image = Link("6"), width = 1280, height = 720, length = 81, batch_size = 1 });
            foreach (var vHigh in new[] { true, false })
            {
                var vId = vHigh ? "h" : "l";
                Node(vId + "1", "UNETLoader", new { unet_name = (vHigh ? WanHigh : WanLow).FileName, weight_dtype = "default" });
                Node(vId + "2", "LoraLoaderModelOnly", new { model = Link(vId + "1"), lora_name = (vHigh ? LoraHigh : LoraLow).FileName, strength_model = 1.0 });
                Node(vId + "3", "ModelSamplingSD3", new { model = Link(vId + "2"), shift = 5.0 });
                Node(vId + "4", "KSamplerAdvanced", new
                {
                    model = Link(vId + "3"), positive = Link("14"), negative = Link("14", 1),
                    latent_image = vHigh ? Link("14", 2) : Link("h4"), add_noise = vHigh ? "enable" : "disable",
                    noise_seed = vSeed, steps = 4, cfg = 1.0, sampler_name = "euler", scheduler = "simple",
                    start_at_step = vHigh ? 0 : 2, end_at_step = vHigh ? 2 : 4, return_with_leftover_noise = vHigh ? "enable" : "disable"
                });
            }

            Node("20", "VAEDecode", new { samples = Link("l4"), vae = Link("11") });
            Node("30", "CreateVideo", new { images = Link("20"), fps = 16.0 });
        }

        // ComfyUI's dynamic format selector and its older flat codec input.
        Node("31", "SaveVideo", new Dictionary<string, object>
        {
            ["video"] = Link("30"), ["filename_prefix"] = "video/TrStudio",
            ["format"] = "mp4", ["format.codec"] = "h264", ["codec"] = "h264"
        });
        return new ComfyTestRunRequest
        {
            WorkflowJson = JsonSerializer.Serialize(vGraph),
            Purpose = "video",
            Seed = vSeed,
            Mappings = aShot is null ? [] : [new ComfyParamMapping { ParamKey = FirstPictureKey, Type = "image", Required = true }],
            PictureAssetId = aShot?.FirstPictureAssetId,
            // Video Studio and the Gallery read the clip's name, length and shape from the stored clip.
            ResultModelName = vH3 ? "MiniMax H3" : "Wan 2.2 14B",
            ResultParamsJson = JsonSerializer.Serialize(aShot is not null
                ? new Dictionary<string, object> { ["durationSeconds"] = Math.Round(aShot.Frames / 24.0, 1), ["aspectRatio"] = aShot.Height > aShot.Width ? "9:16" : "16:9", ["prompt"] = vPrompt, ["spokenLine"] = aRequest.SpokenLine.Trim() }
                : vH3
                ? new Dictionary<string, object> { ["durationSeconds"] = 10, ["aspectRatio"] = "16:9", ["prompt"] = vPrompt, ["spokenLine"] = aRequest.SpokenLine.Trim() }
                : new Dictionary<string, object> { ["durationSeconds"] = 5, ["aspectRatio"] = "16:9", ["prompt"] = vPrompt })
        };
    }
}
