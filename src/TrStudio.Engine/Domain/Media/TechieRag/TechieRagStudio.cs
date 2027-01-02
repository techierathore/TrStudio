using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// The screens' side of TechieRag (BRD-364 to BRD-368): turns library assets and characters into files for
/// <see cref="ITechieRagMedia"/>, and keeps each finished picture or clip in the library like any other, so it shows in
/// the run card, the player and the Gallery. Nothing made here leaves this Mac (BRD-372); only Get asks huggingface.co, for a model's file list and its files.
/// </summary>
public sealed class TechieRagStudio
{
    private readonly ITechieRagMedia objMedia;
    private readonly IAssetRepository objAssets;
    private readonly IAssetStorage objStorage;
    private readonly ICharacterRepository objCharacters;
    private readonly ILogger<TechieRagStudio> objLogger;
    private readonly ConcurrentDictionary<string, Kept> objKept = new();
    private readonly ConcurrentDictionary<string, Avatar> objAvatars = new();
    private readonly IClipJoiner? objJoiner;
    private readonly TechieRagSafety objSafety;
    private readonly VoiceSampleGate? objVoices;
    private const string NoGate = "Whether the voice may be used cannot be checked in this build, so nothing was made.";

    /// <summary>Creates the studio.</summary>
    public TechieRagStudio(ITechieRagMedia aMedia, IAssetRepository aAssets, IAssetStorage aStorage, ICharacterRepository aCharacters, TechieRagSafety aSafety, ILogger<TechieRagStudio> aLogger, IClipJoiner? aJoiner = null, VoiceSampleGate? aVoices = null)
    {
        objVoices = aVoices;
        objJoiner = aJoiner;
        objSafety = aSafety;
        objMedia = aMedia;
        objAssets = aAssets;
        objStorage = aStorage;
        objCharacters = aCharacters;
        objLogger = aLogger;
    }

    private sealed record Kept(string UserId, Guid? AssetId, bool Storing, string? Problem);

    private sealed class Avatar(string aUserId)
    {
        public string UserId { get; } = aUserId;

        public TechieRagJobView View { get; set; } = new();

        public CancellationTokenSource Cancel { get; } = new();
    }

