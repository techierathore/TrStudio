using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.StudioContracts;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>TEST ONLY: a text engine that loads nothing and says what the test wrote.</summary>
internal sealed class FakeLocalEngine : ILocalTextEngine
{
    public IReadOnlyList<string> Says { get; set; } = ["From ", "this app"];

    public StudioError? LoadFails { get; set; }

    public LocalTextFacts Facts { get; set; } = new(4096, false);

    public List<(string VersionId, LocalTextFiles Files)> Loads { get; } = [];

    public List<ChatAsk> Asked { get; } = [];

    /// <summary>What happens on this Mac while the model is loaded.</summary>
    public Func<Task>? WhileItLoads { get; set; }

    public string? LoadedVersionId { get; private set; }

    public LocalTextFacts Read(LocalTextFiles aFiles) => Facts;

    public async Task LoadAsync(string aVersionId, LocalTextFiles aFiles, CancellationToken aCancellationToken)
    {
        Loads.Add((aVersionId, aFiles));
        await (WhileItLoads?.Invoke() ?? Task.CompletedTask);
        if (LoadFails is { } vError)
        {
            throw new StudioContractException(vError);
        }

        LoadedVersionId = aVersionId;
    }

    public async IAsyncEnumerable<ChatPiece> AnswerAsync(ChatAsk aAsk, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        Asked.Add(aAsk);
        foreach (var vPiece in Says)
        {
            await Task.Yield();
            aCancellationToken.ThrowIfCancellationRequested();
            yield return new ChatPiece(ChatPieceKind.Text, vPiece);
        }
    }

    public Task LetGoAsync(CancellationToken aCancellationToken)
    {
        LoadedVersionId = null;
        return Task.CompletedTask;
    }
}

/// <summary>TEST ONLY: copy 2's stand-in library, whose versions the test can change while a question waits.</summary>
internal sealed class ChangingLibrary(params StudioModelVersion[] aVersions) : IStudioModelLibrary
{
    private readonly StandInModelLibrary objInner = new(aVersions);

    public Dictionary<string, StudioModelVersion> Changed { get; } = [];

    public async Task<StudioModelCatalogue> GetCatalogueAsync(StudioModelKind? aKind = null, CancellationToken aCancellationToken = default)
    {
        var vAll = await objInner.GetCatalogueAsync(aKind, aCancellationToken);
        return vAll with { Versions = vAll.Versions.Select(aOne => Changed.GetValueOrDefault(aOne.VersionId, aOne)).ToArray() };
    }

    public async Task<StudioModelVersion> GetVersionAsync(string aVersionId, CancellationToken aCancellationToken = default) =>
        Changed.TryGetValue(aVersionId, out var vNow) ? vNow : await objInner.GetVersionAsync(aVersionId, aCancellationToken);

    public Task<StudioModelInspection> InspectAsync(StudioModelInspectRequest aRequest, string aUserId, CancellationToken aCancellationToken = default) => objInner.InspectAsync(aRequest, aUserId, aCancellationToken);

    public Task<StudioModelTransfer> StartGetAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default) => objInner.StartGetAsync(aVersionId, aUserId, aCancellationToken);

    public Task<StudioModelTransfer> ResumeGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default) => objInner.ResumeGetAsync(aTransferId, aUserId, aCancellationToken);

    public Task<StudioModelTransfer> CancelGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default) => objInner.CancelGetAsync(aTransferId, aUserId, aCancellationToken);

    public Task<IReadOnlyList<StudioModelTransfer>> GetTransfersAsync(CancellationToken aCancellationToken = default) => objInner.GetTransfersAsync(aCancellationToken);

    public Task<StudioModelRemovalPreview> PreviewRemovalAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default) => objInner.PreviewRemovalAsync(aVersionId, aUserId, aCancellationToken);

    public Task<StudioModelRemoval> ConfirmRemovalAsync(Guid aPreviewId, string aUserId, CancellationToken aCancellationToken = default) => objInner.ConfirmRemovalAsync(aPreviewId, aUserId, aCancellationToken);

    public Task<StudioModelVersion> UndoRemovalAsync(Guid aRemovalId, string aUserId, CancellationToken aCancellationToken = default) => objInner.UndoRemovalAsync(aRemovalId, aUserId, aCancellationToken);
}

