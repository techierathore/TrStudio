using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>Options for <see cref="ComfyWorkflowConverter.Convert"/>.</summary>
public sealed class ComfyConvertOptions
{
    /// <summary>
    /// Switch a bypassed picture loader (<c>LoadImage</c> and the like, a node with nothing wired into it) back on.
    /// ComfyUI's image-to-video templates ship their start picture bypassed; a model made for image to video or for
    /// keeping a face needs it on.
    /// </summary>
    public bool ReviveBypassedLoaders { get; init; }
}

/// <summary>The answer of <see cref="ComfyWorkflowConverter.Convert"/>.</summary>
public sealed class ComfyConversion
{
    /// <summary>True when an API-format graph came out.</summary>
    public bool Ok { get; init; }

    /// <summary>A plain sentence when it did not.</summary>
    public string? Error { get; init; }

    /// <summary>The format that went in: <c>api</c> or <c>ui</c>.</summary>
    public string Format { get; init; } = "api";

    /// <summary>The API-format graph (the same text that went in when it already was API format).</summary>
    public string ApiJson { get; init; } = string.Empty;

    /// <summary>Things left out or guessed.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Turns a UI-format ComfyUI workflow (what "Save" writes and what ComfyUI's templates are) into the API-format graph
/// that <c>POST /prompt</c> takes. Muted nodes (mode 2) are dropped; bypassed nodes (mode 4) pass their input through;
/// <c>Reroute</c> nodes pass through; subgraphs are inlined (inner nodes get the id <c>{instance}:{inner}</c>, as
/// ComfyUI's own frontend names them); widget values are matched to input names in the order <c>/object_info</c>
/// declares them; a frontend-only <c>PrimitiveNode</c> becomes the value in each target. Only what feeds a save node is
/// kept, so a template's second, bypassed variant disappears.
/// </summary>
public sealed class ComfyWorkflowConverter
{
    private const string MarkdownNote = "MarkdownNote";
    private const string PlainNote = "Note";

    /// <summary>Tells which format a pasted workflow is in.</summary>
    /// <param name="aJson">The text.</param>
    /// <returns><c>ui</c>, <c>api</c> or <c>unknown</c> (not JSON, or not an object).</returns>
    public static string DetectFormat(string aJson)
    {
        try
        {
            using var vDocument = JsonDocument.Parse(aJson);
            var vRoot = vDocument.RootElement;
            if (vRoot.ValueKind != JsonValueKind.Object)
            {
                return "unknown";
            }

            if (vRoot.TryGetProperty("nodes", out var vNodes) && vNodes.ValueKind == JsonValueKind.Array)
            {
                return "ui";
            }

            return "api";
        }
        catch (JsonException)
        {
            return "unknown";
        }
    }

    /// <summary>Converts a workflow; an API-format one comes back unchanged.</summary>
    /// <param name="aJson">The pasted or fetched text.</param>
    /// <param name="aCatalog">What ComfyUI says about each node type; null when no ComfyUI is connected (the saved names are used instead).</param>
    /// <param name="aOptions">Conversion options, or null.</param>
    /// <returns>The conversion.</returns>
    public ComfyConversion Convert(string aJson, ComfyNodeCatalog? aCatalog, ComfyConvertOptions? aOptions = null)
    {
        var vFormat = DetectFormat(aJson);
        if (vFormat == "unknown")
        {
            return new ComfyConversion { Ok = false, Format = "unknown", Error = "This is not a ComfyUI workflow: the text is not a JSON object." };
        }

        if (vFormat == "api")
        {
            return new ComfyConversion { Ok = true, Format = "api", ApiJson = aJson };
        }

        try
        {
            var vRun = new Run(JsonNode.Parse(aJson)!.AsObject(), aCatalog, aOptions ?? new ComfyConvertOptions());
            return vRun.Execute();
        }
        catch (Exception vException) when (vException is JsonException or InvalidOperationException or KeyNotFoundException or InvalidCastException or FormatException)
        {
            return new ComfyConversion { Ok = false, Format = "ui", Error = $"This workflow could not be read: {vException.Message}" };
        }
    }

