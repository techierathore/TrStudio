using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Rag;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// Films (phase 5, BRD-334 to BRD-346, BRD-376): a story goes in and the finished film comes out, with nothing to approve on the way.
/// The story's scenes are made exactly as written, one clip for each; every line is spoken and checked before the first scene; each clip is
/// heard and checked; the film is joined, opened and measured. Progress is saved after every line and scene, so a closed app goes on.
/// Everything runs on the default local computer of Hardware and Setup and nothing goes to a paid service, unless the creator picks the
/// rented computer: then each shot's clip is made there by MiniMax H3 from a first picture drawn here (BRD-356).
/// With This Mac chosen (BRD-384) TrStudio's own engines make every part and no other program is asked: <see cref="LocalFilmStudio"/>.
/// </summary>
public sealed partial class CartoonMaker : IHostedService, IAsyncDisposable
{
    /// <summary>How many times a line is spoken, and a clip is made, before it counts as failed.</summary>
    public const int Tries = 4;

    /// <summary>How many times a paid shot is tried when the settings file says nothing (BRD-358).</summary>
    public const int RentedTries = 2;

    /// <summary>The one line shown when every first picture is drawn and kept before the rented computer is started (Jarvis, 23 Dec 2026).</summary>
    public const string PicturesReadyLine = "Every first picture is ready ({0} of {0}), drawn on this Mac. Now open RunPod & Ops and press Start (then Install video models if the files are not there), and press Make film again: the rented computer makes only the shots.";

    // Shots on the rented computer, and none with MiniMax H3 runs yet: only the first pictures are drawn, before any money is spent.
    private static readonly Guid PicturesOnly = Guid.Empty;

