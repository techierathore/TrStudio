using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.StudioContracts;

/// <summary>
/// The local studio's contract (BRD-374): one freeze check over every name and signature, one check that it travels as JSON the way the
/// app's own route host sends it, and one example for each interface, on the stand-ins of StudioStandIns.cs.
/// </summary>
public class StudioContractTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly Dictionary<Type, string> Short = new()
    {
        [typeof(string)] = "string", [typeof(bool)] = "bool", [typeof(int)] = "int", [typeof(long)] = "long", [typeof(double)] = "double", [typeof(byte)] = "byte",
    };

    private static readonly Type[] Interfaces =
        [typeof(IStudioModelLibrary), typeof(IStudioGenerationService), typeof(IHeavyModelQueue), typeof(IHeavyModelTurn), typeof(IHeavyModelHolder), typeof(IStudioVoiceService), typeof(IStudioChatService)];

    /// <summary>No name or signature changed since version 1.0.0 was published to the copies.</summary>
    [Fact]
    public void TheSignaturesAreTheFrozenOnes()
    {
        var vFile = Path.Combine(Here(), "StudioContract.signatures.txt");
        var vNow = Signatures();
        Assert.True(File.Exists(vFile), "The frozen signatures are missing.");
        Assert.Equal(File.ReadAllText(vFile).ReplaceLineEndings("\n"), vNow);
    }

    /// <summary>Requests, results and events keep their values as JSON, and every enum goes by its name.</summary>
    [Fact]
    public void ItTravelsAsJson()
    {
        var vRequest = new StudioGenerationRequest
        {
            Task = GenerationTaskType.ImageToVideo, ModelVersionId = "standin--0", Prompt = "a kite", Seed = 7, Settings = new() { Seconds = 5, WithSound = false, Extra = { ["shift"] = "3" } },
            References = [new() { AssetId = Guid.NewGuid(), Role = StudioReferenceRole.FirstFrame }, new() { AssetId = Guid.NewGuid(), Role = StudioReferenceRole.LastFrame }],
        };
        var vText = JsonSerializer.Serialize(vRequest, Web);
        Assert.Contains("\"task\":\"ImageToVideo\"", vText);
        Assert.Contains("\"role\":\"FirstFrame\"", vText);
        var vBack = JsonSerializer.Deserialize<StudioGenerationRequest>(vText, Web)!;
        Assert.Equal(vText, JsonSerializer.Serialize(vBack, Web));
        Assert.Equal(vRequest.References.Select(aReference => aReference.AssetId), vBack.References.Select(aReference => aReference.AssetId));

        var vPage = new StudioEventPage<StudioSpeakEvent>([new() { Sequence = 1, Kind = StudioSpeakEventKind.Audio, Audio = [1, 2, 3], SampleRate = 24000 }], 1, false);
        var vPageBack = JsonSerializer.Deserialize<StudioEventPage<StudioSpeakEvent>>(JsonSerializer.Serialize(vPage, Web), Web)!;
        Assert.Equal([1, 2, 3], vPageBack.Events[0].Audio!);

        var vVersion = StandIn.PictureVersion();
        Assert.Equal(JsonSerializer.Serialize(vVersion, Web), JsonSerializer.Serialize(JsonSerializer.Deserialize<StudioModelVersion>(JsonSerializer.Serialize(vVersion, Web), Web), Web));
        Assert.Null(JsonSerializer.Deserialize<StudioMeasurements>("{}", Web)!.PeakMemoryBytes);
    }

    /// <summary>A version's id depends on its files alone: not on their order, folder or what is downloaded, and other bytes give another id.</summary>
    [Fact]
    public void AVersionIdNeverMeansOtherFiles()
    {
        StudioModelPart vA = new() { Role = "transformer", FileName = "a.gguf", SizeBytes = 5, SourceRevision = "r1", Sha256 = new string('a', 64) };
        StudioModelPart vB = new() { Role = "text-encoder", FileName = "b.gguf", SizeBytes = 6, SourceRevision = "r1", Sha256 = new string('b', 64) };
        var vId = StudioModelVersionId.Create("ltx-2.5", "sd", "gguf", [vA, vB]);
        Assert.Matches("^ltx-2\\.5--[0-9a-f]{12}$", vId);
        Assert.Equal(vId, StudioModelVersionId.Create("ltx-2.5", "sd", "gguf", [vB with { LocalPath = "/elsewhere", BytesHere = 6 }, vA]));
        Assert.NotEqual(vId, StudioModelVersionId.Create("ltx-2.5", "sd", "gguf", [vA, vB with { Sha256 = new string('c', 64) }]));
        Assert.NotEqual(vId, StudioModelVersionId.Create("ltx-2.5", "sd", "gguf", [vA with { SourceRevision = "r2" }, vB]));
        Assert.Throws<ArgumentException>(() => StudioModelVersionId.Create("LTX 2.5", "sd", "gguf", [vA]));
    }

    /// <summary>Example, IStudioModelLibrary: list, get, cancel, resume; look at a removal, confirm it, undo it.</summary>
    [Fact]
    public async Task ExampleModels()
    {
        var vVersion = StandIn.PictureVersion(StudioModelReadiness.Available);
        var vStandIn = new StandInModelLibrary(vVersion);
        IStudioModelLibrary vLibrary = vStandIn;
        Assert.Equal(100, Assert.Single((await vLibrary.GetCatalogueAsync(StudioModelKind.Picture)).Versions).BytesLeft);

        var vGet = await vLibrary.StartGetAsync(vVersion.VersionId, StandIn.User);
        Assert.Equal(vGet.TransferId, (await vLibrary.StartGetAsync(vVersion.VersionId, StandIn.User)).TransferId);
        vStandIn.Bytes(vGet.TransferId, 40);
        Assert.Equal(StudioTransferState.Cancelled, (await vLibrary.CancelGetAsync(vGet.TransferId, StandIn.User)).State);
        var vAgain = await vLibrary.ResumeGetAsync(vGet.TransferId, StandIn.User);
        Assert.Equal((40, 60L, 0), (vAgain.BytesHere, vAgain.BytesLeft, vAgain.BytesFetched));

        vStandIn.Change(StandIn.PictureVersion());
        var vPreview = await vLibrary.PreviewRemovalAsync(vVersion.VersionId, StandIn.User);
        Assert.Equal(100, vPreview.BytesFreed);
        var vRemoval = await vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, StandIn.User);
        Assert.Empty((await vLibrary.GetCatalogueAsync()).Versions);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.UndoRemovalAsync(vRemoval.RemovalId, StandIn.User)).Readiness);

        var vOld = await vLibrary.PreviewRemovalAsync(vVersion.VersionId, StandIn.User);
        vStandIn.Change(StandIn.PictureVersion() with { ReadinessLine = "changed" });
        Assert.Equal(StudioErrorCode.PreviewExpired, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.ConfirmRemovalAsync(vOld.PreviewId, StandIn.User))).Error.Code);
    }

    /// <summary>Example, IStudioGenerationService: check, start, follow to the end; no result without one, and nobody else sees the job.</summary>
    [Fact]
    public async Task ExampleGeneration()
    {
        var vVersion = StandIn.PictureVersion();
        var vStandIn = new StandInGeneration(new StandInModelLibrary(vVersion), new StandInHeavyModelQueue());
        IStudioGenerationService vService = vStandIn;
        var vRequest = new StudioGenerationRequest { Task = GenerationTaskType.TextToImage, ModelVersionId = vVersion.VersionId, Prompt = "a kite", Seed = 7 };
        Assert.True((await vService.CheckAsync(vRequest, StandIn.User)).CanRun);
        Assert.False((await vService.CheckAsync(vRequest with { Task = GenerationTaskType.ImageToImage }, StandIn.User)).CanRun);

        var vFailed = (await ToListAsync(vService.WatchAsync((await vService.StartAsync(vRequest, StandIn.User)).JobId, StandIn.User)))[^1];
        Assert.Equal((JobState.Failed, StudioErrorCode.NotAvailable, 0), (vFailed.Job.State, vFailed.Job.Error!.Code, vFailed.Job.Results.Count));

        vStandIn.Results = [new StudioResultAsset { AssetId = Guid.NewGuid(), Kind = "image", Width = 512, Height = 512 }];
        var vSecond = vRequest with { RequestId = Guid.NewGuid() };
        var vJob = await vService.StartAsync(vSecond, StandIn.User);
        Assert.Equal(vJob.JobId, (await vService.StartAsync(vSecond, StandIn.User)).JobId);
        var vEvents = await ToListAsync(vService.WatchAsync(vJob.JobId, StandIn.User));
        Assert.Equal([JobState.Queued, JobState.Running, JobState.Succeeded], vEvents.Select(aEvent => aEvent.Job.State));
        Assert.Equal([1L, 2L, 3L], vEvents.Select(aEvent => aEvent.Sequence));
        Assert.Null(vEvents[^1].Job.Measurements.PeakMemoryBytes);
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => vService.GetAsync(vJob.JobId, "somebody-else"))).Error.Code);

        vStandIn.Hold = new TaskCompletionSource();
        var vLong = await vService.StartAsync(vRequest with { RequestId = Guid.NewGuid() }, StandIn.User);
        Assert.Equal((JobState.Cancelled, 0), await vService.CancelAsync(vLong.JobId, StandIn.User) is var vStopped ? (vStopped.State, vStopped.Results.Count) : default);
    }

    /// <summary>Example, IHeavyModelQueue: one turn at a time, a cancelled wait leaves, and a loaded chat model lets go first.</summary>
    [Fact]
    public async Task ExampleHeavyModelQueue()
    {
        IHeavyModelQueue vQueue = new StandInHeavyModelQueue(aUsableBytes: 100);
        var vHolder = new Holder { LoadedVersionId = "chat-model", LoadedBytes = 60 };
        using var vName = vQueue.AddHolder(vHolder);
        await (await vQueue.EnterAsync(new HeavyModelWork { UserId = StandIn.User, ModelVersionId = "small-voice", NeededBytes = 10 })).DisposeAsync();
        Assert.Equal("chat-model", vHolder.LoadedVersionId);
        var vFirst = await vQueue.EnterAsync(new HeavyModelWork { UserId = StandIn.User, ModelVersionId = "video-model", Label = "Shot 1" });
        Assert.Null(vHolder.LoadedVersionId);

        using var vStop = new CancellationTokenSource();
        var vGone = vQueue.EnterAsync(new HeavyModelWork { UserId = StandIn.User, ModelVersionId = "video-model", Label = "Shot 2" }, null, vStop.Token);
        var vThird = vQueue.EnterAsync(new HeavyModelWork { UserId = "somebody-else", ModelVersionId = "picture-model", Label = "Private" });
        Assert.Equal(["Shot 1", "Shot 2", null], vQueue.GetEntries(StandIn.User).Select(aEntry => aEntry.Label));
        await vStop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vGone);
        Assert.False(vThird.IsCompleted);

        await vFirst.DisposeAsync();
        await vFirst.DisposeAsync();
        await using var vTurn = await vThird;
        Assert.Equal(vTurn.WorkId, Assert.Single(vQueue.GetEntries(StandIn.User)).WorkId);
    }

    /// <summary>Example, IStudioVoiceService: hear a sentence, speak, interrupt; without a voice both fail and say so.</summary>
    [Fact]
    public async Task ExampleVoice()
    {
        var vStandIn = new StandInVoice();
        IStudioVoiceService vVoice = vStandIn;
        var vSession = Guid.NewGuid();
        Assert.Equal(StudioListenEventKind.Failed, (await ToListAsync(vVoice.ListenAsync(new() { SessionId = vSession }, Sound(1), StandIn.User)))[^1].Kind);
        Assert.Equal(StudioSpeakEventKind.Failed, (await ToListAsync(vVoice.SpeakAsync(new() { SessionId = vSession, Text = "Namaste" }, StandIn.User)))[^1].Kind);

        vStandIn.Hears = "Namaste";
        var vHeard = await ToListAsync(vVoice.ListenAsync(new() { SessionId = vSession, Language = "hi" }, Sound(2), StandIn.User));
        Assert.Equal((StudioListenEventKind.Completed, "Namaste"), (vHeard[^1].Kind, vHeard[^1].Text));

        vStandIn.Speaks = [new byte[4800], new byte[4800], new byte[4800]];
        var vKinds = new List<StudioSpeakEventKind>();
        await foreach (var vEvent in vVoice.SpeakAsync(new() { SessionId = vSession, Text = "Namaste" }, StandIn.User))
        {
            vKinds.Add(vEvent.Kind);
            if (vEvent.Kind == StudioSpeakEventKind.Audio)
            {
                Assert.True(await vVoice.InterruptAsync(vSession, StandIn.User));
            }
        }

        Assert.Equal([StudioSpeakEventKind.Starting, StudioSpeakEventKind.Audio, StudioSpeakEventKind.Interrupted], vKinds);
        Assert.False(await vVoice.InterruptAsync(vSession, "somebody-else"));
    }

    /// <summary>Example, IStudioChatService: an answer in pieces, a stop that keeps what was written, and no made-up answer.</summary>
    [Fact]
    public async Task ExampleChat()
    {
        var vStandIn = new StandInChat();
        IStudioChatService vChat = vStandIn;
        var vModel = new StudioChatModelChoice { Provider = StudioChatProvider.ThisApp, ModelId = "standin-text--0" };
        var vSession = await vChat.CreateSessionAsync(new() { Title = "Test", Model = vModel }, StandIn.User);
        var vFailed = (await ToListAsync(vChat.SendAsync(vSession.SessionId, new() { Text = "Hello" }, StandIn.User)))[^1];
        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.NotAvailable, null), (vFailed.Kind, vFailed.Error!.Code, vFailed.Message));

        vStandIn.Answer = ["Good ", "morning"];
        var vWhole = await ToListAsync(vChat.SendAsync(vSession.SessionId, new() { Text = "Hello" }, StandIn.User));
        Assert.Equal("Good morning", string.Concat(vWhole.Where(aEvent => aEvent.Kind == StudioChatEventKind.Text).Select(aEvent => aEvent.Text)));
        Assert.Equal((StudioChatEventKind.Completed, "Good morning", vModel), (vWhole[^1].Kind, vWhole[^1].Message!.Text, vWhole[^1].Message!.Model));

        StudioChatEvent? vLast = null;
        await foreach (var vEvent in vChat.SendAsync(vSession.SessionId, new() { Text = "Again" }, StandIn.User))
        {
            vLast = vEvent;
            if (vEvent.Kind == StudioChatEventKind.Text)
            {
                Assert.True(await vChat.StopAsync(vSession.SessionId, StandIn.User));
            }
        }

        Assert.Equal((StudioChatEventKind.Stopped, "Good ", false), (vLast!.Kind, vLast.Message!.Text, vLast.Message.IsWhole));
        Assert.Empty(await vChat.GetSessionsAsync(null, "somebody-else"));
        Assert.Equal(5, (await vChat.GetSessionAsync(vSession.SessionId, StandIn.User)).Messages.Count);
    }

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> Sound(int aPieces)
    {
        for (var vIndex = 0; vIndex < aPieces; vIndex++)
        {
            await Task.Yield();
            yield return new byte[320];
        }
    }

    private static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> aEvents)
    {
        using var vLimit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var vList = new List<T>();
        await foreach (var vEvent in aEvents.WithCancellation(vLimit.Token))
        {
            vList.Add(vEvent);
        }

        return vList;
    }

    private static string Here([CallerFilePath] string aFile = "") => Path.GetDirectoryName(aFile)!;

    private static string Signatures()
    {
        var vText = new StringBuilder($"TrStudio local studio contract {StudioContract.Version}\n");
        var vNulls = new NullabilityInfoContext();
        var vTypes = typeof(StudioContract).Assembly.GetExportedTypes()
            .Where(aType => Interfaces.Contains(aType) || aType == typeof(GenerationTaskType) || (aType.Name.StartsWith("Studio", StringComparison.Ordinal) || aType.Name.StartsWith("HeavyModel", StringComparison.Ordinal) || aType == typeof(IStudioEvent)))
            .OrderBy(aType => aType.IsInterface ? 0 : 1).ThenBy(aType => aType.FullName, StringComparer.Ordinal);
        foreach (var vType in vTypes)
        {
            vText.Append('\n').Append(vType.IsInterface ? "interface " : vType.IsEnum ? "enum " : vType.IsAbstract ? "static class " : "class ").Append(vType.Namespace).Append('.').Append(Name(vType)).Append('\n');
            if (vType.IsEnum)
            {
                vText.Append("  ").AppendJoin(", ", Enum.GetNames(vType).Select(aName => $"{aName} = {(int)Enum.Parse(vType, aName)}")).Append('\n');
                continue;
            }

            foreach (var vMaker in vType.GetConstructors().Where(aMaker => aMaker.GetParameters().Length > 0))
            {
                vText.Append($"  new({Parameters(vMaker, vNulls)})\n");
            }

            foreach (var vField in vType.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                vText.Append($"  const {Name(vField.FieldType)} {vField.Name} = \"{vField.GetRawConstantValue()}\"\n");
            }

            foreach (var vProperty in vType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var vInit = vProperty.SetMethod?.ReturnParameter.GetRequiredCustomModifiers().Any(aModifier => aModifier.Name == "IsExternalInit") == true;
                vText.Append($"  {Name(vProperty.PropertyType)}{Mark(vNulls.Create(vProperty), vProperty.PropertyType)} {vProperty.Name} {{ get;{(vProperty.SetMethod is null ? "" : vInit ? " init;" : " set;")} }}\n");
            }

            foreach (var vMethod in vType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                         .Where(aMethod => !aMethod.IsSpecialName && (vType.IsInterface || (vType.IsAbstract && vType.IsSealed))))
            {
                vText.Append($"  {Name(vMethod.ReturnType)} {vMethod.Name}({Parameters(vMethod, vNulls)})\n");
            }
        }

        return vText.ToString();
    }

    private static string Parameters(MethodBase aMethod, NullabilityInfoContext aNulls) => string.Join(", ", aMethod.GetParameters().Select(aParameter =>
        $"{Name(aParameter.ParameterType)}{Mark(aNulls.Create(aParameter), aParameter.ParameterType)} {aParameter.Name}{(aParameter.HasDefaultValue ? $" = {aParameter.DefaultValue?.ToString()?.ToLowerInvariant() ?? "default"}" : "")}"));

    private static string Mark(NullabilityInfo aInfo, Type aType) => !aType.IsValueType && aInfo.ReadState == NullabilityState.Nullable ? "?" : string.Empty;

    private static string Name(Type aType)
    {
        if (Nullable.GetUnderlyingType(aType) is { } vInner)
        {
            return Name(vInner) + "?";
        }

        return aType.IsArray ? Name(aType.GetElementType()!) + "[]"
            : aType.IsGenericType ? $"{aType.Name[..aType.Name.IndexOf('`')]}<{string.Join(", ", aType.GetGenericArguments().Select(Name))}>" : Short.GetValueOrDefault(aType, aType.Name);
    }

    private sealed class Holder : IHeavyModelHolder
    {
        public string? LoadedVersionId { get; set; }

        public long? LoadedBytes { get; init; }

        public Task LetGoAsync(CancellationToken aCancellationToken = default)
        {
            LoadedVersionId = null;
            return Task.CompletedTask;
        }
    }
}
