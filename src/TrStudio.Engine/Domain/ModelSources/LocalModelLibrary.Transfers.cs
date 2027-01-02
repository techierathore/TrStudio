using System.Collections.Concurrent;
using System.Net;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>Downloads (REQ-FN-196): each goes on from the byte it has, takes nothing it already holds, and keeps only files that match their list.</summary>
public sealed partial class LocalModelLibrary
{
    private const int MostTransfers = 50;
    private const long SpareDisk = 2_000_000_000;
    private readonly object objTransferLock = new();
    private readonly SemaphoreSlim objOneDownload = new(1, 1);
    private readonly ConcurrentDictionary<Guid, Running> objRunning = new();

    private sealed class Running(StudioModelTransfer aView, string aAsked, bool aIsCheck, LocalYesNote? aYes)
    {
        public CancellationTokenSource Stop { get; } = new();

        public StudioModelTransfer View { get; set; } = aView;

        public string Asked { get; } = aAsked;

        public bool IsCheck { get; } = aIsCheck;

        public LocalYesNote? Yes { get; } = aYes;

        public bool IsYes => Yes is not null;

        public Task Work { get; set; } = Task.CompletedTask;

        public long Total { get; set; }
    }

    /// <inheritdoc/>
    public async Task<StudioModelTransfer> StartGetAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        NotWhereOnlyRead();
        if (Unfinished(aVersionId) is { } vGoing)
        {
            return vGoing.View;
        }

        // A list that was completed by an earlier download answers to the id it was asked by.
        if (objState.Read(aNotes => aNotes.Imports.Find(aImport => aImport.Completes == aVersionId)) is { } vCompleted)
        {
            aVersionId = WithEngine(vCompleted).VersionId;
        }

        var vPlaced = await FindAsync(aVersionId, aCancellationToken).ConfigureAwait(false);
        if (vPlaced.Version.BytesLeft != 0 && vPlaced.Definition.Files.Any(aFile => aFile.SourceAddress is null) && vPlaced.IsFound)
        {
            throw ModelListReader.Failure(StudioErrorCode.InvalidRequest, "TrStudio did not download these files and does not know where the missing ones come from. Get them with the app that did.");
        }

        if (vPlaced.Definition.Files.All(aFile => aFile is { Sha256: null, GitOid: null, SourceAddress: null }))
        {
            throw ModelListReader.Failure(StudioErrorCode.InvalidRequest, "No digest is known for these files, so there is nothing to check them against.");
        }

        NotBesideOlderWork(vPlaced);

