using System.Text.Json;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>What the library remembers about one file it fetched or checked.</summary>
/// <param name="Size">The size it had then.</param>
/// <param name="Ticks">The date it had then; another date or size means other bytes until it is checked again.</param>
/// <param name="Sha256">The digest it was found to have.</param>
/// <param name="IsManaged">Whether TrStudio fetched or made it; only such a file is ever removed.</param>
/// <param name="DiskId">Which file it is on its disk; another file in its place has another one. Empty in a note of an earlier version and where the disk does not say.</param>
public sealed record LocalFileNote(long Size, long Ticks, string Sha256, bool IsManaged, string DiskId = "");

/// <summary>A folder an earlier version linked. It stays in the notes and is not read any more.</summary>
/// <param name="LinkId">The id of the shared model folder. A yes of an earlier version has the id of a linked folder there and does not count any more.</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="Folder">The folder.</param>
/// <param name="Right">The right to read it that the Mac's folder window gave; null when it came without one.</param>
public sealed record LocalLinkNote(Guid LinkId, string Source, string Folder, string? Right = null);

/// <summary>A download as it is remembered.</summary>
/// <param name="Transfer">The download.</param>
/// <param name="AskedVersionId">The version it was asked for.</param>
/// <param name="IsCheck">It only reads files that are here; it never becomes a download.</param>
/// <param name="Yes">What the user said yes to, when it reads their own files; that yes counts when all of them were read. Null for any other download or check.</param>
public sealed record LocalTransferNote(StudioModelTransfer Transfer, string AskedVersionId, bool IsCheck = false, LocalYesNote? Yes = null);

/// <summary>What was there at the moment the user said yes. It is compared again before the yes counts, so neither another file nor another folder inherits it.</summary>
/// <param name="LinkId">The folder it was given for: the shared one, or a linked one of an earlier version, whose yes counts no more.</param>
/// <param name="Files">Each file's place, number on its disk, size and date.</param>
public sealed record LocalYesNote(Guid LinkId, IReadOnlyList<string> Files);

/// <summary>A yes to use files that no list names.</summary>
/// <param name="VersionId">The version as it was shown; its id says the name and the size of the files, not their bytes.</param>
/// <param name="LinkId">The folder they are in, as in <see cref="LocalYesNote"/>.</param>
/// <param name="Digests">The SHA-256 each file had when it was read for the yes, in the order of the version's files.</param>
public sealed record LocalOwnNote(string VersionId, Guid LinkId, IReadOnlyList<string> Digests);

/// <summary>One file of a removal: where it was and where it waits.</summary>
/// <param name="From">Where it was.</param>
/// <param name="To">Where it waits.</param>
/// <param name="Size">The size it had.</param>
/// <param name="Ticks">The date it had.</param>
/// <param name="Sha256">Its digest when it was known.</param>
/// <param name="DiskId">Which file it is on its disk; a rename keeps it, and another file in its place has another one. Empty when the system does not say.</param>
public sealed record LocalRemovedFile(string From, string To, long Size, long Ticks, string Sha256, string DiskId = "");

/// <summary>A removal that can still be undone.</summary>
/// <param name="Removal">The removal as the user sees it.</param>
/// <param name="UserId">Whose it is.</param>
/// <param name="Files">The files this library moved; none for a store's removal.</param>
/// <param name="StoreRemovalId">The store's own id; null until the store has answered.</param>
/// <param name="StoreId">The store's version, noted before the store is asked, so its removal is found again after a crash.</param>
public sealed record LocalRemovalNote(StudioModelRemoval Removal, string UserId, IReadOnlyList<LocalRemovedFile> Files, string? StoreRemovalId = null, string? StoreId = null);

/// <summary>Everything the library remembers.</summary>
public sealed class LocalModelNotes
{
    /// <summary>The folders an earlier version linked; kept as they were and read for nothing.</summary>
    public List<LocalLinkNote> Links { get; set; } = [];

    /// <summary>The trial folders whose link the user took away in an earlier version; kept as they were.</summary>
    public List<string> ForgottenTrials { get; set; } = [];

    /// <summary>The versions the user got by an address, and lists completed at a source.</summary>
    public List<LocalModelDefinition> Imports { get; set; } = [];

    /// <summary>The checked files, by path.</summary>
    public Dictionary<string, LocalFileNote> Files { get; set; } = [];

