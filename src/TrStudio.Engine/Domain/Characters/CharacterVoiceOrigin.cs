namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// Where a character's voice sample came from (check of 31 Dec 2026, point 1). A recording kept from the Mac is a real person's voice
/// until it is marked as made in TrStudio, whatever the character's picture is; a sample with no recorded origin counts as uploaded.
/// </summary>
public static class CharacterVoiceOrigin
{
    /// <summary>The model id of a recording the owner kept from the Mac (also every sample kept before the origin was recorded).</summary>
    public const string UploadedModelId = "character-voice-sample";

    /// <summary>The model id of a recording kept from the Mac from 31 Dec 2026 on: known to be a recording.</summary>
    public const string RecordingModelId = "character-voice-sample:recording";

    /// <summary>The provenance field set when the owner says on Character library that TrStudio made this voice (never set by itself).</summary>
    public const string MadeHereField = "OwnerSaysTrStudioMadeIt";

    /// <summary>The model id of a sample TrStudio's Local voice spoke for the character.</summary>
    public const string SpokenModelId = "character-voice-sample:spoken";

    /// <summary>Whether a voice asset is, or may be, a real person's recording.</summary>
    /// <param name="aModelId">The asset's model id.</param>
    /// <returns>True for an upload or a sample of unknown origin; false for a voice TrStudio made.</returns>
    public static bool IsRealVoice(string? aModelId) =>
        string.IsNullOrWhiteSpace(aModelId)
        || aModelId.Equals(UploadedModelId, StringComparison.OrdinalIgnoreCase)
        || aModelId.Equals(RecordingModelId, StringComparison.OrdinalIgnoreCase)
        || aModelId.Equals("upload", StringComparison.OrdinalIgnoreCase)
        || aModelId.Contains("-upload:", StringComparison.OrdinalIgnoreCase);

    /// <summary>The one rule for every voice asset, whoever it belongs to: a recording or one of unknown origin, unless the owner said TrStudio made it.</summary>
    /// <param name="aAsset">The voice asset.</param>
    /// <returns>True when it is, or may be, a real person's recording.</returns>
    public static bool IsRealVoice(TrStudio.Models.Entities.GeneratedAsset aAsset) => IsRealVoice(aAsset.ModelId) && !OwnerSaysMadeHere(aAsset.ProvenanceJson);

    /// <summary>Whether the recording's origin is unknown (kept before 31 Dec 2026, when an upload and a spoken sample were kept alike).</summary>
    /// <param name="aAsset">The voice asset.</param>
    /// <returns>True for an old sample of unknown origin.</returns>
    public static bool UnknownOrigin(TrStudio.Models.Entities.GeneratedAsset aAsset) =>
        IsRealVoice(aAsset) && !string.Equals(aAsset.ModelId, RecordingModelId, StringComparison.OrdinalIgnoreCase) && !aAsset.ModelId.Contains("-upload:", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the provenance carries the owner's word that TrStudio made the voice.</summary>
    /// <param name="aProvenanceJson">The asset's provenance.</param>
    /// <returns>True when marked.</returns>
    public static bool OwnerSaysMadeHere(string? aProvenanceJson)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(aProvenanceJson) && System.Text.Json.Nodes.JsonNode.Parse(aProvenanceJson) is System.Text.Json.Nodes.JsonObject vObject
                && vObject[MadeHereField] is System.Text.Json.Nodes.JsonValue vValue && vValue.TryGetValue<bool>(out var vMade) && vMade;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    /// <summary>The provenance field with the SHA-256 of the recording at the moment its consent was given on Character library.</summary>
    public const string ConsentHashField = "VoiceConsentSha256";

    /// <summary>The SHA-256 of the recording the card's consent was given for.</summary>
    /// <param name="aProvenanceJson">The asset's provenance.</param>
    /// <returns>Lower-case hex; null for a consent from before the bytes were noted.</returns>
    public static string? ConsentHash(string? aProvenanceJson)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(aProvenanceJson) && System.Text.Json.Nodes.JsonNode.Parse(aProvenanceJson) is System.Text.Json.Nodes.JsonObject vObject
                && vObject[ConsentHashField] is System.Text.Json.Nodes.JsonValue vValue && vValue.TryGetValue<string>(out var vHash) ? vHash : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
