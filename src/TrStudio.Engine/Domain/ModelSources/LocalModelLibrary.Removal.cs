using System.Collections.Concurrent;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// Removal with preview, a second look and Undo (REQ-FN-196). A removed file is moved beside the models, so Undo is a rename; it is deleted when
/// its undo time is over. A file that TrStudio did not fetch, that changed since, or that another version uses is never moved.
/// </summary>
public sealed partial class LocalModelLibrary
{
    private const string RemovedFolder = "trstudio/.removed";
    private readonly object objRemovalLock = new();
    private readonly ConcurrentDictionary<Guid, Preview> objPreviews = new();

    private sealed record Preview(string UserId, StudioModelRemovalPreview Shown, IReadOnlyList<LocalRemovedFile> Files, string? StoreId = null, string? StorePreviewId = null);

    /// <inheritdoc/>
    public async Task<StudioModelRemovalPreview> PreviewRemovalAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var (vPlaced, vRead) = await FindInAsync(aVersionId, aCancellationToken).ConfigureAwait(false);
        var vPreview = vPlaced.Definition.StoreId is { } vStoreId ? await LookInStoreAsync(vPlaced, vStoreId, aUserId, aCancellationToken).ConfigureAwait(false) : Look(vPlaced, vRead, aUserId);
        foreach (var vOld in objPreviews.Where(aOld => aOld.Value.Shown.ExpiresUtc < Now()))
        {
            objPreviews.TryRemove(vOld.Key, out _);
        }