    // ---- one conversion ----

    private abstract record Source;

    private sealed record LinkSource(string NodeId, int Slot) : Source;

    private sealed record LiteralSource(JsonNode? Value) : Source;

    private sealed record UiLink(string Origin, int OriginSlot, string Target, int TargetSlot);

    private sealed class Scope
    {
        public Scope(string aPrefix, Dictionary<string, JsonObject> aNodes, Dictionary<long, UiLink> aLinks, Scope? aParent, JsonObject? aInstance, JsonObject? aDefinition)
        {
            Prefix = aPrefix;
            Nodes = aNodes;
            Links = aLinks;
            Parent = aParent;
            Instance = aInstance;
            Definition = aDefinition;
        }

        public string Prefix { get; }
        public Dictionary<string, JsonObject> Nodes { get; }
        public Dictionary<long, UiLink> Links { get; }
        public Scope? Parent { get; }
        public JsonObject? Instance { get; }
        public JsonObject? Definition { get; }
        public Dictionary<string, Scope> Expanded { get; } = new(StringComparer.Ordinal);
    }

    private sealed class Run
    {
        private readonly JsonObject objRoot;
        private readonly ComfyNodeCatalog? objCatalog;
        private readonly ComfyConvertOptions objOptions;
        private readonly Dictionary<string, JsonObject> objDefinitions = new(StringComparer.Ordinal);
        private readonly JsonObject objOutput = new();
        private readonly HashSet<string> objVisiting = new(StringComparer.Ordinal);
        private readonly List<string> objWarnings = new();
        private readonly HashSet<string> objWarned = new(StringComparer.Ordinal);

        public Run(JsonObject aRoot, ComfyNodeCatalog? aCatalog, ComfyConvertOptions aOptions)
        {
            objRoot = aRoot;
            objCatalog = aCatalog;
            objOptions = aOptions;
        }

        public ComfyConversion Execute()
        {
            if (objRoot["definitions"]?["subgraphs"] is JsonArray vSubgraphs)
            {
                foreach (var vSubgraph in vSubgraphs.OfType<JsonObject>())
                {
                    var vId = vSubgraph["id"]?.ToString();
                    if (vId is not null)
                    {
                        objDefinitions[vId] = vSubgraph;
                    }
                }
            }

            var vScope = new Scope(string.Empty, NodesOf(objRoot["nodes"]), LinksOf(objRoot["links"]), null, null, null);
            var vRoots = vScope.Nodes.Values.Where(aNode => IsActive(aNode) && IsSaveNode(aNode)).ToList();
            if (vRoots.Count == 0)
            {
                vRoots = vScope.Nodes.Values.Where(aNode => IsActive(aNode) && IsOutputNode(aNode)).ToList();
            }

            if (vRoots.Count == 0)
            {
                return new ComfyConversion { Ok = false, Format = "ui", Error = "This workflow has no save or preview step that is switched on, so there is nothing to run." };
            }

            foreach (var vRoot in vRoots)
            {
                Emit(vScope, vRoot);
            }

            return new ComfyConversion
            {
                Ok = true,
                Format = "ui",
                ApiJson = objOutput.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
                Warnings = objWarnings
            };
        }

        private bool IsActive(JsonObject aNode)
        {
            var vMode = Mode(aNode);
            var vType = TypeOf(aNode);
            return vType is not (MarkdownNote or PlainNote) && vMode == 0;
        }

        private bool IsSaveNode(JsonObject aNode) => TypeOf(aNode).StartsWith("Save", StringComparison.Ordinal);

        private bool IsOutputNode(JsonObject aNode)
        {
            var vType = TypeOf(aNode);
            return objCatalog?.Find(vType)?.IsOutputNode == true || vType.StartsWith("Preview", StringComparison.Ordinal);
        }

        private static int Mode(JsonObject aNode) => aNode["mode"]?.GetValue<int>() ?? 0;

        private static string TypeOf(JsonObject aNode) => aNode["type"]?.ToString() ?? string.Empty;

