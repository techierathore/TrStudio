using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudioUI.Navigation;

/// <summary>
/// REQ-UI-159: the one rule behind every place a creator chooses where a job runs. There are two
/// choices only, "Local" and "Paid" (owner's decision of 27 Nov 2026), in place of Fast / High /
/// Premium. Local lists the models that run on this Mac (ComfyUI, ONNX). Paid lists every connected
/// cloud model, whatever the company (Venice, RunPod, HeyGen, any other key), each labelled with its
/// service. No choice is tied to one company. The engine still carries <see cref="GenerationTier"/>
/// on a job; a job takes the model's own tier. No I/O, so it is unit tested directly.
/// </summary>
public static class TierModels
{
    /// <summary>The choice for models that run on this Mac.</summary>
    public const string Local = "Local";

    /// <summary>The choice for models that run on a paid cloud service.</summary>
    public const string Paid = "Paid";

    /// <summary>The plain message shown when Local is chosen and no local model answers.</summary>
    public const string LocalNotRunning =
        "No ComfyUI answers on this Mac. Start ComfyUI and connect it on Hardware and Setup, or choose Paid.";

    /// <summary>The plain message shown when Paid is chosen and no paid service is connected.</summary>
    public const string PaidNotConnected =
        "No paid service is connected. Open Registry and Providers, press Add provider and connect one, or choose Local.";

    /// <summary>The choices in the order the switch shows them.</summary>
    public static readonly string[] Choices = { Local, Paid };

    /// <summary>Whether a model runs on this Mac (ComfyUI or ONNX local).</summary>
    /// <param name="aModel">The catalog row.</param>
    public static bool IsLocal(CatalogModelResponse aModel)
        => aModel.ProviderKind is ProviderKind.ComfyUi or ProviderKind.OnnxLocal or ProviderKind.TechieRag;

    /// <summary>The choice a model is listed under: Local for a model on this Mac, Paid for every cloud model.</summary>
    /// <param name="aModel">The catalog row.</param>
    public static string ChoiceOf(CatalogModelResponse aModel) => IsLocal(aModel) ? Local : Paid;

    /// <summary>
    /// The choice a job's stored tier reads as in a history list: Fast (this Mac) is Local, High and
    /// Premium (cloud) are Paid. Used only to show old rows in the two plain words.
    /// </summary>
    /// <param name="aTier">The engine tier a job or model carries.</param>
    public static string ChoiceOf(GenerationTier aTier) => aTier == GenerationTier.Fast ? Local : Paid;

    /// <summary>The models of one choice, in the order given.</summary>
    /// <param name="aModels">The connected models that fit the studio's mode.</param>
    /// <param name="aChoice">"Local" or "Paid".</param>
    public static IReadOnlyList<CatalogModelResponse> ForChoice(IEnumerable<CatalogModelResponse> aModels, string aChoice)
        => aModels.Where(aModel => ChoiceOf(aModel) == aChoice).ToList();

    /// <summary>
    /// Keeps the chosen choice when it has a model; otherwise the first choice (Local, Paid) that has
    /// one, so a creator with only Venice connected opens on Paid and sees a model. With no model at
    /// all the choice is kept (and the plain "nothing connected" line shows).
    /// </summary>
    /// <param name="aChosen">The choice now made.</param>
    /// <param name="aModels">The connected models that fit the studio's mode.</param>
    public static string DefaultChoice(string aChosen, IReadOnlyCollection<CatalogModelResponse> aModels)
    {
        if (aModels.Any(aModel => ChoiceOf(aModel) == aChosen))
        {
            return aChosen;
        }

        return Choices.FirstOrDefault(aChoice => aModels.Any(aModel => ChoiceOf(aModel) == aChoice)) ?? aChosen;
    }

    /// <summary>The company or place a model runs on, in plain words.</summary>
    /// <param name="aKind">The provider family.</param>
    public static string ServiceName(ProviderKind aKind) => aKind switch
    {
        ProviderKind.Venice => "Venice",
        ProviderKind.RunPod => "RunPod",
        ProviderKind.HeyGen => "HeyGen",
        ProviderKind.ComfyUi => "ComfyUI",
        ProviderKind.OnnxLocal => "this Mac",
        ProviderKind.TechieRag => "TechieRag",
        ProviderKind.ClosedApi => "Online service",
        ProviderKind.Voice => "Voice service",
        ProviderKind.TextLlm => "Chat service",
        _ => "Built in",
    };

    /// <summary>The text a model shows in a list: its name and its service, e.g. "Wan 3.0 (Venice)" (not repeated when the name already carries it).</summary>
    /// <param name="aModel">The catalog row.</param>
    public static string Label(CatalogModelResponse aModel)
    {
        var vService = ServiceName(aModel.ProviderKind);
        return aModel.DisplayName.Contains($"({vService})", StringComparison.OrdinalIgnoreCase)
            ? aModel.DisplayName
            : $"{aModel.DisplayName} ({vService})";
    }

    /// <summary>The one line shown for the chosen choice.</summary>
    /// <param name="aChoice">"Local" or "Paid".</param>
    public static string Detail(string aChoice) => aChoice == Local
        ? "Runs on this Mac with ComfyUI. Free, a little slower."
        : "Runs on a paid service you connected. Pay per clip.";

    /// <summary>A short tooltip for a choice button.</summary>
    /// <param name="aChoice">"Local" or "Paid".</param>
    public static string Tooltip(string aChoice) => aChoice == Local
        ? "Local: on this Mac"
        : "Paid: any paid service you connected";

    /// <summary>The plain line shown when a choice lists no model.</summary>
    /// <param name="aChoice">"Local" or "Paid".</param>
    public static string NothingConnected(string aChoice) => aChoice == Local ? LocalNotRunning : PaidNotConnected;
}
