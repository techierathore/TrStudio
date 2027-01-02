using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Domain.Safety;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudioDb;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>
/// BRD-379 through the real queue, the real generation service, the real safety check and a real store: a realistic picture of a real person goes only
/// with Adult and that person's agreement to this very photo, asked when the job is given and again when the queue lets it in. The engine loads nothing.
/// </summary>
public sealed class ConsentWhileWaitingTests : IDisposable
{
    private const string User = "owner-1";
    private readonly string strRoot = Path.Combine(TestTemp.Root, "waiting-" + Guid.NewGuid().ToString("N"));
    private readonly TinyEngine objEngine = new();
    private readonly HeavyModelQueue objQueue;
    private readonly AssetRepository objAssets;
    private readonly CharacterRepository objCharacters;
    private readonly ConsentService objConsent;
    private readonly CharacterLikenessRule objRule;
    private readonly LocalModelLibrary objLibrary;
    private readonly LocalGenerationService objService;

    public ConsentWhileWaitingTests()
    {
        Directory.CreateDirectory(Path.Combine(strRoot, "library"));
        var vDatabase = Path.Combine(strRoot, "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vDatabase);
        var vFactory = new DbConnectionFactory(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vDatabase }).Build());
        (objAssets, objCharacters) = (new AssetRepository(vFactory), new CharacterRepository(vFactory));
        var vConsents = new ConsentRepository(vFactory);
        objConsent = new ConsentService(vConsents, NullLogger<ConsentService>.Instance);
        objRule = new CharacterLikenessRule(objAssets, vConsents, objCharacters);
        var vPolicy = Substitute.For<TrStudio.Models.Services.ISafetyPolicyService>();
        vPolicy.GetNsfwPolicyAsync(Arg.Any<CancellationToken>()).Returns(new NsfwPolicyResponse());
        var vOptions = new SafetyOptions { TestSeamEnabled = true };
        var vPipeline = new SafetyPipeline(new HeuristicContentClassifier(vOptions, NullLogger<HeuristicContentClassifier>.Instance), new UnavailableHashMatcher(), new HeuristicPublicFigureMatcher(vOptions), objConsent,
            new PublicFigureRightsRepository(vFactory), vPolicy, new SafetyAuditRepository(vFactory), NullLogger<SafetyPipeline>.Instance);
        var vSafety = new TechieRagSafety(objCharacters, objAssets, vPipeline, vConsents, new CharacterVoiceRule(objAssets, new ConsentRepository(vFactory), new VoiceConsentRepository(vFactory), new KnownVoices(string.Empty)));