    /// <summary>
    /// BRD-368 (owner, 29 Dec 2026: the fourth choice on Avatar studio, This Mac (TechieRag)): the talking avatar from
    /// the character's kept picture, the script and the character's kept voice sample. TechieRag makes at most 15
    /// seconds a call, so the script is made in parts of whole sentences, each at most 15 seconds, joined in order with
    /// nothing dropped; the line says which part is being made.
    /// </summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aScript">The script.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>Where it stands.</returns>
    public async Task<TechieRagJobView> StartAvatarAsync(Guid aCharacterId, string aScript, string aUserId)
    {
        var vCharacter = await objCharacters.GetAsync(aCharacterId, aUserId).ConfigureAwait(false);
        if (vCharacter is null)
        {
            return Refused("the avatar", "That character was not found.");
        }

        // A person from a photo is shown from the photo they agreed to, as in a film; anyone else from the first picture on the card.
        var vPictureId = vCharacter.PhotoAssetId is { } vPhoto && IsRealistic(vCharacter) ? vPhoto : FirstPicture(vCharacter);
        var vPicture = vPictureId is { } vShown ? await PathAsync(vShown, aUserId, CancellationToken.None).ConfigureAwait(false) : null;
        if (vPicture is null)
        {
            return Refused("the avatar", $"{vCharacter.Name} has no picture in Characters. Add one there first.");
        }

        var vVoice = vCharacter.VoiceSampleAssetId is { } vVoiceId ? await PathAsync(vVoiceId, aUserId, CancellationToken.None).ConfigureAwait(false) : null;
        if (vVoice is null)
        {
            return Refused("the avatar", $"{vCharacter.Name} has no kept voice sample in Characters. Give {vCharacter.Name} a voice there first.");
        }

        var vParts = TechieRagParts.Split(aScript ?? string.Empty);
        if (vParts.Count == 0)
        {
            return Refused("the avatar", "Write the script first.");
        }

        if (vParts.Count > 1 && objJoiner is not { IsAvailable: true })
        {
            return Refused("the avatar", "The parts cannot be joined on this computer, so only a script of at most 15 seconds can be made.");
        }

        if (objMedia.CheckOnDisk(TechieRagModel.TalkingShot) is { Length: > 0 } vNotHere)
        {
            return Refused("the avatar", vNotHere);
        }

        var vAsk = new TechieRagAsk(aUserId, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, aScript ?? string.Empty)
        {
            Characters = [vCharacter.CharacterId], Pictures = [vPictureId!.Value], Voices = [vCharacter.VoiceSampleAssetId!.Value], SpeakerCharacters = [vCharacter.CharacterId],
        };
        if (await objSafety.RefusalAsync(vAsk, CancellationToken.None).ConfigureAwait(false) is { } vUnsafe)
        {
            return Refused("the avatar", vUnsafe);
        }

        // From here on only these bytes are used; the file on the card is not opened for the engine.
        byte[]? vTaken;
        try
        {
            vTaken = objVoices is null ? null : await objVoices.OpenCharacterAsync(aCharacterId, aUserId, CancellationToken.None).ConfigureAwait(false);
        }
        catch (VoiceFaultException vNoVoice)
        {
            return Refused("the avatar", vNoVoice.Error.Message);
        }

        if (vTaken is null)
        {
            return Refused("the avatar", objVoices is null ? NoGate : $"{vCharacter.Name}'s voice sample is not there any more. Add it again on Characters.");
        }

        // Asked again for every part when it has its turn: the photo, the recording and both agreements may have changed while it waited.
        var vBegan = await objSafety.ShownAsync(vAsk, CancellationToken.None).ConfigureAwait(false);
        async Task<string?> RefusesAsync(CancellationToken aNow) => await objSafety.AgainAsync(vAsk, vBegan, aNow).ConfigureAwait(false)
            ?? await VoiceSampleGate.ChangedAsync(vTaken, () => objVoices!.OpenCharacterAsync(aCharacterId, aUserId, aNow)).ConfigureAwait(false);

        var vId = "trav-" + Guid.NewGuid().ToString("N")[..12];
        var vAvatar = new Avatar(aUserId) { View = new TechieRagJobView { JobId = vId, Label = $"{vCharacter.Name}'s avatar", State = "waiting", Line = $"Starting: {vParts.Count} part(s) of at most 15 seconds." } };
        objAvatars[vId] = vAvatar;
        _ = Task.Run(() => MakeAvatarAsync(vAvatar, vCharacter, vPicture, vTaken, Path.GetExtension(vVoice), vParts, vBegan, RefusesAsync));
        return vAvatar.View;
    }

