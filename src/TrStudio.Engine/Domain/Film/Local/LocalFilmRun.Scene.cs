using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Engine.Domain.Film.Local;

/// <summary>One scene as Films and Episodes both hand it over: its words and sounds are ready, its people have their sheets.</summary>
/// <param name="Scene">The scene.</param>
/// <param name="Wrong">What the person said is wrong in it.</param>
/// <param name="VoiceSeconds">The length of each spoken line.</param>
/// <param name="Cast">Its people.</param>
/// <param name="Shown">Whose likeness each of the shot's pictures shows; null for a place or a thing.</param>
/// <param name="Cartoon">The look.</param>
/// <param name="Language">The language's name.</param>
/// <param name="First">The first picture kept from an earlier try, or null.</param>
/// <param name="Shot">The pictures, sounds, size, seed and place of the clip.</param>
/// <param name="Work">A folder for passing files.</param>
/// <param name="Label">What the queue shows.</param>
internal sealed record LocalScene(CartoonScene Scene, IReadOnlyList<string> Wrong, IReadOnlyList<double> VoiceSeconds, IReadOnlyDictionary<string, CartoonPerson> Cast, IReadOnlyList<string?> Shown,
    bool Cartoon, string Language, Guid? First, ClipRequest Shot, string Work, string Label);

/// <summary>What came of a scene besides its clip.</summary>
/// <param name="First">Its first picture.</param>
/// <param name="Note">One plain line when the best silent clip still slides or jumps, else empty.</param>
/// <param name="Heard">The sound to lay under the picture when the speaker is only heard, else null.</param>
internal sealed record LocalSceneMade(Guid? First, string Note, string? Heard);

internal sealed partial class LocalFilmRun
{
    /// <summary>Makes one scene: its first picture, then the talking or the silent clip that starts from it.</summary>
    /// <param name="aScene">The scene.</param>
    /// <param name="aDrawn">Told the new first picture before the clip begins, so a clip that fails does not lose it.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>What came of it; the clip is at the place the shot names.</returns>
    /// <exception cref="ClipException">The engine's own reason.</exception>
    internal async Task<LocalSceneMade> SceneAsync(LocalScene aScene, Func<Guid, Task> aDrawn, CancellationToken aStop)
    {
        var (vScene, vShot, vCast) = (aScene.Scene, aScene.Shot, aScene.Cast);
        var vSeen = CartoonPrompt.Seen(vScene, vCast);
        // The sheets are drawn by now, so a person's picture is the sheet's own view; it still says whose likeness it is.
        LocalPicture Shown(CartoonPerson aPerson) => Of(aPerson with { PictureAssetId = aScene.Cartoon ? aPerson.PictureAssetId : null });
        var vReal = vSeen.FirstOrDefault(aPerson => aPerson.IsRealPerson) ?? vSeen.FirstOrDefault(aPerson => aPerson.CharacterId is not null);
        LocalPicture vPicture;
        if (aScene.First is { } vKept && await objAssets.GetAsync(vKept, objUser, aStop).ConfigureAwait(false) is { } vAsset && File.Exists(vAsset.StoragePath))
        {
            vPicture = new(vAsset.StoragePath, vReal?.CharacterId, vReal is { IsRealPerson: true } ? vReal.Name : null, vKept);
        }
        else
        {
            var vFollowed = vShot.ReferenceImages.Select((aPath, aIndex) => aIndex < aScene.Shown.Count && aScene.Shown[aIndex] is { } vName
                ? Shown(vCast[vName] with { PicturePath = aPath }) : new LocalPicture(aPath)).ToList();
            vPicture = await FirstAsync(vShot.Opening.Length > 0 ? vShot.Opening : vShot.Prompt, vFollowed, vShot.Width, vShot.Height, vShot.Seed, $"{aScene.Label}, first picture", aStop).ConfigureAwait(false);
            await aDrawn(vPicture.AssetId!.Value).ConfigureAwait(false);
        }

        // A job names one person for each picture, and a silent shot goes with this one picture only; so the picture itself says who is on it.
        vPicture = vPicture with { People = [.. vSeen.SelectMany(aPerson => aPerson.AllShown).Distinct()] };
        var vTalks = FilmSteps.IsTalking(vScene);
        string? vSound = null;
        if (vScene.Lines.Count > 0)
        {
            var vTurns = new List<byte[]>();
            foreach (var vTurn in vShot.Turns)
            {
                vTurns.Add(await File.ReadAllBytesAsync(vTurn.Sound, aStop).ConfigureAwait(false));
            }

            vSound = Path.Combine(aScene.Work, "sound-of-the-shot.wav");
            await File.WriteAllBytesAsync(vSound, CartoonSound.Join(vTurns, 0), aStop).ConfigureAwait(false);
        }

        const string cQuiet = "Nobody speaks; every mouth stays closed.";
        var vWords = CartoonPrompt.Shot(vScene, aScene.Wrong, aScene.Cartoon);
        var vSeconds = CartoonPrompt.Needed(vScene, aScene.VoiceSeconds);
        var vMovement = vTalks ? null : SilentParts.Actions(vScene, Models.Move!.Of(TrStudio.Models.Enums.GenerationTaskType.ImageToVideo)!.Parts(vSeconds))
            .Select(aAction => $"{CartoonPrompt.Shot(vScene, aScene.Wrong, aScene.Cartoon, aAction)} {cQuiet}").ToList();
        var vFaces = vSeen.Where(aPerson => aPerson.PicturePath is not null).ToList();
        var vNote = await ShotAsync(new LocalShot(
            vTalks ? $"{vWords} {CartoonPrompt.Spoken(vScene, vCast, aScene.Language, true)}".Trim() : $"{vWords} {cQuiet}", vPicture,
            vFaces.Select(Shown).ToList(),
            vTalks ? vShot.ReferenceAudio.Zip(CartoonPrompt.Speakers(vScene), (aPath, aName) => new LocalPicture(aPath, vCast[aName].Voice is null ? null : vCast[aName].CharacterId,
                vCast[aName] is { IsRealPerson: true, Voice: not null } ? vCast[aName].Name : null)).ToList() : [],
            vTalks ? vSound : null, vSeconds, vShot.Width, vShot.Height, vShot.Seed, vShot.OutputPath, aScene.Label, vMovement, vFaces.Select(aPerson => aPerson.Name).ToList()), aStop).ConfigureAwait(false);
        return new(vPicture.AssetId, vNote, vTalks ? null : vSound);
    }
}
