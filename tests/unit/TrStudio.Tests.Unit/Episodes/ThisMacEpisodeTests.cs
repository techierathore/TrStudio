using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Film;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Cartoons;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>REQ-FN-195, REQ-UI-214 and REQ-FN-192 in local Episodes: the same engines, steps and consent as in Films, through the app's own addresses.</summary>
public sealed class ThisMacEpisodeTests
{
    private const string cUser = "user-a";

    /// <summary>Six shots by two invented adults, the second one silent. The shot numbers skip one, as a real script's may.</summary>
    internal static string SixShots(string aSecondLine = "", string? aSecondBy = null) => JsonSerializer.Serialize(new
    {
        shapeVersion = 1, seriesId = 91, title = "The Last Tram", language = "English",
        characters = new object[] { new { name = "Mira", look = "a woman of 34 with a short black bob and a red scarf" }, new { name = "Dev", look = "a man of 41 with a trimmed beard and round glasses" } },
        parts = new[]
        {
            new
            {
                partNumber = 1, hook = "The last tram has gone.",
                shots = new object[]
                {
                    Shot(1, "Mira looks along the empty rails.", "The last tram left a minute ago.", "Mira", "Mira"),
                    Shot(2, "Mira sits down and pulls her scarf closer.", aSecondLine, aSecondBy, "Mira"),
                    Shot(3, "Dev walks in with two paper cups.", "I saved one of these for you.", "Dev", "Dev", "Mira"),
                    Shot(4, "Mira takes a cup.", "You always know when I am late.", "Mira", "Mira", "Dev"),
                    Shot(5, "Dev points along the street.", "We can walk home along the river.", "Dev", "Dev"),
                    Shot(7, "They walk side by side.", "Then let us take the long way.", "Mira", "Mira", "Dev"),
                },
                closingLine = "They took the long way.",
            },
        },
    });

