using System.Text.Json;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// Makes a character's picture from its prompt (REQ-FN-124): finds the connected Venice text-to-image
/// model, reads its price BEFORE anything is sent, queues the picture through the normal job queue and
/// keeps the finished picture as the character's first reference. Every read is owner-scoped (BRD-81).
/// </summary>
public sealed class CharacterPictureService
{
    /// <summary>Settings key of the picture model the creator used last for a character (REQ-UI-161).</summary>
    public const string LastPictureModelKey = "Characters:LastPictureModel";

    /// <summary>Said when no picture model is connected.</summary>
    public const string NoModelMessage = "No picture model is connected yet. Open Registry and Providers, connect Venice, and add a text-to-image model.";

    private readonly IModelCatalogService objCatalog;
    private readonly IEnumerable<IGenerationProvider> objProviders;
    private readonly IJobOrchestrator objOrchestrator;
    private readonly ICharacterRepository objCharacters;
    private readonly IAssetRepository objAssets;
    private readonly IAppSettingStore objSettings;

    /// <summary>Initialises the service.</summary>
    /// <param name="aCatalog">The models a creator can pick.</param>
    /// <param name="aProviders">The generation providers (the Venice one states the price).</param>
    /// <param name="aOrchestrator">The job pipeline.</param>
    /// <param name="aCharacters">Characters (owner-scoped).</param>
    /// <param name="aAssets">Assets (owner-scoped).</param>
    /// <param name="aSettings">The app settings (the picture model used last).</param>
    public CharacterPictureService(
        IModelCatalogService aCatalog,
        IEnumerable<IGenerationProvider> aProviders,
        IJobOrchestrator aOrchestrator,
        ICharacterRepository aCharacters,
        IAssetRepository aAssets,
        IAppSettingStore aSettings)
    {
        objCatalog = aCatalog;
        objProviders = aProviders;
        objOrchestrator = aOrchestrator;
        objCharacters = aCharacters;
        objAssets = aAssets;
        objSettings = aSettings;
    }

    /// <summary>The picture model and its price, asked before anything is sent.</summary>
    /// <param name="aModelId">A model the creator chose, or null for the one used last (else the first connected one).</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The model and price, or a plain sentence saying what to connect.</returns>
    public async Task<CharacterPictureQuote> QuoteAsync(string? aModelId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vModel = await PickModelAsync(aModelId, aCancellationToken).ConfigureAwait(false);
        if (vModel is null)
        {
            return new CharacterPictureQuote { Available = false, Message = NoModelMessage };
        }

        var vProvider = objProviders.OfType<VeniceProvider>().FirstOrDefault();
        if (vProvider is null)
        {
            return new CharacterPictureQuote { Available = false, Message = NoModelMessage };
        }

        var vJob = new GenerationJob
        {
            JobId = Guid.NewGuid(),
            UserId = aUserId,
            ModelId = vModel.Id,
            Task = GenerationTaskType.TextToImage,
            Tier = vModel.Tier,
            ParamsJson = "{}",
            State = JobState.Pending,
            CreatedUtc = DateTime.UtcNow
        };
        var vPrice = await vProvider.EstimateCostAsync(vJob, aCancellationToken).ConfigureAwait(false);
        return new CharacterPictureQuote { Available = true, ModelId = vModel.Id, ModelName = vModel.DisplayName, PriceUsd = vPrice };
    }

    /// <summary>Queues the picture of a character from its prompt (its description).</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aModelId">A model the creator chose, or null for the one used last (else the first connected one).</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <param name="aRememberModel">True when this is the creator's own choice, so the model is kept as the one used last (REQ-UI-161).</param>
    /// <returns>The queued job and its price.</returns>
    /// <exception cref="ArgumentException">No picture model is connected, or the character has no prompt.</exception>
    /// <exception cref="KeyNotFoundException">The character is not this user's.</exception>
    public async Task<CharacterPictureStarted> StartAsync(Guid aCharacterId, string? aModelId, string aUserId, CancellationToken aCancellationToken = default, bool aRememberModel = false)
    {
        var vCharacter = await objCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("That character was not found.");
        if (string.IsNullOrWhiteSpace(vCharacter.Description))
        {
            throw new ArgumentException($"{vCharacter.Name} has no description to make a picture from.");
        }

        var vModel = await PickModelAsync(aModelId, aCancellationToken).ConfigureAwait(false)
            ?? throw new ArgumentException(NoModelMessage);

        var vResponse = await objOrchestrator.SubmitAsync(new JobSubmitRequest
        {
            ModelId = vModel.Id,
            Task = GenerationTaskType.TextToImage,
            Tier = vModel.Tier,
            ParamsJson = JsonSerializer.Serialize(new { prompt = vCharacter.Description.Trim(), characterId = vCharacter.CharacterId }),
            Seed = vCharacter.Seed
        }, aUserId, aCancellationToken).ConfigureAwait(false);
        if (aRememberModel)
        {
            await objSettings.SetAsync(LastPictureModelKey, vModel.Id, aCancellationToken).ConfigureAwait(false);
        }

        return new CharacterPictureStarted { JobId = vResponse.JobId, PriceUsd = vResponse.CostEstimate };
    }

