using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.InProcess;
using TrStudio.InProcess.Routes;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudioUI.Auth;
using TrStudioUI.Components;
using TrStudioUI.Pages.Admin;
using TrStudioUI.Pages.Gallery;
using TrStudioUI.Pages.Image;
using TrStudioUI.Pages.Video;
using TrStudioUI.Services;
using static TrStudio.Models.Contracts.StudioReferenceRole;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>
/// The real pages clicked over the app's own host, routes and services, with a tiny engine that writes tiny real files and a tiny hub on a
/// private port (REQ-UI-215, REQ-UI-218, REQ-FN-191, REQ-FN-196 to REQ-FN-199). No model is loaded and nothing leaves this Mac.
/// </summary>
public sealed partial class StudioScreenTests : BunitContext, IAsyncLifetime
{
    private static readonly TimeSpan cLimit = TimeSpan.FromSeconds(10);
    private readonly string strFolder = DesktopEngine.NewFolder();
    private readonly TinyEngine objEngine = new();
    private readonly TinyHub objHub = new();
    private readonly ComfyRunGate objGate = new();
    private HeavyModelQueue objQueue = null!;
    private EngineHost objHost = null!;
    private UserRole objRole = UserRole.Owner;
    private string? strHeld;

    public async Task InitializeAsync()
    {
        ModelParamSpec Number(string aKey, string aDefault, double aMinimum, double aMaximum, string aType = "int") => new() { Key = aKey, Type = aType, DefaultValue = aDefault, Min = aMinimum, Max = aMaximum };
        ModelParamSpec[] vPicture = [Number("Width", "64", 32, 256), Number("Height", "64", 32, 256), Number("Steps", "4", 1, 8), new() { Key = "NegativePrompt" }, new() { Key = "Adapters", Max = 2 }];
        ModelParamSpec[] vClip = [Number("Seconds", "2", 1, 15, "float"), new() { Key = "WithSound", Type = "bool", DefaultValue = "true" }];
        StudioModelTask Work(GenerationTaskType aTask, ModelParamSpec[] aSettings, bool aSound, params StudioModelInput[] aInputs) => new() { Task = aTask, TakesPrompt = true, TakesSeed = true, MakesSound = aSound, Settings = aSettings, Inputs = aInputs };
        objEngine.Tasks["plain"] = [Work(GenerationTaskType.TextToImage, vPicture[..3], false)];
        objEngine.Tasks["painter"] =
        [
            Work(GenerationTaskType.TextToImage, vPicture, false),
            Work(GenerationTaskType.ImageToImage, vPicture, false, new StudioModelInput(SourcePicture, 1, 1), new StudioModelInput(Reference, 0, 3)),
            Work(GenerationTaskType.Inpaint, vPicture, false, new StudioModelInput(SourcePicture, 1, 1), new StudioModelInput(Mask, 1, 1)),
            Work(GenerationTaskType.BackgroundRemove, [], false, new StudioModelInput(SourcePicture, 1, 1)) with { TakesPrompt = false, TakesSeed = false },
            Work(GenerationTaskType.Upscale, [], false, new StudioModelInput(SourcePicture, 1, 1)) with { TakesPrompt = false },
            Work(GenerationTaskType.ImageToThreeD, [], false, new StudioModelInput(SourcePicture, 1, 1)) with { TakesPrompt = false },
            Work(GenerationTaskType.AdapterTraining, [Number("Steps", "2", 1, 100)], false, new StudioModelInput(TrainingPicture, 2, 40)),
        ];
        objEngine.Tasks["talker"] = [Work(GenerationTaskType.ImageToVideo, vClip, true, new StudioModelInput(Reference, 1, 9), new StudioModelInput(VoiceSample, 0, 3))];
        objEngine.Tasks["mover"] =
        [
            Work(GenerationTaskType.TextToVideo, vClip, true),
            Work(GenerationTaskType.TextToVideo, vClip, true, new StudioModelInput(SourceClip, 1, 1)),
            Work(GenerationTaskType.ImageToVideo, vClip, true, new StudioModelInput(FirstFrame, 1, 1), new StudioModelInput(LastFrame, 0, 1)),
            Work(GenerationTaskType.ImageToVideo, vClip, true, new StudioModelInput(Reference, 1, 1), new StudioModelInput(MotionClip, 1, 1)),
            Work(GenerationTaskType.LipSync, vClip, true, new StudioModelInput(Reference, 1, 1), new StudioModelInput(Soundtrack, 1, 1)),
            Work(GenerationTaskType.Upscale, vClip, true, new StudioModelInput(SourceClip, 1, 1)) with { TakesPrompt = false },
            Work(GenerationTaskType.TextToMusic, [Number("Seconds", "2", 1, 60, "float")], true),
        ];
        objHub.Add("tiny/kite", "transformer/model.safetensors", TinyHub.Bytes(1, 60_000));
        objHub.Add("tiny/kite", "text_encoder/model.safetensors", TinyHub.Bytes(2, 20_000));
        objHub.Add("tiny/kite", "model_index.json", Encoding.UTF8.GetBytes("{\"kite\":1}"));
        objHub.Add("tiny/boat", "transformer/model.safetensors", TinyHub.Bytes(3, 9_000));
        objHub.Add("tiny/boat", "text_encoder/model.safetensors", TinyHub.Bytes(4, 5_000));
        objHub.Add("tiny/boat", "model_index.json", Encoding.UTF8.GetBytes("{\"boat\":1}"));
        var vRoot = Path.Combine(strFolder, "models");
        foreach (var vModel in objEngine.Tasks.Keys)
        {
            Directory.CreateDirectory(Path.Combine(vRoot, vModel));
            await File.WriteAllBytesAsync(Path.Combine(vRoot, vModel, "w.gguf"), new byte[400]);
        }

        objEngine.Tasks["kite"] = objEngine.Tasks["boat"] = [Work(GenerationTaskType.TextToImage, vPicture[..3], false)];
        objQueue = new HeavyModelQueue(objGate);
        objHost = EngineHost.Create(new EngineHostOptions
        {
            DataFolder = strFolder, KeyProtector = new CountingKeyProtector(), WorkerCount = 1, StartWorkers = false,
            ConfigureServices = aServices =>
            {
                aServices.AddSingleton(new LocalModelOptions { ModelRoot = vRoot, StateFolder = Path.Combine(strFolder, "notes"), HuggingFace = objHub.Address, Civitai = objHub.Address, UsableBytes = () => 50_000_000_000 });
                aServices.AddSingleton(objQueue);
                aServices.AddSingleton<ILocalStudioEngine>(objEngine);
                aServices.AddSingleton<ILocalModelContributor>(new Given());
                aServices.AddSingleton<ILocalTextEngine>(new Chat.FakeLocalEngine());
                aServices.AddStudioModelsModule();
            },
            MapExtraRoutes = aRoutes => aRoutes.MapStudioModelEndpoints().MapStudioGenerationEndpoints(),
        });
        await objHost.StartAsync();

        JSInterop.Mode = JSRuntimeMode.Loose;
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ =>
        {
            var vToken = "t-" + objRole;
            objHost.Sessions.SignIn(vToken, "user-a", null, objRole);
            var vClient = new HttpClient(new Holder(this) { InnerHandler = new InProcessEngineHandler(objHost) }, true) { BaseAddress = InProcessEngineHandler.BaseAddress };
            vClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vToken);
            return vClient;
        });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddSingleton(Substitute.For<IFileReveal>());
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
    }

    Task IAsyncLifetime.DisposeAsync() => EndAsync();

    private async Task EndAsync()
    {
        await DisposeAsync();
        await objHost.DisposeAsync();
        objHub.Dispose();
        Directory.Delete(strFolder, true);
    }

    // ----- Models -----

    [Fact(DisplayName = "REQ-FN-196 LookGetCancelGoOnRemoveAndUndoByClicksWithNoByteFetchedTwice")]
    public async Task GetAndRemove()
    {
        var vPage = Render<TechieRagModelsCard>();
        await OpenAddAsync(vPage);
        vPage.Find("[data-testid=input-model-look]").Input($"{objHub.Address}/tiny/kite");
        await ClickAsync(vPage, "btn-model-look");
        Wait(vPage, () => Assert.Contains("Nothing was downloaded", Text(vPage, "text-model-look"), StringComparison.Ordinal));
        Assert.Empty(objHub.Sent);

        // The row's id changes once, when Get has read the digest of the small text file; there is always one row for it.
        string Kite() => vPage.FindAll("[data-version^='kite--']") is [{ } vRow] ? vRow.GetAttribute("data-version")! : "not one row";

        // Slow enough that it cannot end before the press on Cancel, however busy this Mac is.
        objHub.PauseMilliseconds = 250;
        await ClickAsync(vPage, $"btn-{Kite()}-get");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, $"progress-{Kite()}")));
        Wait(vPage, () => Assert.Matches("model.safetensors: [2-9][0-9]* KB of", Text(vPage, $"text-{Kite()}-line")));
        await ClickAsync(vPage, $"btn-{Kite()}-cancel");
        Wait(vPage, () => Assert.StartsWith("Finish download ", Text(vPage, $"btn-{Kite()}-get"), StringComparison.Ordinal));
        Assert.Equal("Incomplete", Text(vPage, $"row-{Kite()}-state"));
        objHub.PauseMilliseconds = 0;
        await ClickAsync(vPage, $"btn-{Kite()}-get");
        Wait(vPage, () => Assert.Equal("Ready", Text(vPage, $"row-{Kite()}-state")));
        Assert.Equal("3 parts80 KB", Text(vPage, $"row-{Kite()}-size"));

        // No file was asked for twice from its start: the half one was asked for again from the byte it had.
        var vAsked = objHub.Requests.ToArray();
        var vFromStart = vAsked.Where(aRequest => aRequest.Contains("/resolve/", StringComparison.Ordinal) && !aRequest.Contains("bytes=", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, vFromStart.Distinct().Count());
        Assert.Equal(3, vFromStart.Length);
        Assert.Single(vAsked, aRequest => aRequest.Contains("bytes=", StringComparison.Ordinal));

        Assert.Empty(Named(vPage, $"btn-remove-{Kite()}"));
        await ClickAsync(vPage, $"btn-{Kite()}-details");
        await ClickAsync(vPage, $"btn-remove-{Kite()}");
        Wait(vPage, () => Assert.Contains("3 files go, 80 KB come free", Text(vPage, "text-remove-preview"), StringComparison.Ordinal));
        await ClickAsync(vPage, "btn-remove-keep");
        Assert.Empty(Named(vPage, "card-remove-preview"));
        await ClickAsync(vPage, $"btn-remove-{Kite()}");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-confirm")));
        await ClickAsync(vPage, "btn-remove-confirm");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-undo")));
        Wait(vPage, () => Assert.Equal("0", Named(vPage, $"row-{Kite()}")[0].GetAttribute("data-here")));
        Assert.Equal("Can be downloaded", Text(vPage, $"row-{Kite()}-state"));
        await ClickAsync(vPage, "btn-remove-undo");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, $"btn-remove-{Kite()}")));
        Assert.Equal(vAsked.Length, objHub.Requests.Count);

        // What was not fetched here has no Remove, also not in its open row.
        await ClickAsync(vPage, $"btn-{await VersionAsync("mover")}-details");
        Assert.Empty(Named(vPage, $"btn-remove-{await VersionAsync("mover")}"));
    }

    [Fact(DisplayName = "REQ-FN-196 UndoStaysWhenAnotherVersionIsLookedAtAndWhenThePageIsOpenedAgain")]
    public async Task UndoIsKept()
    {
        var vPage = Render<TechieRagModelsCard>();
        await OpenAddAsync(vPage);
        foreach (var vName in new[] { "kite", "boat" })
        {
            vPage.Find("[data-testid=input-model-look]").Input($"{objHub.Address}/tiny/{vName}");
            await ClickAsync(vPage, "btn-model-look");
            Wait(vPage, () => Assert.NotEmpty(vPage.FindAll($"[data-version^='{vName}--']")));
            await ClickAsync(vPage, $"btn-{vPage.Find($"[data-version^='{vName}--']").GetAttribute("data-version")}-get");
            Wait(vPage, () => Assert.Equal("Ready", vPage.Find($"[data-testid='card-techierag-models'] [data-version^='{vName}--'] [data-testid$='-state']").TextContent.Trim()));
            await ClickAsync(vPage, $"btn-{vPage.Find($"[data-version^='{vName}--']").GetAttribute("data-version")}-details");
        }

        async Task PreviewAsync(string aName) => await ClickAsync(vPage, vPage.Find($"[data-testid^='btn-remove-{aName}--']").GetAttribute("data-testid")!);
        await PreviewAsync("kite");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-confirm")));
        await ClickAsync(vPage, "btn-remove-confirm");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-undo")));

        // The other version is looked at, removed too, and the page is opened again: both can still be undone.
        await PreviewAsync("boat");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-confirm")));
        Assert.Contains("kite · As found was removed", Text(vPage, "row-removed"), StringComparison.Ordinal);
        await ClickAsync(vPage, "btn-remove-confirm");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-undo-2")));
        vPage = Render<TechieRagModelsCard>();
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-undo-2")));
        var vAsked = objHub.Requests.Count;
        await ClickAsync(vPage, "btn-remove-undo-2");
        Wait(vPage, () => Assert.Empty(Named(vPage, "btn-remove-undo-2")));
        await ClickAsync(vPage, "btn-remove-undo");
        Wait(vPage, () => Assert.Empty(Named(vPage, "btn-remove-undo")));
        Assert.Equal("Ready", vPage.Find("[data-version^='kite--'] [data-testid$='-state']").TextContent.Trim());
        Assert.Equal("Ready", vPage.Find("[data-version^='boat--'] [data-testid$='-state']").TextContent.Trim());
        Assert.Equal(vAsked, objHub.Requests.Count);
    }

    [Fact(DisplayName = "REQ-FN-196 CheckFilesOnThePageAsksNobodyOutsideAndSaysWhatItCannotTell")]
    public async Task CheckAsksNobody()
    {
        var vPage = Render<TechieRagModelsCard>();
        var vMover = await VersionAsync("mover");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, $"btn-{vMover}-inspect")));
        await ClickAsync(vPage, $"btn-{vMover}-inspect");
        Wait(vPage, () => Assert.Contains("No digest is known", Text(vPage, "text-models-error"), StringComparison.Ordinal));
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-FN-200 AnOwnTextFileAsksOnceSaysWhatItIsAndOpensInChatAfterTheYes")]
    public async Task OwnFile()
    {
        var vFolder = Path.Combine(strFolder, "models", "mine");
        Directory.CreateDirectory(vFolder);
        await File.WriteAllBytesAsync(Path.Combine(vFolder, "Small-Words-Q4_K_M.gguf"), Chat.ChatKit.Gguf());
        var vLibrary = objHost.Services.GetRequiredService<LocalModelLibrary>();
        var vId = (await vLibrary.GetCatalogueAsync(StudioModelKind.Text)).Versions.Single(aVersion => aVersion.Keeper == StudioModelKeeper.Linked).VersionId;

        var vPage = Render<TechieRagModelsCard>();
        Wait(vPage, () => Assert.Equal("Needs checking", Text(vPage, $"row-{vId}-state")));
        Assert.Contains("Your own file", Text(vPage, $"row-{vId}"), StringComparison.Ordinal);
        Assert.Empty(Named(vPage, $"btn-{vId}-inspect"));
        Assert.Empty(Named(vPage, $"btn-try-{vId}"));

        // No leaves everything as it was.
        await ClickAsync(vPage, $"btn-{vId}-own");
        Assert.Contains("not compared with a list", Text(vPage, "text-own-file"), StringComparison.Ordinal);
        await ClickAsync(vPage, "btn-own-no");
        Assert.Empty(Named(vPage, "card-own-file"));
        Assert.False((await vLibrary.GetVersionAsync(vId)).IsAccepted);

        await ClickAsync(vPage, $"btn-{vId}-own");
        await ClickAsync(vPage, "btn-own-yes");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, $"btn-try-{vId}")));
        Assert.Empty(Named(vPage, $"btn-{vId}-own"));
        Assert.Equal("Ready", Text(vPage, $"row-{vId}-state"));
        Assert.Contains("Your own file", Text(vPage, $"row-{vId}"), StringComparison.Ordinal);
        Assert.Contains("You said yes to it", Text(vPage, $"row-{vId}"), StringComparison.Ordinal);
        Assert.DoesNotContain("erified", Text(vPage, $"row-{vId}"), StringComparison.Ordinal);
        await ClickAsync(vPage, $"btn-try-{vId}");
        Assert.EndsWith($"/chat?version={Uri.EscapeDataString(vId)}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-FN-200 AModelThatWasLookedAtAndLiesInTheSharedFolderHasCheckFiles")]
    public async Task LookedAtInAFolder()
    {
        objHub.Add("tiny/words-gguf", "words-q4_k_m.gguf", Chat.ChatKit.Gguf());
        var vFolder = Path.Combine(strFolder, "models", "mine");
        Directory.CreateDirectory(vFolder);
        await File.WriteAllBytesAsync(Path.Combine(vFolder, "words-q4_k_m.gguf"), Chat.ChatKit.Gguf());
        var vPage = Render<TechieRagModelsCard>();
        await OpenAddAsync(vPage);
        vPage.Find("[data-testid=input-model-look]").Input($"{objHub.Address}/tiny/words-gguf");
        await ClickAsync(vPage, "btn-model-look");
        Wait(vPage, () => Assert.NotEmpty(vPage.FindAll("[data-testid=list-model-look] [data-version]")));
        var vId = vPage.Find("[data-testid=list-model-look] [data-version]").GetAttribute("data-version")!;
        await ClickAsync(vPage, $"btn-{vId}-inspect");
        Wait(vPage, () => Assert.Equal("Ready", Assert.Single(vPage.FindAll("[data-testid='card-techierag-models'] [data-version^='words-q4-k-m--'] [data-testid$='-state']")).TextContent.Trim()));
        Assert.Empty(vPage.FindAll("[data-testid=list-model-look] [data-version]"));
        Assert.DoesNotContain(objHub.Requests, aRequest => aRequest.Contains("/resolve/", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-FN-196 AfterACancelledCheckGetTheRestIsADownloadAndNotTheCheckAgain")]
    public async Task ACancelledCheckIsNoDownload()
    {
        var vPage = Render<TechieRagModelsCard>();
        await OpenAddAsync(vPage);
        string Row(string aName) => vPage.FindAll($"[data-version^='{aName}--']") is [{ } vRow] ? vRow.GetAttribute("data-version")! : "not one row";
        async Task LookAsync(string aName)
        {
            vPage.Find("[data-testid=input-model-look]").Input($"{objHub.Address}/tiny/{aName}");
            await ClickAsync(vPage, "btn-model-look");
            Wait(vPage, () => Assert.NotEmpty(vPage.FindAll($"[data-version^='{aName}--']")));
            await ClickAsync(vPage, $"btn-{Row(aName)}-get");
        }

        await LookAsync("kite");
        Wait(vPage, () => Assert.Equal("Ready", Text(vPage, $"row-{Row("kite")}-state")));

        // Another download has the turn, so the check waits and is stopped before it read anything.
        objHub.PauseMilliseconds = 4_000;
        await LookAsync("boat");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, $"progress-{Row("boat")}")));
        var vLibrary = objHost.Services.GetRequiredService<LocalModelLibrary>();
        var vKite = (await vLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.VersionId.Contains("tiny/kite", StringComparison.OrdinalIgnoreCase) || aVersion.ModelName.Contains("kite", StringComparison.OrdinalIgnoreCase));
        var vCheck = await vLibrary.StartCheckAsync(vKite.VersionId, "user-a");
        Assert.Equal(StudioTransferState.Cancelled, (await vLibrary.CancelGetAsync(vCheck.TransferId, "user-a")).State);
        objHub.PauseMilliseconds = 0;
        File.Delete(vKite.Parts.Single(aPart => aPart.Role == "transformer").LocalPath!);

        vPage = Render<TechieRagModelsCard>();
        Wait(vPage, () => Assert.Equal("Finish download 60 KB", Text(vPage, $"btn-{Row("kite")}-get")));
        await ClickAsync(vPage, $"btn-{Row("kite")}-get");
        Wait(vPage, () => Assert.Equal("Ready", Text(vPage, $"row-{Row("kite")}-state")));
        Assert.True(File.Exists(vKite.Parts.Single(aPart => aPart.Role == "transformer").LocalPath));
        Assert.Empty(Named(vPage, "text-models-error"));
    }

    [Fact(DisplayName = "REQ-FN-196 AVersionWhoseFilesAreHereAndNotReadThroughIsNotCalledMissingAndHasNoGet")]
    public async Task HereAndNotReadYet()
    {
        // Only as long as the real file, on paper; it takes no room.
        var vFile = Path.Combine(new TrStudio.Engine.Domain.Media.TechieRag.TechieRagMedia(Microsoft.Extensions.Logging.Abstractions.NullLogger<TrStudio.Engine.Domain.Media.TechieRag.TechieRagMedia>.Instance,
            aModelRoot: Path.Combine(strFolder, "models")).ModelFolder(TrStudio.Engine.Domain.Media.TechieRag.TechieRagModel.Picture), "sd_turbo.safetensors");
        Directory.CreateDirectory(Path.GetDirectoryName(vFile)!);
        await using (var vLong = File.Create(vFile))
        {
            vLong.SetLength(5_214_561_328);
        }

        var vPage = Render<TechieRagModelsCard>();
        if (MediaStoreBuild.HasStore)
        {
            // Its digest is known, so it is read through without a press. Until that is over it says so and offers neither a download nor Try it.
            Wait(vPage, () => Assert.StartsWith("Checking", Text(vPage, "row-techierag-picture-state"), StringComparison.Ordinal));
            Assert.Empty(Named(vPage, "btn-techierag-picture-get"));
            Assert.Empty(Named(vPage, "btn-try-picture"));
            await ClickAsync(vPage, "btn-techierag-picture-cancel");
        }

        Wait(vPage, () => Assert.Equal("Needs checking", Text(vPage, "row-techierag-picture-state")));
        await ClickAsync(vPage, "btn-techierag-picture-details");
        Assert.Contains("Every file is here", Text(vPage, "text-techierag-picture-line"), StringComparison.Ordinal);
        Assert.NotEmpty(Named(vPage, "btn-techierag-picture-inspect"));
        // The published packages know no digest of it, so they offer to read the list; the local ones know it, and offer no Get.
        Assert.Equal(MediaStoreBuild.HasStore ? string.Empty : "Read its list", string.Concat(Named(vPage, "btn-techierag-picture-get").Select(static aButton => aButton.TextContent.Trim())));
    }

    [Fact(DisplayName = "REQ-FN-196 ALookBeforeARemovalSaysThatItRunsAndCanBeStoppedWithNothingRemoved")]
    public async Task ALongLookCanBeStopped()
    {
        var vPage = Render<TechieRagModelsCard>();
        await OpenAddAsync(vPage);
        vPage.Find("[data-testid=input-model-look]").Input($"{objHub.Address}/tiny/boat");
        await ClickAsync(vPage, "btn-model-look");
        string Boat() => vPage.FindAll("[data-version^='boat--']") is [{ } vRow] ? vRow.GetAttribute("data-version")! : "not one row";
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, $"btn-{Boat()}-get")));
        await ClickAsync(vPage, $"btn-{Boat()}-get");
        Wait(vPage, () => Assert.Equal("Ready", Text(vPage, $"row-{Boat()}-state")));
        await ClickAsync(vPage, $"btn-{Boat()}-details");

        strHeld = "/removal-preview";
        var vAsked = vPage.InvokeAsync(() => vPage.Find($"[data-testid='btn-remove-{Boat()}']").Click());
        Wait(vPage, () => Assert.Contains("can take some minutes", Text(vPage, "card-remove-looking"), StringComparison.Ordinal));
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=btn-remove-stop]").Click());
        await vAsked;
        Wait(vPage, () => Assert.Empty(Named(vPage, "card-remove-looking")));
        Assert.Empty(Named(vPage, "card-remove-preview"));
        Assert.Empty(Named(vPage, "text-models-error"));

        // Stopped is not broken: the next press looks again.
        strHeld = null;
        await ClickAsync(vPage, $"btn-remove-{Boat()}");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-remove-confirm")));
    }

    /// <summary>TEST ONLY: keeps the requests to one address waiting until they are stopped.</summary>
    private sealed class Holder(StudioScreenTests aTests) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            if (aTests.strHeld is { } vHeld && aRequest.RequestUri!.AbsolutePath.EndsWith(vHeld, StringComparison.Ordinal))
            {
                await Task.Delay(Timeout.Infinite, aCancellationToken);
            }

            return await base.SendAsync(aRequest, aCancellationToken);
        }
    }

    [Fact(DisplayName = "REQ-UI-215 SomeoneWhoMayNotChangeModelsIsToldSoAndNothingIsFetched")]
    public async Task OnlyTheOwnerGets()
    {
        objRole = UserRole.Creator;
        var vPage = Render<TechieRagModelsCard>();
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "btn-techierag-picture-get")));
        await ClickAsync(vPage, "btn-techierag-picture-get");
        Wait(vPage, () => Assert.Contains("Only the owner or an operator", Text(vPage, "text-models-error"), StringComparison.Ordinal));
        Assert.Empty(objHub.Requests);
    }

    // ----- Image Studio -----

    [Fact(DisplayName = "REQ-UI-218 ImageStudioMakesWithExactlyTheVersionTryItNamedAndPlaysTheResult")]
    public async Task ImageFromWords()
    {
        var vPainter = await VersionAsync("painter");
        var vPage = await OpenAsync<ImageStudio>($"/image?version={vPainter}");
        Assert.Equal(vPainter, Select(vPage, "local-version").Value);
        Assert.Contains("words", Text(vPage, "local-takes"), StringComparison.Ordinal);
        Words(vPage, "a paper kite");
        vPage.Find("[data-testid=local-seed]").Change("41");
        vPage.Find("[data-testid=local-set-width]").Change("96");
        vPage.Find("[data-testid=local-set-negativeprompt]").Change("rain");
        await ClickAsync(vPage, "btn-local-make");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "local-result")));
        Assert.Contains("96 × 64 · seed 41", Text(vPage, "local-result-facts"), StringComparison.Ordinal);
        var vWork = Assert.Single(objEngine.Works);
        Assert.Equal((vPainter, "a paper kite", 41L, 96, "rain"), (vWork.Version.VersionId, vWork.Prompt, vWork.Seed!.Value, vWork.Settings.Width!.Value, vWork.Settings.NegativePrompt));

        // It is among the page's results too, and can be worked on further.
        Assert.NotEmpty(vPage.FindAll("[data-testid^=btn-reproduce], .restile, .res-item"));
        await ClickAsync(vPage, "btn-local-edit");
        await GiveAsync(vPage, "sourcepicture", "result ");
        Words(vPage, "at night");
        await ClickAsync(vPage, "btn-local-make");
        Wait(vPage, () => Assert.Equal((2, GenerationTaskType.ImageToImage), (objEngine.Works.Count, objEngine.Works[^1].Task)));
        Assert.Single(objEngine.Works[^1].Files(SourcePicture));

        // The plain version has no box for what it does not take.
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "local-result")));
        await vPage.InvokeAsync(async () => await Select(vPage, "local-version").ValueChanged.InvokeAsync(await VersionAsync("plain")));
        Wait(vPage, () => Assert.Empty(Named(vPage, "local-set-negativeprompt")));
        Assert.NotEmpty(Named(vPage, "local-set-width"));
    }

    [Fact(DisplayName = "REQ-FN-199 WorkTheVersionCannotDoNamesWhatIsMissingAndAnotherVersionIsUsedOnlyWhenChosen")]
    public async Task MissingInImageStudio()
    {
        var vPlain = await VersionAsync("plain");
        var vPage = await OpenAsync<ImageStudio>($"/image?version={vPlain}");
        foreach (var vKey in new[] { "edit", "mask", "erase", "background", "enlarge", "3d", "learn" })
        {
            await ClickAsync(vPage, $"btn-local-{vKey}");
            Assert.Contains("nothing was started", Text(vPage, "local-missing"), StringComparison.Ordinal);
            Assert.Contains("needs a version that can do it", Text(vPage, "local-missing"), StringComparison.Ordinal);
            Assert.Equal(vPlain, Select(vPage, "local-version").Value);
        }

        Assert.Empty(objEngine.Works);
        await KeepAsync("image", "a cup", "cup.png", TinyMedia.Png(32, 32));
        vPage = await OpenAsync<ImageStudio>($"/image?version={vPlain}");
        await ClickAsync(vPage, "btn-local-3d");
        await ClickAsync(vPage, "btn-local-use-other");
        Assert.Equal(await VersionAsync("painter"), Select(vPage, "local-version").Value);
        await GiveAsync(vPage, "sourcepicture", "a cup");
        await ClickAsync(vPage, "btn-local-make");
        Wait(vPage, () => Assert.Contains("3D object", Text(vPage, "local-result-facts"), StringComparison.Ordinal));
        Assert.Equal(GenerationTaskType.ImageToThreeD, Assert.Single(objEngine.Works).Task);

        // A version that is gone is said; nothing takes its place.
        var vGone = await OpenAsync<ImageStudio>("/image?version=gone--000000000000");
        Assert.NotEmpty(Named(vGone, "local-gone"));
        Assert.Null(Select(vGone, "local-version").Value);
        Assert.Empty(Named(vGone, "btn-local-make"));
    }

    [Fact(DisplayName = "REQ-FN-197 AMaskABackgroundAnEnlargementAndAnAdapterGoByClicks")]
    public async Task OtherImageWork()
    {
        await KeepAsync("image", "a cup", "cup.png", TinyMedia.Png(32, 32));
        await KeepAsync("image", "a bowl", "bowl.png", TinyMedia.Png(32, 32, 30));
        var vPage = await OpenAsync<ImageStudio>($"/image?version={await VersionAsync("painter")}");
        async Task MakeAsync(string aKey, GenerationTaskType aTask, string aRole, params string[] aNames)
        {
            await ClickAsync(vPage, $"btn-local-{aKey}");
            if (vPage.FindAll($"[data-testid=local-input-{aRole}] .lv-given").Count == 0)
            {
                foreach (var vName in aNames)
                {
                    await GiveAsync(vPage, aRole, vName);
                }
            }

            if (aTask == GenerationTaskType.Inpaint && vPage.FindAll("[data-testid=local-input-mask] .lv-given").Count == 0)
            {
                // A mask is drawn, so it needs no person.
                Upload(vPage, "mask", "mask.png", TinyMedia.Png(32, 32, 255));
            }

            var vBefore = objEngine.Works.Count;
            await ClickAsync(vPage, "btn-local-make");
            Wait(vPage, () => Assert.Contains("Ready", Text(vPage, "local-line"), StringComparison.Ordinal));
            Assert.Equal((vBefore + 1, aTask), (objEngine.Works.Count, objEngine.Works[^1].Task));
        }

        await MakeAsync("mask", GenerationTaskType.Inpaint, "sourcepicture", "a cup");
        Assert.Single(objEngine.Works[^1].Files(Mask));
        await MakeAsync("erase", GenerationTaskType.Inpaint, "sourcepicture", "a cup");
        await MakeAsync("background", GenerationTaskType.BackgroundRemove, "sourcepicture", "a cup");
        await MakeAsync("enlarge", GenerationTaskType.Upscale, "sourcepicture", "a cup");
        await MakeAsync("learn", GenerationTaskType.AdapterTraining, "trainingpicture", "a cup", "a bowl");

        await ClickAsync(vPage, "btn-local-words");
        Words(vPage, "a kite");
        var vAdapter = Select(vPage, "local-adapter").Items.Single(aItem => aItem.Text.Contains("for painter", StringComparison.Ordinal)).Value;
        await vPage.InvokeAsync(() => Select(vPage, "local-adapter").ValueChanged.InvokeAsync(vAdapter));
        vPage.Find("[data-testid=local-adapter-strength-1]").Change("0.8");
        await ClickAsync(vPage, "btn-local-make");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "local-result")));
        Assert.Equal((vAdapter, 0.8), objEngine.Works[^1].Adapters.Single() is var vUsed ? (vUsed.Version.VersionId, vUsed.Strength) : default);
    }

    [Fact(DisplayName = "REQ-NFR-039 AnAddedPhotoNeedsItsPersonsRecordedConsentBeforeAnythingStarts")]
    public async Task AddedPhoto()
    {
        var vPage = await OpenAsync<ImageStudio>($"/image?version={await VersionAsync("painter")}");
        await ClickAsync(vPage, "btn-local-edit");
        Upload(vPage, "sourcepicture", "asha.png", TinyMedia.Png(32, 32));
        Words(vPage, "at night");
        foreach (var vName in new[] { "", "Asha" })
        {
            vPage.Find("[data-testid=local-person]").Change(vName);
            await ClickAsync(vPage, "btn-local-make");
            Wait(vPage, () => Assert.Contains("consent", Text(vPage, "local-error"), StringComparison.Ordinal));
            Assert.Empty(objEngine.Works);
        }

        using var vClient = Services.GetRequiredService<IHttpClientFactory>().CreateClient("TrStudioApi");
        var vKept = await vClient.PostAsJsonAsync(ApiRoutes.Consent, new ConsentRecordRequest { SubjectReference = "Asha", Modality = ConsentModality.Face, EvidenceType = "spoken", EvidenceDetail = "said yes", ConsentGranted = true });
        Assert.True(vKept.IsSuccessStatusCode, await vKept.Content.ReadAsStringAsync());
        await ClickAsync(vPage, "btn-local-make");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "local-result")));
        Assert.Single(objEngine.Works);
    }

    // ----- Video Studio -----

    [Fact(DisplayName = "REQ-FN-197 LtxSaysThatItsFirstPictureIsCloseAndNotEqual")]
    public void FirstPictureIsClose()
    {
        // The LTX engine holds the first picture at a strength of 0.75, so the page must not let the user expect the same picture.
        var vFrames = new StudioModelTask { Task = GenerationTaskType.ImageToVideo, Inputs = [new StudioModelInput(FirstFrame, 0, 1)] };
        Assert.Equal(" The clip starts close to your first picture, not exactly the same.", StudioModelsClient.FirstPictureNote(new StudioModelVersion { ModelId = "ltx-2.5", Tasks = [vFrames] }));
        Assert.Empty(StudioModelsClient.FirstPictureNote(new StudioModelVersion { ModelId = "minimax-h3", Tasks = [vFrames] }));
        Assert.Empty(StudioModelsClient.FirstPictureNote(new StudioModelVersion { ModelId = "ltx-2.5" }));
    }

    [Fact(DisplayName = "REQ-FN-191 VideoStudioWaitsForTheOtherModuleStopsWhileWaitingAndRetriesASilentClipOfTheAskedLength")]
    public async Task VideoQueue()
    {
        var vPage = await OpenAsync<VideoStudio>($"/video?version={await VersionAsync("mover")}");
        Words(vPage, "a slow wave");
        vPage.Find("[data-testid=local-set-seconds]").Change("3");
        vPage.Find("[data-testid=local-set-withsound]").Change(false);

        // Another module (voice or text) has the turn.
        var vOther = await objQueue.EnterAsync(new HeavyModelWork { UserId = "user-b", ModelVersionId = "voice--1", Label = "A voice" });
        await ClickAsync(vPage, "btn-local-make");
        Wait(vPage, () => Assert.Contains("1 before you", Text(vPage, "local-queue"), StringComparison.Ordinal));
        Assert.Empty(objEngine.Works);
        await ClickAsync(vPage, "btn-local-stop");
        Wait(vPage, () => Assert.Contains("Stopped", Text(vPage, "local-line"), StringComparison.Ordinal));
        Assert.Empty(objEngine.Works);
        await vOther.DisposeAsync();

        await ClickAsync(vPage, "btn-local-retry");
        Wait(vPage, () => Assert.Contains("3 seconds · silent", Text(vPage, "local-result-facts"), StringComparison.Ordinal));
        Assert.Equal((3d, false, "a slow wave"), objEngine.Works.Single() is var vWork ? (vWork.Settings.Seconds, vWork.Settings.WithSound, vWork.Prompt) : default);
        Assert.True(vPage.FindComponents<AssetMedia>().First(aMedia => aMedia.Instance.Kind == "video").Instance.Playable);
        Assert.Contains("clip01", vPage.Find(".vid-clip.is-sel").TextContent, StringComparison.Ordinal);

        // A failure is said in one line, and Try again works.
        objEngine.Fails = "the native part broke";
        await ClickAsync(vPage, "btn-local-make");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "local-error")));
        Assert.DoesNotContain("the native part broke", Text(vPage, "local-error"), StringComparison.Ordinal);
        objEngine.Fails = null;
        await ClickAsync(vPage, "btn-local-retry");
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "local-result")));
        Assert.Equal(1, objEngine.MostAtOnce);
    }

    [Fact(DisplayName = "REQ-FN-197 LongerMovementTalkingEnlargingAndMusicGoByClicksAndAreRefusedInOneLineWithoutAVersion")]
    public async Task OtherVideoWork()
    {
        await KeepAsync("image", "a cup", "cup.png", TinyMedia.Png(32, 32));
        await KeepAsync("video", "a dance", "dance.mp4", TinyMedia.Mp4(64, 64, 2, true));
        await KeepAsync("audio", "a spoken line", "line.wav", TinyMedia.Wav(3));
        var vTalker = await VersionAsync("talker");
        var vPage = await OpenAsync<VideoStudio>($"/video?version={vTalker}");
        Assert.Contains("No exact first picture", Text(vPage, "local-takes"), StringComparison.Ordinal);
        foreach (var vKey in new[] { "words", "frame", "longer", "motion", "talk", "enlarge", "music", "learn", "voices" })
        {
            await ClickAsync(vPage, $"btn-local-{vKey}");
            Assert.Contains("nothing was started", Text(vPage, "local-missing"), StringComparison.Ordinal);
            Assert.Equal(vTalker, Select(vPage, "local-version").Value);
        }

        Assert.Empty(objEngine.Works);
        await vPage.InvokeAsync(async () => await Select(vPage, "local-version").ValueChanged.InvokeAsync(await VersionAsync("mover")));
        async Task MakeAsync(string aKey, GenerationTaskType aTask, params (string Role, string Name)[] aFiles)
        {
            await ClickAsync(vPage, $"btn-local-{aKey}");
            foreach (var (vRole, vName) in aFiles.Where(aFile => vPage.FindAll($"[data-testid=local-input-{aFile.Role}] .lv-given").Count == 0).ToList())
            {
                await GiveAsync(vPage, vRole, vName);
            }

            if (Named(vPage, "local-prompt").Count > 0)
            {
                Words(vPage, "the sea");
            }

            var vBefore = objEngine.Works.Count;
            await ClickAsync(vPage, "btn-local-make");
            Wait(vPage, () => Assert.NotEmpty(Named(vPage, "local-result")));
            Assert.Equal((vBefore + 1, aTask), (objEngine.Works.Count, objEngine.Works[^1].Task));
            Assert.All(aFiles, aFile => Assert.Contains(objEngine.Works[^1].Inputs, aInput => aInput.Role.ToString().Equals(aFile.Role, StringComparison.OrdinalIgnoreCase)));
        }

        await MakeAsync("frame", GenerationTaskType.ImageToVideo, ("firstframe", "a cup"));
        await MakeAsync("longer", GenerationTaskType.TextToVideo, ("sourceclip", "clip01"));
        await MakeAsync("motion", GenerationTaskType.ImageToVideo, ("reference", "a cup"), ("motionclip", "clip01"));
        await MakeAsync("talk", GenerationTaskType.LipSync, ("reference", "a cup"), ("soundtrack", "a spoken line"));
        await MakeAsync("enlarge", GenerationTaskType.Upscale, ("sourceclip", "clip01"));
        await MakeAsync("music", GenerationTaskType.TextToMusic);
        Assert.Contains(vPage.FindComponents<AssetMedia>(), aMedia => aMedia.Instance.Kind == "audio");
    }

    // ----- Gallery -----

    [Fact(DisplayName = "REQ-FN-199 A3DObjectAndMusicOpenInTheGalleryAndGoBackToTheirStudio")]
    public async Task GalleryShowsThem()
    {
        await KeepAsync("image", "a cup", "cup.png", TinyMedia.Png(32, 32));
        var vImages = await OpenAsync<ImageStudio>($"/image?version={await VersionAsync("painter")}");
        await ClickAsync(vImages, "btn-local-3d");
        await GiveAsync(vImages, "sourcepicture", "a cup");
        await ClickAsync(vImages, "btn-local-make");
        Wait(vImages, () => Assert.NotEmpty(Named(vImages, "local-result")));
        var vClips = await OpenAsync<VideoStudio>($"/video?version={await VersionAsync("mover")}");
        await ClickAsync(vClips, "btn-local-music");
        Words(vClips, "a calm piano");
        await ClickAsync(vClips, "btn-local-make");
        Wait(vClips, () => Assert.NotEmpty(Named(vClips, "local-result")));

        var vSheets = Render<TrBlazeUI.Primitives.Services.PortalHost>();
        var vGallery = Render<Gallery>();
        Wait(vGallery, () => Assert.NotEmpty(vGallery.FindAll("[data-testid=thumb-3d]")));
        Assert.Contains("3D objects", Select(vGallery, "field-2").Items.Select(aItem => aItem.Text));
        Assert.DoesNotContain(vGallery.FindComponents<AssetMedia>(), aMedia => aMedia.Instance.Kind == "model3d");
        await vGallery.InvokeAsync(() => Select(vGallery, "field-2").ValueChanged.InvokeAsync("model3d"));
        Wait(vGallery, () => Assert.Single(vGallery.FindAll(".asset")));
        vGallery.Find("[data-testid=thumb-3d]").Click();
        Wait(vSheets, () => Assert.Contains("Show in Finder", vSheets.Find("[data-testid=detail-3d]").TextContent, StringComparison.Ordinal));
        await ClickAsync(vGallery, "btn-reuse-as-input");
        Assert.EndsWith($"/image?version={await VersionAsync("painter")}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        await vGallery.InvokeAsync(() => Select(vGallery, "field-2").ValueChanged.InvokeAsync("audio"));
        Wait(vGallery, () => Assert.Single(vGallery.FindAll(".asset")));
        await ClickAsync(vGallery, "btn-reuse-as-input");
        Assert.EndsWith($"/video?version={await VersionAsync("mover")}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    // ----- Helpers -----

    [Theory(DisplayName = "REQ-UI-221 the picture of a chat is given to the version that takes one, a photo still asks who is in it, and nothing starts")]
    [InlineData(true, "painter", "sourcepicture", "Edit with words")]
    [InlineData(false, "mover", "firstframe", "Start from a picture")]
    public async Task APictureOfAChatIsGiven(bool aPicture, string aModel, string aRole, string aWork)
    {
        foreach (var vPhoto in new[] { false, true })
        {
            var vKept = await KeepAsync("image", "a cup", $"cup-{vPhoto}.png", TinyMedia.Png(32, 32), vPhoto ? "frame-upload:image" : null);
            var vAddress = $"prompt=A%20red%20kite&picture={vKept}";
            if (aPicture)
            {
                GivenIn(await OpenAsync<ImageStudio>("/image?" + vAddress), vPhoto);
            }
            else
            {
                GivenIn(await OpenAsync<VideoStudio>("/video?" + vAddress), vPhoto);
            }
        }

        Assert.Empty(objEngine.Works);

        void GivenIn<T>(IRenderedComponent<T> aPage, bool aPhoto) where T : class, IComponent
        {
            Wait(aPage, () => Assert.Contains("the picture from the chat", Text(aPage, $"local-input-{aRole}"), StringComparison.Ordinal));
            Assert.Equal("The picture from the chat is given here. Nothing was started.", Text(aPage, "local-chat-picture"));
            Assert.Equal("A red kite", aPage.Find("[data-testid=local-prompt] textarea").GetAttribute("value"));
            Assert.Contains(aWork, aPage.FindAll("[data-testid=card-local-version] button[aria-pressed=true]").Select(aButton => aButton.TextContent.Trim()));
            Assert.Contains(aModel, aPage.Find("[data-testid=card-local-version]").TextContent, StringComparison.Ordinal);
            Assert.Equal(aPhoto, aPage.FindAll("[data-testid=local-person]").Count > 0);
        }
    }

    [Fact(DisplayName = "REQ-UI-221 a version that takes no picture keeps its own work, and the card says where the chat's picture can be used")]
    public async Task APictureOfAChatThatIsNotTaken()
    {
        var vKept = await KeepAsync("image", "a cup", "cup.png", TinyMedia.Png(32, 32));
        var vPage = await OpenAsync<ImageStudio>($"/image?version={await VersionAsync("plain")}&picture={vKept}");
        Assert.Equal("The picture from the chat is not used here. To use it, press Edit with words and choose it there.", Text(vPage, "local-chat-picture"));
        Assert.Empty(vPage.FindAll(".lv-given"));
        Assert.Empty(objEngine.Works);
    }

    /// <summary>Opens Add a model, where an address is typed.</summary>
    private static async Task OpenAddAsync(IRenderedComponent<TechieRagModelsCard> aPage)
    {
        Wait(aPage, () => Assert.NotEmpty(Named(aPage, "btn-add-model")));
        await ClickAsync(aPage, "btn-add-model");
        Wait(aPage, () => Assert.NotEmpty(Named(aPage, "input-model-look")));
    }

    private async Task<string> VersionAsync(string aModel) => (await objHost.Services.GetRequiredService<IStudioModelLibrary>().GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == aModel).VersionId;

    /// <summary>Something TrStudio made before, in the library of the user.</summary>
    private async Task<Guid> KeepAsync(string aKind, string aWords, string aName, byte[] aBytes, string? aModel = null)
    {
        var vId = Guid.NewGuid();
        var vPath = Path.Combine(Directory.CreateDirectory(Path.Combine(strFolder, "kept")).FullName, aName);
        File.WriteAllBytes(vPath, aBytes);
        await objHost.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
        {
            AssetId = vId, JobId = Guid.NewGuid(), UserId = "user-a", Kind = aKind, StoragePath = vPath, ModelId = aModel ?? (aKind == "audio" ? "kokoro" : "made-here"), ParamsJson = System.Text.Json.JsonSerializer.Serialize(new { prompt = aWords }), CreatedUtc = DateTime.UtcNow,
        });
        return vId;
    }

    /// <summary>Chooses something already in the library or on the page for an input.</summary>
    private static async Task GiveAsync<T>(IRenderedComponent<T> aPage, string aRole, string aName) where T : class, IComponent
    {
        var vPick = Select(aPage, $"local-pick-{aRole}");
        await aPage.InvokeAsync(() => vPick.ValueChanged.InvokeAsync(vPick.Items.First(aItem => aItem.Text.Contains(aName, StringComparison.Ordinal)).Value));
    }

    private async Task<IRenderedComponent<T>> OpenAsync<T>(string aAddress) where T : class, IComponent
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(aAddress);
        var vPage = Render<T>();
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "card-local-version")));
        var vCard = vPage.FindComponent<LocalVersionCard>();
        await vPage.InvokeAsync(() => vCard.Instance.PollMilliseconds = 25);
        return vPage;
    }

    /// <summary>Waits for a check; when it never comes true, the failure shows what the check said and what the cards show.</summary>
    private static void Wait<T>(IRenderedComponent<T> aPage, Action aCheck) where T : class, IComponent
    {
        try
        {
            aPage.WaitForAssertion(aCheck, cLimit);
        }
        catch (Bunit.Extensions.WaitForHelpers.WaitForFailedException vLate)
        {
            var vShown = string.Join(" | ", aPage.FindAll("[data-testid=card-local-version], [data-testid=card-techierag-models]").Select(aCard => System.Text.RegularExpressions.Regex.Replace(aCard.TextContent, "\\s+", " ")));
            Assert.Fail($"{vLate.InnerException?.Message} SHOWN: {vShown}");
        }
    }

    private static IReadOnlyList<AngleSharp.Dom.IElement> Named<T>(IRenderedComponent<T> aPage, string aId) where T : class, IComponent => aPage.FindAll($"[data-testid='{aId}']");

    private static string Text<T>(IRenderedComponent<T> aPage, string aId) where T : class, IComponent => aPage.Find($"[data-testid='{aId}']").TextContent.Trim();

    private static Task ClickAsync<T>(IRenderedComponent<T> aPage, string aId) where T : class, IComponent
    {
        aPage.WaitForAssertion(() => Assert.False(aPage.Find($"[data-testid='{aId}']").HasAttribute("disabled")), cLimit);
        return aPage.InvokeAsync(() => aPage.Find($"[data-testid='{aId}']").Click());
    }

    private static StudioSelect Select<T>(IRenderedComponent<T> aPage, string aId) where T : class, IComponent => aPage.FindComponents<StudioSelect>().Single(aSelect => aSelect.Instance.TestId == aId).Instance;

    private static void Words<T>(IRenderedComponent<T> aPage, string aText) where T : class, IComponent => aPage.Find("[data-testid=local-prompt] textarea").Input(aText);

    private static void Upload<T>(IRenderedComponent<T> aPage, string aRole, string aName, byte[] aBytes) where T : class, IComponent
    {
        var vBefore = aPage.FindAll($"[data-testid=local-input-{aRole}] .lv-given").Count;
        var vCard = aPage.FindComponent<LocalVersionCard>();
        var vPlace = vCard.FindAll("[data-testid^=local-input-]").Where(aBox => aBox.QuerySelector("input[type=file]") is not null).ToList().FindIndex(aBox => aBox.GetAttribute("data-testid") == $"local-input-{aRole}");
        vCard.FindComponents<InputFile>()[vPlace].UploadFiles(InputFileContent.CreateFromBinary(aBytes, aName));
        aPage.WaitForAssertion(() => Assert.Equal(vBefore + 1, aPage.FindAll($"[data-testid=local-input-{aRole}] .lv-given").Count), cLimit);
    }

    private sealed class Given : ILocalModelContributor
    {
        public IReadOnlyList<LocalModelDefinition> GetDefinitions() =>
        [
            Model("plain", StudioModelKind.Picture), Model("painter", StudioModelKind.Picture), Model("talker", StudioModelKind.Video), Model("mover", StudioModelKind.Video),
        ];

        private static LocalModelDefinition Model(string aModel, StudioModelKind aKind) => new()
        {
            ModelId = aModel, ModelName = aModel, VersionName = "Tiny", Kind = aKind, Engine = "tiny-engine", Format = "gguf", Folder = aModel, Files = [new LocalModelFile { FileName = "w.gguf", SizeBytes = 400 }],
        };
    }
}