    private async Task MakeAvatarAsync(Avatar aAvatar, Character aCharacter, string aPicture, byte[] aVoice, string aEnding, IReadOnlyList<string> aParts,
        IReadOnlyList<Characters.DepictedPerson> aShown, Func<CancellationToken, Task<string?>> aRefuses)
    {
        var vFolder = UserFolder(aAvatar.UserId);
        var vClips = new List<string>();
        var vSeconds = 0.0;
        try
        {
            using var vVoices = new JobVoices(vFolder);
            var vSample = vVoices.Write(aVoice, aEnding, TechieRagParts.ShareOf(1));
            for (var vIndex = 0; vIndex < aParts.Count; vIndex++)
            {
                var vPart = aParts[vIndex];
                var vShot = new TechieRagShot(
                    $"{aCharacter.Description?.Trim().TrimEnd('.')}. Picture 1 looks into the camera and says: \"{vPart}\"",
                    [aPicture], [vSample], Path.Combine(vFolder, $"avatar-{aAvatar.View.JobId}-part{vIndex + 1:00}.mp4"),
                    TechieRagParts.SecondsOf(vPart), 480, 864, Seed: aCharacter.Seed + vIndex) { Refuses = aRefuses };
                var vNumber = vIndex + 1;
                var vEnd = await objMedia.MakeShotAsync(vShot, $"part {vNumber} of {aParts.Count} of {aCharacter.Name}'s avatar",
                    new Progress<TechieRagStatus>(s => aAvatar.View = new TechieRagJobView
                    {
                        JobId = aAvatar.View.JobId, Label = aAvatar.View.Label, State = s.State is "done" ? "making" : s.State,
                        Line = $"Part {vNumber} of {aParts.Count}: {s.Line}", Stage = s.Stage, Completed = s.Completed, Total = s.Total,
                    }), aAvatar.Cancel.Token).ConfigureAwait(false);
                if (vEnd.State != "done" || vEnd.FilePath is null)
                {
                    aAvatar.View = new TechieRagJobView { JobId = aAvatar.View.JobId, Label = aAvatar.View.Label, State = vEnd.State, Line = $"Part {vNumber} of {aParts.Count}: {vEnd.Line}" };
                    return;
                }

                vClips.Add(vEnd.FilePath);
                vSeconds += vEnd.Seconds;
            }

            // The voice is not needed for joining, so its file is gone before the job says that it is ready.
            vVoices.Dispose();
            var vAssetId = Guid.NewGuid();
            var vOutput = Path.Combine(vFolder, $"{vAssetId:N}.mp4");
            if (vClips.Count == 1)
            {
                File.Move(vClips[0], vOutput);
            }
            else
            {
                aAvatar.View = new TechieRagJobView { JobId = aAvatar.View.JobId, Label = aAvatar.View.Label, State = "making", Line = $"Joining the {vClips.Count} parts in order." };
                var vJoined = await objJoiner!.JoinAsync(vClips, vOutput, aAvatar.Cancel.Token).ConfigureAwait(false);
                if (!vJoined.Ok)
                {
                    aAvatar.View = new TechieRagJobView { JobId = aAvatar.View.JobId, Label = aAvatar.View.Label, State = "failed", Line = $"The parts could not be joined: {vJoined.Problem}" };
                    return;
                }
            }

            if (await KeepAsync(aAvatar.UserId, vAssetId, vOutput, "video", 480, 864, aCharacter.Seed,
                JsonSerializer.Serialize(new { characterId = aCharacter.CharacterId, parts = aParts, tier = "techierag" }), TechieRagModels.ShotId, vSeconds, aShown, aRefuses).ConfigureAwait(false) is { } vLate)
            {
                aAvatar.View = new TechieRagJobView { JobId = aAvatar.View.JobId, Label = aAvatar.View.Label, State = "failed", Line = vLate };
                return;
            }

            aAvatar.View = new TechieRagJobView { JobId = aAvatar.View.JobId, Label = aAvatar.View.Label, State = "done", Line = $"Ready: {aParts.Count} part(s) joined, made on this Mac in {Math.Round(vSeconds / 60, 1)} minutes.", AssetId = vAssetId, Seconds = Math.Round(vSeconds, 1) };
        }
        catch (Exception vException)
        {
            aAvatar.View = new TechieRagJobView { JobId = aAvatar.View.JobId, Label = aAvatar.View.Label, State = "failed", Line = TechieRagMedia.Plain(vException) };
        }
        finally
        {
            foreach (var vClip in vClips.Where(File.Exists))
            {
                File.Delete(vClip);
            }
        }
    }

    private static bool IsRealistic(Character aCharacter) => aCharacter.Realism == CharacterRealism.Photoreal || aCharacter.PhotorealOfRealPerson;

