using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Security;
using TrStudio.Engine.Infrastructure.Setup;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Registry;

/// <summary>A provider the app knows: its name, where it answers and what a user enters for it (BRD-205).</summary>
/// <param name="Key">The provider's key in the app.</param>
/// <param name="Name">The provider's name.</param>
/// <param name="StoreName">The name its key is stored under.</param>
/// <param name="Kind">The kind of the models it serves.</param>
/// <param name="Needs">What the user enters.</param>
/// <param name="Description">One plain line on what it is for.</param>
public sealed record KnownProvider(string Key, string Name, string StoreName, ProviderKind Kind, string Needs, string Description);

/// <summary>
/// The addresses of the providers the app knows (BRD-205). Each is the provider's public address, part of
/// the app; the user never types it. The test host replaces one with a stand-in on its own machine.
/// </summary>
public sealed class ProviderAddresses
{
    private readonly Dictionary<string, string> objAddresses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["venice"] = "https://api.venice.ai/api/v1",
        ["heygen"] = "https://api.heygen.com",
        ["fal"] = "https://fal.run"
    };

    /// <summary>The address of a known provider, or null.</summary>
    /// <param name="aKey">The provider's key.</param>
    /// <returns>The address.</returns>
    public string? For(string aKey) => objAddresses.TryGetValue(aKey, out var vAddress) ? vAddress : null;

    /// <summary>TEST HOST ONLY: answers a provider from another address (a stand-in).</summary>
    /// <param name="aKey">The provider's key.</param>
    /// <param name="aAddress">The address.</param>
    public void Use(string aKey, string aAddress) => objAddresses[aKey] = aAddress.TrimEnd('/');
}

/// <summary>
/// Registry &amp; Providers and the provider screen (owner run of 22 Nov 2026, point 3; BRD-204 to BRD-211):
/// the providers the app knows, Connect (save what the provider needs, test it, switch it on only when the
/// test passes), the provider's models to tick, Add model, Disconnect, and the text model for scripts.
/// Keys are stored write-only in the encrypted key store and never returned or logged.
/// </summary>
public sealed partial class ProviderSetupService
{
    /// <summary>The key of a Custom provider starts with this.</summary>
    public const string CustomPrefix = "custom-";

    /// <summary>Every provider the app knows, in the order the Add provider screen lists them.</summary>
    public static readonly IReadOnlyList<KnownProvider> Known = new[]
    {
        new KnownProvider("venice", "Venice", "Venice", ProviderKind.Venice, "key", "Pictures, clips and text models in the cloud; the app lists its models for you."),
        new KnownProvider("heygen", "HeyGen", "HeyGen", ProviderKind.HeyGen, "key", "Talking presenters (avatar clips) in the cloud."),
        new KnownProvider("fal", "fal.ai", "fal.ai", ProviderKind.ClosedApi, "key", "Clips from pictures and descriptions in the cloud."),
        new KnownProvider("runpod", "RunPod", "RunPod", ProviderKind.RunPod, "address-and-key", "A rented computer with a graphics card that runs ComfyUI, started and stopped on RunPod & Ops (its API address is typed here, BRD-321)."),
        new KnownProvider("comfyui", "ComfyUI", string.Empty, ProviderKind.ComfyUi, "address", "Models in a ComfyUI you run yourself, on this Mac or another computer.")
    };

    private static readonly string[] VeniceListTypes = { "image", "inpaint", "upscale", "video", "text" };

    private readonly IKeyStore objKeyStore;
    private readonly IProviderKeyRepository objKeys;
    private readonly IRegistryRepository objRegistry;
    private readonly DesktopProviderSettings objProviderSettings;
    private readonly ProviderConnectionTester objTester;
    private readonly VeniceClient objVenice;
    private readonly ComfyUiConnector objComfy;
    private readonly IAppSettingStore objSettings;
    private readonly IHttpClientFactory objHttp;
    private readonly ProviderAddresses objAddresses;
    private readonly ILogger<ProviderSetupService> objLogger;

    /// <summary>Creates the service.</summary>
    public ProviderSetupService(
        IKeyStore aKeyStore,
        IProviderKeyRepository aKeys,
        IRegistryRepository aRegistry,
        DesktopProviderSettings aProviderSettings,
        ProviderConnectionTester aTester,
        VeniceClient aVenice,
        ComfyUiConnector aComfy,
        IAppSettingStore aSettings,
        IHttpClientFactory aHttp,
        ProviderAddresses aAddresses,
        ILogger<ProviderSetupService> aLogger)
    {
        objKeyStore = aKeyStore;
        objKeys = aKeys;
        objRegistry = aRegistry;
        objProviderSettings = aProviderSettings;
        objTester = aTester;
        objVenice = aVenice;
        objComfy = aComfy;
        objSettings = aSettings;
        objHttp = aHttp;
        objAddresses = aAddresses;
        objLogger = aLogger;
    }

    /// <summary>Every provider: the known ones and the user's Custom ones, each with the user's models.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The providers.</returns>
    public async Task<IReadOnlyList<ProviderSummary>> ListAsync(CancellationToken aCancellationToken = default)
    {
        var vKeys = (await objKeys.ListAsync(aCancellationToken).ConfigureAwait(false))
            .ToDictionary(aInfo => aInfo.ProviderName, StringComparer.OrdinalIgnoreCase);
        var vRows = await objRegistry.ListAsync(false, aCancellationToken).ConfigureAwait(false);
        var vList = new List<ProviderSummary>();
        foreach (var vKnown in Known)
        {
            vList.Add(await SummaryAsync(vKnown, vKeys, vRows, aCancellationToken).ConfigureAwait(false));
        }

        foreach (var vCustom in vKeys.Values.Where(aInfo => aInfo.ProviderName.StartsWith(CustomPrefix, StringComparison.Ordinal)))
        {
            vList.Add(CustomSummary(vCustom, vRows));
        }

        return vList;
    }

