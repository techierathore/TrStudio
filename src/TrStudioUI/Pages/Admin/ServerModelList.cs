using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Admin;

/// <summary>How a model of the server list stands.</summary>
public enum ServerModelState
{
    /// <summary>It can be downloaded to the picked server.</summary>
    Available,

    /// <summary>It comes or waits.</summary>
    Coming,

    /// <summary>It is paused.</summary>
    Paused,

    /// <summary>It was downloaded to a server.</summary>
    Installed,

    /// <summary>It is over 10 GB and goes to a RunPod network volume.</summary>
    NeedsVolume,
}

/// <summary>One file of a server model.</summary>
/// <param name="Reference">Its name at the source.</param>
/// <param name="QueueName">Its name in the queue.</param>
public sealed record ServerModelPart(string Reference, string QueueName);

/// <summary>A model that runs in ComfyUI on a server, not in this app.</summary>
/// <param name="Name">The name.</param>
/// <param name="Subtitle">What it is at its source.</param>
/// <param name="Source">The source's name.</param>
/// <param name="Kind">What it makes.</param>
/// <param name="SizeGb">Its size.</param>
/// <param name="MinVram">The video memory it needs.</param>
/// <param name="Parts">Its files; the first is the one a download starts.</param>
public sealed record ServerModel(string Name, string Subtitle, string Source, StudioModelKind Kind, double SizeGb, string MinVram, params ServerModelPart[] Parts)
{
    /// <summary>The size in words.</summary>
    public string SizeLabel => SizeGb >= 1 ? $"{SizeGb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} GB" : $"{SizeGb * 1000:0} MB";
}

/// <summary>The models of Hugging Face and Civitai that the page offers for a ComfyUI server while that source is on, with sizes as their sources publish them. Showing them asks nobody.</summary>
public static class ServerModelList
{
    /// <summary>Models over this size go to the RunPod network volume by default (the engine's own rule).</summary>
    public const double NetworkVolumeThresholdGb = 10.0;

    /// <summary>The models.</summary>
    public static IReadOnlyList<ServerModel> Models { get; } = new List<ServerModel>
    {
        new("Hunyuan-Avatar", "tencent/HunyuanVideo-Avatar", "Hugging Face", StudioModelKind.Video, 24.0, "24 GB",
            new ServerModelPart("tencent/HunyuanVideo-Avatar", "Hunyuan-Avatar")),
        new("SDXL 1.0", "stabilityai/stable-diffusion-xl · base + refiner", "Hugging Face", StudioModelKind.Picture, 13.4, "12 GB",
            new ServerModelPart("stabilityai/stable-diffusion-xl-base-1.0", "SDXL base"),
            new ServerModelPart("stabilityai/stable-diffusion-xl-refiner-1.0", "SDXL refiner")),
        new("MuseTalk", "TMElyralab/MuseTalk · lip-sync", "Hugging Face", StudioModelKind.Video, 1.8, "8 GB",
            new ServerModelPart("TMElyralab/MuseTalk", "MuseTalk")),
        new("FLUX.1 [dev]", "black-forest-labs/FLUX.1-dev", "Hugging Face", StudioModelKind.Picture, 23.8, "24 GB",
            new ServerModelPart("black-forest-labs/FLUX.1-dev", "FLUX.1 [dev]")),
        new("XTTS v2", "coqui/XTTS-v2 · voice clone", "Hugging Face", StudioModelKind.SpeechOut, 1.9, "6 GB",
            new ServerModelPart("coqui/XTTS-v2", "XTTS v2")),
        new("IndicF5", "ai4bharat/IndicF5 · Hindi + 10 Indic languages", "Hugging Face", StudioModelKind.SpeechOut, 1.2, "6 GB",
            new ServerModelPart("ai4bharat/IndicF5", "IndicF5")),
        new("Realistic Vision v6", "SD 1.5 checkpoint · photoreal portraits", "Civitai", StudioModelKind.Picture, 4.3, "8 GB",
            new ServerModelPart("realistic-vision-v6", "Realistic Vision v6")),
        new("RealESRGAN x4", "4× upscaler for final renders", "Civitai", StudioModelKind.Picture, 0.067, "4 GB",
            new ServerModelPart("realesrgan-x4", "RealESRGAN x4"))
    };
}