    private static Guid? FirstPicture(Character aCharacter)
    {
        try
        {
            var vRefs = JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(aCharacter.ReferenceAssetsJson) ? "[]" : aCharacter.ReferenceAssetsJson);
            return vRefs?.Select(r => Guid.TryParse(r, out var g) ? g : (Guid?)null).FirstOrDefault(g => g is not null);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Starts a picture (Image studio, New Character).</summary>
    /// <param name="aRequest">What to make.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>Where it stands.</returns>
    public async Task<TechieRagJobView> StartPictureAsync(TechieRagPictureRequest aRequest, string aUserId)
    {
        Character? vCharacter = null;
        if (aRequest.CharacterId is { } vCharacterId)
        {
            vCharacter = await objCharacters.GetAsync(vCharacterId, aUserId).ConfigureAwait(false);
            if (vCharacter is null)
            {
                return Refused("Make the picture", "That character was not found.");
            }
        }

        var vAssetId = Guid.NewGuid();
        var vOutput = Path.Combine(UserFolder(aUserId), $"{vAssetId:N}.png");
        // A new picture of a saved character with no prompt given is made from the character's own image prompt.
        var vPrompt = string.IsNullOrWhiteSpace(aRequest.Prompt) ? vCharacter?.Description ?? string.Empty : aRequest.Prompt;
        var vPicture = new TechieRagPicture(vPrompt.Trim(), vOutput, aRequest.Width, aRequest.Height, aRequest.Steps, aRequest.Seed ?? Random.Shared.NextInt64(1, int.MaxValue));
        var vRefused = objMedia.CheckPicture(vPicture) ?? (objMedia.CheckOnDisk(TechieRagModel.Picture) is { Length: > 0 } vNotHere ? vNotHere : null);
        if (vRefused is not null)
        {
            return Refused("Make the picture", vRefused);
        }

        var vAsk = new TechieRagAsk(aUserId, TechieRagModels.PictureId, GenerationTaskType.TextToImage, vPicture.Prompt) { Characters = vCharacter is null ? [] : [vCharacter.CharacterId] };
        if (await objSafety.RefusalAsync(vAsk, CancellationToken.None).ConfigureAwait(false) is { } vUnsafe)
        {
            return Refused("Make the picture", vUnsafe);
        }

        var vShown = await objSafety.ShownAsync(vAsk, CancellationToken.None).ConfigureAwait(false);
        vPicture = vPicture with { Shown = vShown, Refuses = aNow => objSafety.AgainAsync(vAsk, vShown, aNow) };

        var vLabel = vCharacter is null ? "a picture on Image studio" : $"{vCharacter.Name}'s picture";
        var vId = objMedia.StartPicture(vPicture, vLabel);
        objKept[vId] = new Kept(aUserId, null, false, null);
        _ = KeepWhenDoneAsync(vId, aUserId, vAssetId, "image", aRequest.Width, aRequest.Height, vPicture.Seed,
            ChatMaterial.With(JsonSerializer.Serialize(new { prompt = vPicture.Prompt, width = vPicture.Width, height = vPicture.Height, steps = vPicture.Steps, seed = vPicture.Seed }), aRequest.FromChat),
            TechieRagModels.PictureId, vCharacter, vShown, vPicture.Refuses);
        return View(objMedia.Get(vId)!);
    }

    /// <summary>Starts a shot (Video studio, BRD-366 and BRD-367).</summary>
    /// <param name="aRequest">What to make.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>Where it stands.</returns>
    public async Task<TechieRagJobView> StartShotAsync(TechieRagShotRequest aRequest, string aUserId)
    {
        var (vShot, vAssetId, vProblem, vVoices) = await ShotAsync(aRequest, aUserId, CancellationToken.None).ConfigureAwait(false);
        if (vProblem is not null)
        {
            return Refused(aRequest.Label ?? "the shot", vProblem);
        }

        if (objMedia.CheckOnDisk(TechieRagModel.TalkingShot) is { Length: > 0 } vNotHere)
        {
            vVoices?.Dispose();
            return Refused(aRequest.Label ?? "the shot", vNotHere);
        }

        var vId = objMedia.StartShot(vShot!, aRequest.Label ?? (vShot!.Voices.Count > 0 ? "a talking shot on Video studio" : "a shot on Video studio"));
        objKept[vId] = new Kept(aUserId, null, false, null);
        _ = KeepWhenDoneAsync(vId, aUserId, vAssetId, "video", vShot!.Width, vShot.Height, vShot.Seed,
            ChatMaterial.With(JsonSerializer.Serialize(new { prompt = vShot.Prompt, seconds = vShot.Seconds, width = vShot.Width, height = vShot.Height, pictures = aRequest.PictureAssetIds, voices = aRequest.VoiceAssetIds, seed = vShot.Seed }), aRequest.FromChat),
            TechieRagModels.ShotId, null, vShot.Shown, vShot.Refuses, vVoices);
        return View(objMedia.Get(vId)!);
    }

    /// <summary>Builds the files of a shot from library assets: pictures and voice samples.</summary>
    /// <returns>The shot, the asset id its clip will have, or what is wrong; and the job's private voice files, which go when the job is over.</returns>
    private async Task<(TechieRagShot? Shot, Guid AssetId, string? Problem, JobVoices? Voices)> ShotAsync(TechieRagShotRequest aRequest, string aUserId, CancellationToken aCancellationToken)
    {
        var vPictures = new List<string>();
        foreach (var vId in aRequest.PictureAssetIds)
        {
            var vPath = await PathAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vPath is null)
            {
                return (null, Guid.Empty, "A picture of the shot is no longer in the library. Pick it again.", null);
            }

            vPictures.Add(vPath);
        }

        var vVoices = new List<string>();
        foreach (var vId in aRequest.VoiceAssetIds)
        {
            var vPath = await PathAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vPath is null)
            {
                return (null, Guid.Empty, "A voice sample of the shot is no longer in the library. Pick it again.", null);
            }

            vVoices.Add(vPath);
        }

