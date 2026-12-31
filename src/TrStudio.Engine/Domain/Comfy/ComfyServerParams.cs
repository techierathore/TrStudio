using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Engine.Providers;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>Puts the ComfyUI server a job goes to into the job's params document (REQ-FN-165), so the queue's workers send it there.</summary>
public static class ComfyServerParams
{
    /// <summary>Adds <c>comfyServerId</c> and <c>comfyServerName</c> to a params object; a document that is not an object is returned as it was.</summary>
    /// <param name="aParamsJson">The params document.</param>
    /// <param name="aServer">The server, or null to leave the document as it is.</param>
    /// <returns>The params with the server named.</returns>
    public static string With(string aParamsJson, ComfyServerContext? aServer)
    {
        if (aServer is null)
        {
            return aParamsJson;
        }

        try
        {
            if (string.IsNullOrWhiteSpace(aParamsJson))
            {
                aParamsJson = "{}";
            }

            if (JsonNode.Parse(aParamsJson) is not JsonObject vObject)
            {
                return aParamsJson;
            }

            vObject[ComfyUiProvider.ServerIdParam] = aServer.ServerId.ToString("D");
            vObject[ComfyUiProvider.ServerNameParam] = aServer.Name;
            return vObject.ToJsonString();
        }
        catch (JsonException)
        {
            return aParamsJson;
        }
    }

    /// <summary>Reads the server name a params document carries, or null.</summary>
    /// <param name="aParamsJson">The params document.</param>
    /// <returns>The name.</returns>
    public static string? ReadName(string? aParamsJson)
    {
        if (string.IsNullOrWhiteSpace(aParamsJson))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(aParamsJson) is JsonObject vObject && vObject[ComfyUiProvider.ServerNameParam] is JsonValue vValue && vValue.TryGetValue<string>(out var vName) && vName.Length > 0
                ? vName
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