/// <summary>TEST ONLY: Chat over a disposable folder, with a loopback LM Studio, stand-ins for copy 2 and an engine that loads nothing.</summary>
internal sealed class ChatKit : IAsyncDisposable
{
    public const string User = StandIn.User;
    public static readonly Guid Project = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private ServiceProvider objServices;

    public ChatKit(string? aFolder = null, string? aLmAddress = null, Action<IServiceCollection>? aMore = null, params StudioModelVersion[] aVersions)
    {
        Folder = aFolder ?? Path.Combine(TestTemp.Root, "chat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        Lm = new FakeLmStudio();
        LmAddress = aLmAddress ?? Lm.Address;
        OnnxVersion = Version("onnx", "genai_config.json", "model.onnx");
        GgufVersion = Version("gguf", "text.gguf");
        Library = new ChangingLibrary(aVersions.Length > 0 ? aVersions : [OnnxVersion, GgufVersion]);
        Prompt.CompleteAsync(null!, null!).ReturnsForAnyArgs(new PromptChatCompletionResult { Content = "From the connected one", Mode = "live", InputTokens = 5, OutputTokens = 4 });
        Registry.ListAsync(true).ReturnsForAnyArgs([Row]);
        Registry.GetAsync(Row.Id).ReturnsForAnyArgs(Row);
        Keys.RetrieveAsync(Row.Id).ReturnsForAnyArgs("test-key-not-a-real-one");
        Projects.GetAsync(Project, User).Returns(new Project { ProjectId = Project, UserId = User, Name = "Test project" });
        Assets.ListAsync(null!, null!).ReturnsForAnyArgs(new PagedResult<GeneratedAsset>());
        More = aMore;
        objServices = Build();
    }

    public string Folder { get; }

    public FakeLmStudio Lm { get; }

    public string LmAddress { get; set; }

    public FakeLocalEngine Engine { get; } = new();

    public ChangingLibrary Library { get; }

    public StandInHeavyModelQueue Queue { get; } = new();

    public IPromptChatService Prompt { get; } = Substitute.For<IPromptChatService>();

    public IRegistryRepository Registry { get; } = Substitute.For<IRegistryRepository>();

    public IKeyStore Keys { get; } = Substitute.For<IKeyStore>();

    public IProjectRepository Projects { get; } = Substitute.For<IProjectRepository>();

    public IAssetRepository Assets { get; } = Substitute.For<IAssetRepository>();

    public StudioModelVersion OnnxVersion { get; }

    public StudioModelVersion GgufVersion { get; }

    public RegistryModel Row { get; } = new()
    {
        Id = "far-text", DisplayName = "Far Text", Task = GenerationTaskType.TextChat, IsEnabled = true, Endpoint = "https://text.example.test/v1", ChatModel = "far-1",
    };

    public Action<IServiceCollection>? More { get; }

    public IServiceProvider Services => objServices;

    public IChatStudio Chat => objServices.GetRequiredService<IChatStudio>();

    public static StudioChatModelChoice LmStudio { get; } = new() { Provider = StudioChatProvider.LmStudio, ModelId = "lm-text", Revision = "q4", Format = "gguf" };

    public StudioChatModelChoice ThisApp => Choice(OnnxVersion);

    public static StudioChatModelChoice Connected { get; } = new() { Provider = StudioChatProvider.Connected, ModelId = "far-text" };

    public static StudioChatModelChoice Choice(StudioModelVersion aVersion) =>
        new() { Provider = StudioChatProvider.ThisApp, ModelId = aVersion.VersionId, Revision = aVersion.SourceRevision, Format = aVersion.Format };

    /// <summary>The program closed and opened again on the same folder.</summary>
    public async Task ReopenAsync()
    {
        await objServices.DisposeAsync();
        SqliteConnection.ClearAllPools();
        objServices = Build();
    }

    public Task<StudioChatSession> OpenAsync(StudioChatModelChoice? aModel = null, Guid? aProject = null, string aUser = User, string? aInstructions = null) =>
        Chat.CreateSessionAsync(new StudioChatSessionRequest { Model = aModel ?? LmStudio, ProjectId = aProject, Instructions = aInstructions }, aUser);

    public async Task<List<StudioChatEvent>> SendAsync(Guid aSession, string aText, Action<StudioChatSendRequest>? aMore = null, string aUser = User)
    {
        var vRequest = new StudioChatSendRequest { Text = aText };
        aMore?.Invoke(vRequest);
        return await ToListAsync(Chat.SendAsync(aSession, vRequest, aUser));
    }

    public static async Task<List<StudioChatEvent>> ToListAsync(IAsyncEnumerable<StudioChatEvent> aEvents)
    {
        using var vLimit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var vAll = new List<StudioChatEvent>();
        await foreach (var vEvent in aEvents.WithCancellation(vLimit.Token))
        {
            vAll.Add(vEvent);
        }

        Assert.Equal(Enumerable.Range(1, vAll.Count).Select(aNumber => (long)aNumber), vAll.Select(aEvent => aEvent.Sequence));
        Assert.Equal(StudioChatEventKind.Starting, vAll[0].Kind);
        Assert.True(vAll[^1].IsLast);
        Assert.Single(vAll, aEvent => aEvent.IsLast);
        return vAll;
    }

    public static string TextOf(IEnumerable<StudioChatEvent> aEvents) => string.Concat(aEvents.Where(aEvent => aEvent.Kind == StudioChatEventKind.Text).Select(aEvent => aEvent.Text));

    /// <summary>The first lines of a GGUF file: what they say about the model, and no model behind them.</summary>
    public static byte[] Gguf(int aContext = 2048, string aType = "model")
    {
        using var vAll = new MemoryStream();
        using var vOut = new BinaryWriter(vAll);
        vOut.Write("GGUF"u8);
        vOut.Write(3u);
        vOut.Write(0ul);
        vOut.Write(4ul);
        Text("general.architecture");
        vOut.Write(8u);
        Text("llama");
        Text("general.type");
        vOut.Write(8u);
        Text(aType);
        Text("llama.context_length");
        vOut.Write(4u);
        vOut.Write(aContext);
        Text("tokenizer.ggml.model");
        vOut.Write(8u);
        Text("llama");
        return vAll.ToArray();

        void Text(string aText)
        {
            vOut.Write((ulong)aText.Length);
            vOut.Write(System.Text.Encoding.ASCII.GetBytes(aText));
        }
    }

    /// <summary>A text version whose parts are tiny files the test made; no model is in them.</summary>
    private StudioModelVersion Version(string aFormat, params string[] aFiles)
    {
        var vFolder = Path.Combine(Folder, "models", aFormat);
        Directory.CreateDirectory(vFolder);
        var vParts = aFiles.Select(aFile =>
        {
            var vPath = Path.Combine(vFolder, aFile);
            var vBytes = aFormat == "gguf" ? Gguf() : "{}"u8.ToArray();
            File.WriteAllBytes(vPath, vBytes);
            return new StudioModelPart { PartId = aFormat + "-" + aFile, Role = "weights", FileName = aFile, SourceRevision = "r1", SizeBytes = vBytes.Length, BytesHere = vBytes.Length, Sha256 = new string('b', 64), LocalPath = vPath };
        }).ToArray();
        return new StudioModelVersion
        {
            VersionId = StudioModelVersionId.Create("text-" + aFormat, "techierag", aFormat, vParts), ModelId = "text-" + aFormat, ModelName = "Small text " + aFormat, VersionName = "r1",
            Kind = StudioModelKind.Text, Engine = "techierag", Format = aFormat, SourceRevision = "r1", Parts = vParts, SizeBytes = 4, BytesLeft = 0,
            Readiness = StudioModelReadiness.Verified, Keeper = StudioModelKeeper.TrStudio, MemoryFit = new StudioMemoryFit(StudioFit.Fits, 100, 1000, "Fits."),
        };
    }

    private ServiceProvider Build()
    {
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [LocalStoreOptions.DataFolderKey] = Folder,
            ["Chat:LmStudio"] = LmAddress,
        }).Build();
        var vServices = new ServiceCollection();
        vServices.AddLogging();
        vServices.AddSingleton<IConfiguration>(vSettings);
        vServices.AddSingleton<IStudioModelLibrary>(Library);
        vServices.AddSingleton<IHeavyModelQueue>(Queue);
        vServices.AddSingleton<ILocalTextEngine>(Engine);
        vServices.AddSingleton(Prompt);
        vServices.AddSingleton(Registry);
        vServices.AddSingleton(Keys);
        vServices.AddSingleton(Projects);
        vServices.AddSingleton(Assets);
        More?.Invoke(vServices);
        vServices.AddStudioChatModule();
        return vServices.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await objServices.DisposeAsync();
        await Lm.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Folder, true);
        }
        catch (IOException)
        {
            // A temporary folder left behind is harmless.
        }
    }
}