    private static object Shot(int aNumber, string aSeen, string aWords, string? aBy, params string[] aPeople)
        => new { shotNumber = aNumber, seen = aSeen, characters = aPeople, spoken = aWords, spokenBy = aBy, seconds = 6 };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AScriptBecomesAnEpisodeWithoutAnotherProgram(bool aCartoon)
    {
        await using var vKit = await MacKit.StartAsync();
        await vKit.CastAsync();

        var vPlan = await vKit.PlanAsync(aCartoon);
        Assert.Equal(["Story", "Sheets", "Shots", "Film"], vPlan.Steps.Select(aStep => aStep.Name));
        Assert.Empty(vPlan.Missing);
        Assert.Equal("6 planned", vPlan.Steps[2].Text);
        // Six shots of six seconds: an episode has no picture after its last shot, in neither look.
        Assert.Equal("about 36 seconds", vPlan.Steps[3].Text);
        Assert.Empty(vKit.Generation.Asked);
        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), aCartoon));
        var vRun = await vKit.Episodes.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        Assert.Equal(JsonValueKind.Null, vRun.GetProperty("message").ValueKind);
        vKit.NothingElseWasAsked();
        Assert.Equal(5, vKit.Voice.Spoken.Count);
        Assert.Equal(5, vKit.Generation.Of(GenerationTaskType.LipSync).Count);
        Assert.Contains("Nobody speaks", Assert.Single(vKit.Generation.Of(GenerationTaskType.ImageToVideo)).Prompt, StringComparison.Ordinal);
        var vFilm = Assert.Single(vKit.Episodes.Composer.Calls);
        Assert.Equal(6, vFilm.Segments.Count);
        // The hook and the closing line are written on the picture, as in every episode.
        Assert.Contains(vFilm.Overlays, aText => aText.Text == "The last tram has gone.");
        Assert.Contains(vFilm.Overlays, aText => aText.Text == "They took the long way.");
        Assert.True(File.Exists(vRun.GetProperty("outputPath").GetString()));
        var vSteps = (await vKit.Client.GetFromJsonAsync<FilmPlanView>($"/api/v1/episodes/{vRun.GetProperty("runId").GetGuid():D}/steps"))!;
        Assert.All(vSteps.Steps, aStep => Assert.Equal("done", aStep.State));
        Assert.Equal((aCartoon, "local"), (vSteps.Cartoon, vSteps.MadeOn));
        Assert.Equal("This Mac", vRun.GetProperty("serverLabel").GetString());
    }

    [Fact]
    public async Task ALongSilentShotKeepsItsLengthInPartsAndIsMadeAgainWhenItsPictureJumps()
    {
        await using var vKit = await MacKit.StartAsync();
        vKit.Library.Versions.Remove(LocalFakes.Moving);
        vKit.Library.Versions.Add(LocalFakes.ShortMoving);
        // The first part jumps on its first try only; the second part jumps on every try.
        vKit.Media.Jumps = aLook => aLook is 1 or > 2 ? 40 : 0;

        Assert.StartsWith("Shot 2 lasts 6 seconds and is made in 2 parts.", (await vKit.PlanAsync(false)).Parts, StringComparison.Ordinal);
        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), false));
        var vRun = await vKit.Episodes.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        var vMade = vKit.Generation.Of(GenerationTaskType.ImageToVideo);
        Assert.Equal([1, 1, 2, 2, 2], vMade.Select(aPart => aPart.Label.EndsWith("part 1 of 2", StringComparison.Ordinal) ? 1 : 2));
        Assert.All(vMade, aPart => Assert.Equal(3, aPart.Settings.Seconds));
        // The first part begins the action, the second ends it; a part made again keeps its own words.
        Assert.Equal(2, vMade.Select(aPart => aPart.Prompt).Distinct().Count());
        Assert.Contains("Only the beginning of this movement", vMade[0].Prompt, StringComparison.Ordinal);
        Assert.Contains("goes on to its end", vMade[^1].Prompt, StringComparison.Ordinal);
        Assert.All(vMade.Skip(2), aPart => Assert.Equal(LocalFakes.HashOf(vKit.Media.Lasts[1]), Assert.Single(aPart.References).Sha256));
        Assert.Equal(6, Assert.Single(vKit.Episodes.Composer.Calls).Segments[1].Seconds, 1);
        Assert.Contains("shot 2: the picture slid or jumped on all 3 tries; the best one is kept", vRun.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatIsMissingIsNamedAndNothingStarts()
    {
        await using var vKit = await MacKit.StartAsync();
        vKit.Library.Versions.Remove(LocalFakes.Moving);

        const string vMissing = "Silent shots need a video version that starts from a picture. Get one in Model Library; nothing was started.";
        Assert.Equal(vMissing, (await vKit.PlanAsync(false)).Missing);
        foreach (var vRoute in new[] { "/api/v1/episodes/quote", "/api/v1/episodes" })
        {
            var vAnswer = await vKit.Client.PostAsJsonAsync(vRoute, MacKit.Body(SixShots(), false));
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, vAnswer.StatusCode);
            Assert.Equal(vMissing, (await vAnswer.Content.ReadFromJsonAsync<Dictionary<string, string>>())!["error"]);
        }

        Assert.Empty(vKit.Generation.Asked);
        Assert.Empty(vKit.Voice.Spoken);
        vKit.NothingElseWasAsked();
    }

    [Fact]
    public async Task WithoutTheEnginesTheOtherWaysAreNotTakenInSilence()
    {
        await using var vKit = await MacKit.StartAsync(false);
        vKit.Episodes.UseFakeClips();

        var vAnswer = await vKit.Client.PostAsJsonAsync("/api/v1/episodes", MacKit.Body(SixShots(), false));

        Assert.Contains("not in this build", await vAnswer.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.False(JsonDocument.Parse(await vKit.Client.GetStringAsync("/api/v1/episodes/options")).RootElement.GetProperty("thisMacReady").GetBoolean());
        vKit.NothingElseWasAsked();
    }

    [Fact]
    public async Task AFailedShotIsNamedAndMakeEpisodeGoesOnWithOnlyThatShot()
    {
        await using var vKit = await MacKit.StartAsync();
        vKit.Generation.Fails = aRequest => aRequest.Task == GenerationTaskType.ImageToVideo ? new StudioError(StudioErrorCode.EngineFailed, "The engine ran out of memory.") : null;

        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), false));
        var vRun = await vKit.Episodes.WaitAsync();
        Assert.Contains("shot(s) 2", vRun.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Contains("The engine ran out of memory", vRun.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(5, vKit.Episodes.Composer.Calls[^1].Segments.Count);
        var (vSpoken, vDrawn, vTalked) = (vKit.Voice.Spoken.Count, vKit.Pictures, vKit.Generation.Of(GenerationTaskType.LipSync).Count);

        vKit.Generation.Fails = _ => null;
        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), false));
        vRun = await vKit.Episodes.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, vRun.GetProperty("message").ValueKind);
        // The voices, the sheets, the first pictures and the five right clips are kept.
        Assert.Equal((vSpoken, vDrawn, vTalked), (vKit.Voice.Spoken.Count, vKit.Pictures, vKit.Generation.Of(GenerationTaskType.LipSync).Count));
        Assert.Equal(6, vKit.Episodes.Composer.Calls[^1].Segments.Count);
    }

    [Fact]
    public async Task OneShotMadeAgainKeepsTheOthersAndSaysWhatWasWrong()
    {
        await using var vKit = await MacKit.StartAsync();
        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), false));
        var vRun = await vKit.Episodes.WaitAsync();
        var (vSpoken, vAsked) = (vKit.Voice.Spoken.Count, vKit.Generation.Asked.Count);

        var vAnswer = await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRun.GetProperty("runId").GetGuid():D}/remake", new { shot = 7, note = "the lamps are off" });
        Assert.True(vAnswer.IsSuccessStatusCode, await vAnswer.Content.ReadAsStringAsync());
        vRun = await vKit.Episodes.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        // A new first picture and a new clip of that one shot; the words were right already.
        var vNew = vKit.Generation.Asked.Skip(vAsked).ToList();
        Assert.Equal([GenerationTaskType.ImageToImage, GenerationTaskType.LipSync], vNew.Select(aRequest => aRequest.Task));
        Assert.All(vNew, aRequest => Assert.Contains("the lamps are off", aRequest.Prompt, StringComparison.Ordinal));
        Assert.Equal(vSpoken, vKit.Voice.Spoken.Count);
        Assert.Equal(6, vKit.Episodes.Composer.Calls[^1].Segments.Count);
    }

    [Fact]
    public async Task AVoiceThatIsOnlyHeardIsLaidUnderTheSilentClipAndATuneIsMadeHere()
    {
        await using var vKit = await MacKit.StartAsync();
        vKit.Library.Versions.Add(LocalFakes.Version("test-tune", "Test Tune", StudioModelKind.Music, new StudioModelTask { Task = GenerationTaskType.TextToMusic, TakesPrompt = true, TakesSeed = true }));

        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots("Nobody else was awake.", "voice-over"), false, true));
        var vRun = await vKit.Episodes.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        Assert.Equal(6, vKit.Voice.Spoken.Count);
        var vFilm = vKit.Episodes.Composer.Calls[^1];
        var vUnder = Assert.Single(vFilm.Voices!);
        Assert.Equal(vFilm.Segments[0].Seconds, vUnder.StartSeconds, 3);
        Assert.NotNull(vFilm.Music);
        Assert.Single(vKit.Generation.Of(GenerationTaskType.TextToMusic));
        vKit.NothingElseWasAsked();
    }

    [Fact]
    public async Task ARealPersonNeedsAdultAndAnAgreementForThisPhotoAlsoInTheMiddle()
    {
        await using var vKit = await MacKit.StartAsync();
        var vDev = await vKit.AddRealAsync("Dev");

        Assert.Contains("only the cartoon look can be used", (await vKit.PlanAsync(false)).Missing, StringComparison.Ordinal);
        var vRefused = await vKit.Client.PostAsJsonAsync("/api/v1/episodes", MacKit.Body(SixShots(), false));
        Assert.Contains("Dev", await vRefused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(vKit.Generation.Asked);

        var vCard = vKit.Episodes.Engine.Host.Services.GetRequiredService<CharacterLikenessService>();
        await vCard.AgreeAsync(vDev, (await vCard.GetAsync(vDev, cUser)).PhotoHash, true, true, cUser);
        vKit.Generation.Before = async (aRequest, _) =>
        {
            if (aRequest.Label.EndsWith("Shot 2", StringComparison.Ordinal))
            {
                await Task.Delay(5);
                await vCard.WithdrawAsync(vDev, cUser);
            }
        };
        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), false));
        var vRun = await vKit.Episodes.WaitAsync();

        Assert.Equal("Failed", vRun.GetProperty("state").GetString());
        Assert.Contains("only the cartoon look", vRun.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Label.Contains("Shot 3", StringComparison.Ordinal));
        Assert.Empty(vKit.Episodes.Composer.Calls);
        // His likeness was named to the engine wherever his picture went along.
        Assert.Contains(vKit.Generation.Asked, aRequest => aRequest.References.Any(aReference => aReference.CharacterId == vDev && aReference.PersonName == "Dev"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEpisodeGoesOnOnlyWithThePhotoItWasBegunWith(bool aOther)
    {
        await using var vKit = await MacKit.StartAsync();
        var vServices = vKit.Episodes.Engine.Host.Services;
        var vCard = vServices.GetRequiredService<CharacterLikenessService>();
        var vDev = await vKit.AddRealAsync("Dev");
        async Task AgreeAsync() => Assert.True((await vCard.AgreeAsync(vDev, (await vCard.GetAsync(vDev, cUser)).PhotoHash, true, true, cUser)).Allowed);
        await AgreeAsync();
        vKit.Generation.Fails = aRequest => aRequest.Task == GenerationTaskType.ImageToVideo ? new StudioError(StudioErrorCode.EngineFailed, "The engine ran out of memory.") : null;
        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), false));
        await vKit.Episodes.WaitAsync();
        vKit.Generation.Fails = _ => null;
        if (aOther)
        {
            await vServices.GetRequiredService<ICharacterRepository>().SetPhotoAsync(vDev, await vKit.PictureAsync(48), cUser);
            await AgreeAsync();
        }

        var vAsked = vKit.Generation.Asked.Count;
        await vKit.Episodes.MakeAsync(MacKit.Body(SixShots(), false));
        var vRun = await vKit.Episodes.WaitAsync();

        if (aOther)
        {
            Assert.Contains("begun with another photo of Dev", vRun.GetProperty("message").GetString(), StringComparison.Ordinal);
            Assert.NotEqual("Succeeded", vRun.GetProperty("state").GetString());
            Assert.Equal(vAsked, vKit.Generation.Asked.Count);
            return;
        }

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.ToString());
        var vAll = (await vServices.GetRequiredService<IAssetRepository>().ListAsync(new AssetFilterRequest { Kind = "video", PageSize = 100 }, cUser)).Items;
        Assert.Contains(vAll, aAsset => aAsset.ParamsJson.Contains("episodeRunId", StringComparison.Ordinal) && DepictedPeople.Of(aAsset).Any(aOne => aOne.CharacterId == vDev && aOne is { IsReal: true, PhotoHash.Length: 64 }));
    }

    /// <summary>The Episodes test kit with this Mac's own engines put in.</summary>
    private sealed class MacKit : IAsyncDisposable
    {
        public required LocalEpisodeRunTests.Kit Episodes { get; init; }

        public required FakeLocalLibrary Library { get; init; }

        public required FakeLocalGeneration Generation { get; init; }

        public required FakeLocalVoice Voice { get; init; }

        public HttpClient Client => Episodes.Client;

        public FakeLocalMedia Media => (FakeLocalMedia)Episodes.Engine.Host.Services.GetRequiredService<ICartoonMedia>();

        public int Pictures => Generation.Of(GenerationTaskType.TextToImage).Count + Generation.Of(GenerationTaskType.ImageToImage).Count;

        public static async Task<MacKit> StartAsync(bool aWithEngines = true)
        {
            var vLibrary = new FakeLocalLibrary();
            var vVoice = new FakeLocalVoice();
            LocalEpisodeRunTests.Kit? vEpisodes = null;
            var vGeneration = new FakeLocalGeneration(() => vEpisodes!.Engine.Host.Services.GetRequiredService<IAssetRepository>(), () => vEpisodes!.Engine.Folder);
            vEpisodes = await LocalEpisodeRunTests.Kit.StartAsync(aServices =>
            {
                aServices.Replace(ServiceDescriptor.Singleton<ICartoonMedia>(new FakeLocalMedia(new FakeCartoonComposer())));
                aServices.Replace(ServiceDescriptor.Singleton<TrStudio.Engine.Domain.Video.IClipJoiner>(new FakeLocalJoiner()));
                aServices.RemoveAll<IStudioModelLibrary>();
                aServices.RemoveAll<IStudioGenerationService>();
                aServices.RemoveAll<IStudioVoiceService>();
                if (aWithEngines)
                {
                    aServices.AddSingleton<IStudioModelLibrary>(vLibrary);
                    aServices.AddSingleton<IStudioGenerationService>(vGeneration);
                    aServices.AddSingleton<IStudioVoiceService>(vVoice);
                }
            });
            return new MacKit { Episodes = vEpisodes, Library = vLibrary, Generation = vGeneration, Voice = vVoice };
        }

        public static object Body(string aScript, bool aCartoon, bool aMusic = false) => new
        {
            files = new[] { new { name = "tram.json", text = aScript } }, videoModelId = "local", talking = "local", talkingSize = "480x864", cartoon = aCartoon, captions = false, voice = "none", music = aMusic,
        };

        public async Task<FilmPlanView> PlanAsync(bool aCartoon)
            => (await (await Client.PostAsJsonAsync("/api/v1/episodes/plan", Body(SixShots(), aCartoon))).Content.ReadFromJsonAsync<FilmPlanView>())!;

        /// <summary>No job for ComfyUI, no clip and no line from the helper programs.</summary>
        public void NothingElseWasAsked()
        {
            Assert.Empty(Episodes.Orchestrator.Sent);
            Assert.Empty(Episodes.Clips);
            Assert.Empty(Episodes.Voice.Lines);
        }

        /// <summary>The cartoon look takes its people from Characters.</summary>
        public async Task CastAsync()
        {
            foreach (var vName in new[] { "Mira", "Dev" })
            {
                await AddAsync(vName, CharacterRealism.Stylized, false);
            }
        }

        public Task<Guid> AddRealAsync(string aName) => AddAsync(aName, CharacterRealism.Photoreal, true);

        public async Task<Guid> PictureAsync(int aSize)
        {
            var vPicture = Guid.NewGuid();
            var vPath = Path.Combine(Episodes.Engine.Folder, vPicture.ToString("N") + ".png");
            using (var vImage = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(aSize, aSize))
            {
                await SixLabors.ImageSharp.ImageExtensions.SaveAsPngAsync(vImage, vPath);
            }

            await Episodes.Engine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vPicture, UserId = cUser, Kind = "image", StoragePath = vPath, ModelId = "character-picture", CreatedUtc = DateTime.UtcNow }, CancellationToken.None);
            return vPicture;
        }

        private async Task<Guid> AddAsync(string aName, CharacterRealism aLook, bool aReal)
        {
            var vServices = Episodes.Engine.Host.Services;
            var (vId, vPicture) = (Guid.NewGuid(), await PictureAsync(32));
            var vCharacters = vServices.GetRequiredService<ICharacterRepository>();
            await vCharacters.InsertAsync(new Character
            {
                CharacterId = vId, UserId = cUser, Name = aName, Description = "an adult with a red scarf", Realism = aLook, IsRealPerson = aReal,
                ReferenceAssetsJson = JsonSerializer.Serialize(new[] { vPicture }), CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            });
            if (aReal)
            {
                await vCharacters.SetPhotoAsync(vId, vPicture, cUser);
            }

            return vId;
        }

        public ValueTask DisposeAsync() => Episodes.DisposeAsync();
    }
}
