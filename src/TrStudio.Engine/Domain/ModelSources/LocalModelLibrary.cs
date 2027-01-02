using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// The models on this Mac (BRD-377, BRD-385). They lie in one folder all apps of this Mac user share; nothing is read or written anywhere else. The list is read
/// from that folder and the app's own notes; the network is used only by <see cref="InspectAsync"/> and by a download the user started. Only files TrStudio
/// fetched or made itself are ever removed.
/// </summary>
public sealed partial class LocalModelLibrary : IStudioModelLibrary
{
    private readonly LocalModelOptions objOptions;
    private readonly Func<HttpClient> objHttp;
    private readonly ILocalModelClaim[] objClaims;
    private readonly ILocalModelContributor[] objContributors;
    private readonly IHeavyModelUse? objUse;
    private readonly ILocalModelStore[] objStores;
    private readonly Func<IReadOnlyList<string>> objFoldersInUse;
    private readonly Guid objFolderId;
    private readonly ModelListReader objReader;
    private readonly LocalModelState objState;
    private readonly ConcurrentDictionary<string, LocalModelDefinition> objLookedUp = new();

    /// <summary>Creates the library; nothing is read, written or asked yet.</summary>
    /// <param name="aOptions">Where things are.</param>
    /// <param name="aHttp">Gives a client; called only when the network is needed.</param>
    /// <param name="aClaims">The engines of this app.</param>
    /// <param name="aContributors">Versions other parts of the app add.</param>
    /// <param name="aUse">Says whether a version is in use; the shared queue.</param>
    /// <param name="aKeyFor">The saved key for an address, or null.</param>
    /// <param name="aStores">Stores that keep versions of their own.</param>
    /// <param name="aFoldersInUse">The model folders the older TechieRag work uses or fills now.</param>
    public LocalModelLibrary(LocalModelOptions aOptions, Func<HttpClient> aHttp, IEnumerable<ILocalModelClaim>? aClaims = null, IEnumerable<ILocalModelContributor>? aContributors = null,
        IHeavyModelUse? aUse = null, Func<string, CancellationToken, Task<string?>>? aKeyFor = null, IEnumerable<ILocalModelStore>? aStores = null, Func<IReadOnlyList<string>>? aFoldersInUse = null)
    {
        objOptions = aOptions;
        objHttp = aHttp;
        objClaims = aClaims?.ToArray() ?? [];
        objContributors = aContributors?.ToArray() ?? [];
        objUse = aUse;
        objStores = aStores?.ToArray() ?? [];
        objFoldersInUse = aFoldersInUse ?? (static () => []);
        objFolderId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("shared " + SharedModelFolder.Trim(aOptions.ModelRoot))).AsSpan(0, 16));
        objReader = new ModelListReader(aOptions, aHttp, aKeyFor);
        objState = new LocalModelState(aOptions.StateFolder);
    }

    /// <inheritdoc/>
    public Task<StudioModelCatalogue> GetCatalogueAsync(StudioModelKind? aKind = null, CancellationToken aCancellationToken = default) => Task.Run(() =>
    {
        PurgeRemovals();
        var vRead = Read([], aCancellationToken);
        return new StudioModelCatalogue
        {
            Versions = [.. vRead.Placed.Select(aPlaced => aPlaced.Version).Where(aVersion => aKind is null || aVersion.Kind == aKind)],
            BuiltIn = vRead.BuiltIn,
            DiskBytes = vRead.DiskBytes,
            ReadUtc = objOptions.Clock.GetUtcNow().UtcDateTime,
        };
    }, aCancellationToken);

    /// <inheritdoc/>
    public async Task<StudioModelVersion> GetVersionAsync(string aVersionId, CancellationToken aCancellationToken = default) =>
        (await FindAsync(aVersionId, aCancellationToken).ConfigureAwait(false)).Version;

    /// <inheritdoc/>
    public async Task<StudioModelInspection> InspectAsync(StudioModelInspectRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(aRequest.Address))
        {
            throw ModelListReader.Failure(StudioErrorCode.InvalidRequest, "Give an address.");
        }

        var vFound = new List<LocalModelDefinition>();
        foreach (var vVersion in await objReader.ReadAsync(aRequest.Address, aCancellationToken).ConfigureAwait(false))
        {
            var vResolved = WithEngine(vVersion with { Folder = FolderFor(vVersion) });
            objLookedUp[vResolved.VersionId] = vResolved;
            vFound.Add(vResolved);
        }

        var vIds = vFound.Select(aVersion => aVersion.VersionId).ToHashSet();
        var vRead = await Task.Run(() => Read(vFound, aCancellationToken), aCancellationToken).ConfigureAwait(false);
        var vVersions = vRead.Placed.Where(aPlaced => vIds.Contains(aPlaced.Version.VersionId))
            .Select(aPlaced => (vRead.Placed.FirstOrDefault(aOther => !vIds.Contains(aOther.Version.VersionId) && IsSameInstalled(aPlaced, aOther)) ?? aPlaced).Version).DistinctBy(aVersion => aVersion.VersionId).ToArray();
        return new StudioModelInspection(vVersions, vVersions.Length == 0 ? "No model files were found at that address." : $"{Count(vVersions.Length, "version")} found. Nothing was downloaded.");
    }

    /// <summary>
    /// Whether another version is here and holds the same model files: the same format and, for all of them, the same digests. Then an address leads to that one, so
    /// nothing is fetched into a second folder. A name or a size alone says nothing.
    /// </summary>
    private static bool IsSameInstalled(Placed aOne, Placed aOther)
    {
        static HashSet<string?> Weights(LocalModelDefinition aVersion) => [.. aVersion.Files.Where(aFile => aFile.Role is not "configuration" and not "tokenizer").Select(aFile => aFile.Sha256)];
        var vWanted = Weights(aOne.Definition);
        return vWanted.Count > 0 && !vWanted.Contains(null) && aOther.Places.Any(aPlace => aPlace.Here > 0) && aOther.Definition.Format == aOne.Definition.Format && vWanted.SetEquals(Weights(aOther.Definition));
    }

    /// <summary>Keeps a file this app made, such as a trained adapter, as a version of its own (REQ-FN-198).</summary>
    /// <param name="aDefinition">What it is, with one file whose size and digest are not known yet.</param>
    /// <param name="aFile">The finished file; it is moved into the model folder.</param>
    /// <param name="aCancellationToken">Cancels before the file is moved.</param>
    /// <returns>The version.</returns>
    public async Task<StudioModelVersion> AddMadeAsync(LocalModelDefinition aDefinition, string aFile, CancellationToken aCancellationToken = default)
    {
        var vDigest = await ModelFileFacts.Sha256Async(aFile, aCancellationToken).ConfigureAwait(false);
        var vPart = aDefinition.Files.Single() with { SizeBytes = new FileInfo(aFile).Length, Sha256 = vDigest };
        var vMade = WithEngine(aDefinition with { Files = [vPart], Folder = $"trstudio/made/{aDefinition.ModelId}-{vDigest[..12]}" });
        var vPlace = OwnPath(vMade, vPart);
        if (!File.Exists(vPlace))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(vPlace)!);
            File.Move(aFile, vPlace);
        }

        Note(vPlace, vDigest, true);
        KeepImport(vMade);
        return await GetVersionAsync(vMade.VersionId, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>The model an adapter was made for, or null when nobody named it.</summary>
    /// <param name="aVersionId">The adapter.</param>
    /// <param name="aCancellationToken">Cancels the read.</param>
    /// <returns>The model's id and name.</returns>
    public async Task<(string Id, string Name)?> BelongsToAsync(string aVersionId, CancellationToken aCancellationToken = default) =>
        (await FindAsync(aVersionId, aCancellationToken).ConfigureAwait(false)).Definition is { BelongsTo: { } vId } vOne ? (vId, vOne.BelongsToName ?? vId) : null;

    /// <summary>Remembers that a version made a real result here.</summary>
    /// <param name="aVersionId">The version.</param>
    /// <param name="aTask">What it did.</param>
    /// <param name="aCancellationToken">Not used; the note is small.</param>
    /// <returns>Done when it is written.</returns>
    public Task MarkProvenAsync(string aVersionId, GenerationTaskType aTask, CancellationToken aCancellationToken = default)
    {
        var vMark = $"{aVersionId}|{aTask}";
        if (!objState.Read(aNotes => aNotes.Proven.Contains(vMark)))
        {
            objState.Change(aNotes => aNotes.Proven.Add(vMark));
        }

        return Task.CompletedTask;
    }

    private async Task<Placed> FindAsync(string aVersionId, CancellationToken aCancellationToken) => (await FindInAsync(aVersionId, aCancellationToken).ConfigureAwait(false)).Placed;

    private Task<(Placed Placed, Reading Read)> FindInAsync(string aVersionId, CancellationToken aCancellationToken) => Task.Run(() => FindIn(aVersionId, aCancellationToken), aCancellationToken);

    private (Placed Placed, Reading Read) FindIn(string aVersionId, CancellationToken aCancellationToken)
    {
        LocalModelDefinition[] vExtra = objLookedUp.TryGetValue(aVersionId, out var vLookedUp) ? [vLookedUp] : [];
        var vRead = Read(vExtra, aCancellationToken);
        return (vRead.Placed.FirstOrDefault(aPlaced => aPlaced.Version.VersionId == aVersionId)
            ?? throw ModelListReader.Failure(StudioErrorCode.NotFound, "This model is not available any more: no list names it and its files are not in TrStudio's model folder. Choose a model again."), vRead);
    }

    // ----- Reading -----

    /// <summary>One file of a version on this disk.</summary>
    /// <param name="File">The file as its list names it.</param>
    /// <param name="Path">Where it is; null when it is not here under its own name.</param>
    /// <param name="Here">The bytes that are here.</param>
    /// <param name="IsWhole">Whether it has its size.</param>
    /// <param name="Digest">The digest it was found to have, while its size and date are the same.</param>
    /// <param name="IsManaged">Whether TrStudio fetched it and it was not changed since.</param>
    /// <param name="Part">Its half file, while it is not whole: TrStudio's own, or a beginning another program made.</param>
    private sealed record Place(LocalModelFile File, string? Path, long Here, bool IsWhole, string? Digest, bool IsManaged, string? Part = null)
    {
        /// <summary>The file that holds its bytes.</summary>
        public string? OnDisk => Part ?? Path;

        public bool IsWrong => IsWhole && Digest is not null && File.Sha256 is not null && Digest != File.Sha256;
    }

    /// <summary>A version with its files on this disk.</summary>
    /// <param name="Definition">The version.</param>
    /// <param name="IsFound">Whether its files were found at another place of the shared folder than its own. They are used there and only read.</param>
    /// <param name="Places">Its files.</param>
    /// <param name="Version">The version as it is shown.</param>
    private sealed record Placed(LocalModelDefinition Definition, bool IsFound, IReadOnlyList<Place> Places, StudioModelVersion Version);

    private sealed record Reading(IReadOnlyList<Placed> Placed, long DiskBytes, int BuiltIn);

    /// <summary>Reads everything from the disk and the notes. No request leaves this method.</summary>
    private Reading Read(IReadOnlyList<LocalModelDefinition> aExtra, CancellationToken aCancellationToken)
    {
        var (vNotes, vImports, vProven, vYes) = objState.Read(aNotes => (new Dictionary<string, LocalFileNote>(aNotes.Files), aNotes.Imports.ToArray(), aNotes.Proven.ToHashSet(), aNotes.Own.ToArray()));
        var vCompleted = vImports.Select(aImport => aImport.Completes).Where(aId => aId is not null).ToHashSet();
        var vStored = objStores.SelectMany(aStore => aStore.GetDefinitions()).ToArray();
        vCompleted.UnionWith(vStored.Select(aVersion => aVersion.Completes));
        var vKnown = LocalModelCatalogue.GetDefinitions(objOptions.HuggingFace).Concat(LocalTextModels.GetDefinitions(objOptions.HuggingFace, objOptions.ModelRoot)).Concat(objContributors.SelectMany(aContributor => aContributor.GetDefinitions()))
            .Select(WithEngine).Where(aVersion => !vCompleted.Contains(aVersion.VersionId)).Concat(vStored)
            .Concat(vImports.Select(WithEngine)).Concat(aExtra).DistinctBy(aVersion => aVersion.VersionId).ToList();
        var vAdded = vImports.Concat(aExtra).Select(aVersion => aVersion.VersionId).ToHashSet();
        var vFiles = SharedModelFolder.Read(objOptions.ModelRoot, aCancellationToken);
        var vTaken = new HashSet<string>();

        // What stands at a version's own place is that version's. Another one with files of the same names and sizes does not take it for its own.
        var vOwners = vKnown.Where(aVersion => aVersion.Folder.Length > 0).SelectMany(aVersion => aVersion.Files.Select(aFile => (Path: $"{aVersion.Folder}/{aFile.FileName}", aFile.Sha256))).Where(aOwn => aOwn.Sha256 is not null).ToLookup(aOwn => aOwn.Path, aOwn => aOwn.Sha256);

        // A store reads its own versions, without a request. This runs off the screen's thread, so waiting for it holds nothing up.
        var vStoreFiles = objStores.SelectMany(aStore => aStore.ReadAsync(aCancellationToken).GetAwaiter().GetResult()).ToDictionary(aPair => aPair.Key, aPair => aPair.Value);
        var vDraft = new List<(LocalModelDefinition Definition, bool IsFound, IReadOnlyList<Place> Places)>();
        foreach (var vVersion in vKnown)
        {
            aCancellationToken.ThrowIfCancellationRequested();
            if (vVersion.StoreId is { } vStoreId)
            {
                var vPlaces = StorePlaces(vVersion, vStoreFiles.GetValueOrDefault(vStoreId, []));
                vTaken.UnionWith(vPlaces.Where(aPlace => aPlace is { Path: not null, IsWhole: true }).Select(aPlace => aPlace.Path!));
                vDraft.Add((vVersion, false, vPlaces));
                continue;
            }

            var vOwn = vVersion.Files.Select(aFile => OwnPlace(vVersion, aFile, vNotes)).ToArray();
            var vThere = PlacesElsewhere(vVersion, vFiles, vNotes, (aFound, aFile) => !vOwners.Contains(aFound.Path) || vOwners[aFound.Path].Contains(aFile.Sha256)) ?? [];
            vTaken.UnionWith(vOwn.Concat(vThere).Where(aPlace => aPlace is { Path: not null, Part: null, Here: > 0 }).Select(aPlace => aPlace.Path!));
            var vIsFound = !vOwn.All(aPlace => aPlace.IsWhole) && vThere.Sum(aPlace => aPlace.Here) > vOwn.Sum(aPlace => aPlace.Here);
            vDraft.Add((vVersion, vIsFound, vIsFound ? vThere : vOwn));
        }

        // What is left are versions no list knows. What lies with the package's versions is the package's business, and the app's own notes are no models.
        var vSeen = new HashSet<string>(vTaken.Select(ModelFileFacts.Identity));
        var vNotesFolder = SharedModelFolder.Trim(objOptions.StateFolder) + "/";
        var vLeft = vFiles.Where(aFile => !aFile.Path.StartsWith(SharedModelFolder.Media, StringComparison.Ordinal) && !aFile.FullPath.StartsWith(vNotesFolder, StringComparison.Ordinal)
            && (!ModelSearchParser.IsModelFile(aFile.Path) || !vSeen.Contains(ModelFileFacts.Identity(aFile.FullPath)))).ToDictionary(aFile => aFile.Path);
        foreach (var vGroup in LocalModelGrouper.Group([.. vLeft.Values.Select(Listed)], Path.GetFileName(SharedModelFolder.Trim(objOptions.ModelRoot)), null))
        {
            vDraft.Add((WithEngine(vGroup), true, [.. vGroup.Files.Select(aFile => vLeft.TryGetValue(aFile.FileName, out var vHere) ? PlaceOf(aFile, vHere.FullPath, vHere.Size, vHere.Ticks, vNotes) : new Place(aFile, null, 0, false, null, false))]));
        }

        vDraft = [.. vDraft.DistinctBy(aDraft => aDraft.Definition.VersionId)];

        // A content that is whole somewhere is here for every version that uses it.
        var vWhole = vDraft.SelectMany(aDraft => aDraft.Places).Where(aPlace => aPlace.IsWhole && !aPlace.IsWrong).Select(aPlace => PartId(aPlace)).ToHashSet();
        var vShared = Shared([.. vDraft.Select(aDraft => (aDraft.Definition.VersionId, aDraft.Places))]);
        var vPlaced = vDraft.Select((aDraft, aIndex) => new Placed(aDraft.Definition, aDraft.IsFound, aDraft.Places, Build(aDraft.Definition, aDraft.IsFound, aDraft.Places, vWhole, vShared[aIndex], vProven, vYes))).ToArray();
        var vDisk = vPlaced.SelectMany(aPlaced => aPlaced.Places).Where(aPlace => aPlace is { Path: not null, Here: > 0 })
            .Select(aPlace => (Id: ModelFileFacts.Identity(aPlace.OnDisk!), aPlace.Here)).DistinctBy(aFile => aFile.Id).Sum(aFile => aFile.Here);
        return new Reading(vPlaced, vDisk, vKnown.Count - vKnown.Count(aVersion => vAdded.Contains(aVersion.VersionId)));
    }

    /// <summary>
    /// Which files of each version another one needs. Two versions name the same file by its content, its place or its identity on the disk; one of the three is enough.
    /// A version needs its files when it is whole, when a download of it goes on or can be resumed, or when it has something no other version lists. One that only
    /// lists files that came for another version, or that were left when it was removed, needs none, so the last version that needs a file takes it along.
    /// </summary>
    private bool[][] Shared(IReadOnlyList<(string VersionId, IReadOnlyList<Place> Places)> aVersions)
    {
        var vIdentities = new Dictionary<string, string>();
        string[] KeysOf(Place aPlace)
        {
            var vKeys = new List<string> { PartId(aPlace) };
            if (aPlace.Path is { } vPath)
            {
                vKeys.Add("place " + vPath);
                if (aPlace.IsWhole)
                {
                    vKeys.Add("file " + (vIdentities.TryGetValue(vPath, out var vKnown) ? vKnown : vIdentities[vPath] = ModelFileFacts.Identity(vPath)));
                }
            }

            return [.. vKeys];
        }

        var vWanted = objState.Read(aNotes => aNotes.Transfers.Where(aNote => aNote.Transfer.State != StudioTransferState.Completed).SelectMany(aNote => new[] { aNote.Transfer.VersionId, aNote.AskedVersionId }).ToHashSet());
        var vKeys = aVersions.Select(aVersion => aVersion.Places.Select(KeysOf).ToArray()).ToArray();
        var vLists = vKeys.Where((_, aIndex) => aVersions[aIndex].Places.Any(aPlace => aPlace.Here > 0)).SelectMany(aFiles => aFiles.SelectMany(aFile => aFile).Distinct()).CountBy(aKey => aKey).ToDictionary();
        var vUsers = new Dictionary<string, HashSet<int>>();
        for (var vIndex = 0; vIndex < aVersions.Count; vIndex++)
        {
            var (vVersionId, vPlaces) = aVersions[vIndex];
            if (vPlaces.Any(aPlace => aPlace.Here > 0)
                && (vPlaces.All(aPlace => aPlace.IsWhole) || vWanted.Contains(vVersionId) || vPlaces.Where((aPlace, aFile) => aPlace.Here > 0 && vKeys[vIndex][aFile].All(aKey => vLists[aKey] == 1)).Any()))
            {
                foreach (var vKey in vKeys[vIndex].SelectMany(aFile => aFile))
                {
                    (vUsers.TryGetValue(vKey, out var vThere) ? vThere : vUsers[vKey] = []).Add(vIndex);
                }
            }
        }

        return [.. vKeys.Select((aFiles, aIndex) => aFiles.Select(aFile => aFile.Any(aKey => vUsers.TryGetValue(aKey, out var vThere) && (vThere.Count > 1 || !vThere.Contains(aIndex)))).ToArray())];
    }

    private StudioModelVersion Build(LocalModelDefinition aVersion, bool aIsFound, IReadOnlyList<Place> aPlaces, HashSet<string> aWhole, bool[] aShared, HashSet<string> aProven, LocalOwnNote[] aYes)
    {
        var vHasAny = aPlaces.Any(aPlace => aPlace.Here > 0);
        var vParts = aPlaces.Select((aPlace, aIndex) => new StudioModelPart
        {
            PartId = PartId(aPlace), Role = aPlace.File.Role, FileName = aPlace.File.FileName, SourceAddress = aPlace.File.SourceAddress, SourceRevision = aPlace.File.SourceRevision,
            SizeBytes = aPlace.File.SizeBytes, BytesHere = !aPlace.IsWhole && aWhole.Contains(PartId(aPlace)) ? aPlace.File.SizeBytes ?? aPlace.Here : aPlace.Here,
            Sha256 = aPlace.File.Sha256, FoundSha256 = aVersion.StoreId is null && aPlace.IsWhole ? aPlace.Digest : null, LocalPath = aPlace.IsWhole ? aPlace.Path : null, IsShared = aShared[aIndex],
        }).ToArray();
        var vContents = vParts.DistinctBy(aPart => aPart.PartId).ToArray();
        var vIsKnown = vContents.All(aPart => aPart.SizeBytes is not null);
        var vLeft = vIsKnown ? vContents.Sum(aPart => Math.Max(0, aPart.SizeBytes!.Value - aPart.BytesHere)) : (long?)null;
        var vSize = vIsKnown ? vContents.Sum(aPart => aPart.SizeBytes!.Value) : (long?)null;
        var vVersion = new StudioModelVersion
        {
            VersionId = aVersion.VersionId, ModelId = aVersion.ModelId, ModelName = aVersion.ModelName, VersionName = aVersion.BelongsToName is { } vBelongs ? $"{aVersion.VersionName} · for {vBelongs}" : aVersion.VersionName, Kind = aVersion.Kind, Engine = aVersion.Engine,
            Format = aVersion.Format, SourceRevision = aVersion.SourceRevision, Parts = vParts, SizeBytes = vSize, BytesLeft = vLeft, MemoryFit = FitOf(aVersion, vSize),
            Keeper = !vHasAny ? StudioModelKeeper.None : aPlaces.Any(aPlace => aPlace is { Here: > 0, IsManaged: true }) ? StudioModelKeeper.TrStudio : StudioModelKeeper.Linked,
        };
        var vTasks = objClaims.FirstOrDefault(aClaim => aClaim.Engine == aVersion.Engine)?.TasksFor(vVersion, null) ?? [];
        // An adapter runs nothing by itself: it is used with the model it belongs to.
        var vCanRun = vTasks.Count > 0 || aVersion is { Kind: StudioModelKind.Adapter, BelongsTo: not null };
        var (vReadiness, vLine) = Judge(aVersion, aPlaces, vHasAny, vLeft, vCanRun);
        if (vTasks.Count > 0 && IsOwn(aVersion, aIsFound, aPlaces))
        {
            // The id of such a version comes from names and sizes only, so the yes is held against the bytes that are there now.
            var vIsYes = aYes.Any(aNote => aNote.VersionId == aVersion.VersionId && aNote.LinkId == objFolderId && aNote.Digests.SequenceEqual(aPlaces.Select(aPlace => aPlace.Digest)));
            vVersion = vVersion with { IsOwnFile = true, IsAccepted = vIsYes };
            vLine = vIsYes ? $"{OwnWords}. You said yes to it, so Chat can use it. It counts for the file as it was then." : $"{OwnWords}. Chat uses it after your yes.";
            if (!aVersion.Files.Any(aFile => aFile.FileName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)))
            {
                (vVersion, vLine) = (vVersion with { IsOwnFile = false, IsAccepted = false }, $"{OwnWords}. {OnlyGgufWords}.");
            }
        }

        return vVersion with { Tasks = [.. vTasks.Select(aTask => aTask with { Proven = aProven.Contains($"{aVersion.VersionId}|{aTask.Task}") })], CanRun = vCanRun, Readiness = vReadiness, ReadinessLine = vLine };
    }

    /// <summary>What is said of the user's own files wherever they are shown. They are never called verified.</summary>
    internal const string OwnWords = "Your own file, not compared with a list";

    /// <summary>Why the user's own ONNX model is not offered: only a GGUF is compared with the bytes of the yes at the moment it is opened.</summary>
    internal const string OnlyGgufWords = "In this version Chat takes only a GGUF file of your own";

    /// <summary>Whether these are the user's own text files: whole, in the shared folder, and named by no list that could tell what they should be.</summary>
    private static bool IsOwn(LocalModelDefinition aVersion, bool aIsFound, IReadOnlyList<Place> aPlaces) => aIsFound && aVersion is { Kind: StudioModelKind.Text, StoreId: null }
        && aPlaces.Count > 0 && aPlaces.All(aPlace => aPlace is { IsWhole: true, IsManaged: false, File: { Sha256: null, GitOid: null, SourceAddress: null } });

    private static (StudioModelReadiness, string) Judge(LocalModelDefinition aVersion, IReadOnlyList<Place> aPlaces, bool aHasAny, long? aLeft, bool aHasEngine)
    {
        const string cNoEngine = "Nothing in this app can run it yet.";
        if (!aHasAny)
        {
            var vGet = aVersion.Files.Any(ModelListReader.NeedsList) ? "Not on this Mac. Download reads the exact list of files from the source first." : aLeft == 0 ? "Not on this Mac by itself; every file it needs is here already." : "Not on this Mac.";
            return (StudioModelReadiness.Available, aHasEngine ? vGet : $"{vGet} {cNoEngine}");
        }

        if (aPlaces.FirstOrDefault(aPlace => aPlace.IsWrong) is { } vWrong)
        {
            return (StudioModelReadiness.Incomplete, $"{vWrong.File.FileName} is not the file the list names.");
        }

        var vMissing = aPlaces.Where(aPlace => !aPlace.IsWhole).ToArray();
        if (vMissing.Length > 0)
        {
            var vNames = string.Join(", ", vMissing.Take(2).Select(aPlace => aPlace.File.FileName)) + (vMissing.Length > 2 ? $" and {vMissing.Length - 2} more" : string.Empty);
            return (StudioModelReadiness.Incomplete, $"{vMissing.Length} of {Count(aPlaces.Count, "file")} missing or not whole: {vNames}.{(aLeft is { } vBytes ? $" {Size(vBytes)} left." : string.Empty)}");
        }

        if (!aHasEngine)
        {
            return aVersion.Kind == StudioModelKind.Unknown
                ? (StudioModelReadiness.Unknown, "The file is here. TrStudio cannot tell what it is for.")
                : (StudioModelReadiness.Incompatible, $"The files are here. {cNoEngine}");
        }

        return aPlaces.All(aPlace => aPlace.File.Sha256 is not null && aPlace.Digest == aPlace.File.Sha256)
            ? (StudioModelReadiness.Verified, "Every file is here and matches its digest.")
            : aPlaces.All(aPlace => aPlace.File.Sha256 is not null)
                ? (StudioModelReadiness.Unknown, "Every file is here. They are read through once before they are used the first time, which can take some minutes. Check files does that now.")
                : (StudioModelReadiness.Unknown, "Every file is here at its size. No digest is known for them, so they are not verified.");
    }

    private StudioMemoryFit FitOf(LocalModelDefinition aVersion, long? aSize)
    {
        var vUsable = objOptions.UsableBytes();

        // A text model is held in memory whole, so its files and a little more are what it takes. For pictures and video only a measured number counts.
        var vNeeded = aVersion.NeededBytes ?? (aVersion.Kind == StudioModelKind.Text && aSize is { } vText ? (long)(vText * 1.15) : null);
        if (vNeeded is not { } vBytes)
        {
            return new StudioMemoryFit(StudioFit.Unknown, null, vUsable, "How much memory it needs was not measured.");
        }

        if (vUsable is not { } vMost)
        {
            return new StudioMemoryFit(StudioFit.Unknown, vBytes, null, $"It needs about {Size(vBytes)} of memory.");
        }

        return vBytes > vMost ? new StudioMemoryFit(StudioFit.TooLarge, vBytes, vMost, $"Too large for this Mac: it needs about {Size(vBytes)} of memory.")
            : vBytes > vMost * 0.75 ? new StudioMemoryFit(StudioFit.Tight, vBytes, vMost, $"Fits when nothing else large is loaded: it needs about {Size(vBytes)} of memory.")
            : new StudioMemoryFit(StudioFit.Fits, vBytes, vMost, $"Fits: it needs about {Size(vBytes)} of memory.");
    }

    private LocalModelDefinition WithEngine(LocalModelDefinition aVersion)
    {
        if (aVersion.Engine.Length > 0 || objClaims.Length == 0)
        {
            return aVersion;
        }

        var vDraft = new StudioModelVersion
        {
            ModelId = aVersion.ModelId, ModelName = aVersion.ModelName, VersionName = aVersion.VersionName, Kind = aVersion.Kind, Format = aVersion.Format, SourceRevision = aVersion.SourceRevision,
            Parts = [.. aVersion.Files.Select(aFile => new StudioModelPart { Role = aFile.Role, FileName = aFile.FileName, SizeBytes = aFile.SizeBytes, Sha256 = aFile.Sha256, SourceAddress = aFile.SourceAddress, SourceRevision = aFile.SourceRevision })],
        };
        return aVersion with { Engine = objClaims.FirstOrDefault(aClaim => aClaim.TasksFor(vDraft, null).Count > 0)?.Engine ?? string.Empty };
    }

    private Place OwnPlace(LocalModelDefinition aVersion, LocalModelFile aFile, Dictionary<string, LocalFileNote> aNotes)
    {
        if (aFile.FileName == LocalModelFile.WholeList || aVersion.Folder.Length == 0)
        {
            return new Place(aFile, null, 0, false, null, false);
        }

        var vPath = OwnPath(aVersion, aFile);
        var vFacts = new FileInfo(vPath);
        if (vFacts.Exists)
        {
            return PlaceOf(aFile, vPath, vFacts.Length, vFacts.LastWriteTimeUtc.Ticks, aNotes);
        }

        if (OwnParts(vPath, aNotes) is [var vOwn, ..])
        {
            var vHere = new FileInfo(vOwn).Length;
            return new Place(aFile, vPath, Math.Min(vHere, aFile.SizeBytes ?? vHere), false, null, true, vOwn);
        }

        var vTheirs = Beginning(vPath, aFile, aNotes);
        return new Place(aFile, vPath, vTheirs?.Length ?? 0, false, null, false, vTheirs?.FullName);
    }

    private static Place PlaceOf(LocalModelFile aFile, string aPath, long aSize, long aTicks, Dictionary<string, LocalFileNote> aNotes)
    {
        var vNote = aNotes.TryGetValue(aPath, out var vKept) && vKept.Size == aSize && vKept.Ticks == aTicks && ModelFileFacts.IsSame(vKept.DiskId, aPath) ? vKept : null;
        return new Place(aFile, aPath, aFile.SizeBytes is { } vWhole ? Math.Min(aSize, vWhole) : aSize, aSize == aFile.SizeBytes, vNote?.Sha256, vNote?.IsManaged == true);
    }

    /// <summary>What a store says about its version's files. A file it checked has its digest; one it found wrong has none that fits.</summary>
    private static Place[] StorePlaces(LocalModelDefinition aVersion, IReadOnlyList<LocalStoreFile> aFiles)
    {
        var vHere = aFiles.ToDictionary(aFile => aFile.FileName);
        return [.. aVersion.Files.Select(aFile => vHere.TryGetValue(aFile.FileName, out var vOne) && vOne.BytesHere > 0
            ? new Place(aFile, vOne.Path, vOne.BytesHere, vOne.IsWhole, vOne.IsWrong ? "wrong" : vOne.IsChecked ? aFile.Sha256 : null, vOne.IsManaged) : new Place(aFile, null, 0, false, null, false))];
    }

    /// <summary>
    /// The files of a known version at another place of the shared folder: by the version's own paths, or by name and size for a version without folders. Only a
    /// place where all its weights are whole counts; pieces are found by their digests when the version is fetched. Null when there is no such place.
    /// </summary>
    private static IReadOnlyList<Place>? PlacesElsewhere(LocalModelDefinition aVersion, IReadOnlyList<FoundFile> aFiles, Dictionary<string, LocalFileNote> aNotes, Func<FoundFile, LocalModelFile, bool> aMayBe)
    {
        if (aFiles.Count == 0 || aVersion.Files.Any(aFile => aFile.FileName == LocalModelFile.WholeList || aFile.SizeBytes is null))
        {
            return null;
        }

        static string Leaf(FoundFile aFile) => aFile.Path[(aFile.Path.LastIndexOf('/') + 1)..];
        var vWeights = aVersion.Files.Where(aFile => aFile.Role is not "configuration" and not "tokenizer").ToArray();
        if (vWeights.MaxBy(aWeight => aWeight.SizeBytes) is not { } vLargest)
        {
            return null;
        }

        // Files of a version without folders may stand in several; those beside its largest file come first, so an engine that reads one folder gets one folder.
        var vIsFlat = aVersion.Files.All(aFile => !aFile.FileName.Contains('/'));
        var vBases = aFiles.Where(aFound => aFound.Size == vLargest.SizeBytes && aMayBe(aFound, vLargest)
                && (vIsFlat ? Leaf(aFound) == vLargest.FileName : aFound.Path == vLargest.FileName || aFound.Path.EndsWith("/" + vLargest.FileName, StringComparison.Ordinal)))
            .Select(aFound => aFound.Path[..^vLargest.FileName.Length]).Distinct();
        return vBases.Select(aBase => aVersion.Files.Select(aFile =>
        {
            var vHere = aFiles.Where(aFound => aFound.Size == aFile.SizeBytes && aMayBe(aFound, aFile) && (vIsFlat ? Leaf(aFound) == aFile.FileName : aFound.Path == aBase + aFile.FileName))
                .OrderBy(aFound => aFound.Path == aBase + aFile.FileName ? 0 : 1).FirstOrDefault();
            return vHere is null ? new Place(aFile, null, 0, false, null, false) : PlaceOf(aFile, vHere.FullPath, vHere.Size, vHere.Ticks, aNotes) with { IsManaged = false };
        }).ToArray()).Where(aPlaces => vWeights.All(aWeight => aPlaces.Any(aPlace => aPlace.File == aWeight && aPlace.IsWhole))).MaxBy(aPlaces => aPlaces.Sum(aPlace => aPlace.Here));
    }

    private static ListedFile Listed(FoundFile aFile)
    {
        var vHead = ModelSearchParser.IsModelFile(aFile.Path) ? ModelFileFacts.Head(aFile.FullPath, aFile.Size, aFile.Ticks) : new ModelFileHead(null, null);

        // A safetensors file says how long it is; one that is shorter was cut off.
        return new ListedFile(aFile.Path, vHead.WholeSize is { } vWhole && vWhole > aFile.Size ? vWhole : aFile.Size, Architecture: vHead.Architecture);
    }

    /// <summary>The id of a content: its digest, else its place at the source, else the file itself. Two versions with the same content name the same id.</summary>
    private static string PartId(Place aPlace)
    {
        var vFile = aPlace.File;
        return vFile.Sha256 is { } vDigest ? vDigest
            : Short(vFile.Content ?? (vFile.SourceAddress is not null ? $"{vFile.SourceAddress}|{vFile.SourceRevision}|{vFile.SizeBytes}"
                : aPlace.Path is { } vPath && File.Exists(vPath) ? ModelFileFacts.Identity(vPath) : $"{vFile.FileName}|{vFile.SizeBytes}"));
    }

    private const string PartEnd = ".part";

    /// <summary>What the half files of an earlier TrStudio have in their names, beside the model, before eight signs nobody can guess. Those of today lie in the staging folder.</summary>
    private const string OwnMark = ".trstudio-";

    /// <summary>The digest in the note of another program's half file that was no beginning of the file.</summary>
    private const string NoBeginning = "no beginning";

    private static bool IsPartOf(string aPart, string aPath) => (SharedModelLock.TargetOf(aPart) ?? aPart) == aPath + PartEnd
        || (aPart.StartsWith(aPath + OwnMark, StringComparison.Ordinal) && aPart.EndsWith(PartEnd, StringComparison.Ordinal));

    /// <summary>The half files of this file that TrStudio made itself, the longest first. Only these are ever written, renamed or deleted.</summary>
    private static string[] OwnParts(string aPath, Dictionary<string, LocalFileNote> aNotes) =>
        [.. aNotes.Where(aNote => aNote.Value.IsManaged && IsPartOf(aNote.Key, aPath) && IsThere(aNote)).Select(aNote => aNote.Key).OrderByDescending(aPart => new FileInfo(aPart).Length)];

    /// <summary>Whether the noted file is there, and not another one in its place.</summary>
    private static bool IsThere(KeyValuePair<string, LocalFileNote> aNote) => File.Exists(aNote.Key) && ModelFileFacts.IsSame(aNote.Value.DiskId, aNote.Key);

    /// <summary>Forgets the notes of own half files that are gone, or that another file stands for now.</summary>
    private static void ForgetGoneParts(LocalModelNotes aNotes, string aPath)
    {
        foreach (var vGone in aNotes.Files.Where(aNote => aNote.Value.IsManaged && IsPartOf(aNote.Key, aPath) && !IsThere(aNote)).Select(aNote => aNote.Key).ToArray())
        {
            aNotes.Files.Remove(vGone);
        }
    }

    /// <summary>Another program's half file that may be a beginning of this one; it is only read. Null for a link, for one that is too long, and for one whose bytes did not fit before.</summary>
    private static FileInfo? Beginning(string aPath, LocalModelFile aFile, Dictionary<string, LocalFileNote> aNotes)
    {
        var vTheirs = new FileInfo(aPath + PartEnd);
        return vTheirs is { Exists: true, LinkTarget: null, Length: > 0 } && !(vTheirs.Length > aFile.SizeBytes)
            && !(aNotes.GetValueOrDefault(aPath + PartEnd) is { Sha256: NoBeginning } vNote && vNote.Size == vTheirs.Length && vNote.Ticks == vTheirs.LastWriteTimeUtc.Ticks) ? vTheirs : null;
    }

    private string OwnPath(LocalModelDefinition aVersion, LocalModelFile aFile)
    {
        if (!ModelListReader.IsSafePath(aFile.FileName) || !ModelListReader.IsSafePath(aVersion.Folder))
        {
            throw ModelListReader.Failure(StudioErrorCode.InvalidRequest, "The list names a file outside its folder, so it is not used.");
        }

        return Path.Combine(objOptions.ModelRoot, aVersion.Folder, aFile.FileName);
    }

    private static string FolderFor(LocalModelDefinition aVersion) =>
        $"trstudio/{aVersion.ModelId}-{Short(string.Join('\n', aVersion.Files.Select(aFile => $"{aFile.SourceAddress}|{aFile.SourceRevision}")))[..12]}";

    private void Note(string aPath, string aDigest, bool aIsManaged)
    {
        // A name may be a link to the bytes; size and date are those of the bytes, as the list reads them.
        var vFacts = new FileInfo(ModelFileFacts.RealPath(aPath));
        objState.Change(aNotes =>
        {
            aNotes.Files[aPath] = new LocalFileNote(vFacts.Length, vFacts.LastWriteTimeUtc.Ticks, aDigest, aIsManaged, ModelFileFacts.DiskId(aPath));
        });
    }

    private void KeepImport(LocalModelDefinition aVersion) => objState.Change(aNotes =>
    {
        aNotes.Imports.RemoveAll(aImport => aImport.VersionId == aVersion.VersionId || aImport.VersionId == aVersion.Completes);
        aNotes.Imports.Add(aVersion);
    });

    private static string Short(string aText) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(aText)))[..32];

    private static string Count(int aNumber, string aWord) => aNumber == 1 ? $"1 {aWord}" : $"{aNumber} {aWord}s";

    /// <summary>A size as people read it.</summary>
    internal static string Size(long aBytes) => aBytes >= 1_000_000_000 ? $"{(aBytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture)} GB"
        : aBytes >= 1_000_000 ? $"{(aBytes / 1e6).ToString("0", CultureInfo.InvariantCulture)} MB"
        : aBytes >= 1000 ? $"{(aBytes / 1e3).ToString("0", CultureInfo.InvariantCulture)} KB" : aBytes == 1 ? "1 byte" : $"{aBytes} bytes";
}
