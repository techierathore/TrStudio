using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.Video;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Cartoons;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Media;

/// <summary>
/// REQ-FN-192 and REQ-FN-194 where work waits for its turn: the avatar, a shot on Video studio, a cartoon's lines and a realistic film. The bytes that were
/// checked are the ones an engine gets, and a recording, a photo, an age or a consent that changed meanwhile stops the work before the engine. Invented
/// people, disposable files, the real in-process engine; only the program that draws and speaks is a stand-in.
/// </summary>
public sealed class CheckedWhileWaitingTests
{
    private const string UserId = CartoonKit.UserId;
    private static readonly byte[] Sound = CartoonKit.Wav(4, 3);
    private static readonly byte[] Another = CartoonKit.Wav(4, 9);

    [Theory(DisplayName = "REQ-FN-194 REQ-FN-192 every part of an avatar gets the checked recording from a private file, and a change while it waits stops it before the engine")]
    [InlineData("nothing", 3)]
    [InlineData("recording replaced", 0)]
    [InlineData("voice withdrawn", 0)]
    [InlineData("voice withdrawn after part 1", 1)]
    [InlineData("recording replaced after part 1", 1)]
    [InlineData("photo replaced", 0)]
    [InlineData("likeness withdrawn", 0)]
    [InlineData("under 18", 0)]
    [InlineData("cancelled", 0)]
    public async Task AnAvatarIsAskedAgainForEveryPart(string aChange, int aMade)
    {
        await using var vKit = await StartAsync();
        var vPerson = await vKit.PersonAsync("Mira");
        var vStudio = vKit.Get<TechieRagStudio>();
        string? vJob = null;
        vKit.Media.BeforeTurn = async aCount =>
        {
            if (aCount == (aChange.EndsWith("after part 1", StringComparison.Ordinal) ? 1 : 0))
            {
                await vKit.ChangeAsync(vPerson, aChange, () => vStudio.Cancel(vJob!, UserId));
            }
        };
        var vGo = new TaskCompletionSource();
        vKit.Media.Turn = vGo.Task;

        var vStart = await vStudio.StartAvatarAsync(vPerson.Id, string.Join(" ", Enumerable.Repeat("The kite went over the wall and the whole street looked up at it.", 5)), UserId);
        Assert.True(vStart.State == "waiting", vStart.Line);
        vJob = vStart.JobId;
        vGo.SetResult();
        var vEnd = await EndAsync(() => vStudio.Get(vJob, UserId)!);

        Assert.Equal(aMade, vKit.Media.Made.Count);
        Assert.All(vKit.Media.Made, aShot =>
        {
            Assert.Equal(Sound, Assert.Single(aShot.Voices).Bytes);
            Assert.NotEqual(vPerson.VoicePath, aShot.Voices[0].Path);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, aShot.Voices[0].Mode);
        });
        Assert.Equal(aChange == "nothing" ? "done" : aChange == "cancelled" ? "cancelled" : "failed", vEnd.State);
        await vKit.NothingIsLeftAsync();
    }

    [Theory(DisplayName = "REQ-FN-194 a shot on Video studio gets the checked recording from a private file, and a change while it waits stops it before the engine")]
    [InlineData("nothing")]
    [InlineData("recording replaced")]
    [InlineData("voice withdrawn")]
    [InlineData("photo replaced")]
    [InlineData("likeness withdrawn")]
    [InlineData("cancelled")]
    public async Task AShotIsAskedAgain(string aChange)
    {
        await using var vKit = await StartAsync();
        var vPerson = await vKit.PersonAsync("Mira");
        var vStudio = vKit.Get<TechieRagStudio>();
        string? vJob = null;
        vKit.Media.BeforeTurn = _ => vKit.ChangeAsync(vPerson, aChange, () => vStudio.Cancel(vJob!, UserId));
        var vGo = new TaskCompletionSource();
        vKit.Media.Turn = vGo.Task;

        var vStart = await vStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Namaste\"", PictureAssetIds = [vPerson.Photo], VoiceAssetIds = [vPerson.Recording] }, UserId);
        Assert.True(vStart.JobId.Length > 0, vStart.Line);
        vJob = vStart.JobId;
        vGo.SetResult();
        var vEnd = await EndAsync(() => vStudio.Get(vJob, UserId)!);

        Assert.Equal(aChange == "nothing" ? ("done", 1) : aChange == "cancelled" ? ("cancelled", 0) : ("failed", 0), (vEnd.State, vKit.Media.Made.Count));
        Assert.All(vKit.Media.Made, aShot => Assert.True(aShot.Voices.Single().Bytes.SequenceEqual(Sound) && aShot.Voices[0].Path != vPerson.VoicePath));
        await UntilAsync(() => !vKit.HasPrivateFiles());
        await vKit.NothingIsLeftAsync();
    }

    [Theory(DisplayName = "REQ-FN-192 REQ-FN-194 a picture, a shot or an avatar whose agreement is gone when it comes to the library is not kept, and its file is removed")]
    [InlineData("shot", "nothing")]
    [InlineData("shot", "voice withdrawn")]
    [InlineData("shot", "recording replaced")]
    [InlineData("shot", "likeness withdrawn")]
    [InlineData("shot", "photo replaced")]
    [InlineData("shot", "under 18")]
    [InlineData("picture", "nothing")]
    [InlineData("picture", "likeness withdrawn")]
    [InlineData("picture", "photo replaced")]
    [InlineData("avatar", "nothing")]
    [InlineData("avatar", "voice withdrawn")]
    public async Task ALateChangeKeepsTheResultOut(string aWhat, string aChange)
    {
        await using var vKit = await StartAsync();
        var vPerson = await vKit.PersonAsync("Mira");
        var vStudio = vKit.Get<TechieRagStudio>();
        vKit.Media.AfterLastLook = () => vKit.ChangeAsync(vPerson, aChange, () => true);
        var vBefore = vKit.Count("SELECT COUNT(*) FROM \"GeneratedAsset\"") + (aChange == "photo replaced" ? 1 : 0);

        var vStart = aWhat switch
        {
            "shot" => await vStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Namaste\"", PictureAssetIds = [vPerson.Photo], VoiceAssetIds = [vPerson.Recording] }, UserId),
            "picture" => await vStudio.StartPictureAsync(new TechieRagPictureRequest { Prompt = "Mira in the garden", CharacterId = vPerson.Id }, UserId),
            _ => await vStudio.StartAvatarAsync(vPerson.Id, "The kite went over the wall.", UserId),
        };
        Assert.True(vStart.JobId.Length > 0, vStart.Line);
        var vEnd = await EndAsync(() => vStudio.Get(vStart.JobId, UserId)!);

        Assert.Equal(aChange == "nothing" ? "done" : "failed", vEnd.State);
        Assert.Equal(vBefore + (aChange == "nothing" ? 1 : 0), vKit.Count("SELECT COUNT(*) FROM \"GeneratedAsset\""));
        if (aChange != "nothing")
        {
            Assert.Contains("not kept", vEnd.Line, StringComparison.Ordinal);
            Assert.False(File.Exists(vKit.Media.File), "The refused result is still on the disk.");
            var vCard = (await vKit.Get<ICharacterRepository>().GetAsync(vPerson.Id, UserId))!;
            Assert.Single(System.Text.Json.JsonSerializer.Deserialize<string[]>(vCard.ReferenceAssetsJson)!);
        }

        await vKit.NothingIsLeftAsync();
    }

    [Theory(DisplayName = "REQ-FN-192 only the very photo a person agreed to is used: another photo of theirs, one that was replaced, the same one on another card and one uploaded under their name are refused")]
    [InlineData("the agreed one", true)]
    [InlineData("the agreed one, nobody marked", true)]
    [InlineData("nobody marked and no agreement", false)]
    [InlineData("a second one on the card", false)]
    [InlineData("the one from before", false)]
    [InlineData("on another card", false)]
    [InlineData("on another card as a drawn person", false)]
    [InlineData("uploaded under the name", false)]
    [InlineData("the same photo uploaded under another name", false)]
    [InlineData("only the name agreed", false)]
    public async Task OnlyTheVeryPhoto(string aCase, bool aGoes)
    {
        await using var vKit = await StartAsync();
        var vPerson = await vKit.PersonAsync("Mira", aMarked: !aCase.Contains("nobody marked", StringComparison.Ordinal), aAgreed: aCase is not ("nobody marked and no agreement" or "only the name agreed"));
        var (vPicture, vName) = (vPerson.Photo, (string?)null);
        switch (aCase)
        {
            case "a second one on the card":
                vPicture = await vKit.PictureAsync(77, CharacterLikenessRule.PhotoModelId);
                await vKit.EditAsync(vPerson.Id, aPerson => aPerson.ReferenceAssetsJson = $"[\"{vPerson.Photo:D}\",\"{vPicture:D}\"]");
                break;
            case "the one from before":
                await vKit.ChangeAsync(vPerson, "photo replaced", () => false);
                await vKit.AgreeAsync(vPerson.Id);
                break;
            case "on another card" or "on another card as a drawn person":
                var vOther = await vKit.PersonAsync("Dev", aLook: aCase == "on another card" ? CharacterRealism.Photoreal : CharacterRealism.Stylized);
                vPicture = await vKit.PictureAsync(1, CharacterLikenessRule.PictureModelId, vPerson.PhotoBytes);
                await vKit.EditAsync(vOther.Id, aPerson => aPerson.ReferenceAssetsJson = $"[\"{vPicture:D}\"]");
                break;
            case "uploaded under the name":
                (vPicture, vName) = (await vKit.PictureAsync(78, "upload"), "Mira");
                await vKit.RecordAsync("Mira", ConsentModality.Face, true);
                break;
            case "the same photo uploaded under another name":
                (vPicture, vName) = (await vKit.PictureAsync(1, "upload", vPerson.PhotoBytes), "Somebody Else");
                await vKit.RecordAsync("Somebody Else", ConsentModality.Face, true);
                break;
            case "only the name agreed":
                await vKit.RecordAsync("Mira", ConsentModality.Face, true);
                await vKit.RecordAsync(TechieRagSafety.SubjectOf(new Character { CharacterId = vPerson.Id }), ConsentModality.Face, true);
                break;
        }

        var vLine = await vKit.Get<TechieRagSafety>().RefusalAsync(new TechieRagAsk(UserId, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "She looks up.") { Pictures = [vPicture], FaceOf = vName }, CancellationToken.None);
        Assert.True(aGoes == vLine is null, vLine ?? "it went");
    }

    [Theory(DisplayName = "REQ-FN-194 a cartoon speaks with the checked recording, and one that changes while a line waits never reaches the voice")]
    [InlineData("nothing")]
    [InlineData("recording replaced")]
    [InlineData("voice withdrawn")]
    public async Task ACartoonsLineIsAskedAgain(string aChange)
    {
        await using var vKit = await CartoonKit.StartAsync();
        foreach (var vName in new[] { "Gopi", "Tara" })
        {
            await vKit.AddAsync(vName, "a made-up look", aVoiceModel: CharacterVoiceOrigin.RecordingModelId);
        }

        await vKit.ConsentAsync();
        var (vServices, vWas) = (vKit.Engine.Host.Services, System.Text.Encoding.UTF8.GetBytes("voice of Gopi"));
        var vGopi = (await vServices.GetRequiredService<ICharacterRepository>().ListAsync(UserId)).Single(aPerson => aPerson.Name == "Gopi");
        var vPath = (await vServices.GetRequiredService<IAssetRepository>().GetAsync(vGopi.VoiceSampleAssetId!.Value, UserId))!.StoragePath;
        vKit.Studio.BeforeSpeak = async aCount =>
        {
            if (aCount == 0 && aChange == "recording replaced")
            {
                await File.WriteAllBytesAsync(vPath, Another);
            }
            else if (aCount == 0 && aChange == "voice withdrawn")
            {
                await vServices.GetRequiredService<CharacterVoiceConsentService>().WithdrawAsync(vGopi.CharacterId, vGopi.VoiceSampleAssetId!.Value, UserId);
            }
        };

        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vFilm = await vKit.OnlyAsync();

        if (aChange == "nothing")
        {
            Assert.Equal(3, vKit.Studio.Spoken.Count);
            Assert.Equal(vWas, vKit.Studio.Spoken[0].Sample);
            return;
        }

        Assert.Empty(vKit.Studio.Spoken);
        Assert.Empty(vKit.Studio.Clips);
        Assert.NotEqual("Done", vFilm.State);
    }

    [Theory(DisplayName = "REQ-FN-194 both looks take a person's voice only through the check, and a realistic film asks for it again before each part")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheCastTakesOnlyCheckedBytes(bool aCartoon)
    {
        await using var vKit = await StartAsync();
        var vPerson = await vKit.PersonAsync("Mira", aLook: aCartoon ? CharacterRealism.Stylized : CharacterRealism.Photoreal);
        var (vCast, vStory) = (vKit.Get<CartoonCast>(), new CartoonStory { Title = "A kite", Language = "Hindi" });
        vStory.Scenes.Add(new CartoonScene { Number = 1, People = ["Mira"], Action = "She waves.", Lines = [new CartoonLine("Mira", "Namaste")] });
        async Task<(CartoonPerson? Person, string Problem)> FindAsync()
        {
            var (vPeople, vProblem) = aCartoon ? await vCast.FindAsync(vStory, UserId, CancellationToken.None) : await vCast.FindRealisticAsync(vStory, UserId, CancellationToken.None);
            return (vPeople.GetValueOrDefault("Mira"), vProblem);
        }

        var vFirst = await FindAsync();
        Assert.Equal((string.Empty, true), (vFirst.Problem, vFirst.Person!.Voice!.SequenceEqual(Sound)));
        Assert.Null(await vCast.VoicesStillAllowedAsync([vFirst.Person], UserId, CancellationToken.None));

        await File.WriteAllBytesAsync(vPerson.VoicePath, Another);
        Assert.NotNull(await vCast.VoicesStillAllowedAsync([vFirst.Person], UserId, CancellationToken.None));
        Assert.True(aCartoon || await vCast.StillAllowedAsync([vFirst.Person], UserId, CancellationToken.None) is not null);
        Assert.NotEqual(string.Empty, (await FindAsync()).Problem);
        await File.WriteAllBytesAsync(vPerson.VoicePath, Sound);
        Assert.Null(await vCast.VoicesStillAllowedAsync([vFirst.Person], UserId, CancellationToken.None));
        await vKit.ChangeAsync(vPerson, "voice withdrawn", () => false);
        Assert.Contains("no consent in force", (await FindAsync()).Problem, StringComparison.Ordinal);
        Assert.NotNull(await vCast.VoicesStillAllowedAsync([vFirst.Person], UserId, CancellationToken.None));
    }

    [Fact(DisplayName = "REQ-FN-192 a picture or a shot that waits behind other work is asked for again when its turn comes, and a refusal reaches no engine")]
    public async Task TheRealQueueAsksAgain()
    {
        var (vGate, vDrawn, vAsked) = (new ComfyRunGate(), 0, new ConcurrentQueue<string>());
        var vFolder = Path.Combine(TestTemp.Root, "asked-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vFolder);
        var vPicture = Path.Combine(vFolder, "p.png");
        await File.WriteAllBytesAsync(vPicture, [1, 2, 3]);
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: Path.Combine(vFolder, "models"), aHeavy: vGate, aDraw: (_, _, _, _, _, _, _, _) =>
        {
            vDrawn++;
            return (1, "never");
        });
        await vGate.WaitAsync(CancellationToken.None);
        Func<CancellationToken, Task<string?>> Asks(string aWhat) => _ =>
        {
            vAsked.Enqueue(aWhat);
            return Task.FromResult<string?>($"{aWhat}: the agreement was taken back.");
        };
        var vOne = vMedia.MakePictureAsync(new TechieRagPicture("a kite", Path.Combine(vFolder, "k.png")) { Refuses = Asks("picture") }, "a picture", null, CancellationToken.None);
        var vTwo = vMedia.MakeShotAsync(new TechieRagShot("she waves", [vPicture], [], Path.Combine(vFolder, "s.mp4")) { Refuses = Asks("shot") }, "a shot", null, CancellationToken.None);
        await Task.Delay(100);
        Assert.Empty(vAsked);

        vGate.Release();
        Assert.Equal(("failed", "picture: the agreement was taken back."), ((await vOne).State, (await vOne).Line));
        Assert.Equal(("failed", "shot: the agreement was taken back."), ((await vTwo).State, (await vTwo).Line));
        Assert.Equal((0, 2), (vDrawn, vAsked.Count));
        Directory.Delete(vFolder, true);
    }

    private static async Task<TechieRagJobView> EndAsync(Func<TechieRagJobView> aLook)
    {
        await UntilAsync(() => aLook().State is "done" or "failed" or "cancelled");
        return aLook();
    }

    private static async Task UntilAsync(Func<bool> aIsSo)
    {
        for (var vTry = 0; vTry < 400 && !aIsSo(); vTry++)
        {
            await Task.Delay(50);
        }

        Assert.True(aIsSo(), "It did not end within 20 seconds.");
    }

    private static async Task<Kit> StartAsync()
    {
        var vMedia = new WaitingMedia();
        return new Kit(await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: aServices =>
        {
            aServices.Replace(ServiceDescriptor.Singleton<ITechieRagMedia>(vMedia));
            aServices.Replace(ServiceDescriptor.Singleton<IClipJoiner>(new Joiner()));
        }), vMedia);
    }

    private sealed record Saved(Guid Id, Guid Photo, byte[] PhotoBytes, Guid Recording, string VoicePath);

    private sealed class Kit(DesktopEngine aEngine, WaitingMedia aMedia) : IAsyncDisposable
    {
        public WaitingMedia Media { get; } = aMedia;

        public T Get<T>() where T : notnull => aEngine.Host.Services.GetRequiredService<T>();

        public long Count(string aSql) => (long)aEngine.Scalar(aSql)!;

        public ValueTask DisposeAsync() => aEngine.DisposeAsync();

        private string Jobs => Path.Combine(Get<TechieRagStudio>().UserFolder(UserId), "jobs");

        public bool HasPrivateFiles() => Directory.Exists(Jobs) && Directory.EnumerateFileSystemEntries(Jobs).Any();

        // A refused or stopped job says so a moment before its file is removed.
        public async Task NothingIsLeftAsync()
        {
            for (var vTry = 0; vTry < 100 && HasPrivateFiles(); vTry++)
            {
                await Task.Delay(20);
            }

            Assert.False(HasPrivateFiles(), "A private voice file was left behind.");
        }

        public async Task<Guid> PictureAsync(byte aSeed, string aModel, byte[]? aBytes = null)
        {
            var vId = Guid.NewGuid();
            var vPath = Path.Combine(aEngine.Folder, vId.ToString("N") + ".png");
            await File.WriteAllBytesAsync(vPath, aBytes ?? [137, 80, 78, 71, aSeed, 5, 5]);
            await Get<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vId, JobId = Guid.NewGuid(), UserId = UserId, Kind = "image", StoragePath = vPath, ParamsJson = "{}", ModelId = aModel, CreatedUtc = DateTime.UtcNow });
            return vId;
        }

        /// <summary>A made-up person with a photo and a recording, and, unless told otherwise, both agreements.</summary>
        public async Task<Saved> PersonAsync(string aName, bool aMarked = true, bool aAgreed = true, CharacterRealism aLook = CharacterRealism.Photoreal)
        {
            var (vId, vRecording) = (Guid.NewGuid(), Guid.NewGuid());
            var vPhoto = await PictureAsync((byte)(aName.Length + aName[0]), CharacterLikenessRule.PhotoModelId);
            var vPath = Path.Combine(aEngine.Folder, vRecording.ToString("N") + ".wav");
            await File.WriteAllBytesAsync(vPath, Sound);
            await Get<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vRecording, JobId = Guid.NewGuid(), UserId = UserId, Kind = "audio", StoragePath = vPath, ParamsJson = "{}", ModelId = CharacterVoiceOrigin.RecordingModelId, CreatedUtc = DateTime.UtcNow });
            await Get<ICharacterRepository>().InsertAsync(new Character
            {
                CharacterId = vId, UserId = UserId, Name = aName, Description = "a woman of 41", Realism = aMarked ? aLook : CharacterRealism.Stylized, IsRealPerson = aMarked, PhotoAssetId = vPhoto, AgeChoice = CharacterAge.Adult,
                AgeChosenUtc = DateTime.UtcNow.AddMinutes(-5), ReferenceAssetsJson = $"[\"{vPhoto:D}\"]", VoiceSampleAssetId = vRecording, VoiceSampleSeconds = 4, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            });
            await EditAsync(vId, aPerson => (aPerson.AgeChoice, aPerson.AgeChosenUtc) = (CharacterAge.Adult, DateTime.UtcNow.AddMinutes(-5)));
            await Get<ICharacterRepository>().SetPhotoAsync(vId, vPhoto, UserId);
            await Get<CharacterVoiceConsentService>().GiveAsync(vId, vRecording, UserId);
            if (aAgreed)
            {
                await AgreeAsync(vId);
            }

            return new Saved(vId, vPhoto, await File.ReadAllBytesAsync((await Get<IAssetRepository>().GetAsync(vPhoto, UserId))!.StoragePath), vRecording, vPath);
        }

        public async Task EditAsync(Guid aId, Action<Character> aEdit)
        {
            var vPerson = (await Get<ICharacterRepository>().GetAsync(aId, UserId))!;
            aEdit(vPerson);
            await Get<ICharacterRepository>().UpdateAsync(vPerson, UserId);
        }

        public Task RecordAsync(string aSubject, ConsentModality aModality, bool aGranted)
            => Get<IConsentService>().RecordAsync(new ConsentRecordRequest { SubjectReference = aSubject, Modality = aModality, ConsentGranted = aGranted, EvidenceType = "test" }, UserId);

        /// <summary>That person's agreement to the photo that is on the card now.</summary>
        public async Task AgreeAsync(Guid aId, bool aGranted = true)
        {
            var vStands = await Get<CharacterLikenessRule>().JudgeAsync((await Get<ICharacterRepository>().GetAsync(aId, UserId))!, UserId);
            await RecordAsync(CharacterLikenessRule.SubjectOf(aId, vStands.PhotoHash), ConsentModality.Face, aGranted);
        }

        public async Task ChangeAsync(Saved aPerson, string aChange, Func<bool> aCancel)
        {
            await Task.Delay(20);
            switch (aChange.Replace(" after part 1", string.Empty, StringComparison.Ordinal))
            {
                case "recording replaced":
                    await File.WriteAllBytesAsync(aPerson.VoicePath, Another);
                    break;
                case "voice withdrawn":
                    await Get<CharacterVoiceConsentService>().WithdrawAsync(aPerson.Id, aPerson.Recording, UserId);
                    break;
                case "photo replaced":
                    var vNew = await PictureAsync(99, CharacterLikenessRule.PhotoModelId);
                    await EditAsync(aPerson.Id, aCard => aCard.ReferenceAssetsJson = $"[\"{vNew:D}\"]");
                    await Get<ICharacterRepository>().SetPhotoAsync(aPerson.Id, vNew, UserId);
                    break;
                case "likeness withdrawn":
                    await AgreeAsync(aPerson.Id, false);
                    break;
                case "under 18":
                    await EditAsync(aPerson.Id, aCard => (aCard.AgeChoice, aCard.AgeChosenUtc) = (CharacterAge.Under18, DateTime.UtcNow));
                    break;
                case "cancelled":
                    Assert.True(aCancel());
                    break;
            }
        }
    }

    private sealed record Shown(IReadOnlyList<(string Path, byte[] Bytes, UnixFileMode Mode)> Voices);

    /// <summary>TechieRag with its queue and without its engine: a job waits, is asked for once more, and only then counts as made.</summary>
    private sealed class WaitingMedia : ITechieRagMedia
    {
        private readonly ConcurrentDictionary<string, (TechieRagStatus Status, CancellationTokenSource Stop)> objJobs = new();

        public Task Turn { get; set; } = Task.CompletedTask;

        public Func<int, Task> BeforeTurn { get; set; } = _ => Task.CompletedTask;

        public List<Shown> Made { get; } = [];

        /// <summary>What happens after the engine's own last look and before the job says that it is done.</summary>
        public Func<Task> AfterLastLook { get; set; } = () => Task.CompletedTask;

        public string? File { get; private set; }

        public string ModelRoot => "none";

        public string ModelFolder(TechieRagModel aModel) => "none";

        public string? CheckOnDisk(TechieRagModel aModel) => null;

        public string? CheckShot(TechieRagShot aRequest) => null;

        public string? CheckPicture(TechieRagPicture aRequest) => null;

        public string StartPicture(TechieRagPicture aRequest, string aLabel)
        {
            var vId = "picture-" + Guid.NewGuid().ToString("N");
            objJobs[vId] = (new TechieRagStatus(vId, aLabel, "waiting", "Waiting."), new CancellationTokenSource());
            _ = Task.Run(async () =>
            {
                Assert.Null(await aRequest.Refuses!(CancellationToken.None));
                objJobs[vId] = (await DoneAsync(vId, aLabel, aRequest.OutputPath), objJobs[vId].Stop);
            });
            return vId;
        }

        private async Task<TechieRagStatus> DoneAsync(string aId, string aLabel, string aPath)
        {
            await System.IO.File.WriteAllTextAsync(aPath, "made");
            File = aPath;
            await AfterLastLook();
            return new TechieRagStatus(aId, aLabel, "done", "Ready.", FilePath: aPath, Seconds: 1);
        }

        public Task<TechieRagStatus> MakePictureAsync(TechieRagPicture aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken) => throw new NotSupportedException();

        public TechieRagStatus? Get(string aJobId) => objJobs.TryGetValue(aJobId, out var vJob) ? vJob.Status : null;

        public bool Cancel(string aJobId)
        {
            objJobs[aJobId].Stop.Cancel();
            return true;
        }

        public string StartShot(TechieRagShot aRequest, string aLabel)
        {
            var (vId, vStop) = ("shot-" + Guid.NewGuid().ToString("N"), new CancellationTokenSource());
            objJobs[vId] = (new TechieRagStatus(vId, aLabel, "waiting", "Waiting."), vStop);
            _ = Task.Run(async () => objJobs[vId] = (await MakeAsync(vId, aRequest, aLabel, vStop.Token), vStop));
            return vId;
        }

        public Task<TechieRagStatus> MakeShotAsync(TechieRagShot aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken) => MakeAsync("part", aRequest, aLabel, aCancellationToken);

        private async Task<TechieRagStatus> MakeAsync(string aId, TechieRagShot aRequest, string aLabel, CancellationToken aStop)
        {
            await Turn;
            await BeforeTurn(Made.Count);
            if (aStop.IsCancellationRequested)
            {
                return new TechieRagStatus(aId, aLabel, "cancelled", "Stopped.");
            }

            if (aRequest.Refuses is null || await aRequest.Refuses(aStop) is { } vNo && vNo.Length > 0)
            {
                return new TechieRagStatus(aId, aLabel, "failed", "Refused.");
            }

            Made.Add(new Shown([.. aRequest.Voices.Select(aPath => (aPath, System.IO.File.ReadAllBytes(aPath), System.IO.File.GetUnixFileMode(aPath)))]));
            return await DoneAsync(aId, aLabel, aRequest.OutputPath);
        }
    }

    private sealed class Joiner : IClipJoiner
    {
        public string Name => "a stand-in";

        public bool IsAvailable => true;

        public async Task<ClipJoinResult> JoinAsync(IReadOnlyList<string> aInputPaths, string aOutputPath, CancellationToken aCancellationToken = default)
        {
            await File.WriteAllTextAsync(aOutputPath, "joined", aCancellationToken);
            return new ClipJoinResult(true, 10, 480, 864, null);
        }

        public Task<byte[]> LastFrameAsync(string aVideoPath, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<double> DurationSecondsAsync(string aVideoPath, CancellationToken aCancellationToken = default) => Task.FromResult(5.0);
    }
}