        private static string IdOf(JsonObject aNode) => aNode["id"]?.ToString() ?? string.Empty;

        private static Dictionary<string, JsonObject> NodesOf(JsonNode? aNodes)
        {
            var vResult = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            if (aNodes is JsonArray vArray)
            {
                foreach (var vNode in vArray.OfType<JsonObject>())
                {
                    vResult[IdOf(vNode)] = vNode;
                }
            }

            return vResult;
        }

        private static Dictionary<long, UiLink> LinksOf(JsonNode? aLinks)
        {
            var vResult = new Dictionary<long, UiLink>();
            if (aLinks is not JsonArray vArray)
            {
                return vResult;
            }

            foreach (var vLink in vArray)
            {
                if (vLink is JsonArray vTuple && vTuple.Count >= 5)
                {
                    vResult[vTuple[0]!.GetValue<long>()] = new UiLink(vTuple[1]!.ToString(), vTuple[2]!.GetValue<int>(), vTuple[3]!.ToString(), vTuple[4]!.GetValue<int>());
                }
                else if (vLink is JsonObject vObject)
                {
                    vResult[vObject["id"]!.GetValue<long>()] = new UiLink(vObject["origin_id"]!.ToString(), vObject["origin_slot"]!.GetValue<int>(), vObject["target_id"]!.ToString(), vObject["target_slot"]!.GetValue<int>());
                }
            }

            return vResult;
        }

        private static long? LinkIdOf(JsonObject aInput)
            => aInput["link"] is JsonValue vValue && vValue.TryGetValue<long>(out var vId) ? vId : null;

        /// <summary>Where the value at the origin of a link comes from, once muted, bypassed, rerouted and subgraph nodes are seen through.</summary>
        private Source? Resolve(Scope aScope, string aOriginId, int aSlot)
        {
            if (aOriginId == "-10")
            {
                return SubgraphInput(aScope, aSlot);
            }

            if (!aScope.Nodes.TryGetValue(aOriginId, out var vNode))
            {
                return null;
            }

            var vType = TypeOf(vNode);
            if (vType is MarkdownNote or PlainNote)
            {
                return null;
            }

            var vMode = Mode(vNode);
            if (vMode == 2)
            {
                return null;
            }

            if (vMode == 4 && !(objOptions.ReviveBypassedLoaders && IsPictureLoader(vNode)))
            {
                return PassThrough(aScope, vNode, aSlot);
            }

            switch (vType)
            {
                case "Reroute":
                    return FirstInputSource(aScope, vNode, 0);
                case "PrimitiveNode":
                    return new LiteralSource(vNode["widgets_values"] is JsonArray vValues && vValues.Count > 0 ? vValues[0]?.DeepClone() : null);
            }

            if (objDefinitions.TryGetValue(vType, out var vDefinition))
            {
                return ExpandInstanceOutput(aScope, vNode, vDefinition, aSlot);
            }

            Emit(aScope, vNode);
            return new LinkSource(aScope.Prefix + IdOf(vNode), aSlot);
        }

        private static bool IsPictureLoader(JsonObject aNode)
        {
            if (!TypeOf(aNode).StartsWith("Load", StringComparison.Ordinal))
            {
                return false;
            }

            return !(aNode["inputs"] is JsonArray vInputs && vInputs.OfType<JsonObject>().Any(aInput => LinkIdOf(aInput) is not null));
        }

        private Source? FirstInputSource(Scope aScope, JsonObject aNode, int aIndex)
        {
            if (aNode["inputs"] is JsonArray vInputs && aIndex < vInputs.Count && vInputs[aIndex] is JsonObject vInput
                && LinkIdOf(vInput) is { } vLinkId && aScope.Links.TryGetValue(vLinkId, out var vLink))
            {
                return Resolve(aScope, vLink.Origin, vLink.OriginSlot);
            }

            return null;
        }

