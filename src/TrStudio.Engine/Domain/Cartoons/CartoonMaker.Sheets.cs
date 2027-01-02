using System.Collections.Concurrent;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>Make the sheets first: the film draws its sheets and waits for the person's look, and goes on only with exactly the approved ones.</summary>
public sealed partial class CartoonMaker
{
    /// <summary>Said while the film waits for the look at its sheets.</summary>
    public const string SheetsReadyLine = "The sheets are ready. Look at each one. Then press Use these sheets and make the film.";

    private const string cNoFilm = "That film was not found.";

    // The films whose button Make the sheets first was pressed just now: they stop at the sheets also when those were approved before.
    private readonly ConcurrentDictionary<Guid, bool> objLook = new();
    // The sheet to draw again, by film.
    private readonly ConcurrentDictionary<Guid, FilmSheetRetake> objSheetAgain = new();

    /// <summary>Use these sheets and make the film: approves exactly the versions the person looked at, then goes on.</summary>
    /// <param name="aReelId">The film.</param>
    /// <param name="aApproval">What was looked at.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The film being made, or one plain line.</returns>
    public async Task<CartoonAnswer> UseSheetsAsync(Guid aReelId, FilmSheetApproval aApproval, string aUserId, CancellationToken aStop = default)
    {
        if (objFilm is null || await objRepository.GetAsync(aReelId, aUserId, aStop).ConfigureAwait(false) is not { StoryJson.Length: > 0 } vReel)
        {
            return new CartoonAnswer(null, cNoFilm);
        }

        if (IsBusy(aReelId) || vReel.State == CartoonStates.Ready || Story(vReel) is not { ReviewSheets: true } vStory)
        {
            return new CartoonAnswer(null, "This film does not wait for your look.");
        }

        return await objFilm.ApproveAsync(aUserId, aReelId, aApproval, aStop).ConfigureAwait(false) is { } vNot ? new CartoonAnswer(null, vNot)
            : await MakeAsync(new FilmMakeRequest
            {
                Film = aReelId, Title = vReel.Title, Text = vReel.SourceText, FileName = vReel.FileName, Cartoon = IsCartoon(vReel), MadeOn = vStory.MadeOn, Cast = vStory.Cast, FromChat = vStory.FromChat,
            }, aUserId, aStop).ConfigureAwait(false);
    }

    /// <summary>Make this sheet again: draws one sheet, or one view of it, and waits for the look again.</summary>
    /// <param name="aReelId">The film.</param>
    /// <param name="aRetake">The sheet.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The film, or one plain line.</returns>
    public async Task<CartoonAnswer> SheetAgainAsync(Guid aReelId, FilmSheetRetake aRetake, string aUserId, CancellationToken aStop = default)
    {
        if (objFilm is null || await objRepository.GetAsync(aReelId, aUserId, aStop).ConfigureAwait(false) is not { StoryJson.Length: > 0 } vReel)
        {
            return new CartoonAnswer(null, cNoFilm);
        }

        if (IsBusy(aReelId) || vReel.State != CartoonStates.SheetsReady)
        {
            return new CartoonAnswer(null, "The sheets are made again only while the film waits for your look.");
        }

        if (await objFilm.RetakeProblemAsync(aUserId, aReelId, aRetake, aStop).ConfigureAwait(false) is { } vNot)
        {
            return new CartoonAnswer(null, vNot);
        }

        var vStory = Story(vReel);
        var vAsked = new FilmMakeRequest { MadeOn = vStory.MadeOn }.Settled();
        LocalFilmModels? vModels = null;
        Guid? vRented = null;
        string? vNotNow;
        if (vAsked.OnThisMac)
        {
            (vModels, vNotNow) = await LocalReadyAsync(vStory, IsCartoon(vReel), aUserId, aStop, aReelId: aReelId).ConfigureAwait(false);
        }
        else
        {
            (vRented, vNotNow) = await OtherWayReadyAsync(vAsked, vStory, IsCartoon(vReel), aStop).ConfigureAwait(false);
        }

        if (vNotNow is not null)
        {
            return new CartoonAnswer(null, vNotNow);
        }

        // Taken back at the press, so closing TrStudio while it draws cannot let the old sheet through.
        await objFilm.TakeBackAsync(aUserId, aReelId, aRetake.Sheet, aStop).ConfigureAwait(false);
        objSheetAgain[aReelId] = aRetake;
        objOnTechieRag[aReelId] = vAsked.TechieRag == true;
        Remember(aReelId, vModels);
        await BeginAsync(vReel, Scenes(vReel), "Drawing the sheet again", vRented).ConfigureAwait(false);
        return new CartoonAnswer(View(vReel), string.Empty);
    }

    /// <summary>Draws the sheets of a film that asks for a look, before its first voice. Gives true when the film has to wait for the approval.</summary>
    private async Task<bool> WaitsForLookAsync(CartoonReel aReel, CartoonStory aStory, List<CartoonSceneState> aScenes, IReadOnlyDictionary<string, CartoonPerson> aCast, LocalFilmRun? aLocal, CancellationToken aStop)
    {
        if (!aStory.ReviewSheets)
        {
            return false;
        }

        objLook.TryRemove(aReel.CartoonReelId, out var vLooks);
        objSheetAgain.TryRemove(aReel.CartoonReelId, out var vRetake);
        if (objFilm is null)
        {
            throw new InvalidOperationException("The sheets cannot be made in this build.");
        }

        await SaveAsync(aReel, aScenes, vRetake is null ? "Drawing the sheets" : "Drawing the sheet again").ConfigureAwait(false);
        await objFilm.PrepareAsync(aReel.UserId, aReel.CartoonReelId, aStory, IsCartoon(aReel), aCast, aStop, aLocal, vRetake).ConfigureAwait(false);
        if (!vLooks && await objFilm.ApprovedAsync(aReel.UserId, aReel.CartoonReelId, aStop).ConfigureAwait(false))
        {
            return false;
        }

        aReel.State = CartoonStates.SheetsReady;
        await SaveAsync(aReel, aScenes, SheetsReadyLine).ConfigureAwait(false);
        return true;
    }
}