        var vAssetId = Guid.NewGuid();
        var vShot = new TechieRagShot(aRequest.Prompt.Trim(), vPictures, vVoices, Path.Combine(UserFolder(aUserId), $"{vAssetId:N}.mp4"),
            aRequest.Seconds, aRequest.Width, aRequest.Height, Seed: aRequest.Seed ?? Random.Shared.NextInt64(1, int.MaxValue));
        var vRefused = objMedia.CheckShot(vShot);
        if (vRefused is not null)
        {
            return (null, Guid.Empty, vRefused, null);
        }

        var vAsk = new TechieRagAsk(aUserId, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, vShot.Prompt)
        {
            Pictures = [.. aRequest.PictureAssetIds], Voices = [.. aRequest.VoiceAssetIds], FaceOf = aRequest.FaceOf, VoiceOf = aRequest.VoiceOf,
        };
        if (await objSafety.RefusalAsync(vAsk, aCancellationToken).ConfigureAwait(false) is { } vUnsafe)
        {
            return (null, Guid.Empty, vUnsafe, null);
        }

        var vShown = await objSafety.ShownAsync(vAsk, aCancellationToken).ConfigureAwait(false);
        vShot = vShot with { Shown = vShown };
        if (vVoices.Count == 0)
        {
            return (vShot with { Refuses = aNow => objSafety.AgainAsync(vAsk, vShown, aNow) }, vAssetId, null, null);
        }

        if (objVoices is null)
        {
            return (null, Guid.Empty, NoGate, null);
        }

        // The recordings go to the engine as private copies of the bytes that were checked.
        var vTaken = new List<(Guid Id, byte[] Bytes)>();
        var vPrivate = new JobVoices(UserFolder(aUserId));
        try
        {
            var vFiles = new List<string>();
            foreach (var (vId, vPath) in vAsk.Voices.Zip(vVoices))
            {
                var vBytes = await objVoices.OpenAssetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false)
                    ?? throw VoiceFaultException.Of(StudioErrorCode.NotFound, "A voice sample of the shot is no longer in the library. Pick it again.");
                vTaken.Add((vId, vBytes));
                vFiles.Add(vPrivate.Write(vBytes, Path.GetExtension(vPath)));
            }

