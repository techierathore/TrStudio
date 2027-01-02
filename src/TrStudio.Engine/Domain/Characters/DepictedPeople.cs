using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>One saved person on a picture or a clip.</summary>
/// <param name="CharacterId">The character.</param>
/// <param name="PhotoHash">The hash of the photo the likeness comes from; empty for somebody drawn or made up from words.</param>
/// <param name="IsReal">Whether it is a real person.</param>
public sealed record DepictedPerson(Guid CharacterId, string PhotoHash, bool IsReal);

/// <summary>
/// Whom a picture or a clip shows, kept in its own library record together with the photo each real person's likeness was made from (REQ-FN-192). A request
/// names one person for each picture, a picture taken from the Gallery names nobody, and an agreement is for one photo only; so the safety check reads it
/// from here when the job is given, when the queue lets it in and before the result is kept.
/// </summary>
public static class DepictedPeople
{
    private const string Key = "People";

    /// <summary>The saved characters it shows.</summary>
    /// <param name="aAsset">The picture or clip, or null.</param>
    /// <returns>The people; empty when the record names nobody. One person is there twice when two photos were used.</returns>
    public static IReadOnlyList<DepictedPerson> Of(GeneratedAsset? aAsset) => Read(aAsset?.ProvenanceJson)?[Key] is JsonArray vPeople ? [.. vPeople.Select(One).OfType<DepictedPerson>().Distinct()] : [];

    /// <summary>The record with these people added; who is in it already stays, also with an older photo.</summary>
    /// <param name="aProvenanceJson">The record as it is.</param>
    /// <param name="aPeople">The people the picture shows.</param>
    /// <returns>The new record, or null when it names all of them already.</returns>
    public static string? With(string? aProvenanceJson, IEnumerable<DepictedPerson> aPeople)
    {
        var vBefore = Of(new GeneratedAsset { ProvenanceJson = aProvenanceJson });
        var vAll = vBefore.Concat(aPeople).Distinct().ToList();
        if (vAll.Count == vBefore.Count)
        {
            return null;
        }

        var vRecord = Read(aProvenanceJson) ?? [];
        vRecord[Key] = new JsonArray([.. vAll.Select(aOne => (JsonNode)new JsonObject { ["Id"] = aOne.CharacterId.ToString("D"), ["Photo"] = aOne.PhotoHash, ["Real"] = aOne.IsReal })]);
        return vRecord.ToJsonString();
    }

    /// <summary>Whether a real person a job began with is no longer there, or is there with another photo.</summary>
    /// <param name="aBefore">The people when the job was asked for.</param>
    /// <param name="aNow">The people now.</param>
    /// <returns>True when the job may not go on.</returns>
    public static bool Changed(IEnumerable<DepictedPerson> aBefore, IEnumerable<DepictedPerson> aNow) => aBefore.Where(aOne => aOne.IsReal).Except(aNow).Any();

    // An entry that cannot be read in full counts as a real person: then the person must still be there and the rule of their card decides.
    private static DepictedPerson? One(JsonNode? aNode)
    {
        var vEntry = aNode as JsonObject;
        return Guid.TryParse((vEntry is null ? aNode : vEntry["Id"])?.ToString(), out var vId) && vId != Guid.Empty
            ? new DepictedPerson(vId, vEntry?["Photo"]?.ToString() ?? string.Empty, vEntry?["Real"]?.ToString() != "false") : null;
    }

    private static JsonObject? Read(string? aJson)
    {
        try
        {
            return string.IsNullOrWhiteSpace(aJson) ? null : JsonNode.Parse(aJson) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
