using System.Text.Json;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>One value a ComfyUI template ships with that is known to fail on a Mac, and what to use instead.</summary>
/// <param name="ClassType">The node's class.</param>
/// <param name="InputName">The input's name.</param>
/// <param name="Bad">The value that fails (compared without the file extension).</param>
/// <param name="Better">The value that works.</param>
/// <param name="NeedsInstalled">True for a model file: it is suggested only when this ComfyUI lists it.</param>
public sealed record ComfyMacFix(string ClassType, string InputName, string Bad, string Better, bool NeedsInstalled);

/// <summary>
/// The known-on-Mac table (night run of 1-2 Dec 2026, real runs on this Mac): ComfyUI's templates pick values that fail on
/// Apple's graphics (MPS), and the Operator should be told, in plain words, before saving. The scan of a graph also lists
/// every model-file and sampler input with what this ComfyUI actually has, so any value can be changed from a list.
/// </summary>
public static class ComfyMacFixes
{
    /// <summary>The table.</summary>
    public static readonly IReadOnlyList<ComfyMacFix> Table = new[]
    {
        new ComfyMacFix("CLIPLoader", "clip_name", "umt5_xxl_fp8_e4m3fn_scaled", "umt5_xxl_fp16.safetensors", true),
        new ComfyMacFix("KSampler", "sampler_name", "uni_pc", "euler", false),
        new ComfyMacFix("UNETLoader", "unet_name", "flux-2-klein-base-4b-fp8", "flux-2-klein-base-4b.safetensors", true),
        new ComfyMacFix("VAELoader", "vae_name", "full_encoder_small_decoder", "flux2-vae.safetensors", true)
    };

    /// <summary>Whether an input is worth showing as a list: a model file or a sampler setting.</summary>
    /// <param name="aInputName">The input's name.</param>
    /// <returns>True when it is.</returns>
    public static bool IsChoiceInput(string aInputName)
        => ComfyBuiltinNodes.IsModelFileInput(aInputName) || aInputName is "sampler_name" or "scheduler";

    /// <summary>Lists every model-file and sampler input of a graph with what ComfyUI offers and, where known, a better value.</summary>
    /// <param name="aApiJson">The API-format graph.</param>
    /// <param name="aCatalog">What ComfyUI says about its nodes, or null when it could not be asked.</param>
    /// <returns>The inputs.</returns>
    public static List<ComfyInputChoice> Scan(string aApiJson, ComfyNodeCatalog? aCatalog)
    {
        var vResult = new List<ComfyInputChoice>();
        using var vDocument = JsonDocument.Parse(aApiJson);
        var vRoot = vDocument.RootElement;
        if (vRoot.ValueKind == JsonValueKind.Object && vRoot.TryGetProperty("prompt", out var vPrompt) && vPrompt.ValueKind == JsonValueKind.Object)
        {
            vRoot = vPrompt;
        }

        if (vRoot.ValueKind != JsonValueKind.Object)
        {
            return vResult;
        }

        foreach (var vNode in vRoot.EnumerateObject())
        {
            if (vNode.Value.ValueKind != JsonValueKind.Object || !vNode.Value.TryGetProperty("class_type", out var vClass)
                || !vNode.Value.TryGetProperty("inputs", out var vInputs) || vInputs.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var vClassType = vClass.GetString() ?? string.Empty;
            foreach (var vInput in vInputs.EnumerateObject())
            {
                if (vInput.Value.ValueKind != JsonValueKind.String || !IsChoiceInput(vInput.Name))
                {
                    continue;
                }

                var vCurrent = vInput.Value.GetString() ?? string.Empty;
                var vChoices = aCatalog?.ChoicesFor(vClassType, vInput.Name) ?? Array.Empty<string>();
                var vChoice = new ComfyInputChoice
                {
                    NodeInput = $"{vNode.Name}.{vInput.Name}",
                    ClassType = vClassType,
                    InputName = vInput.Name,
                    Current = vCurrent,
                    Choices = vChoices.ToList(),
                    Installed = vChoices.Count == 0 || vChoices.Contains(vCurrent)
                };

                var vFix = Table.FirstOrDefault(aFix => aFix.ClassType == vClassType && aFix.InputName == vInput.Name
                    && string.Equals(Path.GetFileNameWithoutExtension(vCurrent), Path.GetFileNameWithoutExtension(aFix.Bad), StringComparison.Ordinal));
                if (vFix is not null && (!vFix.NeedsInstalled || vChoices.Contains(vFix.Better)))
                {
                    vChoice.Suggested = vFix.Better;
                    vChoice.Reason = vFix.NeedsInstalled
                        ? $"{Path.GetFileNameWithoutExtension(vFix.Bad)} fails on a Mac; {Path.GetFileNameWithoutExtension(vFix.Better)} is installed."
                        : $"{vFix.Bad} fails on a Mac; {vFix.Better} works.";
                }
                else if (!vChoice.Installed && vChoices.Count > 0)
                {
                    vChoice.Reason = vChoices.Count == 1
                        ? $"{vCurrent} is not installed in this ComfyUI; {vChoices[0]} is."
                        : $"{vCurrent} is not installed in this ComfyUI. Pick one it has.";
                    if (vChoices.Count == 1)
                    {
                        vChoice.Suggested = vChoices[0];
                    }
                }

                vResult.Add(vChoice);
            }
        }

        return vResult;
    }
}