        // A stopped download goes on under its own id, from the byte it has. A stopped check is no download: what is missing is fetched under a new one.
        var vStopped = objState.Read(aNotes => aNotes.Transfers.Find(aNote => !aNote.IsCheck && aNote.Transfer.State == StudioTransferState.Cancelled && aNote.Transfer.VersionId == aVersionId));
        return vStopped is null ? Begin(vPlaced, new StudioModelTransfer { TransferId = Guid.NewGuid(), VersionId = aVersionId }, aVersionId).View
            : Begin(vPlaced, vStopped.Transfer, vStopped.AskedVersionId).View;
    }

    private void NotWhereOnlyRead()
    {
        if (objOptions.IsReadOnly)
        {
            throw ModelListReader.Failure(StudioErrorCode.PermissionDenied, "This is a test workspace: it reads the models on this Mac and never fetches or removes one.");
        }

        // A folder that cannot be read may hold the model already. Nothing is fetched a second time because of it.
        if (SharedModelFolder.IsClosed(objOptions.ModelRoot))
        {
            throw ModelListReader.Failure(StudioErrorCode.PermissionDenied, $"The Mac does not let TrStudio read the folder of the models, {objOptions.ModelRoot}. Nothing was fetched or removed.", true);
        }
    }

    /// <summary>Compares the files that are here with their digests. It never uses the network; a version with a missing file is refused, not completed.</summary>
    /// <param name="aVersionId">The version.</param>
    /// <param name="aUserId">Who asks.</param>
    /// <param name="aCancellationToken">Cancels the start.</param>
    /// <returns>The check, shown among the downloads while it runs.</returns>
    public async Task<StudioModelTransfer> StartCheckAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (Unfinished(aVersionId) is { } vGoing)
        {
            return vGoing.View;
        }

        var vPlaced = await FindAsync(aVersionId, aCancellationToken).ConfigureAwait(false);
        OnlyWhatIsHere(vPlaced);
        return Begin(vPlaced, new StudioModelTransfer { TransferId = Guid.NewGuid(), VersionId = aVersionId }, aVersionId, true).View;
    }

    /// <summary>
    /// Starts to check every version whose files all lie in the shared folder and were never compared, the smallest first, so what another app brought is ready
    /// without a press. It uses no network. A check the user stopped, or that found a wrong file, is not started again by itself; one the app was closed in is.
    /// </summary>
    /// <param name="aUserId">Who looks at the models.</param>
    /// <param name="aCancellationToken">Cancels the start.</param>
    /// <returns>How many checks were started.</returns>
    public async Task<int> CheckFoundAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        if (objOptions.IsReadOnly)
        {
            return 0;
        }

        var vRead = await Task.Run(() => Read([], aCancellationToken), aCancellationToken).ConfigureAwait(false);
        var vLeft = objState.Read(aNotes => aNotes.Transfers.Where(aNote => aNote.IsCheck && !(aNote.Transfer is { State: StudioTransferState.Failed, Error.Code: StudioErrorCode.NetworkFailed })).Select(aNote => aNote.Transfer.VersionId).ToHashSet());
        var vStarted = 0;
        foreach (var vPlaced in vRead.Placed.Where(aPlaced => aPlaced.Version is { Readiness: StudioModelReadiness.Unknown, CanRun: true, IsOwnFile: false, BytesLeft: 0, MemoryFit.Fit: not StudioFit.TooLarge }
            && aPlaced.Places.All(aPlace => aPlace is { IsWhole: true, File.Sha256: not null }) && !vLeft.Contains(aPlaced.Version.VersionId) && Unfinished(aPlaced.Version.VersionId) is null).OrderBy(aPlaced => aPlaced.Version.SizeBytes))
        {
            Begin(vPlaced, new StudioModelTransfer { TransferId = Guid.NewGuid(), VersionId = vPlaced.Version.VersionId }, vPlaced.Version.VersionId, true);
            vStarted++;
        }

        return vStarted;
    }

    /// <summary>
    /// The user's yes to their own text files in the shared folder, which no list names. The files are read through once, only read, and without a network; the yes
    /// then counts for exactly these bytes. The version is not verified by it, because there is nothing to compare it with.
    /// </summary>
    /// <param name="aVersionId">The version.</param>
    /// <param name="aUserId">Who says yes.</param>
    /// <param name="aCancellationToken">Cancels the start.</param>
    /// <returns>The reading, shown among the downloads while it runs.</returns>
    public async Task<StudioModelTransfer> AllowOwnAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (Unfinished(aVersionId) is { } vGoing)
        {
            return vGoing.View;
        }

        var vPlaced = await FindAsync(aVersionId, aCancellationToken).ConfigureAwait(false);
        OnlyOwn(vPlaced);
        return Begin(vPlaced, new StudioModelTransfer { TransferId = Guid.NewGuid(), VersionId = aVersionId }, aVersionId, true, new LocalYesNote(objFolderId, FilesOf(vPlaced))).View;
    }

    private static string[] FilesOf(Placed aPlaced) => [.. aPlaced.Places.Select(aPlace => aPlace.Path is { } vPath ? StampOf(vPath) : string.Empty)];

    /// <summary>Which file stands at a place now, and as of when. Another file, or other bytes in the same one, has another stamp.</summary>
    private static string StampOf(string aPath)
    {
        var vFacts = new FileInfo(ModelFileFacts.RealPath(aPath));
        return vFacts.Exists ? $"{aPath}|{ModelFileFacts.DiskId(aPath)}|{vFacts.Length}|{vFacts.LastWriteTimeUtc.Ticks}" : aPath;
    }

    /// <summary>A yes counts for the folder and the files it was given for, and for nothing that took their place while it waited or was stopped.</summary>
    private void OnlyWhatWasAsked(LocalYesNote aYes, Placed aPlaced)
    {
        if (!aPlaced.IsFound || aYes.LinkId != objFolderId)
        {
            throw ModelListReader.Failure(StudioErrorCode.BytesChanged, "That yes was for a file in another folder, so it does not count here. Press Use in Chat again.");
        }

        if (!FilesOf(aPlaced).SequenceEqual(aYes.Files))
        {
            throw ModelListReader.Failure(StudioErrorCode.BytesChanged, "The file has changed since you said yes, so that yes does not count for it. Press Use in Chat again.");
        }
    }

    /// <summary>A yes is asked only where no list can tell what a file should be, and where Chat could use it.</summary>
    private static void OnlyOwn(Placed aPlaced)
    {
        if (!aPlaced.Version.IsOwnFile)
        {
            throw ModelListReader.Failure(StudioErrorCode.InvalidRequest, "A yes is only for a whole text model of your own that no list names. This one is compared with its list; press Check files or Download.");
        }
    }

    /// <summary>A check compares files that are here with digests that are known. Anything else needs a source, and a source is asked only for a download.</summary>
    private static void OnlyWhatIsHere(Placed aPlaced)
    {
        if (aPlaced.Places.Count(aPlace => !aPlace.IsWhole) is > 0 and var vMissing)
        {
            throw ModelListReader.Failure(StudioErrorCode.ModelNotReady, $"{Count(vMissing, "file")} of this version {(vMissing == 1 ? "is" : "are")} missing or not whole. Checking downloads nothing; press Finish download to fetch what is missing.");
        }

        if (aPlaced.Definition.Files.All(aFile => aFile is { Sha256: null, GitOid: null }))
        {
            throw ModelListReader.Failure(StudioErrorCode.InvalidRequest, "No digest is known for these files, so there is nothing to check them against. Nothing was downloaded.");
        }
    }

    /// <inheritdoc/>
    public async Task<StudioModelTransfer> ResumeGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (objRunning.TryGetValue(aTransferId, out var vGoing))
        {
            return vGoing.View;
        }

        var vNote = Noted(aTransferId);
        if (vNote.Transfer.State == StudioTransferState.Completed)
        {
            return vNote.Transfer;
        }

        if (Unfinished(vNote.Transfer.VersionId) is { } vOther)
        {
            return vOther.View;
        }

        var vPlaced = await FindAsync(vNote.Transfer.VersionId, aCancellationToken).ConfigureAwait(false);
        if (!vNote.IsCheck)
        {
            NotWhereOnlyRead();
        }
        else if (vNote.Yes is { } vYes)
        {
            OnlyOwn(vPlaced);
            OnlyWhatWasAsked(vYes, vPlaced);
        }
        else
        {
            // Going on with a check is a check again, never a download.
            OnlyWhatIsHere(vPlaced);
        }

        NotBesideOlderWork(vPlaced);
        return Begin(vPlaced, vNote.Transfer, vNote.AskedVersionId, vNote.IsCheck, vNote.Yes).View;
    }

    /// <inheritdoc/>
    public async Task<StudioModelTransfer> CancelGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (objRunning.TryGetValue(aTransferId, out var vGoing))
        {
            await vGoing.Stop.CancelAsync().ConfigureAwait(false);
            await vGoing.Work.WaitAsync(aCancellationToken).ConfigureAwait(false);
        }

        return Noted(aTransferId).Transfer;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<StudioModelTransfer>> GetTransfersAsync(CancellationToken aCancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StudioModelTransfer>>([.. objState.Read(aNotes => aNotes.Transfers.ToArray()).Select(aNote => objRunning.TryGetValue(aNote.Transfer.TransferId, out var vGoing) ? vGoing.View : aNote.Transfer)]);

    private LocalTransferNote Noted(Guid aTransferId) => objState.Read(aNotes => aNotes.Transfers.Find(aNote => aNote.Transfer.TransferId == aTransferId))
        ?? throw ModelListReader.Failure(StudioErrorCode.NotFound, "That download is not in the list any more.");

    private Running? Unfinished(string aVersionId) => objRunning.Values.FirstOrDefault(aGoing => aGoing.View.VersionId == aVersionId || aGoing.Asked == aVersionId);

    /// <summary>The older TechieRag pictures and shots read the same folder; nothing is fetched into it while one of them works or waits.</summary>
    private void NotBesideOlderWork(Placed aPlaced)
    {
        if (aPlaced.Version.BytesLeft != 0 && IsInOlderUse(aPlaced))
        {
            throw ModelListReader.Failure(StudioErrorCode.InUse, "TechieRag is using or fetching files in the same folder now. Nothing was fetched; press Download again when that is over.", true);
        }
    }

    private bool IsInOlderUse(Placed aPlaced)
    {
        static bool Below(string aPath, string aFolder) => aPath == aFolder || aPath.StartsWith(aFolder + "/", StringComparison.Ordinal);
        var vFolders = objFoldersInUse().Select(aFolder => SharedModelFolder.Trim(ModelFileFacts.RealPath(aFolder))).ToArray();
        return vFolders.Length > 0 && aPlaced.Places.Select(aPlace => aPlace.Path).OfType<string>().Append(Path.Combine(objOptions.ModelRoot, aPlaced.Definition.Folder))
            .Select(ModelFileFacts.RealPath).Any(aPath => vFolders.Any(aFolder => Below(aPath, aFolder)));
    }

    private Running Begin(Placed aPlaced, StudioModelTransfer aTransfer, string aAsked, bool aIsCheck = false, LocalYesNote? aYes = null)
    {
        lock (objTransferLock)
        {
            // Two clicks that came at the same moment are one download.
            if (Unfinished(aTransfer.VersionId) is { } vOther)
            {
                return vOther;
            }

            var vGoing = new Running(aTransfer with
            {
                State = StudioTransferState.Waiting, BytesFetched = 0, Error = null, Line = "Waiting for its turn.", BytesLeft = aPlaced.Version.BytesLeft,
                BytesHere = (aPlaced.Version.SizeBytes ?? 0) - (aPlaced.Version.BytesLeft ?? aPlaced.Version.SizeBytes ?? 0),
            }, aAsked, aIsCheck, aYes);
            try
            {
                objState.Change(aNotes =>
                {
                    aNotes.Transfers.RemoveAll(aNote => aNote.Transfer.TransferId == aTransfer.TransferId);
                    aNotes.Transfers.Insert(0, new LocalTransferNote(vGoing.View, aAsked, aIsCheck, aYes));
                    if (aNotes.Transfers.Count > MostTransfers)
                    {
                        aNotes.Transfers.RemoveRange(MostTransfers, aNotes.Transfers.Count - MostTransfers);
                    }
                });
            }
            catch (Exception vFailed) when (vFailed is IOException or UnauthorizedAccessException)
            {
                throw ModelListReader.Failure(StudioErrorCode.Unknown, "TrStudio could not write down this download, so nothing was started. Look whether the disk is full, then try again.", true, vFailed);
            }

            objRunning[aTransfer.TransferId] = vGoing;
            vGoing.Work = Task.Run(() => RunAsync(vGoing, aPlaced));
            return vGoing;
        }
    }

    private async Task RunAsync(Running aGoing, Placed aPlaced)
    {
        var vHasTurn = false;
        try
        {
            await objOneDownload.WaitAsync(aGoing.Stop.Token).ConfigureAwait(false);
            vHasTurn = true;
            NotBesideOlderWork(aPlaced);
            await (aPlaced.Definition.StoreId is { } vStoreId
                ? aGoing.IsCheck ? CheckInStoreAsync(aGoing, vStoreId, aGoing.Stop.Token) : FetchFromStoreAsync(aGoing, vStoreId, aGoing.Stop.Token)
                : aGoing.IsCheck ? CheckHereAsync(aGoing, aPlaced, aGoing.Stop.Token) : FetchAloneAsync(aGoing, aPlaced, aGoing.Stop.Token)).ConfigureAwait(false);
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Completed, BytesLeft = 0, Line = aGoing.IsYes ? "The file was read. Chat can use it now." : "Every file is here and was checked." });
        }
        catch (OperationCanceledException) when (aGoing.Stop.IsCancellationRequested)
        {
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Cancelled, Line = "Stopped. What is here is kept; Resume goes on from there." });
        }
        catch (StudioContractException vFailed)
        {
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Failed, Line = vFailed.Error.Message, Error = vFailed.Error });
        }
        catch (Exception vFailed) when (vFailed is IOException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            var vIsReading = aGoing.IsCheck || aGoing.View.State == StudioTransferState.Checking;
            var vError = new StudioError(vFailed is UnauthorizedAccessException ? StudioErrorCode.PermissionDenied : StudioErrorCode.Unknown,
                vIsReading && vFailed is UnauthorizedAccessException ? "The Mac does not let TrStudio read the files of this model. They were left as they are."
                : vIsReading ? "The files could not be read through because of a problem on this Mac. They were left as they are."
                : "The download stopped because of a problem on this Mac. What is here is kept.", true, vFailed.Message);
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Failed, Line = vError.Message, Error = vError });
        }
        finally
        {
            objRunning.TryRemove(aGoing.View.TransferId, out _);
            if (vHasTurn)
            {
                objOneDownload.Release();
            }
        }
    }

    /// <summary>Lets a store fetch and check its own version; what it tells is shown under this download's ids.</summary>
    private Task FetchFromStoreAsync(Running aGoing, string aStoreId, CancellationToken aCancellationToken) =>
        StoreOf(aStoreId).FetchAsync(aStoreId, new Telling(aTold => Tell(aGoing, aGoing.View with
        {
            // Only this library ends a download, when the store's call is really over.
            State = aTold.State is StudioTransferState.Waiting or StudioTransferState.Checking ? aTold.State : StudioTransferState.Downloading,
            BytesHere = aTold.BytesHere, BytesLeft = aTold.BytesLeft, BytesFetched = aTold.BytesFetched, Line = aTold.Line,
        })), aCancellationToken);

    /// <summary>Lets a store read its own files again. This call of the store has no network.</summary>
    private Task CheckInStoreAsync(Running aGoing, string aStoreId, CancellationToken aCancellationToken)
    {
        Tell(aGoing, aGoing.View with { State = StudioTransferState.Checking, Line = "Checking the files." });
        return StoreOf(aStoreId).CheckAsync(aStoreId, aCancellationToken);
    }

    /// <summary>
    /// Fetches a version while no other app does. After the wait the folder is looked at again: what another app brought meanwhile is checked and used, and only
    /// what is still missing is fetched.
    /// </summary>
    private async Task FetchAloneAsync(Running aGoing, Placed aPlaced, CancellationToken aCancellationToken)
    {
        if (aPlaced.Definition.Folder.Length == 0)
        {
            // It lies where no list names it and is only compared there; nothing is written for it.
            await CheckHereAsync(aGoing, aPlaced, aCancellationToken).ConfigureAwait(false);
            return;
        }

        NoLinkOnTheWay(SharedModelLock.PathOf(objOptions.ModelRoot, aPlaced.Definition.Folder));
        using var vAlone = await SharedModelLock.TakeAsync(objOptions.ModelRoot, aPlaced.Definition.Folder, () => Tell(aGoing, aGoing.View with { Line = SharedModelLock.WaitingWords }), aCancellationToken).ConfigureAwait(false);
        var vNow = await FindAsync(aPlaced.Version.VersionId, aCancellationToken).ConfigureAwait(false);
        await (vNow is not { IsFound: true, Version.BytesLeft: 0 } ? FetchAsync(aGoing, vNow.Definition, aCancellationToken)
            : vNow.Definition.Files.Any(ModelListReader.NeedsList) ? LearnAsync(aGoing, vNow, aCancellationToken) : CheckHereAsync(aGoing, vNow, aCancellationToken)).ConfigureAwait(false);
    }

    private ILocalModelStore StoreOf(string aStoreId) => objStores.First(aStore => aStore.GetDefinitions().Any(aVersion => aVersion.StoreId == aStoreId));

    private sealed class Telling(Action<StudioModelTransfer> aTell) : IProgress<StudioModelTransfer>
    {
        public void Report(StudioModelTransfer value) => aTell(value);
    }

    /// <summary>
    /// Reads a file that is here and notes its digest. Whether it is TrStudio's is asked now, of the very file that was read: another one may have taken its
    /// place since the list was made. A check never makes a file TrStudio's own. One without a number, from an earlier version, stays its own only when the bytes are right.
    /// </summary>
    private async Task<string> ReadHereAsync(string aPath, LocalModelFile aFile, CancellationToken aCancellationToken)
    {
        var vStamp = StampOf(aPath);
        var vDigest = await ModelFileFacts.Sha256Async(aPath, aCancellationToken).ConfigureAwait(false);
        if (StampOf(aPath) != vStamp)
        {
            throw ModelListReader.Failure(StudioErrorCode.BytesChanged, $"{aFile.FileName} was changed or replaced while it was read. It was left as it is. Press Check files again.", true);
        }

        var vWas = NoteOf(aPath);
        var vIsRight = vWas?.Sha256 == vDigest || (aFile is not { Sha256: null, GitOid: null } && Matches(aFile, aPath, vDigest));
        Note(aPath, vDigest, vWas?.IsManaged == true && (vWas.DiskId.Length > 0 || vIsRight));
        return vDigest;
    }

    /// <summary>Compares files that are here with the digests their list gives, or reads the user's own after their yes. They are only read.</summary>
    private async Task CheckHereAsync(Running aGoing, Placed aPlaced, CancellationToken aCancellationToken)
    {
        if (aGoing.Yes is { } vAsked)
        {
            // It may have waited for its turn for long.
            OnlyWhatWasAsked(vAsked, aPlaced);
        }

        var vRead = new List<string>();
        foreach (var vPlace in aPlaced.Places.Where(aPlace => aPlace.Path is not null))
        {
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Checking, Line = $"{(aGoing.IsYes ? "Reading" : "Checking")} {vPlace.File.FileName}." });
            var vDigest = await ReadHereAsync(vPlace.Path!, vPlace.File, aCancellationToken).ConfigureAwait(false);
            vRead.Add(vDigest);
            if (vPlace.File is not { Sha256: null, GitOid: null } && !Matches(vPlace.File, vPlace.Path!, vDigest))
            {
                throw ModelListReader.Failure(StudioErrorCode.BytesChanged, $"{vPlace.File.FileName} is not the file its list names. It was left as it is.");
            }
        }

        if (aGoing.Yes is { } vGiven)
        {
            OnlyWhatWasAsked(vGiven, aPlaced);
            objState.Change(aNotes =>
            {
                aNotes.Own.RemoveAll(aNote => aNote.VersionId == aPlaced.Version.VersionId && aNote.LinkId == vGiven.LinkId);
                aNotes.Own.Add(new LocalOwnNote(aPlaced.Version.VersionId, vGiven.LinkId, vRead));
            });
        }
        else if (aGoing.IsCheck && objLookedUp.ContainsKey(aPlaced.Definition.VersionId))
        {
            // It was found by its address and lies in the shared folder already. Its list is kept, so it stays in the list of what is here. A small file the source names by
            // its git id only was compared by that, and its digest belongs to the version from now on, as after a download.
            var vWas = aPlaced.Definition;
            var vKept = vWas with { Files = [.. vWas.Files.Zip(vRead, (aFile, aDigest) => aFile.Sha256 is null && aFile.GitOid is not null ? aFile with { Sha256 = aDigest } : aFile)] };
            if (vKept.VersionId != vWas.VersionId)
            {
                vKept = WithEngine(vKept with { Completes = vWas.Completes ?? vWas.VersionId });
            }

            KeepImport(vKept);
            Tell(aGoing, aGoing.View with { VersionId = vKept.VersionId });
        }
    }

    /// <summary>After Download: reads the digests of files that are here from their source and compares the files where they are. No model file is fetched, copied or changed.</summary>
    private async Task LearnAsync(Running aGoing, Placed aPlaced, CancellationToken aCancellationToken)
    {
        Tell(aGoing, aGoing.View with { State = StudioTransferState.Checking, Line = "Reading the exact list of files from the source." });
        var vVersion = await objReader.CompleteAsync(aPlaced.Definition, aCancellationToken).ConfigureAwait(false);
        var vFiles = vVersion.Files.ToArray();
        for (var vIndex = 0; vIndex < vFiles.Length; vIndex++)
        {
            var (vFile, vPlace) = (vFiles[vIndex], aPlaced.Places.First(aPlace => aPlace.File.FileName == vFiles[vIndex].FileName));
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Checking, Line = $"Checking {vFile.FileName}." });
            var vDigest = await ReadHereAsync(vPlace.Path!, vFile, aCancellationToken).ConfigureAwait(false);
            if (!Matches(vFile, vPlace.Path!, vDigest))
            {
                throw ModelListReader.Failure(StudioErrorCode.BytesChanged, $"{vFile.FileName} is not the file its list names. It was left as it is.");
            }

            vFiles[vIndex] = vFile with { Sha256 = vDigest };
        }

        vVersion = WithEngine(vVersion with { Files = vFiles, Completes = aPlaced.Definition.Completes ?? aPlaced.Definition.VersionId });
        KeepImport(vVersion);
        Tell(aGoing, aGoing.View with { VersionId = vVersion.VersionId });
    }

    private async Task FetchAsync(Running aGoing, LocalModelDefinition aVersion, CancellationToken aCancellationToken)
    {
        PurgeRemovals();
        var vVersion = aVersion;
        if (vVersion.Files.Any(ModelListReader.NeedsList))
        {
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Downloading, Line = "Reading the exact list of files from the source." });
            vVersion = await objReader.CompleteAsync(vVersion, aCancellationToken).ConfigureAwait(false);
        }

        // Files that were removed and still wait for Undo are taken back, not fetched again.
        TakeBack(vVersion);

        // A small text file has no digest in the list, only its git id. It is fetched first, checked by that id, and its digest then belongs to the version.
        var vFiles = vVersion.Files.ToArray();
        for (var vIndex = 0; vIndex < vFiles.Length; vIndex++)
        {
            if (vFiles[vIndex] is { Sha256: null, GitOid: not null } vSmall)
            {
                vFiles[vIndex] = vSmall with { Sha256 = await MakeWholeAsync(aGoing, vVersion, vSmall, aCancellationToken).ConfigureAwait(false) };
            }
        }

        vVersion = WithEngine(vVersion with { Files = vFiles });
        if (vVersion.VersionId != aVersion.VersionId)
        {
            vVersion = vVersion with { Completes = aVersion.Completes ?? aVersion.VersionId };
        }

        // A version of the app's own list stays there; one from an address, or a completed list, is kept with the notes.
        if (vVersion.VersionId != aVersion.VersionId || objLookedUp.ContainsKey(aVersion.VersionId))
        {
            KeepImport(vVersion);
        }

        var vNow = await FindAsync(vVersion.VersionId, aCancellationToken).ConfigureAwait(false);
        aGoing.Total = vNow.Version.SizeBytes ?? 0;
        var vLeft = vNow.Version.BytesLeft ?? 0;
        Tell(aGoing, aGoing.View with { State = StudioTransferState.Downloading, VersionId = vVersion.VersionId, BytesLeft = vLeft, BytesHere = aGoing.Total - vLeft, Line = "Starting." });
        RoomFor(vLeft);

        foreach (var vFile in vVersion.Files)
        {
            await MakeWholeAsync(aGoing, vVersion, vFile, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Makes one file whole and checked: it is here already, another version holds the same content, or it is fetched from the byte it has.</summary>
    /// <returns>The digest it has.</returns>
    private async Task<string> MakeWholeAsync(Running aGoing, LocalModelDefinition aVersion, LocalModelFile aFile, CancellationToken aCancellationToken)
    {
        aCancellationToken.ThrowIfCancellationRequested();
        var vPath = OwnPath(aVersion, aFile);
        if (File.Exists(vPath))
        {
            var vNote = NoteOf(vPath);
            var vDigest = vNote?.Sha256;
            if (vDigest is null && new FileInfo(vPath).Length == aFile.SizeBytes)
            {
                Tell(aGoing, aGoing.View with { State = StudioTransferState.Checking, Line = $"Checking {aFile.FileName}." });
                vDigest = await ModelFileFacts.Sha256Async(vPath, aCancellationToken).ConfigureAwait(false);
            }

            if (vDigest is not null && Matches(aFile, vPath, vDigest))
            {
                Note(vPath, vDigest, vNote?.IsManaged == true);
                return vDigest;
            }

            if (vNote?.IsManaged != true)
            {
                throw NotOurs(vPath);
            }

            NoLinkOnTheWay(vPath);
            File.Delete(vPath);
        }

        if (await HeldElsewhereAsync(aGoing, aVersion, aFile, aCancellationToken).ConfigureAwait(false) is { } vHeld)
        {
            NoLinkOnTheWay(vPath);
            // A removed file that still waits for its Undo is on the same disk, so this is only a second name; the lock keeps it there meanwhile.
            lock (vHeld.Path.StartsWith(Path.Combine(objOptions.ModelRoot, RemovedFolder) + "/", StringComparison.Ordinal) ? objRemovalLock : new object())
            {
                ModelFileFacts.LinkOrCopy(vHeld.Path, vPath, () =>
                {
                    RoomFor(aFile.SizeBytes ?? 0);
                    DropOwnParts(vPath);
                    return NewPart(vPath);
                });
            }

            Note(vPath, vHeld.Digest, true);
            DropOwnParts(vPath);
            return vHeld.Digest;
        }

        NoLinkOnTheWay(vPath);
        var vPart = PartFor(vPath, aFile);
        await FetchFileAsync(aGoing, aFile, vPart, aCancellationToken).ConfigureAwait(false);
        Tell(aGoing, aGoing.View with { State = StudioTransferState.Checking, Line = $"Checking {aFile.FileName}." });
        var vNew = await ModelFileFacts.Sha256Async(vPart, aCancellationToken).ConfigureAwait(false);
        NoLinkOnTheWay(vPart);
        if (!objState.Read(aNotes => OwnParts(vPath, aNotes.Files)).Contains(vPart))
        {
            throw NotOurs(vPart);
        }

        if (!Matches(aFile, vPart, vNew))
        {
            var vWrong = new FileInfo(vPart).Length;
            DropOwnParts(vPath);
            if (objState.Read(aNotes => Beginning(vPath, aFile, aNotes.Files)) is { } vTheirs)
            {
                // What another program began may be why. It stays as it is, and the next Get does without it.
                objState.Change(aNotes => aNotes.Files[vPath + PartEnd] = new LocalFileNote(vTheirs.Length, vTheirs.LastWriteTimeUtc.Ticks, NoBeginning, false));
            }

            Tell(aGoing, aGoing.View with { BytesHere = aGoing.View.BytesHere - vWrong, BytesLeft = aGoing.View.BytesLeft + vWrong });
            throw ModelListReader.Failure(StudioErrorCode.BytesChanged, $"What came for {aFile.FileName} is not the file the list names, so it was thrown away. Download fetches it again.", true);
        }

        // The note comes first: a rename keeps the size and the date, so a crash in between never makes a fetched file look like somebody else's.
        var vFacts = new FileInfo(vPart);
        objState.Change(aNotes =>
        {
            aNotes.Files[vPath] = new LocalFileNote(vFacts.Length, vFacts.LastWriteTimeUtc.Ticks, vNew, true, ModelFileFacts.DiskId(vPart));
            aNotes.Files.Remove(vPart);
        });
        Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
        try
        {
            File.Move(vPart, vPath, false);
        }
        catch (IOException) when (File.Exists(vPath))
        {
            // Another app put a file there at this moment. It stays, and nothing is written over it.
            objState.Change(aNotes =>
            {
                aNotes.Files.Remove(vPath);
                aNotes.Files[vPart] = new LocalFileNote(vFacts.Length, vFacts.LastWriteTimeUtc.Ticks, string.Empty, true, ModelFileFacts.DiskId(vPart));
            });
            throw NotOurs(vPath);
        }

        SharedModelLock.TidyStaging(vPart);
        DropOwnParts(vPath);
        return vNew;
    }

    /// <summary>TrStudio writes only in its own model folder: behind a link it makes, renames and deletes nothing.</summary>
    private void NoLinkOnTheWay(string aPath)
    {
        if (IsBehindLink(aPath))
        {
            throw ModelListReader.Failure(StudioErrorCode.PermissionDenied, $"A link stands in the way to {aPath}, and TrStudio writes only in its own model folder. Nothing was fetched.");
        }
    }

    /// <summary>Notes a new name for a half file of TrStudio's own. Nobody can have it already, and it is made with CreateNew, so it never stands for another file.</summary>
    private string NewPart(string aPath)
    {
        var vPart = SharedModelLock.NewStaging(objOptions.ModelRoot, Path.GetRelativePath(objOptions.ModelRoot, aPath), PartEnd);
        NoLinkOnTheWay(vPart);
        Directory.CreateDirectory(Path.GetDirectoryName(vPart)!);
        objState.Change(aNotes =>
        {
            ForgetGoneParts(aNotes, aPath);
            aNotes.Files[vPart] = new LocalFileNote(0, 0, string.Empty, true);
        });
        return vPart;
    }

    /// <summary>The half file to go on with: TrStudio's own, or a new one. A new one starts with a copy of what another program began; that file is only read.</summary>
    private string PartFor(string aPath, LocalModelFile aFile)
    {
        if (objState.Read(aNotes => OwnParts(aPath, aNotes.Files)) is [var vOwn, ..])
        {
            return vOwn;
        }

        if (objState.Read(aNotes => Beginning(aPath, aFile, aNotes.Files)) is not { } vTheirs)
        {
            return NewPart(aPath);
        }

        try
        {
            using var vHeld = new FileStream(vTheirs.FullName, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        catch (IOException vHeld) when (File.Exists(vTheirs.FullName))
        {
            throw ModelListReader.Failure(StudioErrorCode.InUse, $"Something else is writing {vTheirs.Name} now, so nothing was fetched. Press Download again when that is over.", true, vHeld);
        }

        // In the same model folder, so on the same disk: on a Mac's own disk this takes no room and no time.
        var vPart = NewPart(aPath);
        try
        {
            File.Copy(vTheirs.FullName, vPart, false);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(vPart, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }
        }
        catch (Exception vFailed) when (vFailed is IOException or UnauthorizedAccessException)
        {
            DropOwnParts(aPath);
            throw ModelListReader.Failure(StudioErrorCode.Unknown, $"What another program began of {aFile.FileName} could not be copied, so nothing was fetched. It was left as it is.", true, vFailed);
        }

        return vPart;
    }

    /// <summary>Takes away TrStudio's own half files of a file, and their notes. Another program's is never among them.</summary>
    private void DropOwnParts(string aPath)
    {
        foreach (var vPart in objState.Read(aNotes => OwnParts(aPath, aNotes.Files)).Where(aPart => !IsBehindLink(aPart)))
        {
            File.Delete(vPart);
            SharedModelLock.TidyStaging(vPart);
        }

        if (objState.Read(aNotes => aNotes.Files.Any(aNote => aNote.Value.IsManaged && IsPartOf(aNote.Key, aPath))))
        {
            objState.Change(aNotes => ForgetGoneParts(aNotes, aPath));
        }
    }

    private static StudioContractException NotOurs(string aPath) =>
        ModelListReader.Failure(StudioErrorCode.InUse, $"Another file stands at {aPath}, and TrStudio did not put it there. It was left as it is. Move it away, then press Download again.");

    private void RoomFor(long aBytes)
    {
        if (aBytes > 0 && objOptions.FreeBytes(objOptions.ModelRoot) is { } vFree && vFree < aBytes + Math.Min(SpareDisk, aBytes))
        {
            throw ModelListReader.Failure(StudioErrorCode.NotEnoughDisk, $"The disk has {Size(vFree)} free, and this needs {Size(aBytes)} and some room to spare. Nothing was fetched.", true);
        }
    }

    /// <summary>Looks for a checked file with the same digest anywhere the notes know, and for one of the same size in the shared folder, which is checked first.</summary>
    private async Task<(string Path, string Digest)?> HeldElsewhereAsync(Running aGoing, LocalModelDefinition aVersion, LocalModelFile aFile, CancellationToken aCancellationToken)
    {
        if (aFile.Sha256 is not { } vWanted)
        {
            return null;
        }

        var vKnown = objState.Read(aNotes => aNotes.Files.Where(aNote => aNote.Value.Sha256 == vWanted).Select(aNote => aNote.Key).ToArray());
        // An earlier version noted files of other folders, too. They are used for nothing any more, also when they could still be read.
        if (vKnown.FirstOrDefault(aPath => SharedModelFolder.IsBelow(objOptions.ModelRoot, aPath) && NoteOf(aPath) is not null) is { } vPath)
        {
            return (vPath, vWanted);
        }

        // A removed file that still waits for its Undo is the same file, too.
        if (objState.Read(aNotes => aNotes.Removals.SelectMany(aRemoval => aRemoval.Files).Where(aRemoved => aRemoved.Sha256 == vWanted).ToArray())
            .FirstOrDefault(aRemoved => IsRemovedFile(aRemoved) && !IsBehindLink(aRemoved.To)) is { } vRemoved)
        {
            return (vRemoved.To, vWanted);
        }

        var vRead = await Task.Run(() => Read([aVersion], aCancellationToken), aCancellationToken).ConfigureAwait(false);
        foreach (var vPlace in vRead.Placed.SelectMany(aPlaced => aPlaced.Places).Where(aPlace => aPlace is { IsWhole: true, Path: not null } && (aPlace.Digest is null || aPlace.Digest == vWanted) && aPlace.File.SizeBytes == aFile.SizeBytes && aPlace.File.Sha256 == vWanted))
        {
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Checking, Line = $"Checking {aFile.FileName}, which is on this Mac already." });
            var vDigest = await ModelFileFacts.Sha256Async(vPlace.Path!, aCancellationToken).ConfigureAwait(false);
            Note(vPlace.Path!, vDigest, false);
            if (vDigest == vWanted)
            {
                return (vPlace.Path!, vDigest);
            }
        }

        // A piece may stand in the shared folder where no version lists it, such as the words of a voice model beside another model.
        foreach (var vFound in SharedModelFolder.Read(objOptions.ModelRoot, aCancellationToken)
            .Where(aFound => aFound.Size == aFile.SizeBytes && Path.GetFileName(aFound.Path) == Path.GetFileName(aFile.FileName) && NoteOf(aFound.FullPath) is null))
        {
            var vDigest = await ModelFileFacts.Sha256Async(vFound.FullPath, aCancellationToken).ConfigureAwait(false);
            Note(vFound.FullPath, vDigest, false);
            if (vDigest == vWanted)
            {
                return (vFound.FullPath, vDigest);
            }
        }

        return null;
    }

    /// <summary>Fetches a file into its part, from the byte the part has. The bytes that come are counted as they are written.</summary>
    private async Task FetchFileAsync(Running aGoing, LocalModelFile aFile, string aPart, CancellationToken aCancellationToken)
    {
        if (aFile.SourceAddress is not { } vAddress)
        {
            throw ModelListReader.Failure(StudioErrorCode.InvalidRequest, $"{aFile.FileName} is missing, and TrStudio does not know where it comes from.");
        }

        NoLinkOnTheWay(aPart);
        if (new FileInfo(aPart) is { Exists: true } vThere && vThere.Length > aFile.SizeBytes)
        {
            File.Delete(aPart);
        }

        // The part is held alone from here on, before its length is read: nobody else can add bytes to it at the same time.
        var vIsNew = !File.Exists(aPart);
        FileStream vPart;
        try
        {
            vPart = new FileStream(aPart, vIsNew ? FileMode.CreateNew : FileMode.Open, FileAccess.Write, FileShare.None);
            vPart.Seek(0, SeekOrigin.End);
        }
        catch (IOException vHeld) when (File.Exists(aPart))
        {
            throw ModelListReader.Failure(StudioErrorCode.InUse, $"Something else is writing {Path.GetFileName(aPart)} now, so nothing was fetched. Press Download again when that is over.", true, vHeld);
        }

        try
        {
            await using (vPart.ConfigureAwait(false))
            {
                // It is held now, so its number is the number of the file that is written.
                var vKept = objState.Read(aNotes => aNotes.Files.GetValueOrDefault(aPart));
                if (vKept?.IsManaged != true || (!vIsNew && !ModelFileFacts.IsSame(vKept.DiskId, aPart)))
                {
                    throw NotOurs(aPart);
                }

                if (ModelFileFacts.DiskId(aPart) is var vNumber && vNumber != vKept.DiskId)
                {
                    objState.Change(aNotes => aNotes.Files[aPart] = vKept with { DiskId = vNumber });
                }

                await FillAsync(aGoing, aFile, vAddress, vPart, aCancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (vIsNew && new FileInfo(aPart) is { Exists: true, Length: 0 })
            {
                File.Delete(aPart);
                SharedModelLock.TidyStaging(aPart);
            }
        }
    }

    private async Task FillAsync(Running aGoing, LocalModelFile aFile, string aAddress, FileStream aTo, CancellationToken aCancellationToken)
    {
        var vAddress = aAddress;
        var vHere = aTo.Length;
        if (vHere > 0 && vHere == aFile.SizeBytes)
        {
            return;
        }

        try
        {
            using var vClient = objHttp();
            using var vAnswer = await Limited(aLimited => objReader.SendAsync(vClient, vAddress, vHere, aLimited), aCancellationToken).ConfigureAwait(false);
            if (!vAnswer.IsSuccessStatusCode)
            {
                throw ModelListReader.Refused(vAnswer.StatusCode, vAddress);
            }

            var vGoesOn = vAnswer.StatusCode == HttpStatusCode.PartialContent && vAnswer.Content.Headers.ContentRange?.From == vHere;
            if (vHere > 0 && !vGoesOn)
            {
                // The source does not go on from a byte. What is here is not thrown away for it; the user decides by starting again.
                throw ModelListReader.Failure(StudioErrorCode.NetworkFailed, $"{new Uri(vAddress).Host} did not go on from the byte that is here, so nothing was fetched twice. What is here is kept; try again later.", true);
            }

            await using var vFrom = await vAnswer.Content.ReadAsStreamAsync(aCancellationToken).ConfigureAwait(false);
            var vBuffer = new byte[1 << 18];
            Tell(aGoing, aGoing.View with { State = StudioTransferState.Downloading });
            while (await Limited(aLimited => vFrom.ReadAsync(vBuffer, aLimited).AsTask(), aCancellationToken).ConfigureAwait(false) is > 0 and var vCame)
            {
                try
                {
                    await aTo.WriteAsync(vBuffer.AsMemory(0, vCame), CancellationToken.None).ConfigureAwait(false);
                    await aTo.FlushAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (IOException vFull)
                {
                    throw ModelListReader.Failure(StudioErrorCode.NotEnoughDisk, $"The disk did not take more of {aFile.FileName}. What is here is kept. Make room, then press Resume.", true, vFull);
                }

                vHere += vCame;
                aGoing.View = aGoing.View with
                {
                    BytesFetched = aGoing.View.BytesFetched + vCame, BytesHere = aGoing.View.BytesHere + vCame, BytesLeft = aGoing.View.BytesLeft is { } vLeft ? Math.Max(0, vLeft - vCame) : null,
                    Line = aFile.SizeBytes is { } vSize ? $"Downloading {aFile.FileName}: {Size(vHere)} of {Size(vSize)}." : $"Downloading {aFile.FileName}: {Size(vHere)}.",
                };
            }
        }
        catch (Exception vGone) when (vGone is HttpRequestException or IOException and not (FileNotFoundException or DirectoryNotFoundException))
        {
            throw ModelListReader.Failure(StudioErrorCode.NetworkFailed, $"The connection to {new Uri(vAddress).Host} broke. What is here is kept; Resume goes on from there.", true, vGone);
        }

        if (aFile.SizeBytes is { } vExpected && vHere < vExpected)
        {
            throw ModelListReader.Failure(StudioErrorCode.NetworkFailed, $"{new Uri(vAddress).Host} ended before the file was whole. What is here is kept; Resume goes on from there.", true);
        }
    }

    /// <summary>Waits for one step of the network, but not for ever: a source that stands still is a failure that can be resumed.</summary>
    private async Task<T> Limited<T>(Func<CancellationToken, Task<T>> aStep, CancellationToken aCancellationToken)
    {
        using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vLimit.CancelAfter(objOptions.Stall);
        try
        {
            return await aStep(vLimit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException vLate) when (!aCancellationToken.IsCancellationRequested)
        {
            throw ModelListReader.Failure(StudioErrorCode.NetworkFailed, "The source stopped sending. What is here is kept; Resume goes on from there.", true, vLate);
        }
    }

    private static bool Matches(LocalModelFile aFile, string aPath, string aDigest) =>
        aFile.Sha256 is { } vWanted ? aDigest == vWanted : aFile.GitOid is { } vOid ? new FileInfo(ModelFileFacts.RealPath(aPath)).Length == aFile.SizeBytes && ModelFileFacts.GitOid(aPath) == vOid : aFile.SizeBytes is null || new FileInfo(ModelFileFacts.RealPath(aPath)).Length == aFile.SizeBytes;

    /// <summary>What is noted about a file, only while it is the same file and has the size and date it had then.</summary>
    private LocalFileNote? NoteOf(string aPath)
    {
        var vFacts = new FileInfo(ModelFileFacts.RealPath(aPath));
        return vFacts.Exists && objState.Read(aNotes => aNotes.Files.GetValueOrDefault(aPath)) is { } vNote && vNote.Size == vFacts.Length && vNote.Ticks == vFacts.LastWriteTimeUtc.Ticks && ModelFileFacts.IsSame(vNote.DiskId, aPath) ? vNote : null;
    }

    /// <summary>Shows a step; a new state or another version id is also written down, so it survives a restart.</summary>
    private void Tell(Running aGoing, StudioModelTransfer aView)
    {
        var vWrite = aView.State != aGoing.View.State || aView.VersionId != aGoing.View.VersionId;
        aGoing.View = aView;
        if (vWrite)
        {
            objState.Show(aNotes =>
            {
                var vIndex = aNotes.Transfers.FindIndex(aNote => aNote.Transfer.TransferId == aView.TransferId);
                if (vIndex >= 0)
                {
                    aNotes.Transfers[vIndex] = aNotes.Transfers[vIndex] with { Transfer = aView };
                }
            });
        }
    }
}
