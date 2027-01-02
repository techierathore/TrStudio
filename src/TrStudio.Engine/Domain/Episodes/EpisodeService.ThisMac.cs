using System.Text.Json;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>Episodes made by this Mac's own engines: the check before the start and the four steps, the same as in Films (REQ-UI-214, REQ-FN-195).</summary>
public sealed partial class EpisodeService
{
    private const string cNotHere = "TrStudio's own film engines are not in this build. Choose another way under Talking shots; nothing was started.";

    private static bool IsOnThisMac(EpisodeRequest aRequest) => string.Equals(aRequest.VideoModelId, LocalModelId, StringComparison.OrdinalIgnoreCase)
        && string.Equals(aRequest.Talking, ClipPlan.ThisMacChoice, StringComparison.OrdinalIgnoreCase);

    /// <summary>The four steps the picked script will take and what is missing; it starts nothing and asks no other program.</summary>
    /// <param name="aRequest">The files and the choices of the screen.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plan.</returns>
    public async Task<FilmPlanView> PlanAsync(EpisodeRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCartoon = aRequest.Cartoon == true;
        if (aRequest.Files.Count == 0)
        {
            return FilmSteps.Empty(vCartoon);
        }

        var (vFile, vView) = Read(aRequest.Files);
        if (vFile is null || vView.Faults.Count > 0)
        {
            return FilmSteps.Unread(vCartoon, string.Join(" ", vView.Faults.Take(3)));
        }

        var vWanted = EpisodeLanguages.Localize(vFile, aRequest.Language);
        vFile = vWanted.Missing.Count > 0 ? vFile : vWanted.File;
        var vStory = LocalEpisodeMaker.FilmStory(vFile);
        var (vModels, vMissing) = IsOnThisMac(aRequest) ? await ThisMacCheckAsync(vStory, vCartoon, aUserId, false, aCancellationToken).ConfigureAwait(false) : (null, null);
        var vPlan = FilmSteps.Planned(vStory, vCartoon, vMissing ?? string.Empty, 0) with { Parts = FilmSteps.Parts(vStory, vModels) };
        // Each part of a series becomes a film of its own.
        return vFile.Parts.Count < 2 ? vPlan : vPlan with
        {
            Steps = [.. vPlan.Steps.Take(3), vPlan.Steps[3] with { Planned = vFile.Parts.Count, Text = $"{vFile.Parts.Count} parts, {vPlan.Steps[3].Text} together" }],
        };
    }

    /// <summary>The four steps of an episode as they are now.</summary>
    /// <param name="aRunId">The episode.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The steps; null when it is not this user's, or was not made in steps.</returns>
    public async Task<FilmPlanView?> StepsAsync(Guid aRunId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (await objRepository.GetAsync(aRunId, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vRun || !LocalEpisodeMaker.IsFilm(vRun)
            || JsonSerializer.Deserialize<EpisodeScriptFile>(vRun.ScriptJson, cJson) is not { Parts.Count: > 0 } vScript)
        {
            return null;
        }

        var vStory = LocalEpisodeMaker.FilmStory(vScript);
        vStory.MadeOn = vRun.Talking ?? string.Empty;
        var vPlan = objPlanner is null ? null : await objPlanner.OpenAsync(FilmPlanner.Key(aUserId, aRunId), aCancellationToken).ConfigureAwait(false);
        var vScenes = vRun.Takes.OrderBy(aTake => aTake.TakeIndex).Select(aTake => new CartoonSceneState
        {
            Number = aTake.TakeIndex,
            State = aTake.State switch { EpisodeStates.Succeeded => CartoonStates.Done, EpisodeStates.Skipped => CartoonStates.Failed, EpisodeStates.Running => CartoonStates.Making, _ => CartoonStates.Waiting },
        }).ToList();
        return FilmSteps.Of(vStory, vScript.Cartoon == true, vPlan, vScenes, vRun.State == EpisodeStates.Succeeded, vRun.DurationSeconds, 0);
    }

    /// <summary>What keeps this Mac's own engines from making the story with this cast, in plain words; null when nothing does.</summary>
    private async Task<string?> ThisMacProblemAsync(CartoonStory aStory, bool aCartoon, string aUserId, bool aStart, CancellationToken aStop)
        => (await ThisMacCheckAsync(aStory, aCartoon, aUserId, aStart, aStop).ConfigureAwait(false)).Problem;

    /// <summary>The versions this Mac would make the story with, or what keeps it from that.</summary>
    private async Task<(LocalFilmModels? Models, string? Problem)> ThisMacCheckAsync(CartoonStory aStory, bool aCartoon, string aUserId, bool aStart, CancellationToken aStop)
    {
        if (objLocalFilm is not { IsInBuild: true } || objCast is null)
        {
            return (null, cNotHere);
        }

        var (_, vNoCast) = await LocalEpisodeMaker.CastAsync(objCast, aStory, aCartoon, aUserId, aStop).ConfigureAwait(false);
        if (vNoCast.Length > 0)
        {
            return (null, vNoCast);
        }

        var vCheck = await objLocalFilm.CheckAsync(FilmSteps.Needs(aStory), aUserId, aStart, aStop).ConfigureAwait(false);
        return vCheck.Ready ? (vCheck.Models, null) : (null, vCheck.Missing);
    }
}