        objPreviews[vPreview.Shown.PreviewId] = vPreview;
        return vPreview.Shown;
    }

    /// <inheritdoc/>
    public async Task<StudioModelRemoval> ConfirmRemovalAsync(Guid aPreviewId, string aUserId, CancellationToken aCancellationToken = default)
    {
        NotWhereOnlyRead();
        if (!objPreviews.TryGetValue(aPreviewId, out var vPreview) || vPreview.UserId != aUserId)
        {
            throw ModelListReader.Failure(StudioErrorCode.NotFound, "That preview is not there any more. Look at what would be removed again.");
        }

        if (vPreview.Shown.ExpiresUtc < Now())
        {
            throw ModelListReader.Failure(StudioErrorCode.PreviewExpired, "That preview is too old. Look at what would be removed again.");
        }

        if (vPreview.Shown.Refusal is { } vRefused)
        {
            // What was refused was never shown as something that goes. A new look shows it.
            throw new StudioContractException(vRefused);
        }

        var vPlaced = await FindAsync(vPreview.Shown.VersionId, aCancellationToken).ConfigureAwait(false);
        if (vPreview is { StoreId: { } vStoreId, StorePreviewId: { } vStorePreview })
        {
            return await RemoveFromStoreAsync(vPreview, vPlaced, vStoreId, vStorePreview, aCancellationToken).ConfigureAwait(false);
        }

        return await Task.Run(() => Remove(vPreview, aCancellationToken), aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads everything once more and moves the files, all of them or none.</summary>
    private StudioModelRemoval Remove(Preview aPreview, CancellationToken aCancellationToken)
    {
        var (aPreviewId, aUserId) = (aPreview.Shown.PreviewId, aPreview.UserId);
        lock (objRemovalLock)
        {
            var (vPlaced, vRead) = FindIn(aPreview.Shown.VersionId, aCancellationToken);
            var vNow = Look(vPlaced, vRead, aUserId);
            if (vNow.Shown.Refusal is { } vNo)
            {
                throw new StudioContractException(vNo);
            }

            if (!vNow.Files.Select(aFile => aFile with { To = string.Empty }).SequenceEqual(aPreview.Files.Select(aFile => aFile with { To = string.Empty })))
            {
                throw ModelListReader.Failure(StudioErrorCode.PreviewExpired, "The files changed since you looked. Look at what would be removed again.");
            }

            // The same question Undo asks, for every place a file would wait in and before the first one moves: behind a link nothing could come back.
            if (vNow.Files.FirstOrDefault(aFile => IsBehindLink(Waits(aPreviewId, aFile.From))) is not null)
            {
                throw ModelListReader.Failure(StudioErrorCode.PermissionDenied, $"A link stands in the way to {Path.Combine(objOptions.ModelRoot, RemovedFolder)}, where removed files wait for Undo, so nothing was removed. Take the link away, then try again.", true);
            }

            // Another app may be fetching into this very folder now.
            using var vAlone = SharedModelLock.TryTake(objOptions.ModelRoot, vPlaced.Definition.Folder)
                ?? throw ModelListReader.Failure(StudioErrorCode.InUse, $"{SharedModelLock.WaitingWords} Nothing was removed; try again when that is over.", true);
            if (!objPreviews.TryRemove(aPreviewId, out _))
            {
                throw ModelListReader.Failure(StudioErrorCode.NotFound, "That preview was used already.");
            }

            // The note is written before the first file moves, so a crash in between can still be undone.
            var vRemoval = new StudioModelRemoval { RemovalId = aPreviewId, VersionId = aPreview.Shown.VersionId, RemovedUtc = Now(), UndoUntilUtc = Now() + objOptions.UndoPeriod };
            var vNote = new LocalRemovalNote(vRemoval, aUserId, vNow.Files.Select(aFile => aFile with { To = Waits(aPreviewId, aFile.From) }).ToArray());
            Write(vNote);
            try
            {
                foreach (var vFile in vNote.Files)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(vFile.To)!);
                    File.Move(vFile.From, vFile.To, false);
                }
            }
            catch (Exception vFailed) when (vFailed is IOException or UnauthorizedAccessException)
            {
                PutBack(vNote);
                throw ModelListReader.Failure(StudioErrorCode.Unknown, "A file could not be moved, so nothing was removed. Everything is where it was.", true, vFailed);
            }

            // Its old downloads are over, too: a stopped one would hold files for a version nobody wants any more. A part that comes back by Undo is noted again.
            objState.Show(aNotes =>
            {
                aNotes.Transfers.RemoveAll(aTransfer => !objRunning.ContainsKey(aTransfer.Transfer.TransferId) && (aTransfer.Transfer.VersionId == vRemoval.VersionId || aTransfer.AskedVersionId == vRemoval.VersionId));
                foreach (var vPart in vNote.Files.Where(aFile => aFile.From.EndsWith(PartEnd, StringComparison.Ordinal)))
                {
                    aNotes.Files.Remove(vPart.From);
                }
            });
            return vRemoval;
        }
    }

    /// <inheritdoc/>
    public async Task<StudioModelVersion> UndoRemovalAsync(Guid aRemovalId, string aUserId, CancellationToken aCancellationToken = default)
    {
        aCancellationToken.ThrowIfCancellationRequested();
        NotWhereOnlyRead();
        var vNote = objState.Read(aNotes => aNotes.Removals.Find(aRemoval => aRemoval.Removal.RemovalId == aRemovalId && aRemoval.UserId == aUserId))
            ?? throw ModelListReader.Failure(StudioErrorCode.NotFound, "That removal is not there any more.");
        if (vNote.Removal.UndoUntilUtc < Now())
        {
            throw ModelListReader.Failure(StudioErrorCode.PreviewExpired, "The time to undo this is over. Download the version again.");
        }

        var vPlaced = await FindAsync(vNote.Removal.VersionId, aCancellationToken).ConfigureAwait(false);
        if (Unfinished(vNote.Removal.VersionId) is not null || IsInOlderUse(vPlaced))
        {
            throw ModelListReader.Failure(StudioErrorCode.InUse, "Files of this version are being downloaded, checked or used now. Nothing was put back; press Undo again when that is over.", true);
        }

        if (IsStores(vNote))
        {
            var vStoreId = vNote.StoreId ?? vPlaced.Definition.StoreId!;
            if (await WaitingInStoreAsync(vNote, vStoreId, aCancellationToken).ConfigureAwait(false) is { } vWaiting)
            {
                await StoreOf(vStoreId).UndoAsync(vWaiting.RemovalId, aCancellationToken).ConfigureAwait(false);
            }
            else if (vPlaced.Places.All(aPlace => aPlace.Here == 0))
            {
                throw ModelListReader.Failure(StudioErrorCode.NotFound, "The removed files are gone, so this cannot be undone. Download the version again.");
            }

            Forget(vNote);
        }
        else
        {
            PutBack(vNote);
        }

        return await GetVersionAsync(vNote.Removal.VersionId, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>The removals a user can still undo, newest first; they are read from the notes, so they are there after a restart, too.</summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Cancels the read.</param>
    /// <returns>The removals.</returns>
    public async Task<IReadOnlyList<StudioModelRemoval>> GetRemovalsAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        var vShown = new List<StudioModelRemoval>();
        foreach (var vNote in objState.Read(aNotes => aNotes.Removals.Where(aRemoval => aRemoval.UserId == aUserId && aRemoval.Removal.UndoUntilUtc >= Now()).Reverse().ToArray()))
        {
            // A note is written before anything moves. Where nothing moved in the end there is nothing to undo.
            if (vNote.StoreRemovalId is not null || (vNote.StoreId is { } vStoreId
                ? await WaitingInStoreAsync(vNote, vStoreId, aCancellationToken).ConfigureAwait(false) is not null : vNote.Files.Any(aFile => SharedModelFolder.IsBelow(objOptions.ModelRoot, aFile.To) && File.Exists(aFile.To))))
            {
                vShown.Add(vNote.Removal);
            }
        }

        return vShown;
    }

    private static bool IsStores(LocalRemovalNote aNote) => aNote.StoreRemovalId is not null || aNote.StoreId is not null;

    /// <summary>The store's removal a note belongs to; null when the store has none, because it moved nothing or put it back already.</summary>
    private async Task<LocalStoreRemoved?> WaitingInStoreAsync(LocalRemovalNote aNote, string aStoreId, CancellationToken aCancellationToken)
    {
        var vAll = await StoreOf(aStoreId).RemovalsAsync(aCancellationToken).ConfigureAwait(false);
        if (aNote.StoreRemovalId is { } vId)
        {
            return vAll.FirstOrDefault(aRemoved => aRemoved.RemovalId == vId);
        }

        // The store never told its id: it is the removal of this version that came after the note and that no other note names.
        var vOthers = objState.Read(aNotes => aNotes.Removals.Select(aRemoval => aRemoval.StoreRemovalId).ToHashSet());
        return vAll.Where(aRemoved => aRemoved.StoreId == aStoreId && aRemoved.RemovedUtc >= aNote.Removal.RemovedUtc.AddSeconds(-1) && !vOthers.Contains(aRemoved.RemovalId)).MinBy(aRemoved => aRemoved.RemovedUtc);
    }

    /// <summary>Writes a removal down before anything moves. When it cannot be written, nothing is removed.</summary>
    private void Write(LocalRemovalNote aNote)
    {
        try
        {
            objState.Change(aNotes => aNotes.Removals.Add(aNote));
        }
        catch (Exception vFailed) when (vFailed is IOException or UnauthorizedAccessException)
        {
            throw ModelListReader.Failure(StudioErrorCode.Unknown, "TrStudio could not write down this removal, so nothing was removed. Look whether the disk is full, then try again.", true, vFailed);
        }
    }

    /// <summary>The store says which files can go; whether the version is in use or being fetched is asked here, for all modules.</summary>
    private async Task<Preview> LookInStoreAsync(Placed aPlaced, string aStoreId, string aUserId, CancellationToken aCancellationToken)
    {
        var vVersion = aPlaced.Version;
        var vHere = vVersion.Parts.Where((_, aIndex) => aPlaced.Places[aIndex].Here > 0).ToArray();
        var vNo = Busy(aPlaced, vHere.Length);
        var vStore = vNo is null ? await StoreOf(aStoreId).PreviewAsync(aStoreId, aCancellationToken).ConfigureAwait(false) : null;
        vNo ??= vStore!.Refusal;
        return new Preview(aUserId, new StudioModelRemovalPreview
        {
            PreviewId = Guid.NewGuid(), VersionId = vVersion.VersionId, Refusal = vNo, ExpiresUtc = Now() + objOptions.PreviewLifetime, BytesFreed = vNo is null ? vStore!.BytesFreed : 0,
            Removes = vNo is null ? [.. vHere.Where(aPart => vStore!.Removes.Contains(aPart.FileName))] : [], Keeps = [.. vHere.Where(aPart => vNo is not null || !vStore!.Removes.Contains(aPart.FileName)),
                .. (vStore?.Foreign ?? []).Select(aFile => new StudioModelPart { Role = "other", FileName = Path.GetFileName(aFile.Path), LocalPath = aFile.Path, SizeBytes = aFile.Bytes, BytesHere = aFile.Bytes })],
        }, [], aStoreId, vStore?.PreviewId ?? string.Empty);
    }

    private async Task<StudioModelRemoval> RemoveFromStoreAsync(Preview aPreview, Placed aPlaced, string aStoreId, string aStorePreview, CancellationToken aCancellationToken)
    {
        if ((aPreview.Shown.Refusal ?? Busy(aPlaced, aPlaced.Places.Count(aPlace => aPlace.Here > 0))) is { } vNo)
        {
            throw new StudioContractException(vNo);
        }

        if (!objPreviews.TryRemove(aPreview.Shown.PreviewId, out _))
        {
            throw ModelListReader.Failure(StudioErrorCode.NotFound, "That preview was used already.");
        }

        // As with this library's own files the note comes first. What the store answers is added after; if that is lost, the note still finds the store's removal.
        var vNote = new LocalRemovalNote(new StudioModelRemoval { RemovalId = aPreview.Shown.PreviewId, VersionId = aPreview.Shown.VersionId, RemovedUtc = Now(), UndoUntilUtc = Now() + objOptions.UndoPeriod }, aPreview.UserId, [], null, aStoreId);
        Write(vNote);
        try
        {
            var vRemoved = await StoreOf(aStoreId).RemoveAsync(aStorePreview, aCancellationToken).ConfigureAwait(false);
            var vDone = vNote with { Removal = vNote.Removal with { UndoUntilUtc = vRemoved.UndoUntilUtc }, StoreRemovalId = vRemoved.RemovalId };
            objState.Show(aNotes => aNotes.Removals[aNotes.Removals.FindIndex(aRemoval => aRemoval.Removal.RemovalId == vNote.Removal.RemovalId)] = vDone);
            return vDone.Removal;
        }
        catch (StudioContractException)
        {
            // The store refused. The note goes only when the store says that nothing of it waits.
            if (await WaitingInStoreAsync(vNote, aStoreId, CancellationToken.None).ConfigureAwait(false) is null)
            {
                objState.Show(aNotes => aNotes.Removals.RemoveAll(aRemoval => aRemoval.Removal.RemovalId == vNote.Removal.RemovalId));
            }

            throw;
        }
    }

    /// <summary>Why a version cannot be removed now, whoever keeps it.</summary>
    private StudioError? Busy(Placed aPlaced, int aFilesHere) => aFilesHere == 0 ? new StudioError(StudioErrorCode.InvalidRequest, "None of its files are on this Mac.")
        : objUse?.IsInUse(aPlaced.Version.VersionId) == true || IsInOlderUse(aPlaced) ? new StudioError(StudioErrorCode.InUse, "This version is in use now. Remove it when nothing runs or waits with it.", true)
        : Unfinished(aPlaced.Version.VersionId) is not null ? new StudioError(StudioErrorCode.InUse, "This version is being downloaded or checked. Stop that first.", true) : null;

    private Preview Look(Placed aPlaced, Reading aRead, string aUserId)
    {
        var vVersion = aPlaced.Version;
        var vFiles = new Dictionary<string, LocalRemovedFile>();
        var vGoes = new HashSet<string>();
        var vWaiting = objState.Read(aNotes => aNotes.Removals.SelectMany(aRemoval => aRemoval.Files).Select(aFile => aFile.To).ToArray()).Where(File.Exists).ToLookup(ModelFileFacts.Identity);
        for (var vIndex = 0; vIndex < aPlaced.Places.Count; vIndex++)
        {
            // Only a file with a note that still fits it is ours, and a part this library began. A content nobody else needs goes with every name an earlier version left it.
            var vPart = vVersion.Parts[vIndex];
            if (aPlaced.IsFound || aPlaced.Places[vIndex] is not { IsManaged: true, Path: not null, Here: > 0 } || vPart.IsShared)
            {
                continue;
            }

            var vNames = aRead.Placed.Where(aOther => !aOther.IsFound && aOther.Definition.StoreId is null)
                .SelectMany(aOther => aOther.Places.Where((aPlace, aIndex) => aPlace is { IsManaged: true, Path: not null, Here: > 0 } && aOther.Version.Parts[aIndex].PartId == vPart.PartId))
                .Select(aPlace => (Place: aPlace, Facts: new FileInfo(aPlace.OnDisk!))).Where(aName => aName.Facts.Exists).DistinctBy(aName => aName.Facts.FullName).ToArray();
            if (vNames.Length == 0 || vNames.Any(aName => IsBehindLink(aName.Facts.FullName))
                || vNames.GroupBy(aName => ModelFileFacts.Identity(aName.Facts.FullName)).Any(aSame => ModelFileFacts.Names(aSame.First().Facts.FullName) > aSame.Count() + vWaiting[aSame.Key].Count()))
            {
                // A link leads to it, or another program has the same file under a name of its own.
                continue;
            }

            vGoes.Add(vPart.FileName);
            foreach (var (vPlace, vFacts) in vNames)
            {
                vFiles[vFacts.FullName] = new LocalRemovedFile(vFacts.FullName, string.Empty, vFacts.Length, vFacts.LastWriteTimeUtc.Ticks, vPlace.IsWhole ? vPlace.Digest ?? string.Empty : string.Empty, ModelFileFacts.DiskId(vFacts.FullName));
            }
        }

        var vHere = vVersion.Parts.Where((_, aIndex) => aPlaced.Places[aIndex].Here > 0).ToArray();
        var vNo = Busy(aPlaced, vHere.Length) is { } vBusy ? vBusy
            : vFiles.Count > 0 ? null
            : vVersion.Keeper == StudioModelKeeper.TrStudio ? new StudioError(StudioErrorCode.InUse, "Every file of it is used by another version or another program too, or stands behind a link, so nothing can go.")
            : new StudioError(StudioErrorCode.PermissionDenied, "TrStudio did not fetch these files, so it only reads them. Another app may use them; remove them with the app that fetched them.");
        return new Preview(aUserId, new StudioModelRemovalPreview
        {
            PreviewId = Guid.NewGuid(), VersionId = vVersion.VersionId, Refusal = vNo, ExpiresUtc = Now() + objOptions.PreviewLifetime,
            Removes = vNo is null ? [.. vHere.Where(aPart => vGoes.Contains(aPart.FileName))] : [], Keeps = [.. vHere.Where(aPart => vNo is not null || !vGoes.Contains(aPart.FileName))],
            BytesFreed = vNo is null ? vFiles.Values.DistinctBy(aFile => ModelFileFacts.Identity(aFile.From)).Sum(aFile => aFile.Size) : 0,
        }, vNo is null ? [.. vFiles.Values] : []);
    }

    /// <summary>Whether a link stands anywhere between the model folder and the file. What is behind one is not in TrStudio's keeping.</summary>
    private bool IsBehindLink(string aPath)
    {
        // A note of an earlier version may name a place outside the shared folder. Nothing is moved or deleted there either.
        if (!SharedModelFolder.IsBelow(objOptions.ModelRoot, aPath))
        {
            return true;
        }

        // Every step is looked at by itself, so a link is seen also when the file, or what the link leads to, is not there.
        for (var vStep = aPath; vStep is not null && vStep.Length > objOptions.ModelRoot.TrimEnd('/').Length; vStep = Path.GetDirectoryName(vStep))
        {
            if (new FileInfo(vStep).LinkTarget is not null)
            {
                return true;
            }
        }

        return File.Exists(aPath) && ModelFileFacts.RealPath(aPath).Normalize() != Path.Combine(ModelFileFacts.RealPath(objOptions.ModelRoot), Path.GetRelativePath(objOptions.ModelRoot, aPath)).Normalize();
    }

    /// <summary>Whether what waits is still the very file that was removed: its size, its date and its place on the disk.</summary>
    private static bool IsRemovedFile(LocalRemovedFile aFile) =>
        new FileInfo(aFile.To) is { Exists: true } vFacts && vFacts.Length == aFile.Size && vFacts.LastWriteTimeUtc.Ticks == aFile.Ticks && ModelFileFacts.IsSame(aFile.DiskId, aFile.To);

    /// <summary>Puts a removal's files back where they were, all of them or none; a file that is there now is never written over.</summary>
    private void PutBack(LocalRemovalNote aNote)
    {
        lock (objRemovalLock)
        {
            var vWaiting = aNote.Files.Where(aFile => File.Exists(aFile.To)).ToArray();
            if (vWaiting.FirstOrDefault(aFile => File.Exists(aFile.From) || Directory.Exists(aFile.From)) is { } vTaken)
            {
                throw ModelListReader.Failure(StudioErrorCode.InUse, $"A file stands at {vTaken.From} now. It was left as it is, and the removed files still wait.", true);
            }

            if (aNote.Files.Any(aFile => !File.Exists(aFile.To) && !File.Exists(aFile.From)))
            {
                throw ModelListReader.Failure(StudioErrorCode.NotFound, "Some of the removed files are gone, so this cannot be undone. Download the version again.");
            }

            // The same questions as before a removal, for every file and before the first one moves.
            if (vWaiting.FirstOrDefault(aFile => IsBehindLink(aFile.To) || IsBehindLink(aFile.From)) is { } vLinked)
            {
                throw ModelListReader.Failure(StudioErrorCode.PermissionDenied, $"A link stands in the way to {vLinked.From} now, so nothing was put back. The removed files still wait.", true);
            }

            if (vWaiting.FirstOrDefault(aFile => !IsRemovedFile(aFile)) is { } vOther)
            {
                throw ModelListReader.Failure(StudioErrorCode.BytesChanged, $"{vOther.To} is not the file that was removed. It was left as it is, and nothing was put back.");
            }

            var vMoved = new Stack<LocalRemovedFile>();
            try
            {
                foreach (var vFile in vWaiting)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(vFile.From)!);
                    File.Move(vFile.To, vFile.From, false);
                    vMoved.Push(vFile);
                }
            }
            catch (Exception vFailed) when (vFailed is IOException or UnauthorizedAccessException)
            {
                WaitAgain(vMoved);
                throw ModelListReader.Failure(StudioErrorCode.Unknown, "A file could not be put back, so all of them wait as before. Press Undo again.", true, vFailed);
            }

            foreach (var vPart in vWaiting.Where(aFile => aFile.From.EndsWith(PartEnd, StringComparison.Ordinal)))
            {
                objState.Show(aNotes => aNotes.Files[vPart.From] = new LocalFileNote(0, 0, string.Empty, true, vPart.DiskId));
            }

            Forget(aNote);
        }
    }

    /// <summary>Takes files that were put back to where they waited, so a half way back is none. One that will not go stays where it was before the removal, and the next Undo counts it as back.</summary>
    private static void WaitAgain(IEnumerable<LocalRemovedFile> aMoved)
    {
        foreach (var vFile in aMoved)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(vFile.To)!);
                File.Move(vFile.From, vFile.To, false);
            }
            catch (Exception vStays) when (vStays is IOException or UnauthorizedAccessException)
            {
                // It is whole and in its own place.
            }
        }
    }

    /// <summary>A Get takes back what was removed of the same version and still waits.</summary>
    private void TakeBack(LocalModelDefinition aVersion)
    {
        var vPaths = aVersion.Files.Where(aFile => aFile.FileName != LocalModelFile.WholeList).Select(aFile => OwnPath(aVersion, aFile)).ToHashSet();
        bool IsOfIt(string aFrom) => vPaths.Contains(aFrom) || vPaths.Any(aPath => IsPartOf(aFrom, aPath));
        foreach (var vNote in objState.Read(aNotes => aNotes.Removals.Where(aRemoval => aRemoval.Files.Count > 0 && (aRemoval.Removal.VersionId == aVersion.VersionId || aRemoval.Files.All(aFile => IsOfIt(aFile.From)))).ToArray()))
        {
            if (!vNote.Files.Any(aFile => File.Exists(aFile.From) || IsBehindLink(aFile.From) || IsBehindLink(aFile.To)) && vNote.Files.All(IsRemovedFile))
            {
                PutBack(vNote);
            }
        }
    }

    /// <summary>Deletes what waited until its undo time was over, if it is still the very file that was removed and no link leads to it.</summary>
    private void PurgeRemovals()
    {
        var vOver = objState.Read(aNotes => aNotes.Removals.Where(aRemoval => aRemoval.Removal.UndoUntilUtc < Now()).ToArray());
        if (vOver.Length == 0)
        {
            return;
        }

        if (Array.Exists(vOver, IsStores))
        {
            foreach (var vStore in objStores)
            {
                vStore.PurgeAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        }

        lock (objRemovalLock)
        {
            foreach (var vNote in vOver)
            {
                // Behind a link nothing is deleted, and the note stays: the place is looked at again next time.
                var vIsLinked = false;
                foreach (var vFile in vNote.Files.Where(aFile => File.Exists(aFile.To)))
                {
                    if (IsBehindLink(vFile.To))
                    {
                        vIsLinked = true;
                    }
                    else if (IsRemovedFile(vFile))
                    {
                        File.Delete(vFile.To);
                    }
                }

                if (!vIsLinked)
                {
                    Forget(vNote);
                }
            }
        }
    }

    private void Forget(LocalRemovalNote aNote)
    {
        objState.Change(aNotes => aNotes.Removals.RemoveAll(aRemoval => aRemoval.Removal.RemovalId == aNote.Removal.RemovalId));
        var vFolder = Path.Combine(objOptions.ModelRoot, RemovedFolder, aNote.Removal.RemovalId.ToString("N"));
        if (Directory.Exists(vFolder) && !IsBehindLink(vFolder) && !Directory.EnumerateFiles(vFolder, "*", SearchOption.AllDirectories).Any())
        {
            Directory.Delete(vFolder, true);
        }
    }

    private string Waits(Guid aRemovalId, string aFrom) => Path.Combine(objOptions.ModelRoot, RemovedFolder, aRemovalId.ToString("N"), Path.GetRelativePath(objOptions.ModelRoot, aFrom));

    private DateTime Now() => objOptions.Clock.GetUtcNow().UtcDateTime;
}