        /// <summary>A bypassed node hands its input of the output's type straight on.</summary>
        private Source? PassThrough(Scope aScope, JsonObject aNode, int aSlot)
        {
            var vOutputType = aNode["outputs"] is JsonArray vOutputs && aSlot < vOutputs.Count && vOutputs[aSlot] is JsonObject vOutput
                ? vOutput["type"]?.ToString()
                : null;
            if (aNode["inputs"] is not JsonArray vInputs)
            {
                return null;
            }

            JsonObject? vChosen = null;
            if (aSlot < vInputs.Count && vInputs[aSlot] is JsonObject vSame && LinkIdOf(vSame) is not null && (vOutputType is null || vSame["type"]?.ToString() == vOutputType))
            {
                vChosen = vSame;
            }

            vChosen ??= vInputs.OfType<JsonObject>().FirstOrDefault(aInput => LinkIdOf(aInput) is not null && (vOutputType is null || aInput["type"]?.ToString() == vOutputType || aInput["type"]?.ToString() == "*"));
            if (vChosen is not null && LinkIdOf(vChosen) is { } vLinkId && aScope.Links.TryGetValue(vLinkId, out var vLink))
            {
                return Resolve(aScope, vLink.Origin, vLink.OriginSlot);
            }

            return null;
        }

        // ---- subgraphs ----

        private Scope Expand(Scope aOuter, JsonObject aInstance, JsonObject aDefinition)
        {
            var vKey = IdOf(aInstance);
            if (aOuter.Expanded.TryGetValue(vKey, out var vExisting))
            {
                return vExisting;
            }

            var vInner = new Scope(aOuter.Prefix + vKey + ":", NodesOf(aDefinition["nodes"]), LinksOf(aDefinition["links"]), aOuter, aInstance, aDefinition);
            aOuter.Expanded[vKey] = vInner;
            return vInner;
        }

        private Source? ExpandInstanceOutput(Scope aOuter, JsonObject aInstance, JsonObject aDefinition, int aSlot)
        {
            var vInner = Expand(aOuter, aInstance, aDefinition);
            var vInto = vInner.Links.Values.FirstOrDefault(aLink => aLink.Target == "-20" && aLink.TargetSlot == aSlot);
            return vInto is null ? null : Resolve(vInner, vInto.Origin, vInto.OriginSlot);
        }

        /// <summary>The value or wire the instance node gives a subgraph input: its wire, else the value typed on the instance, else nothing (the inner node keeps its own).</summary>
        private Source? SubgraphInput(Scope aInner, int aSlot)
        {
            if (aInner.Instance is null || aInner.Parent is null || aInner.Definition?["inputs"] is not JsonArray vDefInputs || aSlot >= vDefInputs.Count)
            {
                return null;
            }

            var vName = vDefInputs[aSlot]?["name"]?.ToString() ?? string.Empty;
            if (aInner.Instance["inputs"] is JsonArray vInstanceInputs)
            {
                var vInstanceInput = vInstanceInputs.OfType<JsonObject>().FirstOrDefault(aInput => aInput["name"]?.ToString() == vName);
                if (vInstanceInput is not null && LinkIdOf(vInstanceInput) is { } vLinkId && aInner.Parent.Links.TryGetValue(vLinkId, out var vLink))
                {
                    return Resolve(aInner.Parent, vLink.Origin, vLink.OriginSlot);
                }
            }

            var vValue = InstanceValue(aInner.Instance, vDefInputs, aSlot, vName);
            return vValue is null ? null : new LiteralSource(vValue);
        }

        private static readonly HashSet<string> ValueTypes = new(StringComparer.Ordinal) { "INT", "FLOAT", "STRING", "BOOLEAN", "COMBO" };

        private static JsonNode? InstanceValue(JsonObject aInstance, JsonArray aDefInputs, int aSlot, string aName)
        {
            if (aInstance["widgets_values_named"] is JsonObject vNamed && vNamed.ContainsKey(aName))
            {
                return vNamed[aName]?.DeepClone();
            }

            if (aInstance["widgets_values"] is not JsonArray vValues || vValues.Count == 0)
            {
                return null;
            }

            var vWidgetSlots = new List<int>();
            for (var vIndex = 0; vIndex < aDefInputs.Count; vIndex++)
            {
                if (ValueTypes.Contains(aDefInputs[vIndex]?["type"]?.ToString() ?? string.Empty))
                {
                    vWidgetSlots.Add(vIndex);
                }
            }

            if (vWidgetSlots.Count != vValues.Count)
            {
                return null;
            }

            var vPosition = vWidgetSlots.IndexOf(aSlot);
            return vPosition < 0 ? null : vValues[vPosition]?.DeepClone();
        }

