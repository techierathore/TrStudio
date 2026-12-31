namespace TrStudio.Models.Contracts;

/// <summary>One workflow the connected ComfyUI offers: a built-in template or a workflow the Operator saved there.</summary>
public class ComfyWorkflowSource
{
    /// <summary><c>template</c> or <c>saved</c>.</summary>
    public string Source { get; set; } = "template";

    /// <summary>The template name, or the saved file name (e.g. "my-flow.json").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The words to show.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The group the template sits in (e.g. "Image"), or empty.</summary>
    public string Group { get; set; } = string.Empty;
}

/// <summary>What the connected ComfyUI offers to import (<c>GET /api/v1/admin/comfy/sources</c>).</summary>
public class ComfyWorkflowSourceList
{
    /// <summary>Whether a ComfyUI answered.</summary>
    public bool Connected { get; set; }

    /// <summary>A plain sentence for the Operator, e.g. why nothing is listed.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>The templates and saved workflows.</summary>
    public List<ComfyWorkflowSource> Items { get; set; } = new();
}

/// <summary>Asks the engine to fetch one workflow from the connected ComfyUI and turn it into API format (<c>POST .../fetch</c>).</summary>
public class ComfyFetchRequest
{
    /// <summary><c>template</c> or <c>saved</c>.</summary>
    public string Source { get; set; } = "template";

    /// <summary>The template name or the saved file name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>What the model is for (see <see cref="ComfySaveAsModelRequest.Purpose"/>); lets a bypassed picture loader be switched on.</summary>
    public string? Purpose { get; set; }
}

/// <summary>Asks the engine to turn a pasted workflow into API format (<c>POST .../convert</c>).</summary>
public class ComfyConvertRequest
{
    /// <summary>The pasted workflow text, in either format.</summary>
    public string WorkflowJson { get; set; } = string.Empty;

    /// <summary>What the model is for, or null.</summary>
    public string? Purpose { get; set; }
}

/// <summary>A workflow ready for the import screen.</summary>
public class ComfyConvertResult
{
    /// <summary>Whether the workflow could be read.</summary>
    public bool Ok { get; set; }

    /// <summary>A plain sentence when it could not.</summary>
    public string? Error { get; set; }

    /// <summary>The format that was pasted: <c>api</c> or <c>ui</c>.</summary>
    public string Format { get; set; } = "api";

    /// <summary>The API-format graph to parse, map and save.</summary>
    public string WorkflowJson { get; set; } = string.Empty;

    /// <summary>The name the workflow had in ComfyUI, when fetched from there.</summary>
    public string? Name { get; set; }

    /// <summary>Things left out or guessed, in plain words.</summary>
    public List<string> Warnings { get; set; } = new();
}

/// <summary>One model-file or sampler input of a workflow, with what this ComfyUI actually has (<c>POST .../choices</c>).</summary>
public class ComfyInputChoice
{
    /// <summary><c>{NodeId}.{InputName}</c>.</summary>
    public string NodeInput { get; set; } = string.Empty;

    /// <summary>The node's class.</summary>
    public string ClassType { get; set; } = string.Empty;

    /// <summary>The input's name, e.g. <c>clip_name</c>.</summary>
    public string InputName { get; set; } = string.Empty;

    /// <summary>The value the workflow has now.</summary>
    public string Current { get; set; } = string.Empty;

    /// <summary>What this ComfyUI lists for the input; empty when it could not be asked.</summary>
    public List<string> Choices { get; set; } = new();

    /// <summary>Whether the current value is among <see cref="Choices"/> (true when ComfyUI could not be asked).</summary>
    public bool Installed { get; set; } = true;

    /// <summary>The value to use instead, when one is known (a known-on-Mac fix, or the only installed choice); null otherwise.</summary>
    public string? Suggested { get; set; }

    /// <summary>The plain reason for <see cref="Suggested"/>, e.g. "umt5_xxl_fp8_e4m3fn_scaled fails on a Mac; umt5_xxl_fp16 is installed".</summary>
    public string? Reason { get; set; }
}

/// <summary>The inputs worth checking before save, and the controls suggested for the chosen purpose (<c>POST .../choices</c>).</summary>
public class ComfyChoicesResult
{
    /// <summary>Whether a ComfyUI was asked.</summary>
    public bool Connected { get; set; }

    /// <summary>The model-file and sampler inputs.</summary>
    public List<ComfyInputChoice> Inputs { get; set; } = new();

    /// <summary>The controls suggested for the purpose (prompt, seed, width, height, length, start or reference picture).</summary>
    public List<ComfyParamMapping> Suggested { get; set; } = new();
}

/// <summary>Asks for the choices of a graph (<c>POST .../choices</c>).</summary>
public class ComfyChoicesRequest
{
    /// <summary>The API-format graph.</summary>
    public string WorkflowJson { get; set; } = string.Empty;

    /// <summary>What the model is for, or null.</summary>
    public string? Purpose { get; set; }
}
