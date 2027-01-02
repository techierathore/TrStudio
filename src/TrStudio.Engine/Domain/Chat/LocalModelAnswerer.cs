using System.Runtime.CompilerServices;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// A downloaded text model inside this app (BRD-381). It opens one exact version from its own folder, waits its turn in the shared queue and lets
/// the model go when another heavy model needs the memory. Nothing is downloaded, and no other version takes its place.
/// </summary>
internal sealed class LocalModelAnswerer : IChatAnswerer, IHeavyModelHolder, IDisposable
{
    private const string FolderMark = "genai_config.json";
    private readonly IStudioModelLibrary? objLibrary;
    private readonly IHeavyModelQueue? objQueue;
    private readonly ILocalTextEngine? objEngine;
    private readonly IDisposable? objHolding;
    private long? lngLoadedBytes;

    public LocalModelAnswerer(IStudioModelLibrary? aLibrary = null, IHeavyModelQueue? aQueue = null, ILocalTextEngine? aEngine = null)
    {
        objLibrary = aLibrary;
        objQueue = aQueue;
        objEngine = aEngine;
        objHolding = aEngine is null ? null : aQueue?.AddHolder(this);
    }

    public StudioChatProvider Provider => StudioChatProvider.ThisApp;

    public string? LoadedVersionId => objEngine?.LoadedVersionId;

    public long? LoadedBytes => LoadedVersionId is null ? null : lngLoadedBytes;

    public Task LetGoAsync(CancellationToken aCancellationToken = default) => objEngine?.LetGoAsync(aCancellationToken) ?? Task.CompletedTask;

    public void Dispose() => objHolding?.Dispose();

    public async Task<IReadOnlyList<ChatModelFacts>> GetModelsAsync(string aUserId, CancellationToken aCancellationToken)
    {
        if (objLibrary is null)
        {
            return [];
        }

        try
        {
            // Only what is on this Mac: a model that would have to be fetched first is chosen on the Models page.
            var vAll = await objLibrary.GetCatalogueAsync(StudioModelKind.Text, aCancellationToken).ConfigureAwait(false);
            return vAll.Versions.Where(aVersion => aVersion.Kind == StudioModelKind.Text && aVersion.Readiness != StudioModelReadiness.Available).Select(Facts).ToArray();
        }
        catch (StudioContractException)
        {
            return [];
        }
    }

    public async Task<ChatModelFacts> FindAsync(StudioChatModelChoice aChoice, string aUserId, CancellationToken aCancellationToken) => Facts(await VersionAsync(aChoice, aCancellationToken).ConfigureAwait(false));

    public async IAsyncEnumerable<ChatPiece> AnswerAsync(ChatAsk aAsk, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        if (objEngine is null || objQueue is null)
        {
            throw NotThere();
        }

        var vWaiting = await VersionAsync(aAsk.Model, aCancellationToken).ConfigureAwait(false);
        await using var vTurn = await objQueue.EnterAsync(new HeavyModelWork
        {
            WorkId = Guid.NewGuid(), UserId = aAsk.UserId, ModelVersionId = vWaiting.VersionId, NeededBytes = vWaiting.MemoryFit.NeededBytes, Label = aAsk.Label,
        }, null, aCancellationToken).ConfigureAwait(false);

        // The choice and the version are read again now that the turn is here: another model may have been chosen, and the version moved, changed or removed, while this waited.
        await aAsk.CheckAsync(aCancellationToken).ConfigureAwait(false);
        var vVersion = await VersionAsync(aAsk.Model, aCancellationToken).ConfigureAwait(false);
        var (vFiles, vProblem) = Files(vVersion);
        if (vFiles is null)
        {
            throw new StudioContractException(vProblem!);
        }

        await objEngine.LoadAsync(vVersion.VersionId, vFiles, aCancellationToken).ConfigureAwait(false);
        lngLoadedBytes = vVersion.MemoryFit.NeededBytes;
        await StillThisAsync(aAsk.Model, vFiles, aCancellationToken).ConfigureAwait(false);
        await aAsk.CheckAsync(aCancellationToken).ConfigureAwait(false);

        // The file comes last: it may have gone while the chat was looked at.
        await StillThisAsync(aAsk.Model, vFiles, aCancellationToken).ConfigureAwait(false);
        await foreach (var vPiece in objEngine.AnswerAsync(aAsk, aCancellationToken).ConfigureAwait(false))
        {
            yield return vPiece;
        }
    }

