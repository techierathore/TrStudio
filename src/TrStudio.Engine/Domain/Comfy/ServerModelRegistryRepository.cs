using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// REQ-UI-193 (BRD-327, ADR-061): the registry as every screen reads it: the stored rows, plus the models the saved ComfyUI
/// servers hold. Those are read from each server's last test and never written to the database, so a model that leaves a
/// server (or a server that is removed or stopped) leaves every picker with it.
/// </summary>
public sealed class ServerModelRegistryRepository : IRegistryRepository
{
    private readonly IRegistryRepository objStored;
    private readonly IComfyServerStore? objServers;

    /// <summary>Creates the repository.</summary>
    /// <param name="aStored">The stored rows.</param>
    /// <param name="aServers">The saved ComfyUI servers; null where there is no list.</param>
    public ServerModelRegistryRepository(IRegistryRepository aStored, IComfyServerStore? aServers)
    {
        objStored = aStored;
        objServers = aServers;
    }

    /// <inheritdoc />
    public async Task<RegistryModel?> GetAsync(string aModelId, CancellationToken aCancellationToken = default)
        => TechieRagModels.Is(aModelId) ? TechieRagRows.FirstOrDefault(aRow => aRow.Id == aModelId)
        : ServerModels.IsServerModelId(aModelId)
            ? (await ServerRowsAsync(aCancellationToken).ConfigureAwait(false)).FirstOrDefault(aRow => aRow.Id == aModelId)
            : await objStored.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistryModel>> ListAsync(bool aEnabledOnly = false, CancellationToken aCancellationToken = default)
    {
        var vStored = await objStored.ListAsync(aEnabledOnly, aCancellationToken).ConfigureAwait(false);
        var vServer = await ServerRowsAsync(aCancellationToken).ConfigureAwait(false);
        return vStored.Concat(vServer).Concat(TechieRagRows).ToList();
    }

    /// <inheritdoc />
    public Task UpsertAsync(RegistryModel aModel, CancellationToken aCancellationToken = default)
        => ServerModels.IsServerModelId(aModel.Id) || TechieRagModels.Is(aModel.Id) ? Task.CompletedTask : objStored.UpsertAsync(aModel, aCancellationToken);

    /// <inheritdoc />
    public Task SetEnabledAsync(string aModelId, bool aIsEnabled, CancellationToken aCancellationToken = default)
        => ServerModels.IsServerModelId(aModelId) || TechieRagModels.Is(aModelId) ? Task.CompletedTask : objStored.SetEnabledAsync(aModelId, aIsEnabled, aCancellationToken);

    /// <inheritdoc />
    public Task DeleteAsync(string aModelId, CancellationToken aCancellationToken = default)
        => ServerModels.IsServerModelId(aModelId) || TechieRagModels.Is(aModelId) ? Task.CompletedTask : objStored.DeleteAsync(aModelId, aCancellationToken);

    /// <summary>
    /// BRD-364, BRD-366, ADR-077 (owner, 29 Dec 2026): TechieRag's two models, one more choice beside the others in every
    /// picker; never stored, never the default. They run in the app itself, so they belong to no ComfyUI server.
    /// </summary>
    public static readonly IReadOnlyList<RegistryModel> TechieRagRows =
    [
        TechieRagRow(TechieRagModels.PictureId, TechieRagModels.PictureName, GenerationTaskType.TextToImage, false),
        TechieRagRow(TechieRagModels.ShotId, TechieRagModels.ShotName, GenerationTaskType.ImageToVideo, true),
    ];

    private static RegistryModel TechieRagRow(string aId, string aName, GenerationTaskType aTask, bool aTakesPicture) => new()
    {
        Id = aId,
        DisplayName = aName,
        Task = aTask,
        ProviderKind = ProviderKind.TechieRag,
        Tier = GenerationTier.Fast,
        HardwareRequirements = new HardwareRequirements { RunsOnMac = true },
        // BRD-364: the size (multiples of 64, 512 by 512 at first) and the steps (4 at first); the seed is the screen's own.
        Params = aTakesPicture ? [] :
        [
            new ModelParamSpec { Key = "prompt", Type = "text", Required = true, Label = "Prompt" },
            new ModelParamSpec { Key = "width", Type = "int", DefaultValue = "512", Min = 256, Max = 1024, Label = "Width (multiple of 64)" },
            new ModelParamSpec { Key = "height", Type = "int", DefaultValue = "512", Min = 256, Max = 1024, Label = "Height (multiple of 64)" },
            new ModelParamSpec { Key = "steps", Type = "int", DefaultValue = "4", Min = 1, Max = 4, Label = "Steps" },
        ],
        Languages = ["language-agnostic"],
        License = aTakesPicture ? "MiniMax H3 licence" : "Stability AI Community licence",
        SafetyClass = SafetyClass.SyntheticDefault,
        Cost = new ModelCost { Kind = "local-free" },
        IsReady = true,
        IsEnabled = true,
        // Every picker lists only rows a person can use (ModelCatalogService); these are always there, like a server's.
        AddedByUser = true,
        TakesReferencePicture = aTakesPicture,
        // The shot keeps the look of the people from their pictures, so it stays listed when a character is picked.
        KeepsFixedCharacter = aTakesPicture,
    };

    private async Task<IReadOnlyList<RegistryModel>> ServerRowsAsync(CancellationToken aCancellationToken)
    {
        if (objServers is null)
        {
            return Array.Empty<RegistryModel>();
        }

        IReadOnlyList<ComfyServerView> vServers = await objServers.ListAsync(aCancellationToken).ConfigureAwait(false);
        // The default server is listed first, so where two servers hold the same model its files are the ones named.
        return vServers.Where(aServer => !aServer.IsStopped && aServer.LastTest is { Reached: true })
            .SelectMany(aServer => ServerModels.Recognise(aServer.LastTest!.Files).Select(aModel => (Model: aModel, aServer.ServerId)))
            .GroupBy(aPair => aPair.Model.Id)
            .Select(aGroup => ServerModels.ToRegistryModel(aGroup.First().Model, aGroup.Select(aPair => aPair.ServerId).ToList()))
            .ToList();
    }
}