    /// <summary>The downloads, newest first.</summary>
    public List<LocalTransferNote> Transfers { get; set; } = [];

    /// <summary>The user's own files they said yes to.</summary>
    public List<LocalOwnNote> Own { get; set; } = [];

    /// <summary>The removals.</summary>
    public List<LocalRemovalNote> Removals { get; set; } = [];

    /// <summary>Version and task pairs that made a real result here.</summary>
    public List<string> Proven { get; set; } = [];
}

/// <summary>
/// Keeps the library's notes in one small file. It is written beside itself and then put in place, so a crash leaves the old one; a file that
/// cannot be read is put aside and never written over.
/// </summary>
public sealed class LocalModelState
{
    /// <summary>The file's name.</summary>
    public const string FileName = "state.json";

    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object objLock = new();
    private readonly string strFile;
    private LocalModelNotes? objNotes;
    private string strLast = string.Empty;

    /// <summary>Creates it; nothing is read or written yet.</summary>
    /// <param name="aFolder">The folder of the notes.</param>
    public LocalModelState(string aFolder) => strFile = Path.Combine(aFolder, FileName);

    /// <summary>Reads something from the notes.</summary>
    /// <typeparam name="T">What is read.</typeparam>
    /// <param name="aRead">Takes it out; the notes themselves must not leave.</param>
    /// <returns>What was read.</returns>
    public T Read<T>(Func<LocalModelNotes, T> aRead)
    {
        lock (objLock)
        {
            return aRead(Notes());
        }
    }

    /// <summary>Changes the notes and writes them. When they cannot be written the change did not happen.</summary>
    /// <param name="aChange">The change.</param>
    public void Change(Action<LocalModelNotes> aChange)
    {
        lock (objLock)
        {
            var vNotes = Notes();
            var vBefore = strLast;
            try
            {
                aChange(vNotes);
                Write();
            }
            catch
            {
                objNotes = JsonSerializer.Deserialize<LocalModelNotes>(vBefore, cJson);
                strLast = vBefore;
                throw;
            }
        }
    }

    /// <summary>Changes what is shown, such as a download's step. It is written with this or the next change; a full disk does not stop the work.</summary>
    /// <param name="aChange">The change.</param>
    public void Show(Action<LocalModelNotes> aChange)
    {
        lock (objLock)
        {
            aChange(Notes());
            try
            {
                Write();
            }
            catch (Exception vFull) when (vFull is IOException or UnauthorizedAccessException)
            {
                // It stays in memory. A restart then shows the step before, and Resume goes on from the bytes that are here.
            }
        }
    }

    private void Write()
    {
        strLast = JsonSerializer.Serialize(objNotes, cJson);
        Directory.CreateDirectory(Path.GetDirectoryName(strFile)!);
        var vNew = strFile + ".new";
        File.WriteAllText(vNew, strLast);
        File.Move(vNew, strFile, true);
    }

    private LocalModelNotes Notes()
    {
        if (objNotes is not null)
        {
            return objNotes;
        }

        if (File.Exists(strFile))
        {
            try
            {
                objNotes = JsonSerializer.Deserialize<LocalModelNotes>(File.ReadAllText(strFile), cJson);
            }
            catch (JsonException)
            {
                File.Move(strFile, $"{strFile}.unreadable-{DateTime.UtcNow:yyyyMMddHHmmssfff}");
            }
        }

        objNotes ??= new LocalModelNotes();

        // The app was closed during a download: it does not go on by itself (nothing uses the network at the start).
        for (var vIndex = 0; vIndex < objNotes.Transfers.Count; vIndex++)
        {
            if (objNotes.Transfers[vIndex] is { Transfer.State: StudioTransferState.Waiting or StudioTransferState.Downloading or StudioTransferState.Checking } vCut)
            {
                const string cLine = "TrStudio was closed during this download. Resume goes on from what is here.";
                objNotes.Transfers[vIndex] = vCut with { Transfer = vCut.Transfer with { State = StudioTransferState.Failed, BytesFetched = 0, Line = cLine, Error = new StudioError(StudioErrorCode.NetworkFailed, cLine, true) } };
            }
            else
            {
                objNotes.Transfers[vIndex] = objNotes.Transfers[vIndex] with { Transfer = objNotes.Transfers[vIndex].Transfer with { BytesFetched = 0 } };
            }
        }

        strLast = JsonSerializer.Serialize(objNotes, cJson);
        return objNotes;
    }
}
