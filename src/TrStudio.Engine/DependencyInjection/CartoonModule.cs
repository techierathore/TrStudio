using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>DI registrations for Films, called Cartoon reels before (phase 5, BRD-334 to BRD-346).</summary>
public static class CartoonModule
{
    /// <summary>Registers the store, the cast, the programs' seam and the maker. The Mac app replaces the file reader with AVFoundation's.</summary>
    /// <param name="aServices">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddCartoonModule(this IServiceCollection aServices)
    {
        aServices.TryAddSingleton<ICartoonRepository, CartoonRepository>();
        aServices.TryAddSingleton<ICartoonMedia, FfmpegCartoonMedia>();
        aServices.TryAddSingleton<ICartoonStudio, LocalCartoonStudio>();
        // The realistic look of a real person (BRD-379): one rule for Characters, Films and Episodes.
        aServices.TryAddSingleton<CharacterLikenessRule>();
        aServices.TryAddSingleton<CharacterLikenessService>();
        aServices.TryAddSingleton<CartoonCast>();
        // This Mac's own engines (BRD-384). Its model library, generation and voice services come from their own modules; without them it says so.
        aServices.TryAddSingleton<LocalFilmStudio>();
        aServices.TryAddSingleton<CartoonMaker>();
        aServices.TryAddSingleton<FinishedFilms>();
        aServices.TryAddSingleton<FilmHttp>();
        aServices.TryAddSingleton<IFilmWriter, FilmWriter>();
        aServices.TryAddSingleton<IFilmPictures, FilmPictures>();
        aServices.TryAddSingleton(aProvider => new FilmPlanner(
            aProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(),
            aProvider.GetRequiredService<IFilmWriter>(), aProvider.GetRequiredService<IFilmPictures>(),
            aProvider.GetRequiredService<TrStudio.Engine.Infrastructure.Data.IAppSettingStore>()));
        aServices.AddSingleton<IHostedService>(aProvider => aProvider.GetRequiredService<CartoonMaker>());
        return aServices;
    }
}