    /// <summary>One provider, or null when the app does not know it.</summary>
    /// <param name="aKey">The provider's key.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The provider.</returns>
    public async Task<ProviderSummary?> GetAsync(string aKey, CancellationToken aCancellationToken = default)
        => (await ListAsync(aCancellationToken).ConfigureAwait(false)).FirstOrDefault(aProvider => string.Equals(aProvider.Key, aKey, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Connect (BRD-206): saves what the provider needs, tests the connection and switches the provider on
    /// only when the test passes. A failed test keeps the saved key, leaves the provider off and says why.
    /// </summary>
    /// <param name="aKey">The provider's key; "custom" makes a new Custom provider from the request's name.</param>
    /// <param name="aRequest">What the user entered.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>What happened.</returns>
    public async Task<ProviderConnectResponse> ConnectAsync(string aKey, ProviderConnectRequest aRequest, CancellationToken aCancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(aRequest);
        if (string.Equals(aKey, "comfyui", StringComparison.OrdinalIgnoreCase))
        {
            var vComfy = await objComfy.ConnectAsync(aRequest.Address, aCancellationToken).ConfigureAwait(false);
            return new ProviderConnectResponse { Key = "comfyui", Connected = vComfy.Connected, Message = vComfy.Connected ? "Connected. ComfyUI answers at " + vComfy.Address + "." : vComfy.Message };
        }

        var vKnown = Known.FirstOrDefault(aProvider => string.Equals(aProvider.Key, aKey, StringComparison.OrdinalIgnoreCase));
        string vStoreName;
        string vKeyOut;
        string? vAddress;
        if (vKnown is not null)
        {
            vStoreName = vKnown.StoreName;
            vKeyOut = vKnown.Key;
            vAddress = objAddresses.For(vKnown.Key);
            if (vAddress is null && vKnown.Needs == "address-and-key")
            {
                // BRD-321: RunPod's address is typed (no RunPod address is written in the app).
                var vSaved = await objKeys.GetInfoAsync(vStoreName, aCancellationToken).ConfigureAwait(false);
                vAddress = string.IsNullOrWhiteSpace(aRequest.Address) ? vSaved?.BaseUrl : aRequest.Address.Trim().TrimEnd('/');
                if (!Uri.TryCreate(vAddress, UriKind.Absolute, out var vTyped) || (vTyped.Scheme != Uri.UriSchemeHttps && vTyped.Scheme != Uri.UriSchemeHttp))
                {
                    return Failed(vKeyOut, "Type " + vKnown.Name + "'s API address (the usage guide gives it), then try again.");
                }
            }
        }
        else
        {
            var vName = (aRequest.Name ?? string.Empty).Trim();
            vKeyOut = aKey.StartsWith(CustomPrefix, StringComparison.OrdinalIgnoreCase) ? aKey.ToLowerInvariant() : CustomPrefix + Slug(vName);
            if (vKeyOut == CustomPrefix)
            {
                return Failed(vKeyOut, "Give this provider a name first.");
            }

            vStoreName = vKeyOut;
            var vExisting = await objKeys.GetInfoAsync(vStoreName, aCancellationToken).ConfigureAwait(false);
            vAddress = string.IsNullOrWhiteSpace(aRequest.Address) ? vExisting?.BaseUrl : aRequest.Address.Trim().TrimEnd('/');
            if (!Uri.TryCreate(vAddress, UriKind.Absolute, out var vUri) || (vUri.Scheme != Uri.UriSchemeHttps && vUri.Scheme != Uri.UriSchemeHttp))
            {
                return Failed(vKeyOut, "That is not an address. Write it like https://api.example.com/v1, then try again.");
            }
        }

        var vInfo = await objKeys.GetInfoAsync(vStoreName, aCancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(aRequest.ApiKey) && vInfo is not { HasKey: true })
        {
            return Failed(vKeyOut, "Paste the key first.");
        }

        if (!string.IsNullOrWhiteSpace(aRequest.ApiKey))
        {
            try
            {
                await objKeyStore.StoreAsync(vStoreName, aRequest.ApiKey.Trim(), aCancellationToken).ConfigureAwait(false);
            }
            catch (Exception vException) when (vException is not OperationCanceledException and not ArgumentException)
            {
                objLogger.LogError("A provider key could not be stored: {Reason}", vException.GetType().Name);
                return Failed(vKeyOut, "The key could not be kept on this Mac (the system refused to protect it). Nothing was switched on.");
            }
        }

        // Off until the test passes (REQ-FN-118); the address is the app's own for a known provider.
        await objKeys.SetEnabledAsync(vStoreName, false, aCancellationToken).ConfigureAwait(false);
        await objKeys.SetBaseUrlAsync(vStoreName, vAddress, aCancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(aRequest.EndpointId))
        {
            await objProviderSettings.SaveAccountAsync(vStoreName, aRequest.EndpointId.Trim(), aCancellationToken).ConfigureAwait(false);
        }

        var (vConnected, vMessage) = await TestAsync(vKnown, vStoreName, vAddress!, aCancellationToken).ConfigureAwait(false);
        if (vConnected)
        {
            await objKeys.SetEnabledAsync(vStoreName, true, aCancellationToken).ConfigureAwait(false);
            if (vKnown is null || vKnown.Key == "venice")
            {
                await CopyKeyToChatModelsAsync(vStoreName, vAddress!, aCancellationToken).ConfigureAwait(false);
            }

            if (vKnown is not null && vKnown.Key == "venice")
            {
                await RefreshVisionFlagsAsync(aCancellationToken).ConfigureAwait(false);
            }
        }

        await objProviderSettings.RefreshAsync(aCancellationToken).ConfigureAwait(false);
        return new ProviderConnectResponse { Key = vKeyOut, Connected = vConnected, Message = vMessage };
    }

    /// <summary>Disconnect (BRD-208): removes the key; the provider's models stay in the list but no studio offers them.</summary>
    /// <param name="aKey">The provider's key.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when the provider was known.</returns>
    public async Task<bool> DisconnectAsync(string aKey, CancellationToken aCancellationToken = default)
    {
        if (string.Equals(aKey, "comfyui", StringComparison.OrdinalIgnoreCase))
        {
            await objSettings.SetAsync(AppSettingStore.ComfyUiBaseUrlKey, string.Empty, aCancellationToken).ConfigureAwait(false);
            return true;
        }

        var vStoreName = StoreNameFor(aKey);
        if (vStoreName is null)
        {
            return false;
        }

        // Connect copied the key to each of this provider's text models (REQ-RAG-005); take those copies out
        // too, or the key stays in the library after Disconnect (owner run of 23 Nov 2026, REQ-FN-116).
        var vAddress = objAddresses.For(aKey) ?? (await objKeys.GetInfoAsync(vStoreName, aCancellationToken).ConfigureAwait(false))?.BaseUrl;
        if (!string.IsNullOrWhiteSpace(vAddress))
        {
            await RemoveKeyFromChatModelsAsync(vAddress, aCancellationToken).ConfigureAwait(false);
        }

        await objKeyStore.DeleteAsync(vStoreName, aCancellationToken).ConfigureAwait(false);
        if (string.Equals(aKey, "fal", StringComparison.OrdinalIgnoreCase))
        {
            // fal.ai's key may also sit under the older name the Registry screen used before (ClosedApi).
            await objKeyStore.DeleteAsync(DesktopProviderSettings.ClosedApi, aCancellationToken).ConfigureAwait(false);
        }

        await objProviderSettings.RefreshAsync(aCancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>A provider's screen (BRD-207): the user's models and every model the user can tick.</summary>
    /// <param name="aKey">The provider's key.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The screen's data, or null when the provider is not known.</returns>
    public Task<ProviderModelsResponse?> ModelsAsync(string aKey, CancellationToken aCancellationToken = default)
        => ModelsAsync(aKey, true, aCancellationToken);

    /// <summary>
    /// A provider's screen (BRD-207), with a choice: <paramref name="aLive"/> false answers at once from what is stored
    /// (the saved model rows) and never calls the provider; true also reads the provider's own list (REQ-UI-156:
    /// Venice's list is five calls to Venice and took 4-5 s, so the screen asks for the stored answer first).
    /// </summary>
    /// <param name="aKey">The provider's key.</param>
    /// <param name="aLive">Whether to read the provider's own model list too.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The screen's data, or null when the provider is not known.</returns>
    public async Task<ProviderModelsResponse?> ModelsAsync(string aKey, bool aLive, CancellationToken aCancellationToken = default)
    {
        var vProvider = await GetAsync(aKey, aCancellationToken).ConfigureAwait(false);
        if (vProvider is null)
        {
            return null;
        }

        var vResponse = new ProviderModelsResponse { Provider = vProvider };
        var vKnown = Known.FirstOrDefault(aItem => aItem.Key == vProvider.Key);
        var vRows = await objRegistry.ListAsync(false, aCancellationToken).ConfigureAwait(false);
        var vMine = vRows.Where(aRow => BelongsTo(aRow, vProvider.Key, vProvider.Address)).ToList();

        if (aLive && vProvider.Key == "venice" && vProvider.Connected)
        {
            try
            {
                var vAddress = objAddresses.For("venice")!;
                var vApiKey = await objKeyStore.RetrieveAsync("Venice", aCancellationToken).ConfigureAwait(false);
                foreach (var vType in VeniceListTypes)
                {
                    foreach (var vInfo in await objVenice.ListModelsAsync(vAddress, vType, vApiKey, aCancellationToken).ConfigureAwait(false))
                    {
                        if (vType == "text")
                        {
                            await SyncVisionAsync(vInfo, vMine, aCancellationToken).ConfigureAwait(false);
                        }

                        var vTask = vType == "text" ? GenerationTaskType.TextChat : vInfo.ToFill()?.Task;
                        if (vTask is null || vResponse.Available.Any(aEntry => aEntry.ProviderModelId == vInfo.Id))
                        {
                            continue;
                        }

                        var vRow = vMine.FirstOrDefault(aRow => string.Equals(ModelIdOf(aRow), vInfo.Id, StringComparison.OrdinalIgnoreCase));
                        vResponse.Available.Add(new ProviderModelEntry
                        {
                            RegistryId = vRow?.Id,
                            ProviderModelId = vInfo.Id,
                            Name = string.IsNullOrWhiteSpace(vInfo.Name) ? vInfo.Id : vInfo.Name,
                            Task = vTask,
                            Makes = Makes(vTask.Value),
                            Added = vRow?.AddedByUser == true,
                            ListedPriceUsd = vType == "text" ? null : vInfo.ListedPrice(vTask.Value, null, 2)
                        });
                    }
                }
            }
            catch (VeniceApiException vException)
            {
                vResponse.ListProblem = PlainVenice(vException.StatusCode);
            }
            catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                vResponse.ListProblem = "Venice's model list could not be read just now. Check the internet connection and open this page again.";
            }
        }

        // The app's own catalogue rows of this provider (and, for Venice, any it ships that the list lacks).
        foreach (var vRow in vMine.Where(aRow => vResponse.Available.All(aEntry => !string.Equals(aEntry.ProviderModelId, ModelIdOf(aRow), StringComparison.OrdinalIgnoreCase))))
        {
            vResponse.Available.Add(EntryFor(vRow));
        }

        vResponse.Available = vResponse.Available
            .OrderByDescending(aEntry => aEntry.Added)
            .ThenBy(aEntry => aEntry.Makes, StringComparer.Ordinal)
            .ThenBy(aEntry => aEntry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _ = vKnown;
        return vResponse;
    }

    /// <summary>
    /// REQ-UI-149: the free /models list says which Venice text models take a picture (<c>supportsVision</c>).
    /// An existing row of the user's whose flag differs gets the flag updated; nothing else on the row changes.
    /// </summary>
    /// <param name="aInfo">The listed Venice text model.</param>
    /// <param name="aRows">The user's rows of this provider.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    private async Task SyncVisionAsync(VeniceModelInfo aInfo, IReadOnlyList<RegistryModel> aRows, CancellationToken aCancellationToken)
    {
        foreach (var vRow in aRows.Where(aRow => aRow.Task == GenerationTaskType.TextChat
                     && string.Equals(aRow.ChatModel, aInfo.Id, StringComparison.OrdinalIgnoreCase)
                     && aRow.VisionCapable != aInfo.SupportsVision))
        {
            vRow.VisionCapable = aInfo.SupportsVision;
            await objRegistry.UpsertAsync(vRow, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// REQ-UI-149 (UAT 2026-11-30, Gemma 4): a Venice text row added before the picture flag was read stayed
    /// "text only" until someone opened the provider page. Connect and re-ticking a row now read Venice's list
    /// and set every Venice text row's flag, so the Prompt Studio label and attach button follow the model.
    /// Best effort: a Venice outage leaves the rows as they are.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    private async Task RefreshVisionFlagsAsync(CancellationToken aCancellationToken)
    {
        try
        {
            var vProvider = await GetAsync("venice", aCancellationToken).ConfigureAwait(false);
            if (vProvider is null || !vProvider.Connected)
            {
                return;
            }

            var vRows = await objRegistry.ListAsync(false, aCancellationToken).ConfigureAwait(false);
            var vMine = vRows.Where(aRow => BelongsTo(aRow, vProvider.Key, vProvider.Address)).ToList();
            var vApiKey = await objKeyStore.RetrieveAsync("Venice", aCancellationToken).ConfigureAwait(false);
            foreach (var vInfo in await objVenice.ListModelsAsync(objAddresses.For("venice")!, "text", vApiKey, aCancellationToken).ConfigureAwait(false))
            {
                await SyncVisionAsync(vInfo, vMine, aCancellationToken).ConfigureAwait(false);
            }
        }
        catch (VeniceApiException vException)
        {
            objLogger.LogWarning("The picture flags were not refreshed: Venice answered {Status}", vException.StatusCode);
        }
    }

    /// <summary>Adds a model to the user's list (BRD-207, BRD-211): a ticked catalogue row or listed model, or one typed in Add model.</summary>
    /// <param name="aKey">The provider's key.</param>
    /// <param name="aRequest">What to add.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The added row, or a plain reason it was not added.</returns>
    public async Task<(RegistryModel? Model, string? Problem)> AddModelAsync(string aKey, ProviderModelAddRequest aRequest, CancellationToken aCancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(aRequest);
        var vProvider = await GetAsync(aKey, aCancellationToken).ConfigureAwait(false);
        if (vProvider is null)
        {
            return (null, "This provider is not known.");
        }

        var vRows = await objRegistry.ListAsync(false, aCancellationToken).ConfigureAwait(false);
        var vMine = vRows.Where(aRow => BelongsTo(aRow, vProvider.Key, vProvider.Address)).ToList();
        var vProviderModelId = (aRequest.ProviderModelId ?? string.Empty).Trim();

        var vExisting = !string.IsNullOrWhiteSpace(aRequest.RegistryId)
            ? vMine.FirstOrDefault(aRow => aRow.Id == aRequest.RegistryId)
            : vProviderModelId.Length > 0 ? vMine.FirstOrDefault(aRow => string.Equals(ModelIdOf(aRow), vProviderModelId, StringComparison.OrdinalIgnoreCase)) : null;
        if (vExisting is not null)
        {
            vExisting.AddedByUser = true;
            vExisting.IsEnabled = true;
            if (!string.IsNullOrWhiteSpace(aRequest.Name))
            {
                vExisting.DisplayName = aRequest.Name.Trim();
            }

            await objRegistry.UpsertAsync(vExisting, aCancellationToken).ConfigureAwait(false);
            if (vProvider.Key == "venice" && vExisting.Task == GenerationTaskType.TextChat)
            {
                await RefreshVisionFlagsAsync(aCancellationToken).ConfigureAwait(false);
                vExisting = await objRegistry.GetAsync(vExisting.Id, aCancellationToken).ConfigureAwait(false) ?? vExisting;
            }

            return (vExisting, null);
        }

        if (vProviderModelId.Length == 0)
        {
            return (null, "Enter the provider's id for the model.");
        }

        RegistryModel vModel;
        if (vProvider.Key == "venice")
        {
            var vFound = await FindVeniceModelAsync(vProviderModelId, aCancellationToken).ConfigureAwait(false);
            if (vFound.Problem is not null)
            {
                return (null, vFound.Problem);
            }

            vModel = vFound.Type == "text"
                ? ChatRow("venice-chat-" + Slug(vProviderModelId), aRequest.Name ?? vFound.Info!.Name, objAddresses.For("venice")!, vProviderModelId, vFound.Info!.SupportsVision)
                : VeniceRow(vFound.Info!, aRequest.Name);
        }
        else if (vProvider.Key.StartsWith(CustomPrefix, StringComparison.Ordinal))
        {
            vModel = ChatRow(vProvider.Key + "-" + Slug(vProviderModelId), string.IsNullOrWhiteSpace(aRequest.Name) ? vProviderModelId : aRequest.Name, vProvider.Address!, vProviderModelId);
        }
        else
        {
            var vKnown = Known.First(aItem => aItem.Key == vProvider.Key);
            vModel = new RegistryModel
            {
                Id = vKnown.Key + "-" + Slug(vProviderModelId),
                DisplayName = string.IsNullOrWhiteSpace(aRequest.Name) ? vProviderModelId : aRequest.Name.Trim(),
                Task = aRequest.Task ?? GenerationTaskType.TextToImage,
                ProviderKind = vKnown.Kind,
                Tier = GenerationTier.Fast,
                License = "Commercial",
                SafetyClass = SafetyClass.SyntheticDefault,
                IsEnabled = true,
                IsReady = true,
                ProviderModelId = vProviderModelId,
                WorkflowRef = vKnown.Kind == ProviderKind.ComfyUi ? vProviderModelId : null
            };
        }

        if (!string.IsNullOrWhiteSpace(aRequest.ParamsJson))
        {
            try
            {
                vModel.Params = JsonSerializer.Deserialize<List<ModelParamSpec>>(aRequest.ParamsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? vModel.Params;
            }
            catch (JsonException)
            {
                return (null, "The settings under Advanced are not in a form the app can read. Undo the change or clear it.");
            }
        }

        vModel.AddedByUser = true;
        await objRegistry.UpsertAsync(vModel, aCancellationToken).ConfigureAwait(false);
        if (vModel.Task == GenerationTaskType.TextChat)
        {
            await CopyKeyToChatModelsAsync(StoreNameFor(vProvider.Key)!, vModel.Endpoint!, aCancellationToken).ConfigureAwait(false);
        }

        return (vModel, null);
    }

    /// <summary>Takes a model out of the user's list (BRD-208): a catalogue row goes back to the catalogue; the user's own row is removed.</summary>
    /// <param name="aRegistryId">The registry row id.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when the row existed.</returns>
    public async Task<bool> RemoveModelAsync(string aRegistryId, CancellationToken aCancellationToken = default)
    {
        var vRow = await objRegistry.GetAsync(aRegistryId, aCancellationToken).ConfigureAwait(false);
        if (vRow is null)
        {
            return false;
        }

        if (IsCatalogueId(vRow.Id))
        {
            vRow.AddedByUser = false;
            await objRegistry.UpsertAsync(vRow, aCancellationToken).ConfigureAwait(false);
        }
        else
        {
            await objRegistry.DeleteAsync(vRow.Id, aCancellationToken).ConfigureAwait(false);
            if (vRow.Task == GenerationTaskType.TextChat)
            {
                await objKeyStore.DeleteAsync(vRow.Id, aCancellationToken).ConfigureAwait(false);
            }
        }

        return true;
    }

    /// <summary>The text model for scripts and captions and the chat models of connected providers (BRD-209).</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The choice.</returns>
    public async Task<ScriptTextModelResponse> ScriptTextModelAsync(CancellationToken aCancellationToken = default)
    {
        var vProviders = await ListAsync(aCancellationToken).ConfigureAwait(false);
        var vOptions = vProviders.Where(aProvider => aProvider.Connected)
            .SelectMany(aProvider => aProvider.Models.Where(aModel => aModel.Task == GenerationTaskType.TextChat)
                .Select(aModel => new ProviderModelEntry { RegistryId = aModel.RegistryId, ProviderModelId = aModel.ProviderModelId, Name = $"{aModel.Name} — {aProvider.Name}", Task = aModel.Task, Makes = aModel.Makes, Added = true }))
            .ToList();
        var vChosen = await objSettings.GetAsync(AppSettingStore.ScriptTextModelKey, aCancellationToken).ConfigureAwait(false);
        return new ScriptTextModelResponse
        {
            // Only a saved choice shows as chosen: Cartoon reels goes by the saved one.
            ChosenId = vOptions.Any(aOption => aOption.RegistryId == vChosen) ? vChosen : null,
            Options = vOptions
        };
    }

    /// <summary>Chooses the text model for scripts and captions (BRD-209).</summary>
    /// <param name="aModelId">The registry row id; null clears the choice.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>False when the model is not one of the options.</returns>
    public async Task<bool> ChooseScriptTextModelAsync(string? aModelId, CancellationToken aCancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(aModelId))
        {
            var vChoice = await ScriptTextModelAsync(aCancellationToken).ConfigureAwait(false);
            if (vChoice.Options.All(aOption => aOption.RegistryId != aModelId))
            {
                return false;
            }
        }

        await objSettings.SetAsync(AppSettingStore.ScriptTextModelKey, aModelId ?? string.Empty, aCancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>True when a row id is one the app ships (BRD-211): it goes back to the catalogue instead of being deleted.</summary>
    /// <param name="aId">The row id.</param>
    /// <returns>True for a catalogue row.</returns>
    public static bool IsCatalogueId(string aId) => CatalogueIds.Contains(aId);

    /// <summary>The rows the app ships to tick (the same list as 1750_AddedByUser.sql; the two test rows are never shown).</summary>
    public static readonly IReadOnlySet<string> CatalogueIds = new HashSet<string>(StringComparer.Ordinal)
    {
        "avatar-runpod-high", "gpt-4o-chat", "heygen-premium", "llama-3-70b-chat", "musetalk-fast",
        "onnx-sdxl-local", "venice-wan3-i2v", "venice-wan3-r2v",
        "video-i2v-fast", "video-i2v-high", "video-i2v-premium", "video-t2v-fast", "video-t2v-high", "video-t2v-premium"
    };

    private async Task<ProviderSummary> SummaryAsync(KnownProvider aKnown, IReadOnlyDictionary<string, ProviderKeyInfo> aKeys, IReadOnlyList<RegistryModel> aRows, CancellationToken aCancellationToken)
    {
        var vSummary = new ProviderSummary
        {
            Key = aKnown.Key,
            Name = aKnown.Name,
            Description = aKnown.Description,
            Needs = aKnown.Needs,
            ListsItsModels = aKnown.Key == "venice"
        };
        if (aKnown.Key == "comfyui")
        {
            // The saved address only (BRD-315, BRD-320): the default server of the list; empty when none is saved.
            var vSaved = await objComfy.SavedAddressAsync(aCancellationToken).ConfigureAwait(false);
            vSummary.Address = vSaved;
            vSummary.Saved = !string.IsNullOrWhiteSpace(vSaved);
            // REQ-FN-129: connected only when the check of the kept address answered (the same check Hardware & Setup runs).
            vSummary.Connected = (await objComfy.CheckSavedAsync(aCancellationToken).ConfigureAwait(false)).Connected;
        }
        else
        {
            var vInfo = aKeys.TryGetValue(aKnown.StoreName, out var vFound) ? vFound
                : aKnown.Key == "fal" && aKeys.TryGetValue(DesktopProviderSettings.ClosedApi, out var vClosed) ? vClosed : null;
            vSummary.Saved = vInfo is { HasKey: true };
            vSummary.Connected = vInfo is { HasKey: true, IsEnabled: true };
            vSummary.EndpointId = vInfo?.Account;
            if (objAddresses.For(aKnown.Key) is null && aKnown.Needs == "address-and-key")
            {
                // The typed address (RunPod, BRD-321) is shown back in its field.
                vSummary.Address = vInfo?.BaseUrl;
            }

            if (vInfo is { HasKey: true })
            {
                vSummary.MaskedKey = (await objKeyStore.ListMaskedAsync(aCancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(aMasked => aMasked.ProviderName == vInfo.ProviderName)?.MaskedKey ?? string.Empty;
            }
        }

        vSummary.Models = aRows.Where(aRow => aRow.AddedByUser && BelongsTo(aRow, aKnown.Key, objAddresses.For(aKnown.Key))).Select(EntryFor).ToList();
        return vSummary;
    }

    private ProviderSummary CustomSummary(ProviderKeyInfo aInfo, IReadOnlyList<RegistryModel> aRows) => new()
    {
        Key = aInfo.ProviderName,
        Name = aInfo.ProviderName[CustomPrefix.Length..],
        Description = "Text models from an address you gave.",
        Needs = "address-and-key",
        Saved = aInfo.HasKey,
        Connected = aInfo is { HasKey: true, IsEnabled: true },
        Address = aInfo.BaseUrl,
        Models = aRows.Where(aRow => aRow.AddedByUser && BelongsTo(aRow, aInfo.ProviderName, aInfo.BaseUrl)).Select(EntryFor).ToList()
    };

    private bool BelongsTo(RegistryModel aRow, string aKey, string? aAddress)
    {
        if (aRow.Task == GenerationTaskType.TextChat || aRow.ProviderKind == ProviderKind.TextLlm)
        {
            if (aKey.StartsWith(CustomPrefix, StringComparison.Ordinal))
            {
                return aRow.Id.StartsWith(aKey + "-", StringComparison.Ordinal);
            }

            var vAddress = aAddress ?? objAddresses.For(aKey);
            return vAddress is not null && aRow.Endpoint is not null
                && aRow.Endpoint.TrimEnd('/').StartsWith(vAddress.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
        }

        var vKnown = Known.FirstOrDefault(aItem => aItem.Key == aKey);
        return vKnown is not null && aRow.ProviderKind == vKnown.Kind && aRow.ProviderKind != ProviderKind.StubEcho;
    }

    private static string? ModelIdOf(RegistryModel aRow) => aRow.Task == GenerationTaskType.TextChat ? aRow.ChatModel : aRow.ProviderModelId ?? aRow.Id;

    private static ProviderModelEntry EntryFor(RegistryModel aRow) => new()
    {
        RegistryId = aRow.Id,
        ProviderModelId = ModelIdOf(aRow) ?? aRow.Id,
        Name = aRow.DisplayName,
        Task = aRow.Task,
        Makes = Makes(aRow.Task),
        Added = aRow.AddedByUser
    };

    /// <summary>What a task makes, in plain words.</summary>
    /// <param name="aTask">The task.</param>
    /// <returns>The words.</returns>
    public static string Makes(GenerationTaskType aTask) => aTask switch
    {
        GenerationTaskType.TextToImage => "Pictures from a description",
        GenerationTaskType.ImageToImage => "Changes a picture",
        GenerationTaskType.Upscale => "Makes a picture bigger",
        GenerationTaskType.TextToVideo => "Clips from a description",
        GenerationTaskType.ImageToVideo => "Clips from a picture",
        GenerationTaskType.TextChat => "Text (chat, scripts, captions)",
        GenerationTaskType.LipSync => "Talking presenter clips",
        GenerationTaskType.TextToSpeech => "Speech from text",
        _ => aTask.ToString()
    };

    private string? StoreNameFor(string aKey)
    {
        if (aKey.StartsWith(CustomPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return aKey.ToLowerInvariant();
        }

        return Known.FirstOrDefault(aItem => string.Equals(aItem.Key, aKey, StringComparison.OrdinalIgnoreCase) && aItem.StoreName.Length > 0)?.StoreName;
    }

    private async Task<(bool Connected, string Message)> TestAsync(KnownProvider? aKnown, string aStoreName, string aAddress, CancellationToken aCancellationToken)
    {
        var vApiKey = await objKeyStore.RetrieveAsync(aStoreName, aCancellationToken).ConfigureAwait(false);
        if (aKnown?.Key == "venice")
        {
            try
            {
                await objVenice.CheckKeyAsync(aAddress, vApiKey ?? string.Empty, aCancellationToken).ConfigureAwait(false);
                return (true, "Connected. Venice accepted the key.");
            }
            catch (VeniceApiException vException)
            {
                return (false, PlainVenice(vException.StatusCode));
            }
            catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                return (false, "Could not reach Venice. Check the internet connection and press Connect again.");
            }
        }

        if (aKnown?.Key == "runpod")
        {
            // BRD-321: the key is checked by reading the account's balance (RunPod API v2, GET /billing/balance).
            try
            {
                var vClient = objHttp.CreateClient();
                vClient.Timeout = TimeSpan.FromSeconds(20);
                using var vRequest = new HttpRequestMessage(HttpMethod.Get, aAddress.TrimEnd('/') + "/billing/balance");
                vRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", vApiKey);
                using var vResult = await vClient.SendAsync(vRequest, aCancellationToken).ConfigureAwait(false);
                if (vResult.IsSuccessStatusCode)
                {
                    var vNode = System.Text.Json.Nodes.JsonNode.Parse(await vResult.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false));
                    var vBalance = (decimal?)(double?)vNode?["balanceAmount"];
                    return (true, "Connected. RunPod accepted the key" + (vBalance is { } vAmount ? $"; the balance is ${vAmount:0.00}." : "."));
                }

                return vResult.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                    ? (false, "RunPod refused this key. Check it was copied in full and may read billing.")
                    : (false, $"RunPod answered with an error ({(int)vResult.StatusCode}). Check the API address.");
            }
            catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
            {
                return (false, "Nothing answered at that address. Check RunPod's API address and press Connect again.");
            }
        }

        if (aKnown is null)
        {
            try
            {
                var vClient = objHttp.CreateClient();
                vClient.Timeout = TimeSpan.FromSeconds(15);
                using var vRequest = new HttpRequestMessage(HttpMethod.Get, aAddress.TrimEnd('/') + "/models");
                vRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", vApiKey);
                using var vResult = await vClient.SendAsync(vRequest, aCancellationToken).ConfigureAwait(false);
                return vResult.IsSuccessStatusCode
                    ? (true, "Connected. The provider accepted the key.")
                    : vResult.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                        ? (false, "The provider refused this key. Check it was copied in full.")
                        : (false, $"The provider answered with an error ({(int)vResult.StatusCode}). Check the address.");
            }
            catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                return (false, "Nothing answered at that address. Check it and press Connect again.");
            }
        }

        var vTest = await objTester.TestAsync(aStoreName, aCancellationToken).ConfigureAwait(false);
        var vMessage = vTest.Connected
            ? (vTest.Message.StartsWith("No connection check", StringComparison.Ordinal) ? "Connected. The key is kept; " + aKnown.Name + " checks it on the first job." : "Connected. " + aKnown.Name + " accepted the key.")
            : vTest.Message == "The provider refused this key." ? aKnown.Name + " refused this key. Check it was copied in full." : vTest.Message;
        return (vTest.Connected, vMessage);
    }

    private static string PlainVenice(int? aStatus) => aStatus switch
    {
        null => "Could not reach Venice. Check the internet connection and press Connect again.",
        401 or 403 => "Venice refused this key. Check it was copied in full, or make a new key in your Venice account.",
        402 => "Venice says the account has no credit left. Add credit in your Venice account, then press Connect again.",
        429 => "Venice is busy for this account just now. Wait a minute and press Connect again.",
        _ when aStatus >= 500 => "Venice is having a problem on its side. Try again in a few minutes.",
        _ => $"Venice did not accept the request ({aStatus})."
    };

    private async Task<(VeniceModelInfo? Info, string? Type, string? Problem)> FindVeniceModelAsync(string aProviderModelId, CancellationToken aCancellationToken)
    {
        var vAddress = objAddresses.For("venice")!;
        var vApiKey = await objKeyStore.RetrieveAsync("Venice", aCancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var vType in VeniceListTypes)
            {
                var vInfo = (await objVenice.ListModelsAsync(vAddress, vType, vApiKey, aCancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(aEntry => string.Equals(aEntry.Id, aProviderModelId, StringComparison.OrdinalIgnoreCase));
                if (vInfo is not null)
                {
                    return vType != "text" && vInfo.ToFill() is null
                        ? (null, null, $"Venice's model \"{vInfo.Id}\" makes something TrStudio does not use.")
                        : (vInfo, vType, null);
                }
            }
        }
        catch (VeniceApiException vException)
        {
            return (null, null, PlainVenice(vException.StatusCode));
        }

        return (null, null, $"Venice has no model \"{aProviderModelId}\". Check the id on Venice's model list.");
    }

    private static RegistryModel VeniceRow(VeniceModelInfo aInfo, string? aName)
    {
        var vFill = aInfo.ToFill()!;
        var vParams = new List<ModelParamSpec>();
        AddEnum(vParams, "duration", "Length", vFill.Durations);
        AddEnum(vParams, "resolution", "Resolution", vFill.Resolutions);
        AddEnum(vParams, "aspectRatio", "Aspect", vFill.AspectRatios);
        return new RegistryModel
        {
            Id = "venice-" + Slug(aInfo.Id),
            DisplayName = string.IsNullOrWhiteSpace(aName) ? vFill.DisplayName : aName.Trim(),
            Task = vFill.Task,
            ProviderKind = ProviderKind.Venice,
            Tier = GenerationTier.Fast,
            License = "Commercial",
            SafetyClass = SafetyClass.SyntheticDefault,
            Cost = new ModelCost { Kind = "api-call" },
            IsEnabled = true,
            IsReady = true,
            ProviderModelId = vFill.ProviderModelId,
            TakesReferencePicture = vFill.TakesReferencePicture,
            KeepsFixedCharacter = vFill.KeepsFixedCharacter,
            MaxInputImages = vFill.MaxInputImages,
            Params = vParams,
            HardwareRequirements = new HardwareRequirements { Recommended = "Venice cloud", RunsOnMac = true }
        };
    }

    private static void AddEnum(List<ModelParamSpec> aParams, string aKey, string aLabel, string[] aValues)
    {
        if (aValues.Length > 0)
        {
            aParams.Add(new ModelParamSpec { Key = aKey, Type = "enum", Required = false, DefaultValue = aValues[0], Values = aValues, Label = aLabel });
        }
    }

    private static RegistryModel ChatRow(string aId, string aName, string aEndpoint, string aChatModel, bool aVision = false) => new()
    {
        Id = aId,
        DisplayName = aName.Trim(),
        Task = GenerationTaskType.TextChat,
        ProviderKind = ProviderKind.TextLlm,
        Tier = GenerationTier.Fast,
        License = "Commercial",
        SafetyClass = SafetyClass.SyntheticDefault,
        IsEnabled = true,
        IsReady = true,
        Endpoint = aEndpoint,
        ChatModel = aChatModel,
        VisionCapable = aVision
    };

    /// <summary>A text model answers with its provider's key, kept under the model's own id (REQ-RAG-005).</summary>
    private async Task CopyKeyToChatModelsAsync(string aStoreName, string aAddress, CancellationToken aCancellationToken)
    {
        var vApiKey = await objKeyStore.RetrieveAsync(aStoreName, aCancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(vApiKey))
        {
            return;
        }

        foreach (var vRow in await objRegistry.ListAsync(false, aCancellationToken).ConfigureAwait(false))
        {
            if (vRow.Task == GenerationTaskType.TextChat && vRow.Endpoint is not null
                && vRow.Endpoint.TrimEnd('/').StartsWith(aAddress.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                await objKeyStore.StoreAsync(vRow.Id, vApiKey, aCancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Disconnect: removes the copies <see cref="CopyKeyToChatModelsAsync"/> made for this provider's text models.</summary>
    private async Task RemoveKeyFromChatModelsAsync(string aAddress, CancellationToken aCancellationToken)
    {
        foreach (var vRow in await objRegistry.ListAsync(false, aCancellationToken).ConfigureAwait(false))
        {
            if (vRow.Task == GenerationTaskType.TextChat && vRow.Endpoint is not null
                && vRow.Endpoint.TrimEnd('/').StartsWith(aAddress.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                await objKeyStore.DeleteAsync(vRow.Id, aCancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static ProviderConnectResponse Failed(string aKey, string aMessage) => new() { Key = aKey, Connected = false, Message = aMessage };

    private static string Slug(string aText) => SlugPattern().Replace(aText.Trim().ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugPattern();
}