    private static readonly long[] cVoiceSeeds = { 1234, 77, 5, 2024 };
    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);

    private readonly ICartoonRepository objRepository;
    private readonly CartoonCast objCast;
    private readonly FilmPlanner? objFilm;
    private readonly RentedClips? objRented;
    private readonly ITechieRagMedia? objTechieRag;
    // The cartoons whose talking scenes go to TechieRag (BRD-369), by reel.
    private readonly ConcurrentDictionary<Guid, bool> objOnTechieRag = new();
    private readonly ICartoonStudio objStudio;
    private readonly ICartoonMedia objMedia;
    private readonly IEpisodeComposer objComposer;
    private readonly ITextModelSource objTextModel;
    private readonly IComfyServerResolver objServers;
    private readonly IAssetRepository objAssets;
    private readonly IAssetStorage objStorage;
    private readonly IConfiguration objConfiguration;
    private readonly ILogger<CartoonMaker> objLogger;
    private readonly ConcurrentDictionary<Guid, Task> objRunning = new();
    private readonly SemaphoreSlim objOneAtATime = new(1, 1);
    private readonly TechieRagSafety? objSafety;
    private readonly LocalFilmStudio? objLocal;
    // Only the button Write scenes asks it (REQ-FN-203); making a film never does.
    private readonly IChatStudio? objChat;
    // The versions picked by the check of a film on this Mac's own engines, by reel; a film without an entry is made the ways from before.
    private readonly ConcurrentDictionary<Guid, LocalFilmModels> objLocalModels = new();
    private readonly CancellationTokenSource objStopping = new();

    /// <summary>Initialises the maker.</summary>
    public CartoonMaker(ICartoonRepository aRepository, CartoonCast aCast, ICartoonStudio aStudio, ICartoonMedia aMedia, IEpisodeComposer aComposer, ITextModelSource aTextModel,
        IComfyServerResolver aServers, IAssetRepository aAssets, IAssetStorage aStorage, IConfiguration aConfiguration, ILogger<CartoonMaker> aLogger,
        FilmPlanner? aFilm = null, RentedClips? aRented = null, ITechieRagMedia? aTechieRag = null, TechieRagSafety? aSafety = null,
        LocalFilmStudio? aLocal = null, IChatStudio? aChat = null)
    {
        objChat = aChat;
        objLocal = aLocal;
        objTechieRag = aTechieRag;
        objSafety = aSafety;
        objFilm = aFilm;
        objRented = aRented;
        objRepository = aRepository;
        objCast = aCast;
        objStudio = aStudio;
        objMedia = aMedia;
        objComposer = aComposer;
        objTextModel = aTextModel;
        objServers = aServers;
        objAssets = aAssets;
        objStorage = aStorage;
        objConfiguration = aConfiguration;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken aCancellationToken)
        => objRepository.StopUnfinishedAsync("Stopped when TrStudio was closed. Press Make film to go on from the last finished scene.", aCancellationToken);

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken aCancellationToken)
    {
        await objStopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await IdleAsync().WaitAsync(TimeSpan.FromSeconds(5), aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Closing: the cartoon is marked stopped at the next start and goes on from its last finished scene.
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None).ConfigureAwait(false);

    /// <summary>Waits until nothing is being made (tests and closing).</summary>
    /// <returns>A task.</returns>
    public Task IdleAsync() => Task.WhenAll(objRunning.Values);

    /// <summary>The user's cartoons, newest first.</summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The cartoons.</returns>
    public async Task<IReadOnlyList<CartoonReelView>> ListAsync(string aUserId, CancellationToken aCancellationToken = default)
        => (await objRepository.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Select(View).ToList();

    /// <summary>Make film: starts the story, or goes on with it when the same story is not finished yet.</summary>
    /// <param name="aRequest">The story.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The cartoon being made, or one plain line when nothing was started.</returns>
    public Task<CartoonAnswer> MakeAsync(CartoonMakeRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
        => MakeAsync(new FilmMakeRequest { Title = aRequest.Title, Text = aRequest.Text, FileName = aRequest.FileName, Cartoon = aRequest.Cartoon, Rented = aRequest.Rented, TechieRag = aRequest.TechieRag }, aUserId, aCancellationToken);

    /// <summary>Make film: starts the story on the chosen computer, or goes on with it when the same story is not finished yet.</summary>
    /// <param name="aRequest">The story, the look, what it is made on and the picked cast.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The film being made, or one plain line when nothing was started.</returns>
    public async Task<CartoonAnswer> MakeAsync(FilmMakeRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        aRequest = aRequest.Settled();
        var vText = (aRequest.Text ?? string.Empty).Trim();
        var vCartoon = aRequest.Cartoon ?? (objFilm is null || (await objFilm.SettingsAsync(aCancellationToken)).Cartoon);
        var vKey = (vCartoon ? "" : "live:") + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(vText)));
        var vReel = (await objRepository.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).FirstOrDefault(aItem => aItem.StoryKey == vKey && aItem.State != CartoonStates.Ready && (aRequest.Film is null || aItem.CartoonReelId == aRequest.Film));
        if (vReel is not null && IsBusy(vReel.CartoonReelId))
        {
            return new CartoonAnswer(View(vReel), string.Empty);
        }

        CartoonStory? vStory;
        if (vReel is { StoryJson.Length: > 0 })
        {
            vStory = Story(vReel);
        }
        else
        {
            var vRead = CartoonStoryReader.Read(vText, aRequest.FileName);
            if (vRead.Problem is { } vProblem)
            {
                return new CartoonAnswer(null, vProblem);
            }

            vStory = vRead.Story?.Named(vCartoon);
            if (vStory is null && (aRequest.OnThisMac || aRequest.FromChat is not null || aRequest.ReviewSheets))
            {
                // Words out of a chat go to the model the user picks for them, never on their own to the one in the settings.
                return new CartoonAnswer(null, FilmMakeRequest.NeedsScenes);
            }

            if (vStory is null && (await objTextModel.GetChosenLocalAsync(aCancellationToken).ConfigureAwait(false)).Problem is { Length: > 0 } vNoModel)
            {
                return new CartoonAnswer(null, vNoModel);
            }
        }

        if (vStory is not null && aRequest.MadeOn is not null)
        {
            vStory.MadeOn = aRequest.MadeOn;
            vStory.Cast = aRequest.Cast is null ? vStory.Cast : new Dictionary<string, Guid>(aRequest.Cast, StringComparer.OrdinalIgnoreCase);
        }

        if (vStory is not null && aRequest.FromChat is not null)
        {
            vStory.FromChat = aRequest.FromChat;
        }

        if (vStory is not null && aRequest.ReviewSheets)
        {
            vStory.ReviewSheets = true;
        }

        if (aRequest.Rented == true && (aRequest.FromChat ?? vStory?.FromChat) is not null)
        {
            return new CartoonAnswer(null, FilmFromChat.OnlyHere);
        }

        LocalFilmModels? vLocalModels = null;
        if (aRequest.OnThisMac)
        {
            // BRD-384: nothing of ComfyUI, LM Studio or a rented computer is asked below for this way.
            var (vModels, vNotNow) = await LocalReadyAsync(vStory!, vCartoon, aUserId, aCancellationToken, aReelId: vReel?.CartoonReelId).ConfigureAwait(false);
            if (vNotNow is not null)
            {
                return new CartoonAnswer(null, vNotNow);
            }

            vLocalModels = vModels;
        }

        if (vCartoon && !aRequest.OnThisMac && vStory is not null && (await objCast.FindAsync(vStory, aUserId, aCancellationToken).ConfigureAwait(false)).Problem is { Length: > 0 } vMissing)
        {
            return new CartoonAnswer(null, vMissing);
        }

        Guid? vRented = null;
        if (vLocalModels is null)
        {
            (vRented, var vNotReady) = await OtherWayReadyAsync(aRequest, vStory, vCartoon, aCancellationToken).ConfigureAwait(false);
            if (vNotReady is not null)
            {
                return new CartoonAnswer(null, vNotReady);
            }
        }

        if (!objComposer.IsAvailable)
        {
            return new CartoonAnswer(null, "The scenes cannot be joined into a video on this computer.");
        }

        var vTitle = (aRequest.Title ?? string.Empty).Trim();
        if (vReel is null)
        {
            vReel = new CartoonReel
            {
                CartoonReelId = Guid.NewGuid(),
                UserId = aUserId,
                StoryKey = vKey,
                Title = vTitle.Length > 0 ? vTitle : vStory?.Title ?? CartoonStory.NoTitle(vCartoon),
                SourceText = vText,
                FileName = (aRequest.FileName ?? string.Empty).Trim(),
                CreatedUtc = DateTime.UtcNow,
                UpdatedUtc = DateTime.UtcNow
            };
            if (vStory is not null)
            {
                SetStory(vReel, vStory);
            }

            await objRepository.InsertAsync(vReel, aCancellationToken).ConfigureAwait(false);
        }
        else
        {
            vReel.Title = vTitle.Length > 0 ? vTitle : vReel.Title;
            vReel.StoryJson = vStory is null ? vReel.StoryJson : JsonSerializer.Serialize(vStory, cJson);
        }

        // What failed is tried again with new seeds; what is done stays.
        var vScenes = Scenes(vReel);
        foreach (var vScene in vScenes.Where(aScene => aScene.State != CartoonStates.Done))
        {
            vScene.Round += vScene.State == CartoonStates.Failed ? 1 : 0;
            vScene.State = CartoonStates.Waiting;
            vScene.Note = string.Empty;
        }

        objLook[vReel.CartoonReelId] = aRequest.ReviewSheets;
        objOnTechieRag[vReel.CartoonReelId] = aRequest.TechieRag == true && aRequest.Rented != true;
        Remember(vReel.CartoonReelId, vLocalModels);
        await BeginAsync(vReel, vScenes, "Starting", vRented).ConfigureAwait(false);
        return new CartoonAnswer(View(vReel), string.Empty);
    }

    /// <summary>Makes only one scene again after the person said what is wrong in it; the old video stays until the new one is ready (BRD-344).</summary>
    /// <param name="aReelId">The cartoon.</param>
    /// <param name="aNumber">The scene.</param>
    /// <param name="aWrong">What is wrong.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <param name="aRented">Whether the scene's shot is made on the rented computer.</param>
    /// <returns>The cartoon, or one plain line.</returns>
    /// <param name="aTechieRag">Whether a talking scene's shot is made by TechieRag.</param>
    /// <param name="aMadeOn">What makes the scene, one of <see cref="FilmMadeOn"/>; null keeps to the two flags.</param>
    public async Task<CartoonAnswer> AgainAsync(Guid aReelId, int aNumber, string? aWrong, string aUserId, CancellationToken aCancellationToken = default, bool aRented = false, bool aTechieRag = false, string? aMadeOn = null)
    {
        var vAsked = new FilmMakeRequest { Rented = aRented, TechieRag = aTechieRag, MadeOn = aMadeOn }.Settled();
        var vReel = await objRepository.GetAsync(aReelId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vScenes = vReel is null ? new List<CartoonSceneState>() : Scenes(vReel);
        var vScene = vScenes.FirstOrDefault(aScene => aScene.Number == aNumber);
        if (vReel is null || vScene is null)
        {
            return new CartoonAnswer(null, "That scene was not found.");
        }

        if (string.IsNullOrWhiteSpace(aWrong))
        {
            return new CartoonAnswer(null, $"Say what is wrong in scene {aNumber} first.");
        }

        if (IsBusy(aReelId))
        {
            return new CartoonAnswer(null, "This film is being made now. Wait until it is finished.");
        }

        var vStory = Story(vReel);
        if (vAsked.Rented == true && vStory.FromChat is not null)
        {
            return new CartoonAnswer(null, FilmFromChat.OnlyHere);
        }

        LocalFilmModels? vLocalModels = null;
        Guid? vRented = null;
        if (vAsked.OnThisMac)
        {
            (vLocalModels, var vNotNow) = await LocalReadyAsync(vStory, IsCartoon(vReel), aUserId, aCancellationToken, aReelId: aReelId).ConfigureAwait(false);
            if (vNotNow is not null)
            {
                return new CartoonAnswer(null, vNotNow);
            }
        }
        else
        {
            (vRented, var vNotReady) = await OtherWayReadyAsync(vAsked, vStory, IsCartoon(vReel), aCancellationToken, aNumber).ConfigureAwait(false);
            if (vNotReady is not null)
            {
                return new CartoonAnswer(null, vNotReady);
            }
        }

        if (vAsked.MadeOn is not null)
        {
            vStory.MadeOn = vAsked.MadeOn;
            vReel.StoryJson = JsonSerializer.Serialize(vStory, cJson);
        }

        vScene.Wrong.Add(aWrong.Trim());
        // What is wrong may be in the first picture too, so it is drawn again.
        vScene.FirstPicture = null;
        vScene.Round++;
        vScene.Again = true;
        vScene.State = CartoonStates.Waiting;
        vScene.Note = string.Empty;
        objOnTechieRag[vReel.CartoonReelId] = vAsked.TechieRag == true && vAsked.Rented != true;
        Remember(vReel.CartoonReelId, vLocalModels);
        await BeginAsync(vReel, vScenes, $"Making scene {aNumber} again", vRented).ConfigureAwait(false);
        return new CartoonAnswer(View(vReel), string.Empty);
    }

    /// <summary>What the film's look, cast and engines would give before it starts: the four steps and what is missing. It starts nothing.</summary>
    /// <param name="aRequest">The story, the look, what it is made on and the picked cast.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plan.</returns>
    public async Task<FilmPlanView> PlanAsync(FilmMakeRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        aRequest = aRequest.Settled();
        var vCartoon = aRequest.Cartoon ?? (objFilm is null || (await objFilm.SettingsAsync(aCancellationToken).ConfigureAwait(false)).Cartoon);
        var vText = (aRequest.Text ?? string.Empty).Trim();
        if (vText.Length == 0)
        {
            return FilmSteps.Empty(vCartoon);
        }

        var vRead = CartoonStoryReader.Read(vText, aRequest.FileName);
        if (vRead.Story is not { } vStory)
        {
            return FilmSteps.Unread(vCartoon, vRead.Problem ?? string.Empty) with { Plain = vRead.IsPlainText };
        }

        vStory.Cast = new Dictionary<string, Guid>(aRequest.Cast ?? [], StringComparer.OrdinalIgnoreCase);
        var (vModels, vMissing) = aRequest.OnThisMac ? await LocalReadyAsync(vStory, vCartoon, aUserId, aCancellationToken, false).ConfigureAwait(false) : (null, null);
        return FilmSteps.Planned(vStory, vCartoon, vMissing ?? string.Empty) with { Parts = FilmSteps.Parts(vStory, vModels) };
    }

    /// <summary>The four steps of a film as they are now, planned and done.</summary>
    /// <param name="aReelId">The film.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The steps; null when the film is not this user's.</returns>
    public async Task<FilmPlanView?> StepsAsync(Guid aReelId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (await objRepository.GetAsync(aReelId, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vReel)
        {
            return null;
        }

        if (vReel.StoryJson.Length == 0)
        {
            return FilmSteps.Unread(IsCartoon(vReel), string.Empty);
        }

        var vPlan = objFilm is null ? null : await objFilm.OpenAsync(FilmPlanner.Key(aUserId, aReelId), aCancellationToken).ConfigureAwait(false);
        return FilmSteps.Of(Story(vReel), IsCartoon(vReel), vPlan, Scenes(vReel), vReel.State == CartoonStates.Ready, vReel.DurationSeconds);
    }

    private void Remember(Guid aReelId, LocalFilmModels? aModels)
    {
        if (aModels is null)
        {
            objLocalModels.TryRemove(aReelId, out _);
        }
        else
        {
            objLocalModels[aReelId] = aModels;
        }
    }

    /// <summary>Whether this Mac's own engines can make the film with this cast: the versions, or everything that is missing.</summary>
    private async Task<(LocalFilmModels? Models, string? Problem)> LocalReadyAsync(CartoonStory aStory, bool aCartoon, string aUserId, CancellationToken aStop, bool aStart = true, Guid? aReelId = null)
    {
        if (objLocal is null || objFilm is null)
        {
            return (null, "TrStudio's own film engines are not in this build. Choose another computer under Made on; nothing was started.");
        }

        var (vCast, vNoCast) = aCartoon
            ? await objCast.FindAsync(aStory, aUserId, aStop, false).ConfigureAwait(false)
            : await objCast.FindRealisticAsync(aStory, aUserId, aStop).ConfigureAwait(false);
        if (vNoCast.Length > 0)
        {
            return (null, vNoCast);
        }

        if (!aCartoon && aReelId is { } vReelId && await objFilm.BegunWithOthersAsync(aUserId, vReelId, vCast, aStop).ConfigureAwait(false) is { } vOthers)
        {
            return (null, $"{vOthers} To do that, change a word in the story.");
        }

        var vCheck = await objLocal.CheckAsync(FilmSteps.Needs(aStory), aUserId, aStart, aStop).ConfigureAwait(false);
        return vCheck.Ready ? (vCheck.Models, null) : (null, vCheck.Missing);
    }

    /// <summary>The checks of the ways from before: TechieRag, ComfyUI and the rented computer. Gives back the rented computer, or one plain line.</summary>
    private async Task<(Guid? Rented, string? Problem)> OtherWayReadyAsync(FilmMakeRequest aRequest, CartoonStory? aStory, bool aCartoon, CancellationToken aStop, int? aOnlyScene = null)
    {
        if (aRequest.TechieRag == true && aRequest.Rented != true && TechieRagProblem() is { } vNoTechieRag)
        {
            return (null, vNoTechieRag);
        }

        var (vRented, vNoRented) = await RentedServerAsync(aRequest.Rented == true, aStop).ConfigureAwait(false);
        if (vNoRented is RentedClips.NoComputer or RentedClips.NoModels)
        {
            vRented = PicturesOnly;
        }
        else if (vNoRented is not null)
        {
            return (null, vNoRented);
        }

        var (vServer, vServerProblem) = await ServerAsync(aStory?.FromChat is not null, aStop).ConfigureAwait(false);
        if (vServerProblem is not null)
        {
            return (null, vServerProblem);
        }

        using (ComfyServerScope.Enter(vServer))
        {
            if (aStory?.FromChat is not null && NotHere() is { } vNotHere)
            {
                return (null, vNotHere);
            }

            // BRD-369: with TechieRag the talking scenes are not made on ComfyUI, so its moving-shot files are asked for only when a silent scene is made there.
            var vMade = aStory?.Scenes.Where(aScene => aOnlyScene is null || aScene.Number == aOnlyScene).ToList();
            var vComfyMoves = vRented is null && !(aRequest.TechieRag == true && vMade is not null && vMade.All(aScene => aScene.Lines.Count > 0));
            return (vRented, await objStudio.CheckAsync(aStory is null || aStory.Scenes.Any(aScene => aScene.Lines.Count > 0), aCartoon, vComfyMoves, aStop).ConfigureAwait(false));
        }
    }

    /// <summary>Why TechieRag cannot make the talking scenes on this Mac, in one plain line; null when it can (BRD-370).</summary>
    private string? TechieRagProblem() =>
        objTechieRag is null ? "TechieRag cannot be used in this build."
        : objTechieRag.CheckOnDisk(TechieRagModel.TalkingShot) is { } vMissing ? $"TechieRag's talking-shot model is not ready: {vMissing} Press Download on it in Model Library first."
        : null;

    private bool IsBusy(Guid aReelId) => objRunning.TryGetValue(aReelId, out var vTask) && !vTask.IsCompleted;

    /// <summary>The rented computer's id when it was picked and can make the shots; both null for this Mac.</summary>
    private async Task<(Guid? Server, string? Problem)> RentedServerAsync(bool aRented, CancellationToken aStop)
    {
        if (!aRented)
        {
            return (null, null);
        }

        if (objRented is null)
        {
            return (null, "The rented computer cannot be used in this build.");
        }

        var (vComputer, vProblem) = await objRented.FindForCartoonAsync(aStop).ConfigureAwait(false);
        return (vComputer?.ServerId, vProblem);
    }

    private async Task BeginAsync(CartoonReel aReel, List<CartoonSceneState> aScenes, string aMessage, Guid? aRented)
    {
        aReel.State = CartoonStates.Making;
        await SaveAsync(aReel, aScenes, aMessage).ConfigureAwait(false);
        // The work gets its own copy, so what the screen was answered does not change under it.
        var vWork = (await objRepository.GetAsync(aReel.CartoonReelId, aReel.UserId).ConfigureAwait(false))!;
        objRunning[aReel.CartoonReelId] = Task.Run(() => RunAsync(vWork, aRented, objStopping.Token));
    }

    private async Task<(ComfyServerContext? Server, string? Problem)> ServerAsync(bool aFromChat, CancellationToken aCancellationToken)
    {
        var vServer = await objServers.ResolveAsync(null, aCancellationToken).ConfigureAwait(false);
        // The film is made on this Mac whatever computer is the default; a rented one costs money and is never used here. A story from a chat goes to no
        // computer on the internet at all.
        return (vServer is { IsRunPod: true } || (aFromChat && vServer is { IsOwn: false }) ? null : vServer, null);
    }

    /// <summary>Why a story from a chat cannot be filmed just now: one of the programs it would be given to, at its address of this moment, is on the internet (REQ-UI-221).</summary>
    private string? NotHere() => objStudio.Addresses.FirstOrDefault(aAddress => !HomeNetworkBlock.IsOwnMachine(aAddress)) is not { } vFar ? null
        : $"This story came from a chat, and {(Uri.TryCreate(vFar, UriKind.Absolute, out var vAddress) ? vAddress.Host : vFar)}, an address on Hardware and Setup, is on the internet. Nothing was sent. Choose This Mac under Made on, or change that address.";

    private async Task RunAsync(CartoonReel aReel, Guid? aRented, CancellationToken aStop)
    {
        var vScenes = Scenes(aReel);
        try
        {
            await objOneAtATime.WaitAsync(aStop).ConfigureAwait(false);
            try
            {
                var vModels = objLocalModels.GetValueOrDefault(aReel.CartoonReelId);
                var vFromChat = vModels is null && aReel.StoryJson.Length > 0 && Story(aReel).FromChat is not null;
                var (vServer, vServerProblem) = vModels is null ? await ServerAsync(vFromChat, aStop).ConfigureAwait(false) : (null, null);
                using var vScope = vModels is null ? ComfyServerScope.Enter(vServer) : null;
                // The addresses may have been changed since the click, while another film was made.
                var vProblem = vServerProblem ?? (vFromChat ? NotHere() : null) ?? await WorkAsync(aReel, aRented, vModels, aStop).ConfigureAwait(false);
                vScenes = Scenes(aReel);
                if (vProblem is not null)
                {
                    aReel.State = CartoonStates.Failed;
                    await SaveAsync(aReel, vScenes, vProblem).ConfigureAwait(false);
                }
            }
            finally
            {
                objOneAtATime.Release();
            }
        }
        catch (OperationCanceledException) when (aStop.IsCancellationRequested)
        {
            // The app closes: the next start marks it stopped; what is saved stays.
        }
        catch (Exception vException)
        {
            objLogger.LogError(vException, "The film {ReelId} stopped", aReel.CartoonReelId);
            vScenes = Scenes(aReel);
            foreach (var vScene in vScenes.Where(aScene => aScene.State == CartoonStates.Making))
            {
                vScene.State = CartoonStates.Waiting;
            }

            aReel.State = CartoonStates.Failed;
            await SaveAsync(aReel, vScenes, $"It stopped: {CartoonStoryReader.Sentence(vException.Message)} Press Make film to go on.").ConfigureAwait(false);
        }
    }

    /// <summary>The whole work; gives back the plain reason when it could not be finished.</summary>
    private async Task<string?> WorkAsync(CartoonReel aReel, Guid? aRented, LocalFilmModels? aModels, CancellationToken aStop)
    {
        var vScenes = Scenes(aReel);
        var vCartoon = IsCartoon(aReel);
        if (aReel.StoryJson.Length == 0)
        {
            await SaveAsync(aReel, vScenes, "Turning the story into scenes").ConfigureAwait(false);
            var (vModel, vNoModel) = await objTextModel.GetChosenLocalAsync(aStop).ConfigureAwait(false);
            if (vModel is null)
            {
                return vNoModel;
            }

            var (vWritten, vNotWritten) = await CartoonWriter.WriteAsync(vModel, aReel.SourceText, vCartoon ? await objCast.NamesAsync(aReel.UserId, aStop).ConfigureAwait(false) : [], aStop, vCartoon).ConfigureAwait(false);
            if (vWritten is null)
            {
                return vNotWritten;
            }

            if (vCartoon && (await objCast.FindAsync(vWritten, aReel.UserId, aStop).ConfigureAwait(false)).Problem is { Length: > 0 } vUnknown)
            {
                // The scenes are not kept, so a character added to the library is seen the next time.
                return vUnknown;
            }

            aReel.Title = aReel.Title == CartoonStory.NoTitle(vCartoon) ? vWritten.Named(vCartoon).Title : aReel.Title;
            SetStory(aReel, vWritten);
            vScenes = Scenes(aReel);
        }

        var vStory = Story(aReel);
        var (vCast, vNoCast) = aModels is null ? (await objCast.ResolveAsync(vStory, aReel.UserId, vCartoon, aStop).ConfigureAwait(false), string.Empty)
            : vCartoon ? await objCast.FindAsync(vStory, aReel.UserId, aStop, false).ConfigureAwait(false)
            : await objCast.FindRealisticAsync(vStory, aReel.UserId, aStop).ConfigureAwait(false);
        if (vNoCast.Length > 0)
        {
            // BRD-379: an agreement may have been taken back between the press and this moment.
            return vNoCast;
        }

        var vLocal = aModels is null ? null : objLocal!.Open(aReel.CartoonReelId, aReel.UserId, aReel.Title, aModels, vCast, LocalEpisodePlan.LanguageCode(vStory.Language));

        // Codex check of 30 Dec 2026, point A2: on TechieRag every talking scene's people pass the safety check before the first line is
        // spoken, because speaking clones the kept voices; a refusal stops the reel with its one plain line and nothing is made.
        if (vLocal is null && aRented is null && objTechieRag is not null && objOnTechieRag.TryGetValue(aReel.CartoonReelId, out var vOnRag) && vOnRag)
        {
            foreach (var vScene in vStory.Scenes.Where(aScene => aScene.Lines.Count > 0))
            {
                if (await RagRefusalAsync(aReel, vScene, vCast, string.Empty, aStop).ConfigureAwait(false) is { } vUnsafe)
                {
                    return $"Scene {vScene.Number}: {vUnsafe}";
                }
            }
        }

        if (await WaitsForLookAsync(aReel, vStory, vScenes, vCast, vLocal, aStop).ConfigureAwait(false))
        {
            return null;
        }

        if (await SpeakAllAsync(aReel, vStory, vScenes, vCast, vLocal, aStop).ConfigureAwait(false) is { } vNotSpoken)
        {
            return vNotSpoken;
        }

        List<FilmTake>? vTakes = null;
        if (objFilm is not null)
        {
            await SaveAsync(aReel, vScenes, "Preparing the cast, places, props and shots").ConfigureAwait(false);
            vTakes = await objFilm.PrepareAsync(aReel.UserId, aReel.CartoonReelId, vStory, vCartoon, vCast, aStop, vLocal);
            FilmPlanner.StartOver(vScenes, vTakes, vStory.ReviewSheets);
        }
        await MakeScenesAsync(aReel, vStory, vScenes, vCast, vTakes, aRented, vLocal, aStop).ConfigureAwait(false);
        if (aRented == PicturesOnly)
        {
            aReel.State = CartoonStates.PicturesReady;
            var vWaiting = vScenes.Count(aScene => aScene.State != CartoonStates.Done);
            await SaveAsync(aReel, vScenes, string.Format(CultureInfo.InvariantCulture, PicturesReadyLine, vWaiting)).ConfigureAwait(false);
            return null;
        }

        var vFailed = vScenes.Where(aScene => aScene.State != CartoonStates.Done).ToList();
        if (vFailed.Count > 0)
        {
            return string.Join(" ", vFailed.Select(aScene => $"Scene {aScene.Number} could not be made right: {CartoonStoryReader.Sentence(aScene.Note)}"))
                + (aReel.ResultAssetId is not null ? " The old video is kept. Press Make film to try again." : " The other scenes are kept. Press Make film to try again.");
        }

        return await JoinAsync(aReel, vStory, vScenes, vCast, vLocal, aStop).ConfigureAwait(false);
    }

    /// <summary>Speaks every line that has no approved sound yet and checks its words; no scene is made before all are right (BRD-339).</summary>
    private async Task<string?> SpeakAllAsync(CartoonReel aReel, CartoonStory aStory, List<CartoonSceneState> aScenes, IReadOnlyDictionary<string, CartoonPerson> aCast, LocalFilmRun? aLocal, CancellationToken aStop)
    {
        var vLanguage = LocalEpisodePlan.LanguageCode(aStory.Language);
        var vTotal = aStory.Scenes.Sum(aScene => aScene.Lines.Count);
        var vDone = 0;
        for (var vSceneIndex = 0; vSceneIndex < aStory.Scenes.Count; vSceneIndex++)
        {
            var vScene = aStory.Scenes[vSceneIndex];
            var vState = aScenes.Single(aItem => aItem.Number == vScene.Number);
            for (var vIndex = 0; vIndex < vScene.Lines.Count; vIndex++)
            {
                vDone++;
                if (vIndex < vState.Voices.Count && File.Exists(vState.Voices[vIndex].Path))
                {
                    continue;
                }

                await SaveAsync(aReel, aScenes, $"Speaking line {vDone} of {vTotal}").ConfigureAwait(false);
                var vLine = vScene.Lines[vIndex];
                var (vVoice, vHeard) = await SpeakAsync(aReel.UserId, vLine, vLanguage, aCast[vLine.By], aCast.Keys, vState.Round, aLocal, aStop).ConfigureAwait(false);
                if (vVoice is null)
                {
                    vState.State = CartoonStates.Failed;
                    vState.Note = $"{vLine.By}'s line \"{vLine.Words}\" was spoken wrong {Tries} times (heard: \"{vHeard}\")";
                    return $"Scene {vScene.Number}: {vState.Note}. No scene was made. Press Make film to try again, or write the line another way.";
                }

                var vPath = await objStorage.SaveAsync(Relative(aReel, $"scene{vScene.Number:000}-line{vIndex + 1}-{Guid.NewGuid():N}.wav"), vVoice, aStop).ConfigureAwait(false);
                vState.Voices = vState.Voices.Take(vIndex).Append(new CartoonLineVoice { Path = vPath, Heard = vHeard, Seconds = Length(vVoice) }).Concat(vState.Voices.Skip(vIndex + 1)).ToList();
                await SaveAsync(aReel, aScenes, aReel.Message).ConfigureAwait(false);
            }

            var vSeconds = vState.Voices.Select(aVoice => aVoice.Seconds).ToList();
            var vNeeded = CartoonPrompt.Needed(vScene, vSeconds);
            var vLongest = Math.Min(Math.Min(ClipPlan.MaxShotSeconds, ClipPlan.MaxVoiceSeconds), aLocal?.MostSeconds(FilmSteps.IsTalking(vScene)) ?? double.MaxValue);
            if (vScene.Lines.Count == 0 || vNeeded <= vLongest)
            {
                continue;
            }

            // BRD-369 (finding 3): made in parts, in order. A line too long by itself is first cut at its sentences and spoken again.
            if (CartoonParts.Groups(vSeconds, vLongest) is not { } vGroups)
            {
                var vTooLong = Enumerable.Range(0, vScene.Lines.Count).First(aIndex => CartoonParts.Groups([vSeconds[aIndex]], vLongest) is null);
                var vSentences = CartoonParts.Sentences(vScene.Lines[vTooLong].Words);
                if (vSentences.Count < 2)
                {
                    vState.State = CartoonStates.Failed;
                    vState.Note = string.Create(CultureInfo.InvariantCulture,
                        $"{vScene.Lines[vTooLong].By}'s sentence \"{vScene.Lines[vTooLong].Words}\" takes {vSeconds[vTooLong]:0} seconds by itself and one shot can last {vLongest:0}");
                    return $"Scene {vScene.Number}: {vState.Note}. No scene was made. Write that sentence shorter in the story.";
                }

                var vBy = vScene.Lines[vTooLong].By;
                vScene.Lines = [.. vScene.Lines.Take(vTooLong), .. vSentences.Select(aSentence => new CartoonLine(vBy, aSentence)), .. vScene.Lines.Skip(vTooLong + 1)];
                // Each kept sound stays with its own line: the new sentences get empty places, spoken next, and the later lines keep theirs
                // (Codex check C: the later sounds moved up and one person got another's voice).
                vState.Voices = [.. vState.Voices.Take(vTooLong), .. vSentences.Select(_ => new CartoonLineVoice { Path = string.Empty }), .. vState.Voices.Skip(vTooLong + 1)];
                vDone -= vScene.Lines.Count - vSentences.Count + 1;
                vTotal += vSentences.Count - 1;
                aReel.StoryJson = JsonSerializer.Serialize(aStory, cJson);
                await SaveAsync(aReel, aScenes, $"Scene {vScene.Number}: a line was cut at its sentences to fit one shot").ConfigureAwait(false);
                vSceneIndex--;
                continue;
            }

            var vParts = vGroups.Select(aGroup => CartoonParts.Part(vScene, aGroup.Select(aIndex => vScene.Lines[aIndex]))).ToList();
            var vVoices = vState.Voices.ToList();
            var vPartStates = vGroups.Select((aGroup, aPart) => aPart == 0
                ? Reset(vState, aGroup.Select(aIndex => vVoices[aIndex]))
                : new CartoonSceneState { Round = vState.Round, Voices = [.. aGroup.Select(aIndex => vVoices[aIndex])] }).ToList();
            aStory.Scenes.RemoveAt(vSceneIndex);
            aStory.Scenes.InsertRange(vSceneIndex, vParts);
            var vAt = aScenes.IndexOf(vState);
            aScenes.RemoveAt(vAt);
            aScenes.InsertRange(vAt, vPartStates);
            Renumber(aStory, aScenes);
            aReel.StoryJson = JsonSerializer.Serialize(aStory, cJson);
            await SaveAsync(aReel, aScenes, $"Scene {vScene.Number} is made in {vParts.Count} parts, in order, so each fits one shot").ConfigureAwait(false);
            vSceneIndex += vParts.Count - 1;
        }

        return null;
    }

    private static CartoonSceneState Reset(CartoonSceneState aState, IEnumerable<CartoonLineVoice> aVoices)
    {
        aState.Voices = [.. aVoices];
        aState.ClipPath = null;
        aState.CutAt = null;
        aState.FirstPicture = null;
        aState.State = CartoonStates.Waiting;
        return aState;
    }

    /// <summary>Numbers the scenes and their states 1, 2, 3 in the story's order, after a scene was cut into parts.</summary>
    private static void Renumber(CartoonStory aStory, List<CartoonSceneState> aScenes)
    {
        var vOrdered = aStory.Scenes.Select((aScene, aIndex) => (aScene, aState: aScenes[aIndex])).ToList();
        for (var vIndex = 0; vIndex < vOrdered.Count; vIndex++)
        {
            vOrdered[vIndex].aScene.Number = vIndex + 1;
            vOrdered[vIndex].aState.Number = vIndex + 1;
        }
    }

    private Task<(byte[]? Sound, string Heard)> SpeakAsync(string aUserId, CartoonLine aLine, string aLanguage, CartoonPerson aPerson, IEnumerable<string> aNames, int aRound, LocalFilmRun? aLocal, CancellationToken aStop)
        => SpeakRightAsync(aLine.Words, aNames,
            aTry => aLocal is not null ? aLocal.SayAsync(aLine.Words, aLanguage, aPerson, aTry + aRound, aStop)
                : aPerson.Voice is { } vSample ? objStudio.SpeakAsync(aLine.Words, aLanguage, vSample, cVoiceSeeds[aTry] + (aRound * 10_000), aStop, aNow => objCast.VoicesStillAllowedAsync([aPerson], aUserId, aNow))
                : objStudio.SpeakAsAsync(aLine.Words, aLanguage, $"{aPerson.Name} {aPerson.Look}".Trim(), cVoiceSeeds[aTry] + (aRound * 10_000), aStop),
            aSound => aLocal is not null ? aLocal.HearAsync(aSound, aLanguage, aStop) : objStudio.HearAsync(aSound, aLine.Words, aLanguage, aStop));

    /// <summary>Speaks a line until the listener hears its words, a few readings at most. Films and Episodes on this Mac use the same rule.</summary>
    /// <param name="aWords">The line.</param>
    /// <param name="aNames">The names of the story, which a listener may spell its own way.</param>
    /// <param name="aSay">Makes a reading, from 0.</param>
    /// <param name="aHear">Listens to it.</param>
    /// <returns>The right sound, or null, and what was heard.</returns>
    internal static async Task<(byte[]? Sound, string Heard)> SpeakRightAsync(string aWords, IEnumerable<string> aNames, Func<int, Task<byte[]>> aSay, Func<byte[], Task<CartoonHeard>> aHear)
    {
        var vHeard = new List<(byte[] Sound, CartoonVerdict Verdict)>();
        for (var vTry = 0; vTry < cVoiceSeeds.Length; vTry++)
        {
            var vSound = await aSay(vTry).ConfigureAwait(false);
            var vVerdict = CartoonWords.Judge(aWords, await aHear(vSound).ConfigureAwait(false), null, aNames);
            if (vVerdict.Kind == CartoonVerdictKind.Right)
            {
                return (vSound, vVerdict.Heard);
            }

            // The listener spells some names its own way. Two different sayings heard the same are the listener's spelling, not a slip of the
            // voice, only when every word that differs is a name of the story in its own place, with no word missing or added (Codex check B2).
            var vSame = vHeard.FirstOrDefault(aOther => vVerdict.Kind == CartoonVerdictKind.WrongWords && aOther.Verdict.Kind == CartoonVerdictKind.WrongWords
                && string.Concat(CartoonWords.Split(aOther.Verdict.Heard)) == string.Concat(CartoonWords.Split(vVerdict.Heard))
                && CartoonWords.OnlyNamesDiffer(aWords, vVerdict.Heard, aNames));
            if (vSame.Sound is not null)
            {
                return (vSound, vVerdict.Heard);
            }

            vHeard.Add((vSound, vVerdict));
        }

        return (null, vHeard.OrderByDescending(aItem => aItem.Verdict.Score).First().Verdict.Heard);
    }

    /// <summary>Makes the scenes that are not done, one after another in the story's order (BRD-340, BRD-341, BRD-345).</summary>
    private async Task MakeScenesAsync(CartoonReel aReel, CartoonStory aStory, List<CartoonSceneState> aScenes, IReadOnlyDictionary<string, CartoonPerson> aCast, List<FilmTake>? aTakes, Guid? aRented, LocalFilmRun? aLocal, CancellationToken aStop)
    {
        var vTries = aRented is null ? Tries
            : int.TryParse(objConfiguration["Film:RentedTries"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vSet) && vSet > 0 ? vSet : RentedTries;
        var vOnTechieRag = aLocal is null && aRented is null && objTechieRag is not null && objOnTechieRag.TryGetValue(aReel.CartoonReelId, out var vRag) && vRag;
        var vRagTries = int.TryParse(objConfiguration["Film:TechieRagTries"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vRagSet) && vRagSet > 0 ? vRagSet : TechieRagCartoon.Tries;
        foreach (var vScene in aStory.Scenes)
        {
            var vState = aScenes.Single(aItem => aItem.Number == vScene.Number);
            if (vState.State == CartoonStates.Done && vState.ClipPath is not null && File.Exists(vState.ClipPath))
            {
                continue;
            }

            if (aStory.ReviewSheets)
            {
                await objFilm!.StillApprovedAsync(aReel.UserId, aReel.CartoonReelId, aStop).ConfigureAwait(false);
            }

            // BRD-369: with This Mac (TechieRag) only the talking scenes go to TechieRag; a silent one stays on ComfyUI (TR-RAG-010).
            var vByRag = vOnTechieRag && vScene.Lines.Count > 0;
            var vSceneTries = vByRag ? vRagTries : vTries;
            vState.State = CartoonStates.Making;
            vState.Note = string.Empty;
            await SaveAsync(aReel, aScenes, aRented == PicturesOnly ? $"Drawing the first picture of scene {vScene.Number} of {aStory.Scenes.Count}" : $"Making scene {vScene.Number} of {aStory.Scenes.Count}").ConfigureAwait(false);
            if (aLocal is null)
            {
                await objStudio.FreeMemoryAsync(aStop).ConfigureAwait(false);
            }

            var vWork = Directory.CreateTempSubdirectory("trstudio-cartoon-").FullName;
            try
            {
                var vTake = aTakes?[vScene.Number - 1];
                var vRequest = await RequestAsync(vScene, vState, vTake?.Cast ?? aCast, aStory.Language, vWork, aStop, vTake, IsCartoon(aReel)).ConfigureAwait(false);
                // A paid clip is never thrown away: the best-heard one is held until a right one comes (BRD-358).
                var vBest = aLocal is null && aRented is null && !vByRag ? null : new BestTry();
                Guid? vFirst = aLocal is null && aRented is null && !vByRag ? null : await KeptPictureAsync(aReel, vState, aStop).ConfigureAwait(false);
                if (aRented == PicturesOnly)
                {
                    vState.FirstPicture = vFirst ?? await FirstPictureAsync(aReel, vScene, vRequest with { Seed = 42 + (vState.Round * 100) }, aStop).ConfigureAwait(false);
                    vState.State = CartoonStates.Waiting;
                    vState.Note = "first picture ready";
                    continue;
                }

                // Codex review of 30 Dec 2026, finding 1: a TechieRag scene's people seen and heard pass the safety check once, before anything of it
                // is made; a refusal is the scene's one plain line and no try is made.
                if (vByRag && await RagRefusalAsync(aReel, vScene, vTake?.Cast ?? aCast, vRequest.Prompt, aStop).ConfigureAwait(false) is { } vUnsafe)
                {
                    vState.Note = vUnsafe;
                    vSceneTries = 0;
                }

                // BRD-379: asked again right before each scene, so an agreement taken back in the middle of a film stops it there.
                if (aLocal is not null && !IsCartoon(aReel) && await objCast.StillAllowedAsync(vScene.Names.Select(aName => aCast[aName]), aReel.UserId, aStop).ConfigureAwait(false) is { } vNoLonger)
                {
                    vState.Note = vNoLonger;
                    vSceneTries = 0;
                }

                for (var vTry = 0; vTry < vSceneTries && vState.State != CartoonStates.Done; vTry++)
                {
                    if (vTry > 0)
                    {
                        await SaveAsync(aReel, aScenes, $"Making scene {vScene.Number} of {aStory.Scenes.Count}, try {vTry + 1}").ConfigureAwait(false);
                    }

                    var vShot = vRequest with { Seed = 42 + vTry + (vState.Round * 100), OutputPath = Path.Combine(vWork, $"clip{vTry + 1}.mp4") };
                    async Task MakeAsync()
                    {
                        if (aLocal is not null)
                        {
                            vFirst = await MakeOnThisMacAsync(aReel, aStory, vScene, vState, vTake?.Cast ?? aCast, vTake?.Shown ?? [], vFirst, vShot, vWork, aScenes, aLocal, vTry, aStop).ConfigureAwait(false);
                            return;
                        }

                        if (vByRag)
                        {
                            // The first picture is drawn on ComfyUI as today (TR-RAG-008), once for the scene; the tries differ by seed.
                            vFirst ??= await FirstPictureAsync(aReel, vScene, vShot, aStop).ConfigureAwait(false);
                            vState.FirstPicture = vFirst;
                            await MakeOnTechieRagAsync(aReel, aStory, vScene, vState, vTake?.Cast ?? aCast, vFirst.Value, vShot, vWork, aScenes, aStop).ConfigureAwait(false);
                            return;
                        }

                        if (aRented is not { } vServer)
                        {
                            await objStudio.MakeClipAsync(vShot, aStop).ConfigureAwait(false);
                            return;
                        }

                        // One first picture for the scene: the tries differ by the rented computer's own seed.
                        vFirst ??= await FirstPictureAsync(aReel, vScene, vShot, aStop).ConfigureAwait(false);
                        vState.FirstPicture = vFirst;
                        await MakeRentedAsync(aReel, aStory, vScene, vState, vTake?.Cast ?? aCast, vServer, vFirst.Value, vShot.OutputPath, aStop).ConfigureAwait(false);
                    }

                    if (await TryClipAsync(aReel, aStory, vScene, vState, vShot, MakeAsync, vBest, aLocal, aStop).ConfigureAwait(false))
                    {
                        // Another try cannot help: what was asked is refused, or the version cannot take it.
                        break;
                    }
                }

                if (vState.State != CartoonStates.Done && vBest?.Clip is { } vKept && aRented is not null)
                {
                    // BRD-358: a paid clip is never thrown away, so the best-heard one is kept and joined.
                    await KeepClipAsync(aReel, vScene, vState, vKept, vBest.CutAt, aStop).ConfigureAwait(false);
                    vState.Note = $"kept the best of {vSceneTries} tries; heard: \"{vBest.Heard}\"";
                }
                else if (vState.State != CartoonStates.Done && vBest?.Clip is { } vToSee)
                {
                    // Codex review of 30 Dec 2026, finding 7: a TechieRag scene heard wrong on every try (BRD-341) is not made. Its best try is
                    // kept only to look at, the scene is named and offered again, the cartoon is not Ready and its earlier video stays.
                    vState.BestTryPath = await objStorage.SaveAsync(Relative(aReel, $"scene{vScene.Number:000}-best-try-{Guid.NewGuid():N}.mp4"), vToSee, aStop).ConfigureAwait(false);
                    vState.Note = $"its words were heard wrong on all {vSceneTries} tries (the best one said \"{vBest.Heard}\"); that try is kept to look at in {Path.GetFileName(vState.BestTryPath)}. Press Make this scene again on scene {vScene.Number}";
                }

                if (vState.State == CartoonStates.Done)
                {
                    // Finding 6: each scene records what made it, so the finished cartoon names its true maker.
                    vState.Maker = aLocal is not null ? MakerLocal : vByRag ? MakerTechieRag : aRented is not null ? MakerRented : MakerComfy;
                    vState.BestTryPath = null;
                }
            }
            finally
            {
                Directory.Delete(vWork, true);
            }

            if (vState.State != CartoonStates.Done)
            {
                vState.State = CartoonStates.Failed;
            }

            await SaveAsync(aReel, aScenes, aReel.Message).ConfigureAwait(false);
        }
    }

    /// <summary>What one scene needs for its clip: a sound for each speaker, each line in its place, the pictures and the size.</summary>
    internal static async Task<ClipRequest> RequestAsync(CartoonScene aScene, CartoonSceneState aState, IReadOnlyDictionary<string, CartoonPerson> aCast, string aLanguage, string aWork, CancellationToken aStop, FilmTake? aTake, bool aCartoon)
    {
        var vSounds = new List<string>();
        foreach (var vSpeaker in CartoonPrompt.Speakers(aScene))
        {
            // One sound for each speaker: that person's own lines of this scene. A listener gets none (BRD-340).
            var vOwn = new List<byte[]>();
            for (var vIndex = 0; vIndex < aScene.Lines.Count; vIndex++)
            {
                if (aScene.Lines[vIndex].By.Equals(vSpeaker, StringComparison.OrdinalIgnoreCase))
                {
                    vOwn.Add(await File.ReadAllBytesAsync(aState.Voices[vIndex].Path, aStop).ConfigureAwait(false));
                }
            }

            var vJoined = CartoonSound.Join(vOwn);
            var vFit = Length(vJoined) < 2.3 ? ClipAudio.Fit(vJoined, 2.6, ClipPlan.MaxVoiceSeconds) : ClipAudio.Fit(vJoined, ClipPlan.MinVoiceSeconds, ClipPlan.MaxVoiceSeconds);
            var vPath = Path.Combine(aWork, $"voice{vSounds.Count + 1}.wav");
            await File.WriteAllBytesAsync(vPath, vFit ?? vJoined, aStop).ConfigureAwait(false);
            vSounds.Add(vPath);
        }

        var vSize = ClipPlan.DefaultSize;
        var vTurns = new List<ClipTurn>();
        for (var vIndex = 0; vIndex < aScene.Lines.Count; vIndex++)
        {
            // Half a second to settle before the first word and after the last one.
            var vLine = aScene.Lines[vIndex];
            var vWords = await File.ReadAllBytesAsync(aState.Voices[vIndex].Path, aStop).ConfigureAwait(false);
            var vLead = vIndex == 0 ? CartoonPrompt.RoomSeconds / 2 : CartoonPrompt.TurnSeconds / 2;
            var vTail = vIndex == aScene.Lines.Count - 1 ? CartoonPrompt.RoomSeconds / 2 : CartoonPrompt.TurnSeconds / 2;
            var vPath = Path.Combine(aWork, $"line{vIndex + 1}.wav");
            await File.WriteAllBytesAsync(vPath, ClipAudio.Place(vWords, vLead, vLead + Length(vWords) + vTail) ?? vWords, aStop).ConfigureAwait(false);
            vTurns.Add(new ClipTurn(vLine.By, aScene.People.Contains(vLine.By, StringComparer.OrdinalIgnoreCase) ? aCast[vLine.By].PicturePath : null, vPath));
        }

        // What the person said is wrong leads the pictures, not only the movement.
        var vWrong = string.Concat(aState.Wrong.Select(aWrong => " Most important, get this right: " + CartoonStoryReader.Sentence(aWrong)));
        return new ClipRequest(
            CartoonPrompt.Write(aScene, aCast, aLanguage, aState.Wrong, aTake?.Direction, aCartoon),
            aTake?.Pictures ?? CartoonPrompt.Seen(aScene, aCast).Select(aPerson => aPerson.PicturePath!).ToList(),
            vSounds, vSize.Width, vSize.Height,
            CartoonPrompt.Frames(CartoonPrompt.Needed(aScene, aState.Voices.Select(aVoice => aVoice.Seconds).ToList())), 0, string.Empty)
        {
            Turns = vTurns,
            Cartoon = aCartoon,
            People = aScene.People.Count,
            Place = aTake?.Place,
            Opening = aTake is null ? string.Empty : aTake.Moment.Opening + vWrong,
            Alone = aTake is null ? string.Empty : aTake.Alone + vWrong,
            Closing = aTake is { Moment.Closing.Length: > 0 } ? aTake.Moment.Closing + vWrong : string.Empty,
            Settling = aTake?.Moment.Settling ?? string.Empty,
            Motion = aTake?.Moment.Motion ?? string.Empty
        };
    }

    /// <summary>The scene's kept first picture when it is still in the library, else null.</summary>
    private async Task<Guid?> KeptPictureAsync(CartoonReel aReel, CartoonSceneState aState, CancellationToken aStop)
    {
        if (aState.FirstPicture is not { } vId)
        {
            return null;
        }

        var vAsset = await objAssets.GetAsync(vId, aReel.UserId, aStop).ConfigureAwait(false);
        return vAsset is not null && File.Exists(vAsset.StoragePath) ? vId : null;
    }

    /// <summary>Draws the shot's first picture on this Mac and keeps it in the library, from where it is sent to the rented computer.</summary>
    private async Task<Guid> FirstPictureAsync(CartoonReel aReel, CartoonScene aScene, ClipRequest aRequest, CancellationToken aStop)
    {
        var vPicture = await objStudio.FirstPictureAsync(aRequest, aStop).ConfigureAwait(false);
        var vId = Guid.NewGuid();
        var vSize = ClipGraph.Size(aRequest.Width, aRequest.Height);
        var vPath = await objStorage.SaveAsync(Relative(aReel, $"scene{aScene.Number:000}-first-{vId:N}.png"), vPicture, aStop).ConfigureAwait(false);
        await objAssets.InsertAsync(new GeneratedAsset
        {
            AssetId = vId,
            JobId = Guid.Empty,
            UserId = aReel.UserId,
            Kind = "image",
            StoragePath = vPath,
            Width = vSize.Width,
            Height = vSize.Height,
            ModelId = "flux2-klein",
            ParamsJson = JsonSerializer.Serialize(new { cartoonReelId = aReel.CartoonReelId, scene = aScene.Number }),
            ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio Films", CreatedUtc = DateTime.UtcNow }),
            CreatedUtc = DateTime.UtcNow
        }, aStop).ConfigureAwait(false);
        return vId;
    }

    /// <summary>
    /// What one scene's shot asks of the rented computer (BRD-356): the direction, who says which words (each voice described by the age and
    /// sex on the person's card), the length on MiniMax H3's grid to hold every voice, the upright shape and the first picture. A test builds
    /// the real job of a story with it.
    /// </summary>
    /// <param name="aStory">The story.</param>
    /// <param name="aScene">The scene.</param>
    /// <param name="aVoiceSeconds">The length of each line's approved voice.</param>
    /// <param name="aWrong">What the person said was wrong in this scene.</param>
    /// <param name="aCast">Everyone of the story by name.</param>
    /// <param name="aCartoon">Whether the film is a cartoon.</param>
    /// <param name="aServerId">The rented computer.</param>
    /// <param name="aFirstPicture">The first picture's asset.</param>
    /// <returns>The request and the shot.</returns>
    public static (RentedVideoRequest Request, RentedShot Shot) RentedJob(CartoonStory aStory, CartoonScene aScene, IReadOnlyList<double> aVoiceSeconds, IReadOnlyList<string> aWrong,
        IReadOnlyDictionary<string, CartoonPerson> aCast, bool aCartoon, Guid aServerId, Guid aFirstPicture)
    {
        var vFrames = RentedVideoGraph.H3Frames(CartoonPrompt.Needed(aScene, aVoiceSeconds));
        var vRequest = new RentedVideoRequest(aServerId, "h3", CartoonPrompt.Shot(aScene, aWrong, aCartoon), CartoonPrompt.Spoken(aScene, aCast, aStory.Language));
        return (vRequest, new RentedShot(aFirstPicture, vFrames, 576, 1024, aCartoon));
    }

    /// <summary>One try on the rented computer: MiniMax H3 makes the clip with its voices and it is written where a local clip would be.</summary>
    private async Task MakeRentedAsync(CartoonReel aReel, CartoonStory aStory, CartoonScene aScene, CartoonSceneState aState,
        IReadOnlyDictionary<string, CartoonPerson> aCast, Guid aServerId, Guid aFirstPicture, string aOutput, CancellationToken aStop)
    {
        var (vRequest, vShot) = RentedJob(aStory, aScene, aState.Voices.Select(aVoice => aVoice.Seconds).ToList(), aState.Wrong, aCast, IsCartoon(aReel), aServerId, aFirstPicture);
        var vRun = await objRented!.StartAsync(vRequest, aReel.UserId, vShot, aStop).ConfigureAwait(false);
        if (!vRun.Finished)
        {
            vRun = await objRented.WaitAsync(vRun.RunId, aReel.UserId, aStop).ConfigureAwait(false);
        }

        var vAsset = vRun is { State: "succeeded", ResultAssetId: { } vId } ? await objAssets.GetAsync(vId, aReel.UserId, aStop).ConfigureAwait(false) : null;
        if (vAsset is null)
        {
            throw new ClipException(vRun.Error ?? vRun.Note ?? "The rented computer gave no clip.");
        }

        File.Copy(vAsset.StoragePath, aOutput, true);
    }

    /// <summary>One try on this Mac's own engines (BRD-384): the first picture once for the scene, then the clip. Gives back the first picture.</summary>
    private async Task<Guid?> MakeOnThisMacAsync(CartoonReel aReel, CartoonStory aStory, CartoonScene aScene, CartoonSceneState aState, IReadOnlyDictionary<string, CartoonPerson> aCast,
        IReadOnlyList<string?> aShown, Guid? aFirst, ClipRequest aShot, string aWork, List<CartoonSceneState> aScenes, LocalFilmRun aLocal, int aTry, CancellationToken aStop)
    {
        // A try takes minutes, so the line says all the time why there is another one; the note still holds what the last one got wrong.
        var vAgain = aTry == 0 ? string.Empty : $", try {aTry + 1}{(aState.Note is { Length: > 0 } vWhy ? $", because {vWhy}" : string.Empty)}";
        aLocal.Told = aLine => SaveAsync(aReel, aScenes, $"Making scene {aScene.Number} of {aStory.Scenes.Count}{vAgain}: {aLine}");
        aLocal.Refuses = IsCartoon(aReel) ? null : aNow => objCast.StillAllowedAsync(aScene.Names.Select(aName => aCast[aName]), aReel.UserId, aNow);
        var vMade = await aLocal.SceneAsync(new LocalScene(aScene, aState.Wrong, aState.Voices.Select(aVoice => aVoice.Seconds).ToList(), aCast, aShown, IsCartoon(aReel), aStory.Language, aFirst, aShot, aWork,
            $"{aReel.Title}: scene {aScene.Number}"), async aPicture =>
            {
                aState.FirstPicture = aPicture;
                await SaveAsync(aReel, aScenes, aReel.Message).ConfigureAwait(false);
            }, aStop).ConfigureAwait(false);
        aState.Note = vMade.Note;
        // A voice that is only heard is laid under the picture when the film is joined.
        aState.SoundPath = vMade.Heard is null ? null
            : await objStorage.SaveAsync(Relative(aReel, $"scene{aScene.Number:000}-heard-{Guid.NewGuid():N}.wav"), await File.ReadAllBytesAsync(vMade.Heard, aStop).ConfigureAwait(false), aStop).ConfigureAwait(false);
        return vMade.First;
    }

    /// <summary>One try through TechieRag on this Mac (BRD-369): it waits its turn behind any other TechieRag job (BRD-371).</summary>
    /// <summary>The safety check of a TechieRag scene (finding 1): null when it may be made.</summary>
    internal async Task<string?> RagRefusalAsync(CartoonReel aReel, CartoonScene aScene, IReadOnlyDictionary<string, CartoonPerson> aCast, string aPrompt, CancellationToken aStop, IReadOnlyList<DepictedPerson>? aBefore = null) =>
        objSafety is null
            ? "The safety check is not available, so nothing was made."
            : await objSafety.AgainAsync(RagAsk(aReel, aScene, aCast, aPrompt), aBefore ?? [], aStop).ConfigureAwait(false);

    private static TechieRagAsk RagAsk(CartoonReel aReel, CartoonScene aScene, IReadOnlyDictionary<string, CartoonPerson> aCast, string aPrompt) => new(aReel.UserId, TechieRagModels.ShotId,
        TrStudio.Models.Enums.GenerationTaskType.ImageToVideo, string.Join(" ", new[] { aPrompt }.Concat(aScene.Lines.Select(aLine => aLine.Words))))
    {
        Faces = CartoonPrompt.Seen(aScene, aCast).Select(aPerson => aPerson.Name).ToList(), Speakers = CartoonPrompt.Speakers(aScene), Title = aReel.Title,
    };

    private async Task MakeOnTechieRagAsync(CartoonReel aReel, CartoonStory aStory, CartoonScene aScene, CartoonSceneState aState,
        IReadOnlyDictionary<string, CartoonPerson> aCast, Guid aFirstPicture, ClipRequest aShot, string aWork, List<CartoonSceneState> aScenes, CancellationToken aStop)
    {
        var vFirst = await objAssets.GetAsync(aFirstPicture, aReel.UserId, aStop).ConfigureAwait(false)
            ?? throw new ClipException("the scene's first picture is no longer in the library");
        var vBegan = objSafety is null ? [] : await objSafety.ShownAsync(RagAsk(aReel, aScene, aCast, aShot.Prompt), aStop).ConfigureAwait(false);
        var vShot = TechieRagCartoon.Shot(aScene, aCast, aStory.Language, aState.Wrong, IsCartoon(aReel), vFirst.StoragePath, aShot.ReferenceAudio,
            CartoonPrompt.Needed(aScene, aState.Voices.Select(aVoice => aVoice.Seconds).ToList()), aWork, aShot.OutputPath, aShot.Seed) with
        {
            // Asked again when the shot has its turn: the people seen and heard, and the very recordings the shot carries.
            Refuses = async aNow => await RagRefusalAsync(aReel, aScene, aCast, aShot.Prompt, aNow, vBegan).ConfigureAwait(false)
                ?? (IsCartoon(aReel) ? await objCast.VoicesStillAllowedAsync(CartoonPrompt.Speakers(aScene).Where(aCast.ContainsKey).Select(aName => aCast[aName]), aReel.UserId, aNow).ConfigureAwait(false)
                    : await objCast.StillAllowedAsync(aScene.Names.Where(aCast.ContainsKey).Select(aName => aCast[aName]), aReel.UserId, aNow).ConfigureAwait(false)),
        };
        var vLabel = $"Cartoon \"{aReel.Title}\", scene {aScene.Number}";
        var vShown = (string?)null;
        var vShownLine = (string?)null;
        var vShownAt = DateTime.MinValue;
        var vSaving = Task.CompletedTask;
        var vLock = new object();
        var vProgress = new Progress<TechieRagStatus>(aStatus =>
        {
            // The screen reads the cartoon's line: it is saved at once when the stage or the state changes, and when only the
            // step count moves at most every few seconds, one save after another (owner run 29 Dec 2026: "denoise 0 of 30" stood
            // for a whole shot because a new step is not a new stage).
            var vLine = $"Making scene {aScene.Number} of {aStory.Scenes.Count} on TechieRag: {aStatus.Line}";
            lock (vLock)
            {
                var vKey = aStatus.State + "/" + aStatus.Stage;
                var vNow = DateTime.UtcNow;
                if (TechieRagCartoon.SaveLine(vShown, vShownLine, vShownAt, vKey, vLine, vNow))
                {
                    (vShown, vShownLine, vShownAt) = (vKey, vLine, vNow);
                    vSaving = vSaving.ContinueWith(_ => SaveAsync(aReel, aScenes, vLine), TaskScheduler.Default).Unwrap();
                }
            }
        });
        var vEnd = await objTechieRag!.MakeShotAsync(vShot, vLabel, vProgress, aStop).ConfigureAwait(false);
        Task vLast;
        lock (vLock)
        {
            vLast = vSaving;
        }

        await vLast.ConfigureAwait(false);
        if (vEnd.State != "done" || vEnd.FilePath is null || !File.Exists(vEnd.FilePath))
        {
            throw new ClipException(vEnd.Line.Length > 0 ? vEnd.Line : "TechieRag gave no clip.");
        }

        objLogger.LogInformation("Cartoon scene {Scene} made by TechieRag in {Seconds:0} s", aScene.Number, vEnd.Seconds);
        if (!vEnd.FilePath.Equals(aShot.OutputPath, StringComparison.Ordinal))
        {
            File.Copy(vEnd.FilePath, aShot.OutputPath, true);
        }
    }

    /// <summary>One try: made, opened, heard and kept when it is right. Gives back true when another try cannot help.</summary>
    private async Task<bool> TryClipAsync(CartoonReel aReel, CartoonStory aStory, CartoonScene aScene, CartoonSceneState aState, ClipRequest aRequest,
        Func<Task> aMake, BestTry? aBest, LocalFilmRun? aLocal, CancellationToken aStop)
    {
        try
        {
            await aMake().ConfigureAwait(false);
        }
        catch (ClipException vException)
        {
            aState.Note = vException.Message;
            return vException.IsFinal;
        }

        var vFacts = await objMedia.MeasureAsync(aRequest.OutputPath, aStop).ConfigureAwait(false);
        if (!vFacts.Ok || vFacts.Width == 0 || vFacts.Seconds < 1)
        {
            aState.Note = "the video program gave a clip that cannot be opened";
            return false;
        }

        var vBytes = await File.ReadAllBytesAsync(aRequest.OutputPath, aStop).ConfigureAwait(false);
        double? vCut = null;
        // The words of a scene whose speakers are only heard were checked when they were spoken, and that very sound is joined.
        if (aScene.Lines.Count > 0 && aState.SoundPath is null)
        {
            var vLanguage = LocalEpisodePlan.LanguageCode(aStory.Language);
            var vHeard = aLocal is not null ? await aLocal.HearAsync(vBytes, vLanguage, aStop).ConfigureAwait(false) : await objStudio.HearAsync(vBytes, aScene.Words, vLanguage, aStop).ConfigureAwait(false);
            var vVerdict = CartoonWords.Judge(aScene.Words, vHeard, string.Join(" ", aState.Voices.Select(aVoice => aVoice.Heard)), aStory.Scenes.SelectMany(aOne => aOne.Names));
            objLogger.LogInformation("Cartoon scene {Scene}, seed {Seed}: {Kind} ({Score})", aScene.Number, aRequest.Seed, vVerdict.Kind, vVerdict.Score);
            // This Mac's own listener gives no times, so a clip that says its words twice cannot be cut and is made again.
            if (!vVerdict.Ok || (aLocal is not null && vVerdict.Kind != CartoonVerdictKind.Right))
            {
                aState.Note = $"{vVerdict.Why} (heard: \"{vVerdict.Heard}\")";
                if (aBest is not null && (aBest.Clip is null || vVerdict.Score > aBest.Score))
                {
                    (aBest.Clip, aBest.Score, aBest.CutAt, aBest.Heard) = (vBytes, vVerdict.Score, vVerdict.CutAt, vVerdict.Heard);
                }

                return false;
            }

            vCut = vVerdict.CutAt;
        }

        // The new clip takes the old one's place only now that it is right.
        var vNote = aLocal is null ? string.Empty : aState.Note;
        await KeepClipAsync(aReel, aScene, aState, vBytes, vCut, aStop).ConfigureAwait(false);
        aState.Note = vNote;
        return false;
    }

    private async Task KeepClipAsync(CartoonReel aReel, CartoonScene aScene, CartoonSceneState aState, byte[] aClip, double? aCutAt, CancellationToken aStop)
    {
        aState.ClipPath = await objStorage.SaveAsync(Relative(aReel, $"scene{aScene.Number:000}-{Guid.NewGuid():N}.mp4"), aClip, aStop).ConfigureAwait(false);
        aState.CutAt = aCutAt;
        aState.Again = false;
        aState.Note = string.Empty;
        aState.State = CartoonStates.Done;
    }

    /// <summary>Joins every scene with the tune, and a cartoon with its closing picture (realistic people end on the last scene), opens the file and measures it, and only then says Ready (BRD-342).</summary>
    private async Task<string?> JoinAsync(CartoonReel aReel, CartoonStory aStory, List<CartoonSceneState> aScenes, IReadOnlyDictionary<string, CartoonPerson> aCast, LocalFilmRun? aLocal, CancellationToken aStop)
    {
        await SaveAsync(aReel, aScenes, "Joining the scenes").ConfigureAwait(false);
        var vSegments = new List<EpisodeSegment>();
        var vPassages = new List<CartoonPassage>();
        var vOverlays = new List<EpisodeOverlay>();
        var vAt = 0.0;
        foreach (var vScene in aStory.Scenes)
        {
            var vState = aScenes.Single(aItem => aItem.Number == vScene.Number);
            var vFacts = await objMedia.MeasureAsync(vState.ClipPath!, aStop).ConfigureAwait(false);
            if (!vFacts.Ok)
            {
                vState.State = CartoonStates.Failed;
                vState.Note = "its clip can no longer be opened";
                return $"Scene {vScene.Number}: {vState.Note}. Press Make film to make it again.";
            }

            // Whole thirtieths of a second, so the picture and the sound stay together over a long film.
            var vSeconds = Math.Floor(Math.Min(vState.CutAt ?? vFacts.Seconds, vFacts.Seconds) * 30) / 30;
            vSegments.Add(EpisodeSegment.Clip(vState.ClipPath!, vSeconds) with { Muted = true });
            vPassages.Add(new CartoonPassage(vScene.Lines.Count > 0 ? await objMedia.ReadSoundAsync(vState.SoundPath ?? vState.ClipPath!, aStop).ConfigureAwait(false) : null, vSeconds));
            if (vScene.OnScreenText.Trim().Length > 0)
            {
                vOverlays.Add(new EpisodeOverlay(vAt, vAt + vSeconds, vScene.OnScreenText.Trim(), "onscreen"));
            }

            vAt += vSeconds;
        }

        // The closing picture, its stretch of sound and its seconds come together or not at all.
        var vClosing = CartoonClosingPicture.SecondsOf(IsCartoon(aReel));
        var vTotal = vAt + vClosing;
        if (vClosing > 0)
        {
            vPassages.Add(new CartoonPassage(null, vClosing));
        }
        else if (aStory.EndText.Trim() is { Length: > 0 } vEnd)
        {
            // The story's own closing line is not lost: it stands low over the end of the last scene, clear of the face and of the scene's own words.
            vOverlays.Add(new EpisodeOverlay(Math.Max(vAt - vSegments[^1].Seconds, vAt - EpisodePlanner.ClosingSeconds), vAt, vEnd, "caption"));
        }

        var vTuneNote = string.Empty;
        if (aReel.TunePath is null || !File.Exists(aReel.TunePath))
        {
            await SaveAsync(aReel, aScenes, "Making the tune").ConfigureAwait(false);
            var vTuneSeed = LocalEpisodePlan.StableSeed(aReel.CartoonReelId.ToString("D"));
            var (vTune, vNoTune) = aLocal is not null ? await aLocal.TuneAsync(vTotal, vTuneSeed, aStop).ConfigureAwait(false) : await objStudio.MakeTuneAsync(vTotal, vTuneSeed, aStop).ConfigureAwait(false);
            aReel.TunePath = vTune is null ? null : await objStorage.SaveAsync(Relative(aReel, "tune.mp3"), vTune, aStop).ConfigureAwait(false);
            vTuneNote = vTune is null ? $"There is no tune in it: {CartoonStoryReader.Sentence(vNoTune ?? "the tune program gave none")}" : string.Empty;
            await SaveAsync(aReel, aScenes, "Joining the scenes").ConfigureAwait(false);
        }

        var vAssetId = Guid.NewGuid();
        var vWork = Directory.CreateTempSubdirectory("trstudio-cartoon-").FullName;
        try
        {
            if (vClosing > 0)
            {
                var vPicture = Path.Combine(vWork, "closing.png");
                await CartoonClosingPicture.WriteAsync(vPicture, aStory.ClosingWords, 1080, 1920).ConfigureAwait(false);
                vSegments.Add(EpisodeSegment.Still(vPicture, vClosing));
            }

            var vSound = Path.Combine(vWork, "sound.wav");
            var vTuneTrack = aReel.TunePath is null ? null : await objMedia.ReadSoundAsync(aReel.TunePath, aStop).ConfigureAwait(false);
            await File.WriteAllBytesAsync(vSound, CartoonSound.Film(vPassages, vTuneTrack), aStop).ConfigureAwait(false);
            var vFilm = Path.Combine(vWork, "film.mp4");
            var vResult = await objComposer.ComposeAsync(new EpisodeComposition(vSegments, vOverlays, 1080, 1920, vFilm, new[] { new EpisodeVoice(vSound, 0) }), aStop).ConfigureAwait(false);
            if (!vResult.Ok)
            {
                return $"{vResult.Problem ?? "The scenes could not be joined."} The scenes are kept. Press Make film to join them again.";
            }

            var vFacts = await objMedia.MeasureAsync(vFilm, aStop).ConfigureAwait(false);
            if (!vFacts.Ok || vFacts.Width != 1080 || vFacts.Height != 1920 || !vFacts.HasSound || Math.Abs(vFacts.Seconds - vTotal) > 0.5 + (aStory.Scenes.Count * 0.02))
            {
                return string.Create(CultureInfo.InvariantCulture, $"The joined file is not right: it should last {vTotal:0.0} seconds and it has {vFacts.Seconds:0.0}. The scenes are kept. Press Make film to join them again.");
            }

            var vStored = await objStorage.SaveAsync(Relative(aReel, $"{vAssetId:N}.mp4"), await File.ReadAllBytesAsync(vFilm, aStop).ConfigureAwait(false), aStop).ConfigureAwait(false);
            var vMadeBy = MadeBy(aScenes, aLocal?.Models);
            var vProvenance = JsonSerializer.Serialize(new
            {
                Generator = "TrStudio Films", Source = vMadeBy.Source, Scenes = aScenes.OrderBy(aScene => aScene.Number).Select(aScene => new { aScene.Number, Maker = MakerOf(aScene) }),
                Composer = objComposer.Name, DurationSeconds = vFacts.Seconds, CreatedUtc = DateTime.UtcNow,
            });
            await objAssets.InsertAsync(new GeneratedAsset
            {
                AssetId = vAssetId,
                JobId = Guid.Empty,
                UserId = aReel.UserId,
                Kind = "video",
                StoragePath = vStored,
                Width = vFacts.Width,
                Height = vFacts.Height,
                ModelId = vMadeBy.ModelId,
                ParamsJson = JsonSerializer.Serialize(new { cartoonReelId = aReel.CartoonReelId, title = aReel.Title, scenes = aStory.Scenes.Count }),
                // The film shows its people too, wherever it is used next.
                ProvenanceJson = DepictedPeople.With(vProvenance, aCast.Values.SelectMany(aPerson => aPerson.AllShown)) ?? vProvenance,
                CreatedUtc = DateTime.UtcNow
            }, aStop).ConfigureAwait(false);
            aReel.OutputPath = Export(aReel, vStored);
            aReel.ResultAssetId = vAssetId;
            aReel.DurationSeconds = vFacts.Seconds;
            aReel.State = CartoonStates.Ready;
            // A kept-best clip's note is shown with the finished video.
            var vKeptNotes = aScenes.Where(aScene => aScene.Note.Length > 0).Select(aScene => $"Scene {aScene.Number}: {CartoonStoryReader.Sentence(aScene.Note)}");
            await SaveAsync(aReel, aScenes, string.Join(" ", vKeptNotes.Append(vTuneNote).Where(aNote => aNote.Length > 0))).ConfigureAwait(false);
            return null;
        }
        finally
        {
            Directory.Delete(vWork, true);
        }
    }

    /// <summary>Puts the finished file in the folder for Finder: over this cartoon's own earlier file, never over another's.</summary>
    private string Export(CartoonReel aReel, string aStored)
    {
        var vFolder = EpisodeOutput.Folder(objConfiguration);
        Directory.CreateDirectory(vFolder);
        var vTarget = aReel.OutputPath;
        if (vTarget is null)
        {
            var vName = new string(aReel.Title.Select(aChar => Path.GetInvalidFileNameChars().Contains(aChar) || aChar is ':' or '/' ? '-' : aChar).ToArray()).Trim(' ', '.');
            vName = vName.Length == 0 ? CartoonStory.NoTitle(IsCartoon(aReel)) : vName.Length > 80 ? vName[..80].Trim() : vName;
            vTarget = Path.Combine(vFolder, EpisodeOutput.UniqueName(vFolder, vName, aReel.CartoonReelId) + ".mp4");
        }

        var vNew = vTarget + ".new";
        File.Copy(aStored, vNew, true);
        File.Move(vNew, vTarget, true);
        return vTarget;
    }

    private async Task SaveAsync(CartoonReel aReel, List<CartoonSceneState> aScenes, string aMessage)
    {
        aReel.ScenesJson = JsonSerializer.Serialize(aScenes, cJson);
        aReel.Message = aMessage;
        aReel.UpdatedUtc = DateTime.UtcNow;
        await objRepository.UpdateAsync(aReel, CancellationToken.None).ConfigureAwait(false);
    }

    private const string MakerLocal = FilmMadeOn.Local;
    private const string MakerTechieRag = "techierag";
    private const string MakerComfy = "comfyui";
    private const string MakerRented = "rented";

    /// <summary>A scene's maker; a clip kept before makers were recorded counts as ComfyUI's, as it was then.</summary>
    private static string MakerOf(CartoonSceneState aScene) => aScene.Maker.Length > 0 ? aScene.Maker : MakerComfy;

    /// <summary>The finished cartoon's true maker (finding 6): TechieRag when it made any talking scene, with the silent ones named too.</summary>
    private static (string ModelId, string Source) MadeBy(IReadOnlyCollection<CartoonSceneState> aScenes, LocalFilmModels? aModels)
    {
        var vMakers = aScenes.Select(MakerOf).Distinct(StringComparer.Ordinal).ToList();
        if (vMakers.Contains(MakerLocal))
        {
            return (ClipPlan.ThisMacModelId, vMakers.Count == 1 ? $"TrStudio on this Mac: {aModels?.Names}" : $"TrStudio on this Mac: {aModels?.Names}; earlier scenes by {string.Join(" and ", vMakers.Where(aMaker => aMaker != MakerLocal))}");
        }

        if (!vMakers.Contains(MakerTechieRag))
        {
            return (ClipPlan.ModelId, vMakers.Contains(MakerRented) ? $"{ClipPlan.ProviderName} on the rented computer" : ClipPlan.ProviderName);
        }

        return vMakers.Count == 1
            ? (TechieRagModels.ShotId, $"{TechieRagModels.ShotName} for every scene")
            : (TechieRagModels.ShotId, $"{TechieRagModels.ShotName} for the talking scenes; {ClipPlan.ProviderName} for the others");
    }

    private sealed class BestTry
    {
        public byte[]? Clip { get; set; }

        public int Score { get; set; }

        public double? CutAt { get; set; }

        public string Heard { get; set; } = string.Empty;
    }

    private static void SetStory(CartoonReel aReel, CartoonStory aStory)
    {
        aReel.StoryJson = JsonSerializer.Serialize(aStory, cJson);
        aReel.ScenesJson = JsonSerializer.Serialize(aStory.Scenes.Select(aScene => new CartoonSceneState { Number = aScene.Number }), cJson);
    }

    private static CartoonStory Story(CartoonReel aReel)
    {
        var vStory = JsonSerializer.Deserialize<CartoonStory>(aReel.StoryJson, cJson)!;
        vStory.Looks = new Dictionary<string, string>(vStory.Looks, StringComparer.OrdinalIgnoreCase);
        return vStory;
    }

    private static List<CartoonSceneState> Scenes(CartoonReel aReel) => JsonSerializer.Deserialize<List<CartoonSceneState>>(aReel.ScenesJson, cJson) ?? new List<CartoonSceneState>();

    private static bool IsCartoon(CartoonReel aReel) => !aReel.StoryKey.StartsWith("live:", StringComparison.Ordinal);

    internal static CartoonReelView View(CartoonReel aReel)
    {
        var vStates = Scenes(aReel).ToDictionary(aScene => aScene.Number);
        var vScenes = aReel.StoryJson.Length == 0 ? new List<CartoonScene>() : Story(aReel).Scenes;
        return new CartoonReelView(aReel.CartoonReelId, aReel.Title, aReel.State, aReel.Message, aReel.SourceText, aReel.FileName,
            vScenes.Select(aScene => new CartoonSceneView(aScene.Number, Short(aScene, IsCartoon(aReel)), vStates[aScene.Number].State, vStates[aScene.Number].Note)).ToList(),
            aReel.ResultAssetId, aReel.OutputPath, aReel.DurationSeconds, IsCartoon(aReel)) { FromChat = aReel.StoryJson.Length == 0 ? null : Story(aReel).FromChat };
    }

    private static string Short(CartoonScene aScene, bool aCartoon)
    {
        var vText = aScene.Lines.Count > 0 ? string.Join(" ", aScene.Lines.Select(aLine => $"{aLine.By}: {aLine.Words}")) : FilmLook.Visual(aScene.Action, aCartoon);
        return vText.Length <= 110 ? vText : vText[..110].TrimEnd() + "…";
    }

    internal static double Length(byte[] aWav)
    {
        var (vSamples, vRate) = CartoonSound.ReadMono(aWav);
        return vSamples.Length / (double)vRate;
    }

    private static string Relative(CartoonReel aReel, string aName) => Relative(aReel.UserId, aReel.CartoonReelId, aName);

    /// <summary>Where a cartoon's file lies in the library.</summary>
    internal static string Relative(string aUserId, Guid aReelId, string aName)
    {
        var vUser = new string(aUserId.Select(aChar => Path.GetInvalidFileNameChars().Contains(aChar) ? '_' : aChar).ToArray());
        return Path.Combine(vUser.Length == 0 ? "unknown" : vUser, "cartoons", aReelId.ToString("N"), aName);
    }
}
