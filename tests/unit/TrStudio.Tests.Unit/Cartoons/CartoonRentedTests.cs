using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.RunPod;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>Cartoon reels with the shots made on the rented computer (BRD-356 to BRD-358), with stand-ins: nothing is rented or sent.</summary>
public sealed class CartoonRentedTests
{
    /// <summary>A rented computer that answers at once with a made-up clip kept in the library.</summary>
    private sealed class FakeRentedClips() : RentedClips(null!, null!, null!)
    {
        public Func<IServiceProvider> Services { get; set; } = null!;

        public List<(RentedVideoRequest Request, RentedShot Shot)> Started { get; } = new();

        public int Asked { get; private set; }

        /// <summary>What finding the computer answers, or null when one with H3 runs.</summary>
        public string? Problem { get; set; }

        public override Task<(ComfyServerView? Server, string? Problem)> FindForCartoonAsync(CancellationToken aStop)
        {
            Asked++;
            return Task.FromResult<(ComfyServerView?, string?)>(Problem is null ? (new ComfyServerView { ServerId = Guid.NewGuid() }, null) : (null, Problem));
        }

        public override async Task<ComfyTestRunState> StartAsync(RentedVideoRequest aRequest, string aUserId, RentedShot? aShot, CancellationToken aStop)
        {
            Started.Add((aRequest, aShot!));
            var vId = Guid.NewGuid();
            var vPath = Path.Combine(TestTemp.Root, vId.ToString("N") + ".mp4");
            await File.WriteAllTextAsync(vPath, $"clip {Started.Count}", aStop);
            await Services().GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vId, UserId = aUserId, Kind = "video", StoragePath = vPath, CreatedUtc = DateTime.UtcNow }, aStop);
            return new ComfyTestRunState { RunId = Guid.NewGuid(), State = "succeeded", ResultAssetId = vId };
        }
    }

    private static async Task<CartoonKit> KitAsync(RentedClips? aRented = null, string? aTries = null)
    {
        var vKit = await CartoonKit.StartAsync(aConfigure: aServices =>
        {
            if (aRented is not null)
            {
                aServices.Replace(ServiceDescriptor.Singleton<RentedClips>(aRented));
            }

            if (aTries is not null)
            {
                var vShipped = (IConfiguration)aServices.Last(aOne => aOne.ServiceType == typeof(IConfiguration)).ImplementationInstance!;
                aServices.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddConfiguration(vShipped)
                    .AddInMemoryCollection(new Dictionary<string, string?> { ["Film:RentedTries"] = aTries }).Build());
            }
        });
        await vKit.AddAsync("Gopi", "8 year old boy, a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock");
        return vKit;
    }

    private static async Task<CartoonAnswer> MakeRentedAsync(CartoonKit aKit)
    {
        var vAnswer = await aKit.Maker.MakeAsync(new CartoonMakeRequest(null, CartoonKit.TwoScenes(), "kite.json", Cartoon: true, Rented: true), CartoonKit.UserId);
        await aKit.Maker.IdleAsync();
        return vAnswer;
    }

    [Fact(DisplayName = "REQ-FN-186 with no running rented computer every first picture is drawn here and kept, then one line says RunPod & Ops, Start; nothing is rented")]
    public async Task NoRunningComputer()
    {
        var vRented = new FakeRentedClips { Problem = RentedClips.NoComputer };
        await using var vKit = await KitAsync(vRented);
        vRented.Services = () => vKit.Engine.Host.Services;

        var vAnswer = await MakeRentedAsync(vKit);

        Assert.Equal(string.Empty, vAnswer.Problem);
        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.PicturesReady, vReel.State);
        Assert.Equal(string.Format(System.Globalization.CultureInfo.InvariantCulture, CartoonMaker.PicturesReadyLine, 2), vReel.Message);
        Assert.Contains("RunPod & Ops and press Start", vReel.Message, StringComparison.Ordinal);
        Assert.Equal(2, vKit.Studio.FirstPictures.Count);
        Assert.Empty(vRented.Started);
        Assert.Empty(vKit.Studio.Clips);
        Assert.Empty(vKit.Composer.Calls);
    }

    [Fact(DisplayName = "REQ-UI-206 after Start the kept first pictures are sent as they are: the paid time holds only the shots")]
    public async Task KeptPicturesAreSentAfterStart()
    {
        var vRented = new FakeRentedClips { Problem = RentedClips.NoComputer };
        await using var vKit = await KitAsync(vRented);
        vRented.Services = () => vKit.Engine.Host.Services;
        await MakeRentedAsync(vKit);
        var vKept = (await vKit.OnlyAsync()).Scenes.Count;
        Assert.Equal(2, vKit.Studio.FirstPictures.Count);

        // Start was pressed and the H3 files are in.
        vRented.Problem = null;
        var vAnswer = await MakeRentedAsync(vKit);

        Assert.Equal(string.Empty, vAnswer.Problem);
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal(2, vKit.Studio.FirstPictures.Count);
        Assert.Equal(vKept, vRented.Started.Count);
        Assert.Equal(2, vRented.Started.Select(aOne => aOne.Shot.FirstPictureAssetId).Distinct().Count());
    }

    [Fact(DisplayName = "REQ-FN-186 a running rented computer without the H3 files: the first pictures are drawn meanwhile, nothing is sent to it")]
    public async Task NoH3Files()
    {
        var (vComputers, vPath) = RentedVideoEngineTests.Computers(Substitute.For<IRunPodPodApi>());
        RentedVideoEngineTests.TrackPod(vPath);
        var vStore = Substitute.For<IComfyServerStore>();
        vStore.ListAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<ComfyServerView>>(
            new[] { RentedVideoEngineTests.View(RentedVideoModels.Files.Where(aFile => aFile != RentedVideoModels.H3Audio)) }));
        var vRuns = Substitute.For<IComfyTestRunService>();
        Assert.Equal(RentedClips.NoModels, (await new RentedClips(vStore, vComputers, vRuns).FindForCartoonAsync(default)).Problem);
        await using var vKit = await KitAsync(new RentedClips(vStore, vComputers, vRuns));

        var vAnswer = await MakeRentedAsync(vKit);

        Assert.Equal(string.Empty, vAnswer.Problem);
        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.PicturesReady, vReel.State);
        Assert.Contains("Install video models", vReel.Message, StringComparison.Ordinal);
        Assert.Equal(2, vKit.Studio.FirstPictures.Count);
        await vRuns.DidNotReceive().StartAsync(Arg.Any<ComfyTestRunRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

        // The start-picture model is not needed: the first picture comes from this Mac.
        vStore.ListAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<ComfyServerView>>(
            new[] { RentedVideoEngineTests.View(RentedVideoModels.Files.Where(aFile => aFile != RentedVideoModels.Picture)) }));
        Assert.Null((await new RentedClips(vStore, vComputers, vRuns).FindForCartoonAsync(default)).Problem);
    }

    [Theory(DisplayName = "REQ-FN-187 a rented shot is tried Film:RentedTries times and the best-heard clip is kept with what was heard")]
    [InlineData(null, 2)]
    [InlineData("3", 3)]
    public async Task KeepsTheBestHeardClip(string? aSetting, int aTries)
    {
        var vRented = new FakeRentedClips();
        await using var vKit = await KitAsync(vRented, aSetting);
        vRented.Services = () => vKit.Engine.Host.Services;
        // Scene 1 is never heard right: its first try is the closest. Scene 2 is heard right at once.
        vKit.Studio.ClipSays = (_, aWords) => vRented.Started.Count == 1 ? "मेरी पतंग" : vRented.Started.Count <= aTries ? "कुछ" : aWords;

        var vAnswer = await MakeRentedAsync(vKit);

        Assert.Equal(string.Empty, vAnswer.Problem);
        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Ready, vReel.State);
        Assert.All(vReel.Scenes, aScene => Assert.Equal(CartoonStates.Done, aScene.State));
        Assert.Equal($"kept the best of {aTries} tries; heard: \"मेरी पतंग\"", vReel.Scenes[0].Note);
        Assert.Contains($"Scene 1: kept the best of {aTries} tries", vReel.Message, StringComparison.Ordinal);
        Assert.Equal(aTries + 1, vRented.Started.Count);
        // One first picture for each scene, however many tries, and the film holds scene 1's first try.
        Assert.Equal(2, vKit.Studio.FirstPictures.Count);
        Assert.StartsWith("clip 1", await File.ReadAllTextAsync(vKit.Composer.Calls[^1].Segments[0].ClipPath!), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-206 every scene's clip is made by H3 on the rented computer from a first picture drawn here")]
    public async Task EverySceneIsMadeRented()
    {
        var vRented = new FakeRentedClips();
        await using var vKit = await KitAsync(vRented);
        vRented.Services = () => vKit.Engine.Host.Services;

        await MakeRentedAsync(vKit);

        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Empty(vKit.Studio.Clips);
        Assert.Equal(2, vKit.Studio.FirstPictures.Count);
        Assert.Equal(2, vRented.Started.Count);
        Assert.All(vRented.Started, aOne =>
        {
            Assert.Equal("h3", aOne.Request.Model);
            Assert.Equal((576, 1024, 5), (aOne.Shot.Width, aOne.Shot.Height, aOne.Shot.Frames % 17));
        });
        Assert.Contains("Gopi (8 year old boy) says once, in Hindi, exactly: “मेरी पतंग कहाँ गई”", vRented.Started[0].Request.SpokenLine, StringComparison.Ordinal);
        Assert.Contains(" Then ", vRented.Started[1].Request.SpokenLine, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-NFR-035 the This Mac path never calls the rented computer")]
    public async Task ThisMacNeverCallsTheRentedComputer()
    {
        var vRented = new FakeRentedClips();
        await using var vKit = await KitAsync(vRented);

        await vKit.MakeAsync(CartoonKit.TwoScenes(), "kite.json");

        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal(0, vRented.Asked);
        Assert.Empty(vRented.Started);
        Assert.Empty(vKit.Studio.FirstPictures);
        Assert.Equal(2, vKit.Studio.Clips.Count);
    }

    private static FilmMakeRequest OfAChat(string aStory, bool aRented = false, bool aFromChat = true) =>
        new() { Text = aStory, FileName = "kite.json", Cartoon = true, Rented = aRented, FromChat = aFromChat ? new FilmFromChat(Guid.NewGuid(), "A chat") : null };

    [Fact(DisplayName = "REQ-UI-220 a film whose story came from a chat is made on this Mac: the rented computer is refused for Make film and for Make this scene again, and gets nothing")]
    public async Task AChatsFilmIsMadeHere()
    {
        var vRented = new FakeRentedClips();
        await using var vKit = await KitAsync(vRented);
        vRented.Services = () => vKit.Engine.Host.Services;

        Assert.Equal(cOnlyHere, (await vKit.Maker.MakeAsync(OfAChat(CartoonKit.TwoScenes(), aRented: true), CartoonKit.UserId)).Problem);
        Assert.Empty(await vKit.Maker.ListAsync(CartoonKit.UserId));

        Assert.Equal(string.Empty, (await vKit.Maker.MakeAsync(OfAChat(CartoonKit.TwoScenes()), CartoonKit.UserId)).Problem);
        await vKit.Maker.IdleAsync();
        var vFilm = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Ready, vFilm.State);
        Assert.Equal(cOnlyHere, (await vKit.Maker.AgainAsync(vFilm.Id, 1, "The kite is missing.", CartoonKit.UserId, aRented: true)).Problem);
        await vKit.Maker.IdleAsync();
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal((0, 0), (vRented.Asked, vRented.Started.Count));

        // A story that was typed may still go there.
        Assert.Equal(string.Empty, (await vKit.Maker.AgainAsync(await TypedFilmAsync(vKit), 1, "The kite is missing.", CartoonKit.UserId, aRented: true)).Problem);
        await vKit.Maker.IdleAsync();
        Assert.NotEmpty(vRented.Started);
    }

    private const string cOnlyHere = "This story came from a chat, so its film is made on this Mac. A rented computer cannot be used for it.";

    private static async Task<Guid> TypedFilmAsync(CartoonKit aKit)
    {
        var vMade = await aKit.Maker.MakeAsync(OfAChat(CartoonKit.TwoScenes().Replace("The Lost Kite", "The Kite Is Back", StringComparison.Ordinal), aFromChat: false), CartoonKit.UserId);
        Assert.Equal(string.Empty, vMade.Problem);
        await aKit.Maker.IdleAsync();
        return (await aKit.Maker.ListAsync(CartoonKit.UserId)).Single(aFilm => aFilm.Title == "The Kite Is Back").Id;
    }

    [Fact(DisplayName = "REQ-UI-221 a ComfyUI computer on the internet that is the default gets no story of a chat through This Mac; one on the home network and a typed story stay as they were")]
    public async Task TheDefaultComputerOnTheInternet()
    {
        await using var vKit = await KitAsync();
        var vServers = vKit.Engine.Host.Services.GetRequiredService<IComfyServerStore>();
        var vAsked = new List<string?>();
        vKit.Studio.BeforeClip = (_, _) =>
        {
            vAsked.Add(ComfyServerScope.Current?.Address);
            return Task.CompletedTask;
        };

        foreach (var (vAddress, vFromChat, vGoesTo) in new (string, bool, string?)[] { ("https://comfy.example.com", true, null), ("https://comfy.example.com", false, "https://comfy.example.com"), ("http://192.168.1.20:8188", true, "http://192.168.1.20:8188") })
        {
            var vSaved = await vServers.SaveAsync(new ComfyServerSaveRequest { Name = $"Card {vAddress} {vFromChat}", Address = vAddress });
            await vServers.MakeDefaultAsync(vSaved.Server!.ServerId);
            vAsked.Clear();
            var vStory = CartoonKit.TwoScenes().Replace("The Lost Kite", $"Kite {vAddress} {vFromChat}", StringComparison.Ordinal);
            Assert.Equal(string.Empty, (await vKit.Maker.MakeAsync(OfAChat(vStory, aFromChat: vFromChat), CartoonKit.UserId)).Problem);
            await vKit.Maker.IdleAsync();
            Assert.Equal([vGoesTo, vGoesTo], vAsked);
        }
    }

    [Fact(DisplayName = "REQ-UI-221 the address is looked at again when the film's turn comes: one on the internet gets no story of a chat, at the click or after it")]
    public async Task TheAddressWhenItsTurnComes()
    {
        await using var vKit = await KitAsync();
        vKit.Studio.Addresses = ["http://127.0.0.1:8188", "https://comfy.example.com"];
        var vNo = (await vKit.Maker.MakeAsync(OfAChat(CartoonKit.TwoScenes()), CartoonKit.UserId)).Problem;
        Assert.Contains("comfy.example.com, an address on Hardware and Setup, is on the internet. Nothing was sent.", vNo, StringComparison.Ordinal);

        // A typed film is being made; the chat's film waits for its turn, and meanwhile the address is changed.
        vKit.Studio.Addresses = ["http://127.0.0.1:8188"];
        var vOpen = new TaskCompletionSource();
        vKit.Studio.BeforeClip = (_, aStop) => vOpen.Task.WaitAsync(aStop);
        Assert.Equal(string.Empty, (await vKit.Maker.MakeAsync(OfAChat(CartoonKit.TwoScenes(), aFromChat: false), CartoonKit.UserId)).Problem);
        var vTurn = (await vKit.Maker.MakeAsync(OfAChat(CartoonKit.TwoScenes().Replace("The Lost Kite", "Out Of A Chat", StringComparison.Ordinal)), CartoonKit.UserId)).Problem;
        Assert.Equal(string.Empty, vTurn);
        vKit.Studio.Addresses = ["https://comfy.example.com"];
        vOpen.SetResult();
        await vKit.Maker.IdleAsync();

        var vFilms = await vKit.Maker.ListAsync(CartoonKit.UserId);
        Assert.Equal(CartoonStates.Ready, vFilms.Single(aFilm => aFilm.Title == "The Lost Kite").State);
        var vStopped = vFilms.Single(aFilm => aFilm.Title == "Out Of A Chat");
        Assert.Equal(CartoonStates.Failed, vStopped.State);
        Assert.Contains("is on the internet. Nothing was sent.", vStopped.Message, StringComparison.Ordinal);
        Assert.Equal(2, vKit.Studio.Clips.Count);
    }

    [Fact(DisplayName = "REQ-UI-206 the H3 graph of a shot starts on the uploaded first picture and draws none itself")]
    public void ShotGraph()
    {
        var vPicture = Guid.NewGuid();
        var vRun = RentedVideoGraph.Create(new RentedVideoRequest(Guid.NewGuid(), "h3", "Gopi looks up.", string.Empty), new RentedShot(vPicture, 97, 576, 1024));
        var vGraph = JsonNode.Parse(vRun.WorkflowJson)!.AsObject();

        var vVideo = Assert.Single(vGraph, aPair => (string)aPair.Value!["class_type"]! == "MiniMaxH3ImageToVideo").Value!["inputs"]!;
        Assert.Equal("LoadImage", (string)vGraph["40"]!["class_type"]!);
        Assert.Equal("40", (string)vVideo["first_frame"]![0]!);
        Assert.Equal((576, 1024, 97), ((int)vVideo["width"]!, (int)vVideo["height"]!, (int)vVideo["length"]!));
        Assert.Contains("<Picture 1> Gopi looks up.", (string)vVideo["prompt"]!, StringComparison.Ordinal);
        Assert.Contains("No speech, only the soft sound of the room.", (string)vVideo["prompt"]!, StringComparison.Ordinal);
        Assert.DoesNotContain(vGraph, aPair => (string)aPair.Value!["class_type"]! == "CheckpointLoaderSimple");
        Assert.Equal(vPicture, vRun.PictureAssetId);
        // The same plan the run service makes: one picture input, filled with the asset.
        var vPlan = ComfyTestPlan.Create(new ComfyParamMapper(new ComfyWorkflowParser()), vRun.WorkflowJson, vRun.Mappings, vRun.Seed, null, vRun.PictureAssetId);
        Assert.Equal(RentedVideoGraph.FirstPictureKey, Assert.Single(vPlan.PictureSpecs).NodeInput);
        Assert.Contains(vPicture.ToString(), vPlan.ParamsJson, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-206 the first picture is drawn without any video model, and its check asks for none")]
    public void OpeningPictureOnly()
    {
        var vRequest = new ClipRequest("Gopi looks up.", ["gopi.png"], [], 480, 864, 73, 42, "out.mp4");
        var vGraph = ClipGraph.Write(vRequest, new ClipInputs(["gopi.png"], null, []), aOpeningOnly: true);

        Assert.Contains("SaveImage", vGraph, StringComparison.Ordinal);
        Assert.DoesNotContain(ClipGraph.Mover, vGraph, StringComparison.Ordinal);
        Assert.DoesNotContain("SaveVideo", vGraph, StringComparison.Ordinal);

        static JsonObject Lists(string aInput, string aFile) => new() { ["input"] = new JsonObject { ["required"] = new JsonObject { [aInput] = new JsonArray(new JsonArray(aFile)) } } };
        var vNodes = new JsonObject { ["UNETLoader"] = Lists("unet_name", FilmPictures.Klein), ["CLIPLoader"] = Lists("clip_name", FilmPictures.Encoder), ["VAELoader"] = Lists("vae_name", FilmPictures.Vae) };
        Assert.Null(FilmClips.Missing(vNodes, aMoving: false));
        Assert.NotNull(FilmClips.Missing(vNodes));
    }
}
