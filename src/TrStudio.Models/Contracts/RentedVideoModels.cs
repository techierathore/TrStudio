namespace TrStudio.Models.Contracts;

/// <summary>Video Studio creates its first frame from text. No asset or workflow from the client can be uploaded.</summary>
public sealed record RentedVideoRequest(Guid ServerId, string Model, string Prompt, string SpokenLine);

/// <summary>A public ComfyUI weight and its destination on the temporary server; Gb is its size as seen on the paid runs (0 when not known).</summary>
public sealed record RentedModelFile(string Folder, string FileName, string DownloadUrl, double Gb = 0);

/// <summary>One inventory for Model Library, the Video Studio picker and the two workflow graphs.</summary>
public static class RentedVideoModels
{
    private const string H3 = "Comfy-Org/MiniMax-H3/resolve/main";
    private const string Wan = "Comfy-Org/Wan_2.2_ComfyUI_Repackaged/resolve/main/split_files";

    private static RentedModelFile Weight(string aRepository, string aFolder, string aName, double aGb)
        => new(aFolder, aName, $"https://huggingface.co/{aRepository}/{aFolder}/{aName}", aGb);

    public static readonly RentedModelFile Picture = new("checkpoints", "RealVisXL_V5.0_fp16.safetensors",
        "https://huggingface.co/SG161222/RealVisXL_V5.0/resolve/main/RealVisXL_V5.0_fp16.safetensors", 6.9);
    public static readonly RentedModelFile H3Model = Weight(H3, "diffusion_models", "minimax_h3_fl2va_pruned_bf16.safetensors", 40.2);
    public static readonly RentedModelFile H3Text = Weight(H3, "text_encoders", "qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors", 15.7);
    public static readonly RentedModelFile H3Video = Weight(H3, "vae", "minimax_h3_video_vae_fp16.safetensors", 5.2);
    public static readonly RentedModelFile H3Audio = Weight(H3, "vae", "minimax_h3_audio_vae_fp32.safetensors", 0.6);
    public static readonly RentedModelFile WanText = Weight(Wan, "text_encoders", "umt5_xxl_fp8_e4m3fn_scaled.safetensors", 6.7);
    public static readonly RentedModelFile WanVae = Weight(Wan, "vae", "wan_2.1_vae.safetensors", 0.3);
    public static readonly RentedModelFile WanHigh = Weight(Wan, "diffusion_models", "wan2.2_i2v_high_noise_14B_fp8_scaled.safetensors", 14.3);
    public static readonly RentedModelFile WanLow = Weight(Wan, "diffusion_models", "wan2.2_i2v_low_noise_14B_fp8_scaled.safetensors", 14.3);
    public static readonly RentedModelFile LoraHigh = Weight(Wan, "loras", "wan2.2_i2v_lightx2v_4steps_lora_v1_high_noise.safetensors", 1.2);
    public static readonly RentedModelFile LoraLow = Weight(Wan, "loras", "wan2.2_i2v_lightx2v_4steps_lora_v1_low_noise.safetensors", 1.2);

    /// <summary>The ComfyUI node every MiniMax H3 clip needs; a ComfyUI without it cannot use the H3 files.</summary>
    public const string H3Node = "MiniMaxH3ImageToVideo";

    private static readonly RentedModelFile[] H3Files = [H3Model, H3Text, H3Video, H3Audio];
    private static readonly RentedModelFile[] WanFiles = [WanHigh, WanLow, WanText, WanVae, LoraHigh, LoraLow];

    /// <summary>The shared first-frame model is installed once.</summary>
    public static IReadOnlyList<RentedModelFile> Files { get; } = [.. H3Files, .. WanFiles, Picture];

    /// <summary>
    /// Jarvis, 24 Dec 2026 (REQ-UI-208): Install queued all 11 files (about 117 GB) for one talking shot that needs the 4 H3 files (61.7 GB).
    /// Install now fetches only the files of the model the waiting shots ask for, the biggest first: "h3" (every cartoon and film talking
    /// shot) or "wan" (the Wan files and the first-frame model a Video Studio Wan clip needs).
    /// </summary>
    /// <param name="aModel">"h3" or "wan"; anything else means "h3".</param>
    /// <returns>The files, biggest first.</returns>
    public static IReadOnlyList<RentedModelFile> For(string? aModel)
        => (aModel == "wan" ? [.. WanFiles, Picture] : H3Files).OrderByDescending(aFile => aFile.Gb).ToList();

    /// <summary>How many GB the files are, rounded to one decimal.</summary>
    /// <param name="aFiles">The files.</param>
    /// <returns>For example 61.7.</returns>
    public static double GbOf(IEnumerable<RentedModelFile> aFiles) => Math.Round(aFiles.Sum(aFile => aFile.Gb), 1);

    private static bool Has(ComfyServerView aServer, RentedModelFile aFile)
        => aServer.LastTest?.Files.GetValueOrDefault(aFile.Folder)?.Contains(aFile.FileName, StringComparer.Ordinal) == true;

    /// <summary>How many of the video model files this server's last test saw.</summary>
    public static int CountOn(ComfyServerView aServer) => Files.Count(aFile => Has(aServer, aFile));

    /// <summary>Whether this is a rented computer that is not stopped and holds every MiniMax H3 file.</summary>
    public static bool HasH3(ComfyServerView aServer)
        => !aServer.IsStopped && !string.IsNullOrEmpty(aServer.RunPodPodId) && H3Files.All(aFile => Has(aServer, aFile));

    /// <summary>Only complete sets from this particular server can run.</summary>
    public static IEnumerable<string> Available(ComfyServerView aServer)
    {
        if (aServer.IsStopped || string.IsNullOrEmpty(aServer.RunPodPodId) || !Has(aServer, Picture))
        {
            yield break;
        }

        if (HasH3(aServer)) yield return "h3";
        if (WanFiles.All(aFile => Has(aServer, aFile))) yield return "wan";
    }
}
