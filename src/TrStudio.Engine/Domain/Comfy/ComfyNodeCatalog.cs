using System.Text.Json;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>One input of a ComfyUI node type, as <c>/object_info</c> declares it.</summary>
public sealed class ComfyInputSpec
{
    /// <summary>The input name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The declared type (<c>INT</c>, <c>FLOAT</c>, <c>STRING</c>, <c>BOOLEAN</c>, <c>COMBO</c>, a link type such as <c>MODEL</c>, or a dynamic combo).</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>True when the input is a value typed into the node (it has a slot in <c>widgets_values</c>), not a wire.</summary>
    public bool IsWidget { get; init; }

    /// <summary>True for a combo that opens more inputs depending on the chosen option (named <c>input.nested</c> in the API graph).</summary>
    public bool IsDynamicCombo { get; init; }

    /// <summary>For an INT that the page re-rolls after each run (seed): the saved list carries one extra word after it.</summary>
    public bool ControlAfterGenerate { get; init; }

    /// <summary>For a picture, video or audio picker: the saved list carries one extra word (the upload button) after it.</summary>
    public bool HasUploadWidget { get; init; }

    /// <summary>The files or words a combo offers.</summary>
    public IReadOnlyList<string> Choices { get; init; } = Array.Empty<string>();

    /// <summary>For a dynamic combo: the inputs each option opens, keyed by option.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ComfyInputSpec>> Options { get; init; } = new Dictionary<string, IReadOnlyList<ComfyInputSpec>>();
}

/// <summary>One node type of the connected ComfyUI.</summary>
public sealed class ComfyNodeSpec
{
    /// <summary>The class name.</summary>
    public string ClassType { get; init; } = string.Empty;

    /// <summary>True for a node that ends a graph (save, preview).</summary>
    public bool IsOutputNode { get; init; }

    /// <summary>The required inputs, then the optional ones, in the order ComfyUI declares them (hidden inputs left out).</summary>
    public IReadOnlyList<ComfyInputSpec> Inputs { get; init; } = Array.Empty<ComfyInputSpec>();

    /// <summary>The names of the outputs, in order.</summary>
    public IReadOnlyList<string> OutputTypes { get; init; } = Array.Empty<string>();
}

/// <summary>
/// What <c>GET /object_info</c> says about every node type: the order of each node's widget inputs (needed to read a
/// UI-format workflow's <c>widgets_values</c>), the choices of each combo, and which nodes end a graph.
/// </summary>
public sealed class ComfyNodeCatalog
{
    private static readonly HashSet<string> WidgetTypes = new(StringComparer.Ordinal) { "INT", "FLOAT", "STRING", "BOOLEAN", "COMBO" };
    private const string DynamicComboType = "COMFY_DYNAMICCOMBO_V3";

    private readonly Dictionary<string, ComfyNodeSpec> objNodes = new(StringComparer.Ordinal);

    /// <summary>How many node types are known.</summary>
    public int Count => objNodes.Count;

    /// <summary>Looks a node type up.</summary>
    /// <param name="aClassType">The class name.</param>
    /// <returns>The spec, or null when ComfyUI does not list it.</returns>
    public ComfyNodeSpec? Find(string aClassType) => objNodes.TryGetValue(aClassType, out var vSpec) ? vSpec : null;

    /// <summary>The files or words ComfyUI offers for one input; empty when it lists none.</summary>
    /// <param name="aClassType">The class name.</param>
    /// <param name="aInputName">The input name.</param>
    /// <returns>The choices.</returns>
    public IReadOnlyList<string> ChoicesFor(string aClassType, string aInputName)
        => Find(aClassType)?.Inputs.FirstOrDefault(aInput => aInput.Name == aInputName)?.Choices ?? Array.Empty<string>();