            vShot = vShot with { Voices = vFiles };
        }
        catch (Exception vException)
        {
            vPrivate.Dispose();
            return vException is VoiceFaultException vFault ? (null, Guid.Empty, vFault.Error.Message, null) : throw vException;
        }

        async Task<string?> RefusesAsync(CancellationToken aNow)
        {
            if (await objSafety.AgainAsync(vAsk, vShown, aNow).ConfigureAwait(false) is { } vNo)
            {
                return vNo;
            }

            foreach (var (vId, vBytes) in vTaken)
            {
                if (await VoiceSampleGate.ChangedAsync(vBytes, () => objVoices.OpenAssetAsync(vId, aUserId, aNow)).ConfigureAwait(false) is { } vChanged)
                {
                    return vChanged;
                }
            }

            return null;
        }

        return (vShot with { Refuses = RefusesAsync }, vAssetId, null, vPrivate);
    }

    /// <summary>Where a job stands, with the library asset once it is kept.</summary>
    /// <param name="aJobId">The job.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>The view, or null for an unknown job or another user's.</returns>
    public TechieRagJobView? Get(string aJobId, string aUserId)
    {
        if (objAvatars.TryGetValue(aJobId, out var vAvatar))
        {
            return vAvatar.UserId == aUserId ? vAvatar.View : null;
        }

        if (objMedia.Get(aJobId) is not { } vStatus)
        {
            return null;
        }

        if (objKept.TryGetValue(aJobId, out var vKept) && vKept.UserId != aUserId)
        {
            return null;
        }

        var vView = View(vStatus);
        if (vKept is null || vStatus.State != "done")
        {
            return vView;
        }

        if (vKept.Problem is not null)
        {
            vView.State = "failed";
            vView.Line = vKept.Problem;
        }
        else if (vKept.AssetId is null)
        {
            vView.State = "making";
            vView.Line = "Keeping it in the library.";
        }
        else
        {
            vView.AssetId = vKept.AssetId;
        }

        return vView;
    }

    /// <summary>Cancels a job of this user.</summary>
    /// <returns>Whether it was running.</returns>
    public bool Cancel(string aJobId, string aUserId)
    {
        if (objAvatars.TryGetValue(aJobId, out var vAvatar) && vAvatar.UserId == aUserId)
        {
            vAvatar.Cancel.Cancel();
            return true;
        }

        return objKept.TryGetValue(aJobId, out var vKept) && vKept.UserId == aUserId && objMedia.Cancel(aJobId);
    }

    /// <summary>The view of a status.</summary>
    /// <param name="aStatus">The status.</param>
    /// <returns>The view.</returns>
    public static TechieRagJobView View(TechieRagStatus aStatus) => new()
    {
        JobId = aStatus.JobId,
        Label = aStatus.Label,
        State = aStatus.State,
        Line = aStatus.Line,
        Stage = aStatus.Stage,
        Completed = aStatus.Completed,
        Total = aStatus.Total,
        Seconds = Math.Round(aStatus.Seconds, 1),
        Folder = aStatus.State == "done" && aStatus.FilePath is { } vPath && Directory.Exists(vPath) ? vPath : null,
    };

    /// <summary>Keeps a finished file in the library as a picture or a clip, without moving it. Whoever is in it is asked about once more right before; refused, the file goes.</summary>
    /// <returns>Null when it is kept; otherwise the plain refusal.</returns>
    private async Task<string?> KeepAsync(string aUserId, Guid aAssetId, string aPath, string aKind, int aWidth, int aHeight, long aSeed, string aParamsJson, string aModelId, double aSeconds,
        IReadOnlyList<Characters.DepictedPerson> aShown, Func<CancellationToken, Task<string?>>? aRefuses)
    {
        var vNow = DateTime.UtcNow;
        // Finding 4 (30 Dec 2026): a clip keeps its measured length, the field every screen reads.
        var vProvenance = JsonSerializer.Serialize(new
        {
            Generator = "TechieRag.Media 1.2.3 in TrStudio", ModelId = aModelId, Seed = aSeed, MadeInSeconds = Math.Round(aSeconds, 1),
            DurationSeconds = aKind == "video" ? Mp4Facts.Seconds(aPath) is { } vLength ? Math.Round(vLength, 2) : (double?)null : null,
            Synthetic = true, CreatedUtc = vNow,
        });
        if (aRefuses is not null && await aRefuses(CancellationToken.None).ConfigureAwait(false) is { } vLate)
        {
            File.Delete(aPath);
            return TechieRagSafety.Late(vLate);
        }

        await objAssets.InsertAsync(new GeneratedAsset
        {
            AssetId = aAssetId,
            JobId = Guid.NewGuid(),
            UserId = aUserId,
            Kind = aKind,
            StoragePath = aPath,
            ThumbnailPath = aKind == "image" ? aPath : null,
            Width = aWidth,
            Height = aHeight,
            SeedUsed = aSeed,
            ParamsJson = aParamsJson,
            ModelId = aModelId,
            ProvenanceJson = Characters.DepictedPeople.With(vProvenance, aShown) ?? vProvenance,
            CreatedUtc = vNow,
        }).ConfigureAwait(false);
        return null;
    }

    /// <summary>The library file of an asset of this user.</summary>
    /// <returns>The path, or null.</returns>
    public async Task<string?> PathAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken)
    {
        var vAsset = await objAssets.GetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false);
        return vAsset is not null && File.Exists(vAsset.StoragePath) ? vAsset.StoragePath : null;
    }

    /// <summary>The folder TechieRag's files of a user go in, under the library.</summary>
    /// <param name="aUserId">The user.</param>
    /// <returns>The folder.</returns>
    public string UserFolder(string aUserId)
    {
        var vInvalid = Path.GetInvalidFileNameChars();
        var vClean = new string(aUserId.Select(c => vInvalid.Contains(c) ? '_' : c).ToArray());
        var vFolder = Path.Combine(objStorage.RootPath, string.IsNullOrWhiteSpace(vClean) ? "unknown" : vClean, "techierag");
        Directory.CreateDirectory(vFolder);
        return vFolder;
    }

    private async Task KeepWhenDoneAsync(string aJobId, string aUserId, Guid aAssetId, string aKind, int aWidth, int aHeight, long aSeed, string aParamsJson, string aModelId, Character? aCharacter,
        IReadOnlyList<Characters.DepictedPerson> aShown, Func<CancellationToken, Task<string?>>? aRefuses, JobVoices? aVoices = null)
    {
        try
        {
            TechieRagStatus? vStatus;
            while ((vStatus = objMedia.Get(aJobId)) is { IsOver: false })
            {
                await Task.Delay(500).ConfigureAwait(false);
            }

            if (vStatus is not { State: "done", FilePath: { } vPath })
            {
                return;
            }

            if (await KeepAsync(aUserId, aAssetId, vPath, aKind, aWidth, aHeight, aSeed, aParamsJson, aModelId, vStatus.Seconds, aShown, aRefuses).ConfigureAwait(false) is { } vLate)
            {
                objKept[aJobId] = new Kept(aUserId, null, false, vLate);
                return;
            }

            if (aCharacter is not null)
            {
                await AttachPictureAsync(aCharacter, aAssetId, aUserId).ConfigureAwait(false);
            }

            objKept[aJobId] = new Kept(aUserId, aAssetId, false, null);
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "A TechieRag result could not be kept");
            objKept[aJobId] = new Kept(aUserId, null, false, $"It was made but could not be kept in the library: {vException.Message}");
        }
        finally
        {
            aVoices?.Dispose();
        }
    }

    /// <summary>Keeps a new picture as the character's picture (BRD-365); a kept picture is never replaced (BRD-337).</summary>
    private async Task AttachPictureAsync(Character aCharacter, Guid aAssetId, string aUserId)
    {
        var vRefs = new List<string>();
        try
        {
            vRefs = JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(aCharacter.ReferenceAssetsJson) ? "[]" : aCharacter.ReferenceAssetsJson) ?? [];
        }
        catch (JsonException)
        {
        }

        // A character that already has a picture keeps it first; the new one is added after it.
        vRefs.Add(aAssetId.ToString("D"));
        await objCharacters.SetReferenceAssetsAsync(aCharacter.CharacterId, JsonSerializer.Serialize(vRefs), aUserId).ConfigureAwait(false);
    }

    private static TechieRagJobView Refused(string aLabel, string aLine) => new()
    {
        JobId = string.Empty,
        Label = aLabel,
        State = "failed",
        Line = aLine,
    };
}
