using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrStudio.Models.Contracts;

/// <summary>
/// Marks work whose description or picture was brought from a chat (REQ-UI-221). The mark is the chat's id in the job's own parameters, so it is kept
/// with the job and its result, and is there again when the same job is repeated.
/// </summary>
public static class ChatMaterial
{
    /// <summary>The name of the mark in the parameters.</summary>
    public const string Key = "fromChat";

    /// <summary>The chat the parameters name, or null.</summary>
    /// <param name="aParamsJson">The job's parameters.</param>
    public static Guid? Read(string? aParamsJson) =>
        Document(aParamsJson)?[Key] is JsonValue vValue && vValue.TryGetValue<string>(out var vText) && Guid.TryParse(vText, out var vChat) ? vChat : null;

    /// <summary>The parameters with the chat named; unchanged when there is no chat.</summary>
    /// <param name="aParamsJson">The job's parameters.</param>
    /// <param name="aChat">The chat, or null.</param>
    public static string With(string aParamsJson, Guid? aChat)
    {
        if (aChat is not { } vChat || Document(aParamsJson) is not { } vAll)
        {
            return aParamsJson;
        }

        vAll[Key] = vChat.ToString("D");
        return vAll.ToJsonString();
    }

    private static JsonObject? Document(string? aParamsJson)
    {
        try
        {
            return JsonNode.Parse(string.IsNullOrWhiteSpace(aParamsJson) ? "{}" : aParamsJson) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
