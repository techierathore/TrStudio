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
        var vStory = FilmStory(aContext.Script);
        var vShots = aContext.Part.Shots.Where(aShot => aShot.Seconds > 0).ToArray();
        var vCast = await objServices.GetRequiredService<CartoonCast>().ResolveAsync(vStory, vRun.UserId, aCartoon, aContext.Stop);
        var vTakes = await objServices.GetRequiredService<FilmPlanner>().PrepareAsync(vRun.UserId, vRun.EpisodeRunId, vStory, aCartoon, vCast, aContext.Stop);
        foreach (var vPerson in vCast.Values)
            if (vPerson.Voice is not null) aContext.Samples[vPerson.Name] = vPerson;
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

    private Task<LocalVoiceSpeech> SpeakLineAsync(Context aContext, LocalVoiceClient aClient, string aWords, string aLanguage, string aKey, long aSeed)
        => aContext.Samples.TryGetValue(aKey, out var vPerson)
            ? aClient.SpeakLikeAsync(aWords, aLanguage, vPerson.Voice!, aSeed, aContext.Stop,
                aNow => objServices.GetRequiredService<CartoonCast>().VoicesStillAllowedAsync([vPerson], aContext.Run.UserId, aNow))
            : aClient.SpeakAsync(aWords, aLanguage, aKey, aSeed, aContext.Stop);
}