    /// <summary>Keeps the finished picture of a job as the character's first reference.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aJobId">The finished picture job.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The asset kept.</returns>
    /// <exception cref="KeyNotFoundException">The character or the job is not this user's.</exception>
    /// <exception cref="ArgumentException">The job made no picture.</exception>
    public async Task<Guid> AttachAsync(Guid aCharacterId, Guid aJobId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCharacter = await objCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("That character was not found.");
        var vAssets = await objOrchestrator.GetResultAsync(aJobId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("That picture job was not found.");
        var vPicture = vAssets.FirstOrDefault(aAsset => aAsset.Kind == "image")
            ?? throw new ArgumentException("The job has not made a picture.");

        var vRefs = new List<string>();
        try
        {
            vRefs = JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(vCharacter.ReferenceAssetsJson) ? "[]" : vCharacter.ReferenceAssetsJson) ?? new List<string>();
        }
        catch (JsonException)
        {
            // A damaged list starts again with the new picture.
        }

        vRefs.RemoveAll(aRef => string.Equals(aRef, vPicture.AssetId.ToString("D"), StringComparison.OrdinalIgnoreCase));
        vRefs.Insert(0, vPicture.AssetId.ToString("D"));
        await objCharacters.SetReferenceAssetsAsync(aCharacterId, JsonSerializer.Serialize(vRefs), aUserId, aCancellationToken).ConfigureAwait(false);
        return vPicture.AssetId;
    }

    private async Task<RegistryModel?> PickModelAsync(string? aModelId, CancellationToken aCancellationToken)
    {
        var vModels = (await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false))
            .Where(aModel => aModel.Task == GenerationTaskType.TextToImage && aModel.ProviderKind == ProviderKind.Venice && aModel.IsEnabled)
            .ToList();
        if (!string.IsNullOrWhiteSpace(aModelId))
        {
            return vModels.FirstOrDefault(aModel => string.Equals(aModel.Id, aModelId, StringComparison.OrdinalIgnoreCase));
        }

        // REQ-UI-161: no choice made means the model used last, while it is still connected. Before a
        // first choice (or when it is gone) the first by name wins; that rule alone made "Flux 2 Pro"
        // the default for everyone, because it sorts first.
        var vLast = await objSettings.GetAsync(LastPictureModelKey, aCancellationToken).ConfigureAwait(false);
        return vModels.FirstOrDefault(aModel => string.Equals(aModel.Id, vLast, StringComparison.OrdinalIgnoreCase))
            ?? vModels.OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }
}

/// <summary>The picture model and its price, shown before a picture is made.</summary>
public sealed class CharacterPictureQuote
{
    /// <summary>Whether a picture model is connected.</summary>
    public bool Available { get; set; }

    /// <summary>The registry id of the model.</summary>
    public string? ModelId { get; set; }

    /// <summary>The model's name.</summary>
    public string? ModelName { get; set; }

    /// <summary>The price of one picture in US dollars (zero when Venice states none).</summary>
    public decimal PriceUsd { get; set; }

    /// <summary>A plain sentence when nothing is connected.</summary>
    public string? Message { get; set; }
}

/// <summary>A queued picture job.</summary>
public sealed class CharacterPictureStarted
{
    /// <summary>The job to follow.</summary>
    public Guid JobId { get; set; }

    /// <summary>The price read before the job was queued.</summary>
    public decimal? PriceUsd { get; set; }
}
