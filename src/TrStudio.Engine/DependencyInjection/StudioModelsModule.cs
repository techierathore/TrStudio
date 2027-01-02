using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>
/// Models, Try it and making things on this Mac (BRD-377, BRD-378, BRD-385). Nothing is read, loaded or asked for when these are registered or created.
/// Chat, voice and later engines join by registering an <see cref="ILocalStudioEngine"/>, an <see cref="ILocalModelClaim"/> or an <see cref="ILocalModelContributor"/>,
/// and everything heavy waits in the one <see cref="IHeavyModelQueue"/>.
/// </summary>
public static class StudioModelsModule
{
    /// <summary>The model folder; the one all apps of this Mac user share when it is not set.</summary>
    public const string ModelRootKey = "StudioModels:ModelRoot";

    /// <summary>"true" where the model folder is only read (a test workspace): nothing is fetched into it and nothing removed from it.</summary>
    public const string ReadOnlyKey = "StudioModels:ReadOnly";

    /// <summary>The name of the client for lists and downloads. It follows no address by itself; the reader does, so a key stays where it belongs.</summary>
    public const string HttpClientName = "StudioModels";

    /// <summary>Registers the services. Call it after AddTechieRagModule and the repositories.</summary>
    /// <param name="aServices">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddStudioModelsModule(this IServiceCollection aServices)
    {
        if (aServices.Any(aService => aService.ServiceType == typeof(LocalModelLibrary)))
        {
            // Added already (a host may add it on top of the engine's own list): a second store or engine would show every version twice.
            return aServices;
        }

        aServices.AddHttpClient(HttpClientName, aClient => aClient.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(30) });
        aServices.TryAddSingleton(aProvider => Options(aProvider));
        aServices.TryAddSingleton(aProvider => new HeavyModelQueue(null, aProvider.GetRequiredService<LocalModelOptions>().UsableBytes));
        aServices.TryAddSingleton<IHeavyModelQueue>(aProvider => aProvider.GetRequiredService<HeavyModelQueue>());
        aServices.TryAddSingleton<IHeavyModelUse>(aProvider => aProvider.GetRequiredService<HeavyModelQueue>());
        aServices.TryAddEnumerable(ServiceDescriptor.Singleton<ILocalStudioEngine, SdStudioEngine>(static _ => new SdStudioEngine()));
        aServices.TryAddEnumerable(ServiceDescriptor.Singleton<ILocalStudioEngine, H3StudioEngine>(static aProvider => new H3StudioEngine(aProvider.GetService<ITechieRagMemoryFreer>())));
        foreach (var vVoice in LocalVoiceModels.Claims)
        {
            aServices.AddSingleton(vVoice);
        }

#if TECHIERAG_MODEL_STORE
        aServices.TryAddSingleton(aProvider => new TechieRagModelStore(aProvider.GetRequiredService<LocalModelOptions>().ModelRoot, aProvider.GetRequiredService<LocalModelOptions>().HuggingFace,
            aProvider.GetService<HuggingFaceKey>() is { } vSaved ? vSaved.ForAsync : null));
        aServices.AddSingleton<ILocalModelStore>(aProvider => aProvider.GetRequiredService<TechieRagModelStore>());
        foreach (var vEngine in TechieRagVersionEngine.Engines)
        {
            aServices.AddSingleton<ILocalStudioEngine>(aProvider => new TechieRagVersionEngine(vEngine, aProvider.GetRequiredService<TechieRagModelStore>(), aProvider.GetService<ITechieRagMemoryFreer>()));
        }

#endif
        aServices.TryAddSingleton(aProvider => new LocalModelLibrary(
            aProvider.GetRequiredService<LocalModelOptions>(),
            () => aProvider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
            aProvider.GetServices<ILocalStudioEngine>().Concat(aProvider.GetServices<ILocalModelClaim>()),
            aProvider.GetServices<ILocalModelContributor>(),
            aProvider.GetRequiredService<IHeavyModelUse>(),
            aProvider.GetService<HuggingFaceKey>() is { } vKey ? vKey.ForAsync : null,
            aProvider.GetServices<ILocalModelStore>(),
            aProvider.GetService<ITechieRagMedia>() is { } vOlder ? vOlder.FoldersInUse : null));
        aServices.TryAddSingleton<IStudioModelLibrary>(aProvider => aProvider.GetRequiredService<LocalModelLibrary>());
        aServices.TryAddSingleton<IStudioGenerationService>(aProvider => new LocalGenerationService(
            aProvider.GetRequiredService<LocalModelLibrary>(),
            aProvider.GetRequiredService<IHeavyModelQueue>(),
            aProvider.GetServices<ILocalStudioEngine>(),
            aProvider.GetRequiredService<IAssetRepository>(),
            aProvider.GetRequiredService<TechieRagStudio>().UserFolder,
            aProvider.GetRequiredService<TechieRagSafety>().RefusalAsync,
            aProvider.GetRequiredService<ILogger<LocalGenerationService>>(),
            aProvider.GetRequiredService<IHeavyModelUse>(),
            aProvider.GetRequiredService<TechieRagSafety>().ShownAsync));
        return aServices;
    }

    private static LocalModelOptions Options(IServiceProvider aProvider)
    {
        var vConfiguration = aProvider.GetRequiredService<IConfiguration>();
        var vRoot = Set(vConfiguration[ModelRootKey]) ?? aProvider.GetRequiredService<ITechieRagMedia>().ModelRoot;
        var vSources = ModelSourceOptions.FromConfiguration(vConfiguration);
        return new LocalModelOptions
        {
            ModelRoot = vRoot, StateFolder = Path.Combine(Set(vConfiguration[LocalStoreOptions.DataFolderKey]) ?? Path.Combine(vRoot, "trstudio"), "studio-models"),
            HuggingFace = vSources.HuggingFaceBaseUrl, Civitai = vSources.CivitaiBaseUrl, UsableBytes = Usable, FreeBytes = Free,
            IsReadOnly = string.Equals(vConfiguration[ReadOnlyKey], "true", StringComparison.OrdinalIgnoreCase),
        };
    }

    private static string? Set(string? aValue) => string.IsNullOrWhiteSpace(aValue) ? null : aValue.Trim();

    /// <summary>What a model may take: the Mac's memory without a fifth, which the system and the app keep.</summary>
    private static long? Usable() => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes is > 0 and var vAll ? (long)(vAll * 0.8) : null;

    private static long? Free(string aFolder)
    {
        try
        {
            var vThere = Path.GetFullPath(aFolder);
            while (!Directory.Exists(vThere) && Path.GetDirectoryName(vThere) is { } vAbove)
            {
                vThere = vAbove;
            }

            return new DriveInfo(vThere).AvailableFreeSpace;
        }
        catch (Exception vUnknown) when (vUnknown is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