    /// <summary>
    /// Loading a large model takes long. Its file may have been taken away or replaced meanwhile: then nothing is asked, and the model is let go.
    /// </summary>
    private async Task StillThisAsync(StudioChatModelChoice aChoice, LocalTextFiles aFiles, CancellationToken aCancellationToken)
    {
        try
        {
            var (vFiles, vProblem) = Files(await VersionAsync(aChoice, aCancellationToken).ConfigureAwait(false));
            if (vFiles != aFiles)
            {
                throw vProblem is not null ? new StudioContractException(vProblem) : ChatFailure.Of(StudioErrorCode.ModelNotReady, "The file of this model was changed while it was loaded. Press Retry.", true);
            }
        }
        catch (StudioContractException)
        {
            await objEngine!.LetGoAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>The chosen version as the library has it now, and never another one.</summary>
    private async Task<StudioModelVersion> VersionAsync(StudioChatModelChoice aChoice, CancellationToken aCancellationToken)
    {
        var vVersion = await (objLibrary ?? throw NotThere()).GetVersionAsync(aChoice.ModelId, aCancellationToken).ConfigureAwait(false);
        return vVersion.VersionId != aChoice.ModelId || (aChoice.Revision is { } vRevision && vRevision != vVersion.SourceRevision) || (aChoice.Format is { } vFormat && vFormat != vVersion.Format)
            ? throw ChatFailure.Of(StudioErrorCode.ModelIncompatible, $"{vVersion.ModelName} is now another version than the one this chat uses. Choose the model again.")
            : vVersion;
    }

    private static StudioContractException NotThere() => ChatFailure.Of(StudioErrorCode.NotAvailable, "Models inside TrStudio are not there yet. Choose LM Studio.");

    private ChatModelFacts Facts(StudioModelVersion aVersion)
    {
        var (vFiles, vProblem) = Files(aVersion);
        var vFacts = vFiles is not null && objEngine is not null ? objEngine.Read(vFiles) : new LocalTextFacts(null, false);
        return new ChatModelFacts(new StudioChatModel
        {
            Choice = new StudioChatModelChoice { Provider = StudioChatProvider.ThisApp, ModelId = aVersion.VersionId, Revision = aVersion.SourceRevision, Format = aVersion.Format },
            Name = aVersion.VersionName.Length == 0 || aVersion.ModelName.EndsWith(aVersion.VersionName, StringComparison.OrdinalIgnoreCase) ? aVersion.ModelName : $"{aVersion.ModelName} {aVersion.VersionName}".Trim(),
            TakesPictures = vFacts.TakesPictures,
            Problem = vProblem ?? (objEngine is null ? NotThere().Error : null),
            Note = aVersion.IsOwnFile ? LocalModelLibrary.OwnWords : string.Empty,
        }, vFacts.ContextTokens);
    }

    /// <summary>
    /// Whether the engine in this app opens this kind of version, judged by its list of files only: a GGUF of one file, or an ONNX folder with its
    /// description. For the Models page, which offers a version only when an engine says so.
    /// </summary>
    /// <param name="aVersion">The version, on this Mac or not.</param>
    internal static bool CanOpen(StudioModelVersion aVersion) => aVersion.Kind == StudioModelKind.Text && (GgufParts(aVersion) is { Length: > 0 } vGguf
        ? vGguf.Length == 1
        : aVersion.Format.StartsWith("onnx", StringComparison.OrdinalIgnoreCase) && aVersion.Parts.Any(aPart => Path.GetFileName(aPart.FileName) == FolderMark));

    /// <summary>The version's files as the engine opens them, or why it cannot answer here.</summary>
    private static (LocalTextFiles? Files, StudioError? Problem) Files(StudioModelVersion aVersion)
    {
        if (aVersion.Kind != StudioModelKind.Text)
        {
            return No(StudioErrorCode.ModelIncompatible, $"{aVersion.ModelName} is not a text model.");
        }

        // A GGUF is one file for llama.cpp, an ONNX model is a folder for ONNX Runtime. Neither is ever opened as the other.
        var vGguf = GgufParts(aVersion);
        var vIsGguf = vGguf.Length > 0 || aVersion.Format.Contains("gguf", StringComparison.OrdinalIgnoreCase);
        if (!vIsGguf && !aVersion.Format.StartsWith("onnx", StringComparison.OrdinalIgnoreCase))
        {
            return No(StudioErrorCode.ModelIncompatible, $"{aVersion.ModelName} is in the format {aVersion.Format}. Chat inside TrStudio opens GGUF and ONNX models.");
        }

        if (vGguf.Length > 1)
        {
            return No(StudioErrorCode.ModelIncompatible, $"{aVersion.ModelName} comes in {vGguf.Length} files. Chat inside TrStudio opens a GGUF of one file only; open this one in LM Studio and choose LM Studio here.");
        }

        if (aVersion.Parts.Select(aPart => MissingDisk(aPart.LocalPath)).FirstOrDefault(aDisk => aDisk is not null) is { } vDisk)
        {
            return (null, new StudioError(StudioErrorCode.ModelNotReady, $"{aVersion.ModelName} is on the disk {vDisk}, and the disk {vDisk} is not connected. Connect it, then press Retry.", true));
        }

        // The user's own file is used after their yes, and only while it is the file that yes was for. It is never called verified.
        if (aVersion is { IsOwnFile: true, IsAccepted: false })
        {
            return No(StudioErrorCode.ModelNotReady, $"{LocalModelLibrary.OwnWords}. Say yes to it once in Model Library, with Use in Chat.");
        }

        if (aVersion.Readiness != StudioModelReadiness.Verified && !aVersion.IsOwnFile)
        {
            return aVersion.Readiness == StudioModelReadiness.Incompatible
                ? No(StudioErrorCode.ModelIncompatible, aVersion.ReadinessLine.Length > 0 ? aVersion.ReadinessLine : $"{aVersion.ModelName} cannot run in this app.")
                : No(StudioErrorCode.ModelNotReady, aVersion.ReadinessLine.Length > 0 ? aVersion.ReadinessLine : $"The files of {aVersion.ModelName} are not all here. Finish it on the Models page.");
        }

        if (aVersion.MemoryFit.Fit == StudioFit.TooLarge)
        {
            return No(StudioErrorCode.NotEnoughMemory, $"{aVersion.ModelName} needs more memory than this Mac can give it.");
        }

        return vIsGguf ? GgufFile(aVersion.ModelName, vGguf.FirstOrDefault(), aVersion.IsAccepted)
            : Folder(aVersion) is { } vFolder ? (new LocalTextFiles(vFolder), null) : No(StudioErrorCode.ModelNotReady, $"The files of {aVersion.ModelName} are not in one ONNX model folder. Look at it on the Models page.");
    }

    private static (LocalTextFiles? Files, StudioError? Problem) GgufFile(string aName, StudioModelPart? aPart, bool aIsAccepted)
    {
        // A folder of another program may hold a name that only points at the file.
        if (aPart?.LocalPath is not { } vNamed || !File.Exists(vNamed) || (File.ResolveLinkTarget(vNamed, true)?.FullName ?? vNamed) is not { } vPath)
        {
            return No(StudioErrorCode.ModelNotReady, $"The file of {aName} is not there any more. Get it again on the Models page.");
        }

        // The engine compares the file with this digest before it opens it, so a file that was changed a moment ago is not opened either.
        var vDigest = aPart.Sha256 ?? (aIsAccepted ? aPart.FoundSha256 : null);
        if (aPart.SizeBytes is not { } vSize || vDigest is not { Length: 64 })
        {
            return No(StudioErrorCode.ModelNotReady, $"The file of {aName} has not been checked yet. Check it on the Models page.");
        }

        if (new FileInfo(vPath).Length != vSize)
        {
            return No(StudioErrorCode.ModelNotReady, $"The file of {aName} is not whole. Get it again on the Models page.");
        }

        return GgufFacts.Read(vPath) switch
        {
            null => No(StudioErrorCode.ModelIncompatible, $"The file of {aName} is not a GGUF model. Get it again on the Models page."),
            { IsAdapter: true } => No(StudioErrorCode.ModelIncompatible, $"{aName} is an add-on for another model and cannot answer by itself."),
            _ => (new LocalTextFiles(vPath, vDigest), null),
        };
    }

    /// <summary>The name of the disk a file is on, when that disk is not connected; null when it is there, or when the file is on this Mac's own disk.</summary>
    private static string? MissingDisk(string? aPath) =>
        aPath?.Split('/') is [_, "Volumes", { Length: > 0 } vDisk, _, ..] && !Directory.Exists("/Volumes/" + vDisk) ? vDisk : null;

    private static StudioModelPart[] GgufParts(StudioModelVersion aVersion) =>
        aVersion.Parts.Where(aPart => aPart.FileName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && !IsProjector(aPart)).ToArray();

    /// <summary>The file that lets a model see pictures. The engine here reads text only and does not need it.</summary>
    private static bool IsProjector(StudioModelPart aPart) => aPart.Role == "projector" || Path.GetFileName(aPart.FileName).StartsWith("mmproj", StringComparison.OrdinalIgnoreCase);

    private static (LocalTextFiles? Files, StudioError? Problem) No(StudioErrorCode aCode, string aLine) => (null, new StudioError(aCode, aLine));

    /// <summary>The one folder that holds the version's own files with the engine's description; null when there is none.</summary>
    private static string? Folder(StudioModelVersion aVersion)
    {
        if (aVersion.Parts.Count == 0 || aVersion.Parts.Any(aPart => aPart.LocalPath is null || !File.Exists(aPart.LocalPath)))
        {
            return null;
        }

        var vMark = aVersion.Parts.FirstOrDefault(aPart => Path.GetFileName(aPart.LocalPath) == FolderMark)?.LocalPath;
        var vFolder = vMark is null ? null : Path.GetDirectoryName(vMark);
        return vFolder is not null && aVersion.Parts.All(aPart => Path.GetDirectoryName(aPart.LocalPath) == vFolder) ? vFolder : null;
    }
}
