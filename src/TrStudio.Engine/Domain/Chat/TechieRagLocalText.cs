#if TECHIERAG_LOCAL
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TechieRag.Local;
using TechieRag.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// The text engine inside the app (BRD-381): TechieRag.Local on one model that is already on this Mac, an ONNX folder or a GGUF file. Both are named by
/// their path, so the package has nothing to download. It only reads them: it writes, links and deletes nothing, and a GGUF must have its SHA-256.
/// Compiled when TECHIERAG_LOCAL is defined, which goes with the package reference (1.3.1-local.7 or newer).
/// </summary>
internal sealed class TechieRagLocalText : ILocalTextEngine, IAsyncDisposable
{
    /// <summary>The most tokens read at once. More takes more memory than the Models page counted for the version.</summary>
    private const int MostTokens = 4096;

    /// <summary>The longest answer, so that a small model that repeats itself ends.</summary>
    private const int LongestAnswer = 1024;

    private readonly ILogger<LocalLlmProvider> objLogger;
    private readonly SemaphoreSlim objGate = new(1, 1);
    private volatile Loaded? objLoaded;

    public TechieRagLocalText(ILogger<LocalLlmProvider> aLogger) => objLogger = aLogger;

    public string? LoadedVersionId => objLoaded?.VersionId;

    public LocalTextFacts Read(LocalTextFiles aFiles)
    {
        var vContext = Context(aFiles);
        return new LocalTextFacts(vContext, aFiles.GgufSha256 is null && Folder(aFiles.Place, vContext).ReadsImages);
    }

    public async Task LoadAsync(string aVersionId, LocalTextFiles aFiles, CancellationToken aCancellationToken)
    {
        await objGate.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            if (objLoaded is { } vNow && vNow.VersionId == aVersionId && vNow.Files == aFiles)
            {
                return;
            }

            await LetGoOfItAsync().ConfigureAwait(false);
            var vContext = Context(aFiles);
            LocalLlmProvider? vProvider = null;
            try
            {
                var vModel = aFiles.GgufSha256 is { } vSha ? LocalModel.FromGgufFile(aFiles.Place, vSha, contextSize: vContext) : Folder(aFiles.Place, vContext);
                vProvider = new LocalLlmProvider(new LocalLlmOptions { Model = vModel, ContextSize = vContext, MaxTokens = LongestAnswer }, objLogger);
                await vProvider.LoadAsync(aCancellationToken).ConfigureAwait(false);
            }
            catch (Exception vProblem)
            {
                await (vProvider?.DisposeAsync() ?? ValueTask.CompletedTask).ConfigureAwait(false);
                if (vProblem is OperationCanceledException && aCancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                // For a GGUF this kind of error holds llama.cpp's own reason.
                throw Failure(vProblem, aFiles.GgufSha256 is not null && vProblem.GetType() == typeof(InvalidOperationException) ? vProblem.Message : "The model could not be loaded. Look at it on the Models page, then press Retry.");
            }

            objLoaded = new Loaded(aVersionId, aFiles, vProvider);
        }
        finally
        {
            objGate.Release();
        }
    }

    public async IAsyncEnumerable<ChatPiece> AnswerAsync(ChatAsk aAsk, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        var vLoaded = objLoaded is { } vNow && vNow.VersionId == aAsk.Model.ModelId ? vNow : throw ChatFailure.Of(StudioErrorCode.ModelNotReady, "The model is not loaded. Press Retry.", true);
        // Given here, the limit goes before the one the model was loaded with; the package still keeps it within the room that is left.
        var vOptions = aAsk.AnswerTokens is { } vMost ? new LlmCompletionOptions { MaxTokens = vMost } : null;
        await using var vEvents = vLoaded.Provider.ChatStreamEventsAsync([.. aAsk.Turns.Select(Message)], vOptions, aCancellationToken).GetAsyncEnumerator(aCancellationToken);
        var vHasBegun = false;
        while (await NextAsync(vEvents, aCancellationToken).ConfigureAwait(false))
        {
            // The model's thinking (LlmStreamEventKind.Thinking) is raw, not a summary made for the user, so it is not shown.
            if (vEvents.Current is { Kind: LlmStreamEventKind.TextDelta, Text.Length: > 0 } vWords)
            {
                // Many models put a blank before their first word.
                var vText = vHasBegun ? vWords.Text : vWords.Text.TrimStart();
                if (vText.Length > 0)
                {
                    vHasBegun = true;
                    yield return new ChatPiece(ChatPieceKind.Text, vText);
                }
            }
            else if (vEvents.Current is { Kind: LlmStreamEventKind.Completed } vEnd)
            {
                yield return new ChatPiece(ChatPieceKind.Usage, InputTokens: vEnd.Usage?.InputTokens, OutputTokens: vEnd.Usage?.OutputTokens);
                if (vEnd.OutputLimitReached)
                {
                    throw ChatFailure.CutOff();
                }
            }
        }
    }

