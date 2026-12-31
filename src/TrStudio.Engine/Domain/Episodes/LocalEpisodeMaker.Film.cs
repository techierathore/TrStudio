using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Episodes;

public sealed partial class LocalEpisodeMaker
{
    private async Task FilmPicturesAsync(Context aContext, bool aCartoon)
    {
        var vRun = aContext.Run;
        var vStory = CartoonStoryReader.FromScript(aContext.Script);
        var vShots = aContext.Part.Shots.Where(aShot => aShot.Seconds > 0).ToArray();
        vStory.Scenes.RemoveAll(aScene => aScene.Seconds <= 0);
        for (var vIndex = 0; vIndex < vShots.Length; vIndex++)
        {
            var vScene = vStory.Scenes[vIndex];
            vScene.People = ShotDirection.PictureOrder(vShots[vIndex]).ToList();
            // The per-take correction is applied to the actual clip below. It must never recast the production.
            vScene.Action = vScene.Action.Split(EpisodeService.CorrectionMark, 2, StringSplitOptions.None)[0];
            if (vShots[vIndex].Spoken.Trim().Length > 0)
            {
                // The speaker close, one hard action and the things the line speaks of (BRD-293 to BRD-296) are planned before anything is drawn.
                var vShot = vShots[vIndex];
                vScene.Action = ShotDirection.Direct(new EpisodeShotInfo
                {
                    ShotNumber = vShot.ShotNumber, Seen = vScene.Action, Characters = vShot.Characters, Spoken = vShot.Spoken, SpokenBy = vShot.SpokenBy,
                    SpokenLines = vShot.SpokenLines, OnScreenText = vShot.OnScreenText, Seconds = vShot.Seconds
                }).Description;
            }
        }
        var vCast = await objServices.GetRequiredService<CartoonCast>().ResolveAsync(vStory, vRun.UserId, aCartoon, aContext.Stop);
        var vTakes = await objServices.GetRequiredService<FilmPlanner>().PrepareAsync(vRun.UserId, vRun.EpisodeRunId, vStory, aCartoon, vCast, aContext.Stop);
        foreach (var vPerson in vCast.Values)
            if (vPerson.Voice is { } vSample) aContext.Samples[vPerson.Name] = vSample;
        for (var vIndex = 0; vIndex < vShots.Length; vIndex++)
        {
            var vTake = vTakes[vIndex];
            aContext.FilmShots.Add(vShots[vIndex].ShotNumber, vTake);
            foreach (var vName in vStory.Scenes[vIndex].People)
            {
                var vPerson = vTake.Cast[vName];
                aContext.Looks[vName] = vPerson.Look;
                if (IsFilm(vRun) || aContext.Pictures.ContainsKey(vName)) continue;
                // The Comfy image-to-video path takes asset ids rather than local paths.
                var vId = Guid.NewGuid();
                await objAssets.InsertAsync(new GeneratedAsset
                {
                    AssetId = vId, UserId = vRun.UserId, Kind = "image", StoragePath = vPerson.PicturePath!,
                    ModelId = "film-reference", ParamsJson = "{}", ProvenanceJson = "{}", CreatedUtc = DateTime.UtcNow
                }, aContext.Stop);
                aContext.Pictures.Add(vName, vId);
            }
        }
    }

    private static Task<LocalVoiceSpeech> SpeakLineAsync(Context aContext, LocalVoiceClient aClient, string aWords, string aLanguage, string aKey, long aSeed)
        => aContext.Samples.TryGetValue(aKey, out var vSample)
            ? aClient.SpeakLikeAsync(aWords, aLanguage, vSample, aSeed, aContext.Stop)
            : aClient.SpeakAsync(aWords, aLanguage, aKey, aSeed, aContext.Stop);
}
