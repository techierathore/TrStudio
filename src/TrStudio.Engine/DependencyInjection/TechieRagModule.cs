using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Infrastructure.Install;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>DI registrations for TechieRag's pictures and shots inside the app (ADR-076, ADR-077, BRD-363 to BRD-372).</summary>
public static class TechieRagModule
{
    /// <summary>Registers one <see cref="ITechieRagMedia"/> for the app and the screens' <see cref="TechieRagStudio"/>.</summary>
    /// <param name="aServices">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddTechieRagModule(this IServiceCollection aServices)
    {
        aServices.TryAddSingleton<ITechieRagKeySource>(aProvider => new SavedHuggingFaceKey(aProvider.GetService<HuggingFaceKey>()));
        aServices.TryAddSingleton<ITechieRagMemoryFreer>(aProvider => new FilmWriterFreer(aProvider.GetService<IFilmWriter>(), aProvider.GetService<IFilmPictures>()));
        aServices.TryAddSingleton<ITechieRagMedia>(aProvider => new TechieRagMedia(
            aProvider.GetRequiredService<ILogger<TechieRagMedia>>(),
            aProvider.GetService<ITechieRagKeySource>(),
            aProvider.GetService<ITechieRagMemoryFreer>()));
        aServices.TryAddSingleton<TechieRagSafety>();
        aServices.TryAddSingleton<TechieRagStudio>();
        return aServices;
    }

    private sealed class SavedHuggingFaceKey(HuggingFaceKey? aKey) : ITechieRagKeySource
    {
        public async Task<string?> GetHuggingFaceKeyAsync() =>
            aKey is null ? null : await aKey.ForAsync("https://huggingface.co/").ConfigureAwait(false);
    }

    /// <summary>
    /// BRD-349, BRD-371: before a shot the text model the film loaded in LM Studio is let go, and so are ComfyUI's models when
    /// ComfyUI is idle (a cartoon's first picture was drawn there just before), so one heavy model is in memory at a time.
    /// </summary>
    private sealed class FilmWriterFreer(IFilmWriter? aWriter, IFilmPictures? aPictures) : ITechieRagMemoryFreer
    {
        public async Task FreeAsync(CancellationToken aCancellationToken)
        {
            if (aWriter is not null)
            {
                await aWriter.FreeAsync(aCancellationToken).ConfigureAwait(false);
            }

            if (aPictures is not null)
            {
                await aPictures.FreeAsync(aCancellationToken).ConfigureAwait(false);
            }
        }
    }
}
