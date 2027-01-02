using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Compare;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>DI registrations for Compare pictures and Compare video (REQ-FN-132, REQ-FN-133) and for comparing two versions (REQ-UI-217).</summary>
public static class CompareModule
{
    /// <summary>Registers the comparison store, the price source and the service.</summary>
    /// <param name="aServices">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddCompareModule(this IServiceCollection aServices)
    {
        aServices.TryAddSingleton<IDbConnectionFactory, DbConnectionFactory>();
        aServices.TryAddSingleton<ComparisonStore>();
        aServices.TryAddSingleton<IComparisonPriceSource, ComparisonPriceSource>();
        aServices.TryAddSingleton<ModelComparisonService>();
        // BRD-383: the local studio's parts come from another module; while they are not in the app the service says so instead of failing.
        aServices.TryAddSingleton(aProvider => new LocalComparisonService(
            aProvider.GetRequiredService<ComparisonStore>(), aProvider.GetRequiredService<IAssetRepository>(), aProvider.GetRequiredService<IGenerationLogRepository>(),
            aProvider.GetService<IStudioModelLibrary>(), aProvider.GetService<IStudioGenerationService>(), aProvider.GetService<IHeavyModelQueue>(), aProvider.GetService<ILogger<LocalComparisonService>>()));
        // REQ-FN-136: the one place that deletes rows and files together.
        aServices.TryAddSingleton<TrStudio.Engine.Domain.Library.LibraryDeletionService>();
        return aServices;
    }
}