    /// <summary>Reads an <c>/object_info</c> answer (or a saved subset of it).</summary>
    /// <param name="aObjectInfoJson">The JSON.</param>
    /// <returns>The catalog.</returns>
    public static ComfyNodeCatalog Parse(string aObjectInfoJson)
    {
        var vCatalog = new ComfyNodeCatalog();
        using var vDocument = JsonDocument.Parse(aObjectInfoJson);
        if (vDocument.RootElement.ValueKind != JsonValueKind.Object)
        {
            return vCatalog;
        }

        foreach (var vNode in vDocument.RootElement.EnumerateObject())
        {
            if (vNode.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var vInputs = new List<ComfyInputSpec>();
            if (vNode.Value.TryGetProperty("input", out var vInput) && vInput.ValueKind == JsonValueKind.Object)
            {
                foreach (var vGroupName in new[] { "required", "optional" })
                {
                    if (vInput.TryGetProperty(vGroupName, out var vGroup) && vGroup.ValueKind == JsonValueKind.Object)
                    {
                        vInputs.AddRange(ReadGroup(vGroup));
                    }
                }
            }

            var vOutputs = new List<string>();
            if (vNode.Value.TryGetProperty("output", out var vOutput) && vOutput.ValueKind == JsonValueKind.Array)
            {
                vOutputs.AddRange(vOutput.EnumerateArray().Select(aItem => aItem.ValueKind == JsonValueKind.String ? aItem.GetString() ?? string.Empty : "COMBO"));
            }

            vCatalog.objNodes[vNode.Name] = new ComfyNodeSpec
            {
                ClassType = vNode.Name,
                IsOutputNode = vNode.Value.TryGetProperty("output_node", out var vIsOutput) && vIsOutput.ValueKind == JsonValueKind.True,
                Inputs = vInputs,
                OutputTypes = vOutputs
            };
        }

        return vCatalog;
    }

    private static List<ComfyInputSpec> ReadGroup(JsonElement aGroup)
    {
        var vResult = new List<ComfyInputSpec>();
        foreach (var vProperty in aGroup.EnumerateObject())
        {
            vResult.Add(ReadInput(vProperty.Name, vProperty.Value));
        }

        return vResult;
    }

    private static ComfyInputSpec ReadInput(string aName, JsonElement aSpec)
    {
        if (aSpec.ValueKind != JsonValueKind.Array || aSpec.GetArrayLength() == 0)
        {
            return new ComfyInputSpec { Name = aName, Type = "?" };
        }

        var vFirst = aSpec[0];
        var vOptions = aSpec.GetArrayLength() > 1 && aSpec[1].ValueKind == JsonValueKind.Object ? aSpec[1] : default;
        var vHasOptions = vOptions.ValueKind == JsonValueKind.Object;
        var vForceInput = vHasOptions && vOptions.TryGetProperty("forceInput", out var vForce) && vForce.ValueKind == JsonValueKind.True;

        // Old style: the first item is the list of choices. New style: "COMBO" plus {"options": [...]}.
        if (vFirst.ValueKind == JsonValueKind.Array)
        {
            return new ComfyInputSpec
            {
                Name = aName,
                Type = "COMBO",
                IsWidget = !vForceInput,
                Choices = Strings(vFirst),
                HasUploadWidget = HasUpload(vOptions)
            };
        }

        var vType = vFirst.ValueKind == JsonValueKind.String ? vFirst.GetString() ?? string.Empty : string.Empty;
        if (vType == DynamicComboType && vHasOptions && vOptions.TryGetProperty("options", out var vDynamic) && vDynamic.ValueKind == JsonValueKind.Array)
        {
            var vByOption = new Dictionary<string, IReadOnlyList<ComfyInputSpec>>(StringComparer.Ordinal);
            foreach (var vOption in vDynamic.EnumerateArray())
            {
                var vKey = vOption.TryGetProperty("key", out var vKeyElement) ? vKeyElement.ToString() : string.Empty;
                var vNested = new List<ComfyInputSpec>();
                if (vOption.TryGetProperty("inputs", out var vNestedInputs) && vNestedInputs.ValueKind == JsonValueKind.Object)
                {
                    foreach (var vGroupName in new[] { "required", "optional" })
                    {
                        if (vNestedInputs.TryGetProperty(vGroupName, out var vGroup) && vGroup.ValueKind == JsonValueKind.Object)
                        {
                            vNested.AddRange(ReadGroup(vGroup));
                        }
                    }
                }

                vByOption[vKey] = vNested;
            }

            return new ComfyInputSpec
            {
                Name = aName,
                Type = vType,
                IsWidget = true,
                IsDynamicCombo = true,
                Choices = vByOption.Keys.ToList(),
                Options = vByOption
            };
        }

        if (vType == "COMBO")
        {
            var vChoices = vHasOptions && vOptions.TryGetProperty("options", out var vList) ? Strings(vList) : new List<string>();
            return new ComfyInputSpec { Name = aName, Type = "COMBO", IsWidget = !vForceInput, Choices = vChoices, HasUploadWidget = HasUpload(vOptions) };
        }

        var vControl = vHasOptions && vOptions.TryGetProperty("control_after_generate", out var vControlElement)
            && (vControlElement.ValueKind == JsonValueKind.True || (vControlElement.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(vControlElement.GetString())));
        return new ComfyInputSpec
        {
            Name = aName,
            Type = vType,
            IsWidget = WidgetTypes.Contains(vType) && !vForceInput,
            ControlAfterGenerate = vControl
        };
    }

    private static bool HasUpload(JsonElement aOptions)
        => aOptions.ValueKind == JsonValueKind.Object
           && (Flag(aOptions, "image_upload") || Flag(aOptions, "video_upload") || Flag(aOptions, "audio_upload") || Flag(aOptions, "animated_image_upload"));

    private static bool Flag(JsonElement aOptions, string aName)
        => aOptions.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.True;

    private static List<string> Strings(JsonElement aArray)
    {
        var vResult = new List<string>();
        if (aArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var vItem in aArray.EnumerateArray())
            {
                vResult.Add(vItem.ValueKind == JsonValueKind.String ? vItem.GetString() ?? string.Empty : vItem.ToString());
            }
        }

        return vResult;
    }
}
