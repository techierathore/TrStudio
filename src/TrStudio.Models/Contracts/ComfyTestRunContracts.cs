namespace TrStudio.Models.Contracts;

/// <summary>Starts a real test run of a workflow on the connected ComfyUI (<c>POST /api/v1/admin/comfy/test-run</c>).</summary>
public class ComfyTestRunRequest
{
    /// <summary>The API-format graph.</summary>
    public string WorkflowJson { get; set; } = string.Empty;

    /// <summary>The inputs matched to controls, with the default values the test uses.</summary>
    public List<ComfyParamMapping> Mappings { get; set; } = new();

    /// <summary>What the model is for (see <see cref="ComfySaveAsModelRequest.Purpose"/>), or null.</summary>
    public string? Purpose { get; set; }

    /// <summary>The seed for the test; null lets the engine pick one.</summary>
    public long? Seed { get; set; }

    /// <summary>The picture to use for the test (an asset of the caller's), for a purpose that needs one; null otherwise.</summary>
    public Guid? PictureAssetId { get; set; }

    /// <summary>The model name the result is stored under; null stores it as a test. Set by the engine only.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ResultModelName { get; set; }

    /// <summary>What the stored result says about itself (length, shape, prompt), as JSON; null stores the test's own values. Set by the engine only.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ResultParamsJson { get; set; }
}

/// <summary>Where a test run is: waiting, running, done or failed (<c>GET /api/v1/admin/comfy/test-run/{id}</c>).</summary>
public class ComfyTestRunState
{
    /// <summary>The run's id; poll with it.</summary>
    public Guid RunId { get; set; }

    /// <summary><c>waiting</c> (for ComfyUI or an earlier call), <c>running</c>, <c>succeeded</c> or <c>failed</c>.</summary>
    public string State { get; set; } = "running";

    /// <summary>The plain note about what the run is doing now.</summary>
    public string? Note { get; set; }

    /// <summary>Seconds since the run was started (frozen once it ends).</summary>
    public double ElapsedSeconds { get; set; }

    /// <summary>The asset id of the picture or clip it made (when succeeded).</summary>
    public Guid? ResultAssetId { get; set; }

    /// <summary><c>image</c>, <c>video</c> or <c>audio</c> (when succeeded).</summary>
    public string? ResultKind { get; set; }

    /// <summary>Seconds ComfyUI worked on it, after any waiting (when finished).</summary>
    public double? TakenSeconds { get; set; }

    /// <summary>Most RAM the Mac used while it ran, in gigabytes.</summary>
    public decimal? PeakMemoryGb { get; set; }

    /// <summary>Most graphics memory held while it ran, in gigabytes.</summary>
    public decimal? PeakVramGb { get; set; }

    /// <summary>ComfyUI's error in plain words, naming the node (when failed).</summary>
    public string? Error { get; set; }

    /// <summary>True when the run is over (succeeded or failed).</summary>
    public bool Finished => State is "succeeded" or "failed";
}
