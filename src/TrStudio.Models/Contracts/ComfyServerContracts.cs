namespace TrStudio.Models.Contracts;

/// <summary>What Test read from a ComfyUI server's own report (REQ-UI-192, BRD-314).</summary>
public class ComfyServerTestResult
{
    /// <summary>True when ComfyUI answered at the address.</summary>
    public bool Reached { get; set; }

    /// <summary>ComfyUI's version, or empty.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>The machine's chip (from the helper when there is one, else ComfyUI's own device name), or empty.</summary>
    public string Chip { get; set; } = string.Empty;

    /// <summary>The machine's memory in GB, or null.</summary>
    public double? MemoryGb { get; set; }

    /// <summary>How many models each folder of ComfyUI holds (checkpoints, loras, vae, upscale_models, ...).</summary>
    public Dictionary<string, int> Models { get; set; } = new();

    /// <summary>The model files each folder holds, by name, as ComfyUI lists them (REQ-UI-193).</summary>
    public Dictionary<string, List<string>> Files { get; set; } = new();

    /// <summary>True when macOS did not let TrStudio reach the home network (REQ-UI-196).</summary>
    public bool NetworkBlocked { get; set; }

    /// <summary>Jobs running now.</summary>
    public int Running { get; set; }

    /// <summary>Jobs waiting.</summary>
    public int Waiting { get; set; }

    /// <summary>True when the server has a helper address and key.</summary>
    public bool HasHelper { get; set; }

    /// <summary>True when the helper answered.</summary>
    public bool HelperAnswers { get; set; }

    /// <summary>A plain line about the helper ("Helper answers", "No helper", "The helper did not answer ...").</summary>
    public string HelperMessage { get; set; } = string.Empty;

    /// <summary>A plain sentence for the Operator.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>When it was tested (UTC).</summary>
    public DateTime? TestedUtc { get; set; }
}

/// <summary>One ComfyUI server in the list (the helper key is never sent back, only whether one is kept).</summary>
public class ComfyServerView
{
    /// <summary>The server's id.</summary>
    public Guid ServerId { get; set; }

    /// <summary>The name shown in pickers.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The ComfyUI address the Operator typed.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>The TrStudio helper's address, or empty.</summary>
    public string HelperAddress { get; set; } = string.Empty;

    /// <summary>True when a helper key is kept (encrypted).</summary>
    public bool HasHelperKey { get; set; }

    /// <summary>True for the default server.</summary>
    public bool IsDefault { get; set; }

    /// <summary>True when the server has a helper address and a key.</summary>
    public bool HasHelper => HelperAddress.Length > 0 && HasHelperKey;

    /// <summary>When it was last tested (UTC), or null.</summary>
    public DateTime? LastTestedUtc { get; set; }

    /// <summary>What the last test read, or null.</summary>
    public ComfyServerTestResult? LastTest { get; set; }

    /// <summary>The RunPod computer this server is (BRD-322), or empty for a server the owner typed.</summary>
    public string RunPodPodId { get; set; } = string.Empty;

    /// <summary>True when this is a RunPod computer that is not running now: shown as Stopped, not as an error (BRD-322).</summary>
    public bool IsStopped { get; set; }

    /// <summary>Why the RunPod computer stopped, in plain words, or empty.</summary>
    public string StoppedNote { get; set; } = string.Empty;
}

/// <summary>Add or edit a server (<c>POST</c> with no id adds; with an id changes).</summary>
public class ComfyServerSaveRequest
{
    /// <summary>The server's id, or null to add one.</summary>
    public Guid? ServerId { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The ComfyUI address.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>The helper's address (optional).</summary>
    public string? HelperAddress { get; set; }

    /// <summary>The helper's key; null or empty keeps the key already kept.</summary>
    public string? HelperKey { get; set; }
}

/// <summary>The answer to a save: the view and a plain message (empty when fine).</summary>
public class ComfyServerSaveResult
{
    /// <summary>True when kept.</summary>
    public bool Saved { get; set; }

    /// <summary>The kept server, when saved.</summary>
    public ComfyServerView? Server { get; set; }

    /// <summary>A plain sentence.</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>One server as a creator's pick shows it: no address and no key (REQ-FN-165).</summary>
/// <param name="ServerId">The id.</param>
/// <param name="Name">The name.</param>
/// <param name="IsDefault">True for the default.</param>
/// <param name="HasHelper">True when it has a TrStudio helper.</param>
/// <param name="IsRunPod">True for a computer rented from RunPod.</param>
/// <param name="IsElsewhere">True when it is not this Mac, so its button says where the work goes.</param>
/// <param name="IsOnline">True when it is on the internet, so it is not a machine of the user.</param>
public sealed record ComfyServerPick(Guid ServerId, string Name, bool IsDefault, bool HasHelper, bool IsRunPod = false, bool IsElsewhere = false, bool IsOnline = false);
