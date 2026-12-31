using System.Text.Json;
using TrStudio.Engine.Domain.Media;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>What came of adding a finished film.</summary>
public enum FinishedFilmResult
{
    /// <summary>It is in Your cartoons.</summary>
    Added,

    /// <summary>A cartoon of that title is there already; nothing was changed.</summary>
    AlreadyThere,

    /// <summary>The title or the file cannot be used; nothing was changed.</summary>
    NotUsable
}

/// <summary>
/// A film edited outside TrStudio, added to Cartoon reels with its title (BRD-347, BRD-348): the file is copied into the library byte for
/// byte, opened and measured there, and its poster picture is made. It is a <see cref="CartoonReel"/> that is ready and has no scenes.
/// The window and the <c>--add-cartoon</c> command both come here.
/// </summary>
public sealed class FinishedFilms
{
    /// <summary>What Gallery shows where a made clip names its model.</summary>
    public const string ModelId = "Made outside TrStudio";

    /// <summary>The longest title.</summary>
    public const int MaxTitle = 200;

    private readonly ICartoonRepository objRepository;
    private readonly ICartoonMedia objMedia;
    private readonly IAssetThumbnailService objPosters;
    private readonly IAssetRepository objAssets;
    private readonly IAssetStorage objStorage;

    /// <summary>Initialises the service.</summary>
    public FinishedFilms(ICartoonRepository aRepository, ICartoonMedia aMedia, IAssetThumbnailService aPosters, IAssetRepository aAssets, IAssetStorage aStorage)
    {
        objRepository = aRepository;
        objMedia = aMedia;
        objPosters = aPosters;
        objAssets = aAssets;
        objStorage = aStorage;
    }

    /// <summary>What is wrong with the title or the file's name, or null.</summary>
    /// <param name="aTitle">The title.</param>
    /// <param name="aFileName">The file's name.</param>
    /// <returns>One plain line, or null.</returns>
    public static string? Problem(string? aTitle, string? aFileName)
        => string.IsNullOrWhiteSpace(aTitle) ? "Type the video's title first."
            : aTitle.Trim().Length > MaxTitle ? $"The title is too long ({MaxTitle} letters at most)."
            : !string.Equals(Path.GetExtension(aFileName), ".mp4", StringComparison.OrdinalIgnoreCase) ? "The finished video must be an MP4 file."
            : null;

    /// <summary>Adds a film.</summary>
    /// <param name="aTitle">Its title.</param>
    /// <param name="aFileName">The name of the file it comes from.</param>
    /// <param name="aContent">The file's content.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>What came of it, the kept cartoon when it was added, and one plain line when it was not.</returns>
    public async Task<(FinishedFilmResult Result, CartoonReelView? Reel, string Message)> AddAsync(string? aTitle, string aFileName, Stream aContent, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (Problem(aTitle, aFileName) is { } vProblem)
        {
            return (FinishedFilmResult.NotUsable, null, vProblem);
        }

        var vTitle = aTitle!.Trim();
        if ((await objRepository.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Any(aReel => string.Equals(aReel.Title.Trim(), vTitle, StringComparison.OrdinalIgnoreCase)))
        {
            return (FinishedFilmResult.AlreadyThere, null, $"A cartoon called {vTitle} is already in Your cartoons. Nothing was changed. Give this one another title.");
        }

        var vReelId = Guid.NewGuid();
        var vAssetId = Guid.NewGuid();
        var vStored = await objStorage.SaveAsync(CartoonMaker.Relative(aUserId, vReelId, $"{vAssetId:N}.mp4"), aContent, aCancellationToken).ConfigureAwait(false);
        var vKept = false;
        try
        {
            var vFacts = await objMedia.MeasureAsync(vStored, aCancellationToken).ConfigureAwait(false);
            if (!vFacts.Ok || vFacts.Width == 0 || vFacts.Seconds <= 0 || await objPosters.GetAsync(vStored, "video", aCancellationToken).ConfigureAwait(false) is null)
            {
                return (FinishedFilmResult.NotUsable, null, $"{aFileName} cannot be opened as a video on this computer. Nothing was added.");
            }

            var vNow = DateTime.UtcNow;
            await objAssets.InsertAsync(new GeneratedAsset
            {
                AssetId = vAssetId,
                JobId = Guid.Empty,
                UserId = aUserId,
                Kind = "video",
                StoragePath = vStored,
                Width = vFacts.Width,
                Height = vFacts.Height,
                ModelId = ModelId,
                ParamsJson = JsonSerializer.Serialize(new { cartoonReelId = vReelId, title = vTitle }),
                ProvenanceJson = JsonSerializer.Serialize(new { Generator = ModelId, Source = aFileName, DurationSeconds = vFacts.Seconds, CreatedUtc = vNow }),
                CreatedUtc = vNow
            }, aCancellationToken).ConfigureAwait(false);
            var vReel = new CartoonReel
            {
                CartoonReelId = vReelId,
                UserId = aUserId,
                // No story's fingerprint looks like this, so Make cartoon never goes on with a film.
                StoryKey = "film:" + vReelId.ToString("N"),
                Title = vTitle,
                FileName = aFileName,
                State = CartoonStates.Ready,
                ResultAssetId = vAssetId,
                OutputPath = vStored,
                DurationSeconds = vFacts.Seconds,
                CreatedUtc = vNow,
                UpdatedUtc = vNow
            };
            await objRepository.InsertAsync(vReel, aCancellationToken).ConfigureAwait(false);
            vKept = true;
            return (FinishedFilmResult.Added, CartoonMaker.View(vReel), string.Empty);
        }
        finally
        {
            if (!vKept)
            {
                objStorage.TryDelete(vStored);
                objStorage.TryDelete(vStored + ".thumb.jpg");
            }
        }
    }
}
