using TrStudio.Engine.Domain.Comfy;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// REQ-NFR-029 (BRD-313): a character made from a real person's photo, its photo, its picture and its voice sample go only to Local
/// providers. A paid model (Venice, HeyGen, a closed API) is refused for such a character with a plain sentence and nothing is sent;
/// RunPod counts as not Local. Local means a program on the owner's own machines: ComfyUI, the on-device ONNX models and the test stub.
/// </summary>
public sealed class PhotoCharacterGuard
{
    private readonly ICharacterRepository objCharacters;
    private readonly IComfyServerResolver? objServers;

    /// <summary>Initialises the guard.</summary>
    /// <param name="aCharacters">The characters (owner-scoped).</param>
    /// <param name="aServers">The ComfyUI servers, so a ComfyUI job on a RunPod computer counts as not Local (BRD-324).</param>
    public PhotoCharacterGuard(ICharacterRepository aCharacters, IComfyServerResolver? aServers = null)
    {
        objCharacters = aCharacters;
        objServers = aServers;
    }

    /// <summary>
    /// Whether a model's job stays on the owner's own machines: a Local provider, unless it is ComfyUI on a RunPod computer (BRD-324,
    /// owner of 10 Dec 2026: a character made from a photo is never sent to RunPod).
    /// </summary>
    private async Task<(bool Local, ProviderKind Kind)> WhereAsync(RegistryModel aModel, string? aParamsJson, CancellationToken aCancellationToken)
    {
        if (!IsLocal(aModel.ProviderKind))
        {
            return (false, aModel.ProviderKind);
        }

        if (aModel.ProviderKind != ProviderKind.ComfyUi)
        {
            return (true, aModel.ProviderKind);
        }

        var vServer = ComfyServerScope.Current;
        if (vServer is null && objServers is not null)
        {
            vServer = await objServers.ResolveAsync(TrStudio.Engine.Providers.ComfyUiProvider.ReadServerId(aParamsJson), aCancellationToken).ConfigureAwait(false);
        }

        return vServer is { IsRunPod: true } ? (false, ProviderKind.RunPod) : (true, aModel.ProviderKind);
    }

    /// <summary>Whether a provider runs on the owner's own machines. RunPod and every paid or hosted provider are not Local.</summary>
    /// <param name="aKind">The provider.</param>
    /// <returns>True for Local.</returns>
    public static bool IsLocal(ProviderKind aKind) => aKind is ProviderKind.ComfyUi or ProviderKind.OnnxLocal or ProviderKind.StubEcho or ProviderKind.TechieRag;

    /// <summary>The plain refusal, naming the character and the provider.</summary>
    /// <param name="aCharacterName">The photo-made character.</param>
    /// <param name="aModelName">The model that was picked.</param>
    /// <param name="aKind">The model's provider.</param>
    /// <returns>The sentence the screen shows.</returns>
    public static string Refusal(string aCharacterName, string aModelName, ProviderKind aKind)
    {
        var vWhere = aKind == ProviderKind.RunPod ? "RunPod is not Local (a RunPod computer is rented, not one of your own machines), so it would send them off your own machines" : $"{aModelName} is a paid model that sends them over the internet";
        return $"{aCharacterName} was made from a real person's photo, so the photo, the picture and the voice sample stay on this Mac. {vWhere}, so nothing was sent. Pick a Local model instead.";
    }

    /// <summary>
    /// Whether a job for this model may carry the user's photo-made characters. A job is refused when its params name a photo-made character
    /// or any of that character's photo, picture or voice sample, and the model is not Local.
    /// </summary>
    /// <param name="aModel">The model the job is for.</param>
    /// <param name="aParamsJson">The job's params.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null when the job may go.</returns>
    public async Task<string?> RefusalForJobAsync(RegistryModel aModel, string? aParamsJson, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(aParamsJson))
        {
            return null;
        }

        var (vLocal, vKind) = await WhereAsync(aModel, aParamsJson, aCancellationToken).ConfigureAwait(false);
        if (vLocal)
        {
            return null;
        }

        foreach (var vCharacter in await PhotoCharactersAsync(aUserId, aCancellationToken).ConfigureAwait(false))
        {
            if (Identifiers(vCharacter).Any(aId => aParamsJson.Contains(aId, StringComparison.OrdinalIgnoreCase)))
            {
                return Refusal(vCharacter.Name, string.IsNullOrWhiteSpace(aModel.DisplayName) ? aModel.Id : aModel.DisplayName, vKind);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether an episode on this model may use these characters, by name (a script names its people; Character library keeps one called
    /// "Name (Title)" or just "Name").
    /// </summary>
    /// <param name="aModel">The video model the episode is made on.</param>
    /// <param name="aNames">The script's character names.</param>
    /// <param name="aTitle">The episode's title.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null when the episode may go.</returns>
    public async Task<string?> RefusalForNamesAsync(RegistryModel aModel, IEnumerable<string> aNames, string? aTitle, string aUserId, CancellationToken aCancellationToken = default)
    {
        var (vLocal, vKind) = await WhereAsync(aModel, null, aCancellationToken).ConfigureAwait(false);
        if (vLocal)
        {
            return null;
        }

        var vWanted = aNames.Where(aName => !string.IsNullOrWhiteSpace(aName)).Select(aName => aName.Trim()).ToList();
        foreach (var vCharacter in await PhotoCharactersAsync(aUserId, aCancellationToken).ConfigureAwait(false))
        {
            var vName = vCharacter.Name.Trim();
            if (vWanted.Any(aName => string.Equals(aName, vName, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(aTitle) && string.Equals($"{aName} ({aTitle.Trim()})", vName, StringComparison.OrdinalIgnoreCase))))
            {
                return Refusal(vCharacter.Name, string.IsNullOrWhiteSpace(aModel.DisplayName) ? aModel.Id : aModel.DisplayName, vKind);
            }
        }

        return null;
    }

    private async Task<IReadOnlyList<Character>> PhotoCharactersAsync(string aUserId, CancellationToken aCancellationToken)
        => (await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Where(aCharacter => aCharacter.PhotoAssetId is not null).ToList();

    private static IEnumerable<string> Identifiers(Character aCharacter)
    {
        yield return aCharacter.CharacterId.ToString("D");
        if (aCharacter.PhotoAssetId is { } vPhoto)
        {
            yield return vPhoto.ToString("D");
        }

        if (aCharacter.VoiceSampleAssetId is { } vVoice)
        {
            yield return vVoice.ToString("D");
        }

        List<string> vReferences;
        try
        {
            vReferences = System.Text.Json.JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(aCharacter.ReferenceAssetsJson) ? "[]" : aCharacter.ReferenceAssetsJson) ?? new List<string>();
        }
        catch (System.Text.Json.JsonException)
        {
            vReferences = new List<string>();
        }

        foreach (var vReference in vReferences)
        {
            if (Guid.TryParse(vReference, out var vId))
            {
                yield return vId.ToString("D");
            }
        }
    }
}
