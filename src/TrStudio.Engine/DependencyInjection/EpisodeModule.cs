using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>DI registrations for Make episode (BRD-259 to BRD-268): the store, the service, the joiner and the in-app runner.</summary>
public static class EpisodeModule
{
    /// <summary>Registers the episode store, service, joiner and background runner. The Mac app replaces the joiner with AVFoundation's.</summary>
    /// <param name="aServices">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddEpisodeModule(this IServiceCollection aServices)
    {
        aServices.TryAddSingleton<IDbConnectionFactory, DbConnectionFactory>();
        aServices.TryAddSingleton<IEpisodeRepository, EpisodeRepository>();
        aServices.TryAddSingleton<IEpisodeComposer, FfmpegEpisodeComposer>();
        aServices.TryAddSingleton<ILocalMemoryProbe, ComfyMemoryProbe>();
        aServices.TryAddSingleton<IAppSettingStore, AppSettingStore>();
        // Makes the talking and silent shots of Episodes and Cartoon reels in ComfyUI.
        aServices.TryAddSingleton<FilmClips>();
        aServices.TryAddSingleton<LocalEpisodeMaker>();
        aServices.TryAddSingleton<EpisodeMusicMaker>();
        aServices.TryAddSingleton<EpisodeRunner>();
        aServices.AddSingleton<IHostedService>(aProvider => aProvider.GetRequiredService<EpisodeRunner>());
        aServices.TryAddSingleton<EpisodeService>();
        return aServices;
    }
}