        objEngine.Tasks["mover"] = [new() { Task = GenerationTaskType.ImageToVideo, TakesPrompt = true, TakesSeed = true, Settings = [new() { Key = "Seconds", Type = "float", DefaultValue = "2", Min = 1, Max = 5 }], Inputs = [new(StudioReferenceRole.FirstFrame, 1, 1)] },
            new() { Task = GenerationTaskType.ImageToImage, TakesPrompt = true, TakesSeed = true, Inputs = [new(StudioReferenceRole.Reference, 1, 4)] }];
        objQueue = new HeavyModelQueue(new ComfyRunGate(), () => 1_000_000);
        objLibrary = new LocalModelLibrary(new LocalModelOptions { ModelRoot = Path.Combine(strRoot, "root"), StateFolder = Path.Combine(strRoot, "state"), UsableBytes = () => 1_000_000 },
            () => throw new InvalidOperationException("The network was used."), [objEngine], [new Mover()], objQueue);
        var vFile = Path.Combine(strRoot, "root", "media", "mover", "w.gguf");
        Directory.CreateDirectory(Path.GetDirectoryName(vFile)!);
        File.WriteAllBytes(vFile, new byte[400]);
        objService = new LocalGenerationService(objLibrary, objQueue, [objEngine], objAssets, aUser => Directory.CreateDirectory(Path.Combine(strRoot, "library", aUser)).FullName, vSafety.RefusalAsync, NullLogger<LocalGenerationService>.Instance, objQueue, vSafety.ShownAsync);
    }

    public void Dispose()
    {
        // Not ClearAllPools: that closes the connections of tests running beside this one.
        Directory.Delete(strRoot, true);
    }

    [Theory(DisplayName = "REQ-FN-192 a job that waits is refused when the agreement, the photo or the age changed meanwhile")]
    [InlineData("nothing")]
    [InlineData("withdrawn")]
    [InlineData("withdrawn under the older subject")]
    [InlineData("photo replaced")]
    [InlineData("under 18")]
    [InlineData("age chosen again")]
    public async Task AWaitingJobIsAskedAgain(string aChange)
    {
        var vPerson = await PersonAsync();
        await AgreeAsync(vPerson);
        var vRequest = await RequestAsync(vPerson);
        var vTurn = await objQueue.EnterAsync(new HeavyModelWork { UserId = "chat", ModelVersionId = "chat" });
        var vJob = await objService.StartAsync(vRequest, User);
        Assert.Equal(JobState.Queued, vJob.State);

        await Task.Delay(20);
        await ChangeAsync(vPerson, aChange);
        await vTurn.DisposeAsync();

        var vEnd = await EndAsync(vJob.JobId);
        if (aChange == "nothing")
        {
            Assert.True(vEnd.State == JobState.Succeeded, vEnd.Error?.Message);
            Assert.Single(objEngine.Works);
            return;
        }

        Assert.Equal((JobState.Blocked, StudioErrorCode.ConsentMissing), (vEnd.State, vEnd.Error!.Code));
        Assert.Contains("only the cartoon look can be used", vEnd.Error.Message, StringComparison.Ordinal);
        Assert.Empty(objEngine.Works);
        Assert.Empty(vEnd.Results);
    }

    [Theory(DisplayName = "REQ-FN-192 a second person, whom only the picture itself names, is asked for too when the queue lets the job in")]
    [InlineData("nothing")]
    [InlineData("withdrawn")]
    [InlineData("photo replaced")]
    [InlineData("under 18")]
    public async Task ASecondPersonOnThePictureIsAskedForAgain(string aChange)
    {
        var (vMira, vDev) = (await PersonAsync(aName: "Mira"), await PersonAsync());
        await AgreeAsync(vMira);
        await AgreeAsync(vDev);
        var vRequest = await RequestAsync(vMira);
        // Films writes into the picture's own record whom it shows; the request can name one person only.
        await objAssets.UpdateProvenanceAsync(vRequest.References[0].AssetId, User, DepictedPeople.With(null, await Task.WhenAll(new[] { vMira, vDev }.Select(async aOne => new DepictedPerson(aOne.CharacterId, (await objRule.JudgeAsync(aOne, User)).PhotoHash, true))))!);
        var vTurn = await objQueue.EnterAsync(new HeavyModelWork { UserId = "chat", ModelVersionId = "chat" });
        var vJob = await objService.StartAsync(vRequest, User);

        await Task.Delay(20);
        await ChangeAsync(vDev, aChange);
        await vTurn.DisposeAsync();

        var vEnd = await EndAsync(vJob.JobId);
        var vSaved = (await objAssets.ListByJobAsync(vJob.JobId, User)).Count;
        if (aChange == "nothing")
        {
            Assert.True(vEnd.State == JobState.Succeeded, vEnd.Error?.Message);
            Assert.Equal((1, 1), (objEngine.Works.Count, vSaved));
            return;
        }

        Assert.Equal((JobState.Blocked, StudioErrorCode.ConsentMissing), (vEnd.State, vEnd.Error!.Code));
        Assert.StartsWith("Dev ", vEnd.Error.Message, StringComparison.Ordinal);
        Assert.Equal((0, 0), (objEngine.Works.Count, vSaved));
    }

    [Theory(DisplayName = "REQ-FN-192 an older consent under the name or the character does not stand for this photo")]
    [InlineData("name")]
    [InlineData("character")]
    public async Task AnOlderConsentDoesNotCount(string aSubject)
    {
        var vPerson = await PersonAsync();
        await RecordAsync(aSubject == "name" ? vPerson.Name : TechieRagSafety.SubjectOf(vPerson), true);

        var vError = await Assert.ThrowsAsync<StudioContractException>(async () => await objService.StartAsync(await RequestAsync(vPerson), User));

        Assert.Equal(StudioErrorCode.ConsentMissing, vError.Error.Code);
        Assert.Contains("agreed to this photo", vError.Error.Message, StringComparison.Ordinal);
        Assert.Empty(objEngine.Works);
    }

    [Fact(DisplayName = "REQ-FN-192 a realistic person made up from words needs no agreement")]
    public async Task AnInventedPersonNeedsNone()
    {
        var vPerson = await PersonAsync(false);

        Assert.Equal(JobState.Succeeded, (await EndAsync((await objService.StartAsync(await RequestAsync(vPerson), User)).JobId)).State);
    }

    [Theory(DisplayName = "REQ-FN-192 what was made from an older photo is covered neither by an agreement to a new one nor when the person is gone")]
    [InlineData("nothing")]
    [InlineData("photo replaced and agreed to")]
    [InlineData("deleted")]
    public async Task APictureKeepsThePhotoItWasMadeFrom(string aChange)
    {
        var vPerson = await PersonAsync();
        await AgreeAsync(vPerson);
        var vPicture = await MadeAsync(vPerson);
        await Task.Delay(20);
        await ChangeAsync(vPerson, aChange);

        // Picked from the Gallery, the request names nobody; the picture does.
        var vRequest = await ClipOfAsync(vPicture);
        if (aChange == "nothing")
        {
            Assert.Equal(JobState.Succeeded, (await EndAsync((await objService.StartAsync(vRequest, User)).JobId)).State);
            return;
        }

        var vError = await Assert.ThrowsAsync<StudioContractException>(() => objService.StartAsync(vRequest, User));
        Assert.Equal(StudioErrorCode.ConsentMissing, vError.Error.Code);
        Assert.Single(objEngine.Works);
        Assert.True(File.Exists((await objAssets.GetAsync(vPicture, User))!.StoragePath));
    }

    [Theory(DisplayName = "REQ-FN-192 a waiting job goes only with the photo it was asked for with, for the named person and for a second one on the picture")]
    [InlineData("photo replaced and agreed to", false)]
    [InlineData("photo replaced and agreed to", true)]
    [InlineData("deleted", false)]
    [InlineData("deleted", true)]
    public async Task AWaitingJobKeepsThePhotoItWasAskedWith(string aChange, bool aSecond)
    {
        var (vMira, vDev) = (await PersonAsync(aName: "Mira"), await PersonAsync());
        await AgreeAsync(vMira);
        await AgreeAsync(vDev);
        var vRequest = aSecond ? await ClipOfAsync(await MadeAsync(vMira, vDev), vMira) : await RequestAsync(vDev);
        var vBefore = objEngine.Works.Count;
        var vTurn = await objQueue.EnterAsync(new HeavyModelWork { UserId = "chat", ModelVersionId = "chat" });
        var vJob = await objService.StartAsync(vRequest, User);

        await Task.Delay(20);
        await ChangeAsync(vDev, aChange);
        await vTurn.DisposeAsync();

        var vEnd = await EndAsync(vJob.JobId);
        Assert.Equal((JobState.Blocked, StudioErrorCode.ConsentMissing), (vEnd.State, vEnd.Error!.Code));
        Assert.Equal((vBefore, 0), (objEngine.Works.Count, (await objAssets.ListByJobAsync(vJob.JobId, User)).Count));
    }

    [Theory(DisplayName = "REQ-FN-192 an agreement that ends while the engine works keeps the result out of the Gallery, and its file is not left behind")]
    [InlineData("nothing", false)]
    [InlineData("withdrawn", false)]
    [InlineData("withdrawn", true)]
    [InlineData("photo replaced and agreed to", false)]
    [InlineData("under 18", false)]
    [InlineData("deleted", false)]
    [InlineData("deleted", true)]
    public async Task AResultIsAskedForBeforeItIsKept(string aChange, bool aSecond)
    {
        var (vMira, vDev) = (await PersonAsync(aName: "Mira"), await PersonAsync());
        await AgreeAsync(vMira);
        await AgreeAsync(vDev);
        var vRequest = aSecond ? await ClipOfAsync(await MadeAsync(vMira, vDev), vMira) : await RequestAsync(vDev);
        var vBefore = (Works: objEngine.Works.Count, Files: Files());
        objEngine.Hold = new TaskCompletionSource();
        var vJob = await objService.StartAsync(vRequest, User);
        for (var vTry = 0; vTry < 200 && objEngine.Works.Count == vBefore.Works; vTry++)
        {
            await Task.Delay(20);
        }

        await ChangeAsync(vDev, aChange);
        objEngine.Hold.SetResult();

        var vEnd = await EndAsync(vJob.JobId);
        var vSaved = (await objAssets.ListByJobAsync(vJob.JobId, User)).Count;
        Assert.Equal(vBefore.Works + 1, objEngine.Works.Count);
        if (aChange == "nothing")
        {
            Assert.Equal((JobState.Succeeded, 1, vBefore.Files + 1), (vEnd.State, vSaved, Files()));
            return;
        }

        Assert.Equal((JobState.Blocked, StudioErrorCode.ConsentMissing), (vEnd.State, vEnd.Error!.Code));
        Assert.Empty(vEnd.Results);
        Assert.Equal((0, vBefore.Files), (vSaved, Files()));
    }

    private int Files() => Directory.EnumerateFiles(Path.Combine(strRoot, "library"), "*", SearchOption.AllDirectories).Count();

    // A picture the service itself makes from these people's pictures.
    private async Task<Guid> MadeAsync(params Character[] aPeople)
    {
        var vReferences = new List<StudioAssetReference>();
        foreach (var vPerson in aPeople)
        {
            vReferences.Add((await RequestAsync(vPerson)).References[0] with { Role = StudioReferenceRole.Reference });
        }

        var vEnd = await EndAsync((await objService.StartAsync((await RequestAsync(aPeople[0])) with { Task = GenerationTaskType.ImageToImage, References = vReferences }, User)).JobId);
        Assert.True(vEnd.State == JobState.Succeeded, vEnd.Error?.Message);
        return vEnd.Results[0].AssetId;
    }

    private async Task<StudioGenerationRequest> ClipOfAsync(Guid aPicture, Character? aPerson = null) => (await RequestAsync(aPerson ?? new Character())) with
    {
        References = [new() { AssetId = aPicture, Role = StudioReferenceRole.FirstFrame, CharacterId = aPerson?.CharacterId, PersonName = aPerson?.Name }],
    };

    private async Task ChangeAsync(Character aPerson, string aChange)
    {
        switch (aChange)
        {
            case "photo replaced and agreed to":
                await objCharacters.SetPhotoAsync(aPerson.CharacterId, await PhotoAsync(48), User);
                await AgreeAsync((await objCharacters.GetAsync(aPerson.CharacterId, User))!);
                break;
            case "deleted":
                await objCharacters.DeleteAsync(aPerson.CharacterId, User);
                break;
            case "withdrawn":
                await RecordAsync((await SubjectAsync(aPerson))!, false);
                break;
            case "withdrawn under the older subject":
                await RecordAsync(TechieRagSafety.SubjectOf(aPerson), false);
                break;
            case "photo replaced":
                await objCharacters.SetPhotoAsync(aPerson.CharacterId, await PhotoAsync(48), User);
                break;
            case "under 18" or "age chosen again":
                (aPerson.AgeChoice, aPerson.AgeChosenUtc) = (aChange == "under 18" ? CharacterAge.Under18 : CharacterAge.Adult, DateTime.UtcNow);
                await objCharacters.UpdateAsync(aPerson, User);
                break;
        }
    }

    private async Task<Character> PersonAsync(bool aReal = true, string aName = "Dev")
    {
        var vPicture = await PhotoAsync(32);
        var vPerson = new Character
        {
            CharacterId = Guid.NewGuid(), UserId = User, Name = aName, Description = "a man of 41", Realism = CharacterRealism.Photoreal, IsRealPerson = aReal, PhotoAssetId = aReal ? vPicture : null,
            AgeChoice = CharacterAge.Adult, AgeChosenUtc = DateTime.UtcNow.AddMinutes(-5), ReferenceAssetsJson = $"[\"{vPicture:D}\"]", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
        };
        await objCharacters.InsertAsync(vPerson);
        return (await objCharacters.GetAsync(vPerson.CharacterId, User))!;
    }

    private async Task<Guid> PhotoAsync(int aSize)
    {
        var vPath = Path.Combine(strRoot, $"photo-{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(vPath, TinyMedia.Png(aSize, aSize));
        var vAsset = new GeneratedAsset { AssetId = Guid.NewGuid(), UserId = User, Kind = "image", StoragePath = vPath, ModelId = "made-here", CreatedUtc = DateTime.UtcNow };
        await objAssets.InsertAsync(vAsset);
        return vAsset.AssetId;
    }

    private async Task<string?> SubjectAsync(Character aPerson)
        => await objRule.JudgeAsync(aPerson, User) is { PhotoHash.Length: > 0 } vStanding ? CharacterLikenessRule.SubjectOf(aPerson.CharacterId, vStanding.PhotoHash) : null;

    private async Task AgreeAsync(Character aPerson) => await RecordAsync((await SubjectAsync(aPerson))!, true);

    private Task RecordAsync(string aSubject, bool aGranted)
        => objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = aSubject, Modality = ConsentModality.Face, ConsentGranted = aGranted, EvidenceType = "test" }, User);

    // What Films sends for a silent shot: its first picture, a file of the film's own, with whose likeness it is.
    private async Task<StudioGenerationRequest> RequestAsync(Character aPerson) => new()
    {
        Task = GenerationTaskType.ImageToVideo, ModelVersionId = (await objLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "mover").VersionId, Prompt = "He looks up.",
        References = [new() { AssetId = await PhotoAsync(40), Role = StudioReferenceRole.FirstFrame, CharacterId = aPerson.CharacterId, PersonName = aPerson.IsRealPerson ? aPerson.Name : null }],
    };

    private async Task<StudioGenerationJob> EndAsync(Guid aJob)
    {
        using var vLimit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        StudioGenerationJob? vLast = null;
        await foreach (var vEvent in objService.WatchAsync(aJob, User, 0, vLimit.Token))
        {
            vLast = vEvent.Job;
        }

        return vLast!;
    }

    private sealed class Mover : ILocalModelContributor
    {
        public IReadOnlyList<LocalModelDefinition> GetDefinitions() =>
        [
            new() { ModelId = "mover", ModelName = "mover", VersionName = "Tiny", Kind = StudioModelKind.Video, Engine = "tiny-engine", Format = "gguf", Folder = "media/mover", Files = [new LocalModelFile { FileName = "w.gguf", SizeBytes = 400 }] },
        ];
    }
}