        // ---- emitting ----

        private void Emit(Scope aScope, JsonObject aNode)
        {
            var vId = aScope.Prefix + IdOf(aNode);
            if (objOutput.ContainsKey(vId) || !objVisiting.Add(vId))
            {
                return;
            }

            var vType = TypeOf(aNode);
            var vInputs = new JsonObject();
            var vSpec = objCatalog?.Find(vType);
            AssignWidgets(aNode, vType, vSpec, vInputs);

            if (aNode["inputs"] is JsonArray vNodeInputs)
            {
                foreach (var vInput in vNodeInputs.OfType<JsonObject>())
                {
                    var vName = vInput["name"]?.ToString();
                    if (vName is null || LinkIdOf(vInput) is not { } vLinkId || !aScope.Links.TryGetValue(vLinkId, out var vLink))
                    {
                        continue;
                    }

                    switch (Resolve(aScope, vLink.Origin, vLink.OriginSlot))
                    {
                        case LinkSource vFrom:
                            vInputs[vName] = new JsonArray(JsonValue.Create(vFrom.NodeId), JsonValue.Create(vFrom.Slot));
                            break;
                        case LiteralSource { Value: not null } vLiteral:
                            vInputs[vName] = vLiteral.Value.DeepClone();
                            break;
                    }
                }
            }

            var vEntry = new JsonObject { ["class_type"] = vType, ["inputs"] = vInputs };
            if (aNode["title"] is JsonValue vTitle && !string.IsNullOrWhiteSpace(vTitle.ToString()))
            {
                vEntry["_meta"] = new JsonObject { ["title"] = vTitle.ToString() };
            }

            objOutput[vId] = vEntry;
            objVisiting.Remove(vId);
        }

        private void AssignWidgets(JsonObject aNode, string aType, ComfyNodeSpec? aSpec, JsonObject aInputs)
        {
            var vValues = aNode["widgets_values"] as JsonArray;
            if (aSpec is not null && vValues is not null)
            {
                var vIndex = 0;
                AssignFromSpec(aSpec.Inputs, string.Empty, vValues, ref vIndex, aInputs);
                return;
            }

            if (aNode["widgets_values_named"] is JsonObject vNamed)
            {
                foreach (var vPair in vNamed)
                {
                    aInputs[vPair.Key] = vPair.Value?.DeepClone();
                }

                return;
            }

            if (vValues is { Count: > 0 } && objWarned.Add(aType))
            {
                objWarnings.Add($"ComfyUI does not describe the node '{aType}', so its settings were left out. Connect to a ComfyUI that has it and import again.");
            }
        }

        private static void AssignFromSpec(IReadOnlyList<ComfyInputSpec> aSpecs, string aPrefix, JsonArray aValues, ref int aIndex, JsonObject aInputs)
        {
            foreach (var vSpec in aSpecs)
            {
                if (!vSpec.IsWidget)
                {
                    continue;
                }

                if (aIndex >= aValues.Count)
                {
                    return;
                }

                var vValue = aValues[aIndex++];
                aInputs[aPrefix + vSpec.Name] = vValue?.DeepClone();
                if (vSpec.IsDynamicCombo)
                {
                    var vKey = vValue?.ToString() ?? string.Empty;
                    if (vSpec.Options.TryGetValue(vKey, out var vNested))
                    {
                        AssignFromSpec(vNested, aPrefix + vSpec.Name + ".", aValues, ref aIndex, aInputs);
                    }

                    continue;
                }

                if (vSpec.ControlAfterGenerate || vSpec.HasUploadWidget)
                {
                    aIndex++;
                }
            }
        }
    }
}
