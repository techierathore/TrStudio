using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>One provider as Registry &amp; Providers and the Add provider screen show it (BRD-204, BRD-205).</summary>
public class ProviderSummary
{
    /// <summary>The provider's key in the app: venice, heygen, fal, runpod, comfyui, or custom-&lt;name&gt;.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>The provider's name as people know it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>One plain line on what the provider is for.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>True when a key is saved, its test passed and the provider is switched on.</summary>
    public bool Connected { get; set; }

    /// <summary>True when a key or address was saved but the provider is not switched on (its test did not pass).</summary>
    public bool Saved { get; set; }

    /// <summary>What the user enters: "key", "endpoint-and-key", "address", or "address-and-key" (Custom).</summary>
    public string Needs { get; set; } = "key";

    /// <summary>True when the app can fetch the provider's own model list (Venice).</summary>
    public bool ListsItsModels { get; set; }

    /// <summary>The stored key, masked (never the key itself); empty when none.</summary>
    public string MaskedKey { get; set; } = string.Empty;

    /// <summary>The RunPod endpoint id, when saved.</summary>
    public string? EndpointId { get; set; }

    /// <summary>The address, shown only where the user types it (ComfyUI, Custom).</summary>
    public string? Address { get; set; }

    /// <summary>The user's models of this provider.</summary>
    public List<ProviderModelEntry> Models { get; set; } = new();
}

/// <summary>A model on a provider's screen: one of the user's, or one the user can tick (BRD-207).</summary>
public class ProviderModelEntry
{
    /// <summary>The registry row id when the model is in the user's list or in the app's catalogue; null for a model only the provider lists.</summary>
    public string? RegistryId { get; set; }

    /// <summary>The provider's own id for the model.</summary>
    public string ProviderModelId { get; set; } = string.Empty;

    /// <summary>The model's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>What the model makes, in plain words (picture, clip from a description, …).</summary>
    public string Makes { get; set; } = string.Empty;

    /// <summary>The task the model does.</summary>
    public GenerationTaskType? Task { get; set; }

    /// <summary>True when the model is in the user's own list.</summary>
    public bool Added { get; set; }

    /// <summary>The provider's listed price, when it states one (USD per picture).</summary>
    public decimal? ListedPriceUsd { get; set; }
}

/// <summary>A provider's screen: the provider and the models the user can tick (BRD-207).</summary>
public class ProviderModelsResponse
{
    /// <summary>The provider.</summary>
    public ProviderSummary Provider { get; set; } = new();

    /// <summary>Every model the user can tick: the provider's own list (Venice) and the app's catalogue.</summary>
    public List<ProviderModelEntry> Available { get; set; } = new();

    /// <summary>Why the provider's own list could not be read; null when it was read or there is none.</summary>
    public string? ListProblem { get; set; }
}

/// <summary>Connect: save what the provider needs, test it, switch it on when the test passes (BRD-206).</summary>
public class ProviderConnectRequest
{
    /// <summary>The key; empty keeps the saved one (testing again).</summary>
    public string? ApiKey { get; set; }

    /// <summary>The RunPod endpoint id.</summary>
    public string? EndpointId { get; set; }

    /// <summary>The address (ComfyUI and Custom only; the app knows every other provider's).</summary>
    public string? Address { get; set; }

    /// <summary>A Custom provider's name.</summary>
    public string? Name { get; set; }
}

/// <summary>What Connect did (BRD-206).</summary>
public class ProviderConnectResponse
{
    /// <summary>The provider's key (a new Custom provider's is made from its name).</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>True when the test passed and the provider is now switched on.</summary>
    public bool Connected { get; set; }

    /// <summary>One plain sentence: connected, or why not.</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>Add a model to the user's list (BRD-207): tick one, or add one the list does not hold.</summary>
public class ProviderModelAddRequest
{
    /// <summary>A catalogue row to add, by its registry id.</summary>
    public string? RegistryId { get; set; }

    /// <summary>The provider's own model id (a ticked provider-listed model, or one typed in Add model).</summary>
    public string? ProviderModelId { get; set; }

    /// <summary>The name to show (Add model); empty takes the provider's name for it.</summary>
    public string? Name { get; set; }

    /// <summary>What it makes (Add model, for a provider that cannot list its models).</summary>
    public GenerationTaskType? Task { get; set; }

    /// <summary>Advanced: the settings table as JSON, when the user changed it; null lets the app fill it.</summary>
    public string? ParamsJson { get; set; }
}

/// <summary>The text model for scripts and captions and the ones to choose from (BRD-209).</summary>
public class ScriptTextModelResponse
{
    /// <summary>The chosen registry row id, or null when none is chosen (the first ready one is used).</summary>
    public string? ChosenId { get; set; }

    /// <summary>The chat models of connected providers.</summary>
    public List<ProviderModelEntry> Options { get; set; } = new();
}

/// <summary>Chooses the text model for scripts and captions (BRD-209).</summary>
public class ScriptTextModelRequest
{
    /// <summary>The registry row id; null or empty clears the choice.</summary>
    public string? ModelId { get; set; }
}