    public async Task LetGoAsync(CancellationToken aCancellationToken)
    {
        await objGate.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            await LetGoOfItAsync().ConfigureAwait(false);
        }
        finally
        {
            objGate.Release();
        }
    }

    public async ValueTask DisposeAsync() => await LetGoAsync(CancellationToken.None).ConfigureAwait(false);

    private static async Task<bool> NextAsync(IAsyncEnumerator<LlmStreamEvent> aEvents, CancellationToken aCancellationToken)
    {
        try
        {
            return await aEvents.MoveNextAsync().ConfigureAwait(false);
        }
        catch (Exception vProblem) when (vProblem is not OperationCanceledException || !aCancellationToken.IsCancellationRequested)
        {
            throw Failure(vProblem, "The model stopped with an error. Press Retry.");
        }
    }

    private static StudioContractException Failure(Exception aProblem, string aLine) => aProblem switch
    {
        StudioContractException vSaid => vSaid,
        LocalModelIntegrityException => ChatFailure.Of(StudioErrorCode.ModelNotReady, "The file of this model is damaged. Get it again on the Models page.", false, aProblem.Message, aProblem),

        // The package's own words name the disk, the folder or the file, and say what to do.
        DirectoryNotFoundException or FileNotFoundException or UnauthorizedAccessException => ChatFailure.Of(StudioErrorCode.ModelNotReady, aProblem.Message, true, null, aProblem),
        InvalidDataException => ChatFailure.Of(StudioErrorCode.ModelIncompatible, aProblem.Message, false, null, aProblem),
        LocalModelMemoryException => ChatFailure.Of(StudioErrorCode.NotEnoughMemory, "This model needs more free memory than this Mac has now. Close another program, then press Retry.", true, aProblem.Message, aProblem),
        LocalPromptTooLongException => ChatFailure.Of(StudioErrorCode.InvalidRequest, "This chat is too long for the model. Shorten the chat, then press Retry.", true, aProblem.Message, aProblem),
        LocalModelInputNotSupportedException => ChatFailure.Of(StudioErrorCode.InputNotSupported, "This model does not read pictures. Take the picture out, or choose another model.", false, aProblem.Message, aProblem),
        PlatformNotSupportedException or NotSupportedException => ChatFailure.Of(StudioErrorCode.ModelIncompatible, "This model cannot run in this app on this Mac. Choose another model.", false, aProblem.Message, aProblem),
        _ => ChatFailure.Of(StudioErrorCode.EngineFailed, aLine, true, aProblem.Message, aProblem),
    };

    private static ChatMessage Message(ChatTurn aTurn) => aTurn.Role switch
    {
        "system" => ChatMessage.System(aTurn.Text),
        "assistant" => ChatMessage.Assistant(aTurn.Text),
        _ when aTurn.Pictures.Count > 0 => ChatMessage.UserWithImages(aTurn.Text, [.. aTurn.Pictures.Select(aPicture => ChatImage.FromBytes(aPicture.Bytes, aPicture.MediaType))]),
        _ => ChatMessage.User(aTurn.Text),
    };

    private static LocalModel Folder(string aFolder, int aContext) => LocalModel.FromFolder(aFolder, LocalChatTemplate.ModelDefined, aContext);

    /// <summary>What the model says it reads at once, never more than <see cref="MostTokens"/>.</summary>
    private static int Context(LocalTextFiles aFiles)
    {
        if (aFiles.GgufSha256 is not null)
        {
            return Math.Min(GgufFacts.Read(aFiles.Place)?.ContextTokens ?? MostTokens, MostTokens);
        }

        try
        {
            var vSays = JsonNode.Parse(File.ReadAllText(Path.Combine(aFiles.Place, "genai_config.json")))?["model"]?["context_length"]?.GetValue<int>();
            return vSays is > 0 ? Math.Min(vSays.Value, MostTokens) : MostTokens;
        }
        catch (Exception vProblem) when (vProblem is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            return MostTokens;
        }
    }

    private async Task LetGoOfItAsync()
    {
        if (objLoaded is { } vOld)
        {
            objLoaded = null;
            await vOld.Provider.DisposeAsync().ConfigureAwait(false);
        }
    }

    private sealed record Loaded(string VersionId, LocalTextFiles Files, LocalLlmProvider Provider);
}
#endif
