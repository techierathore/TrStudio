using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// Reads the exact list of a model's files at Hugging Face or Civitai, only when the user asked for it by an address or pressed Get
/// (REQ-UI-215, REQ-NFR-039). It asks for lists only, never for a file. A key goes only to the address it belongs to.
/// </summary>
internal sealed partial class ModelListReader(LocalModelOptions aOptions, Func<HttpClient> aHttp, Func<string, CancellationToken, Task<string?>>? aKeyFor)
{
    private const int MostListBytes = 64_000_000;

    /// <summary>Reads what is at an address a person typed.</summary>
    public async Task<IReadOnlyList<LocalModelDefinition>> ReadAsync(string aAddress, CancellationToken aCancellationToken)
    {
        if (!Uri.TryCreate(aAddress.Trim(), UriKind.Absolute, out var vUri) || aAddress.Contains("..", StringComparison.Ordinal))
        {
            throw Wrong();
        }

        var vPath = Uri.UnescapeDataString(vUri.AbsolutePath).Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (IsAt(vUri, aOptions.Civitai) && vPath is ["models", var vModel, ..] && long.TryParse(vModel, out var vNumber))
        {
            return await CivitaiAsync(vNumber, VersionNumber().Match(vUri.Query) is { Success: true } vMatch ? long.Parse(vMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null, aCancellationToken).ConfigureAwait(false);
        }

        if (!IsAt(vUri, aOptions.HuggingFace) || vPath.Length < 2 || !vPath.All(aPiece => SafeName().IsMatch(aPiece)))
        {
            throw Wrong();
        }

        var vRepository = $"{vPath[0]}/{vPath[1]}";
        var vHasPlace = vPath.Length > 3 && vPath[2] is "tree" or "blob" or "resolve";
        if (vPath.Length > 2 && !vHasPlace)
        {
            throw Wrong();
        }

        var (vRevision, vFiles) = await HuggingFaceAsync(vRepository, vHasPlace ? vPath[3] : "main", aCancellationToken).ConfigureAwait(false);
        var vBelow = vHasPlace ? string.Join('/', vPath[4..]) : string.Empty;
        var vChosen = vFiles.Where(aFile => vBelow.Length == 0 || aFile.Path == vBelow || aFile.Path.StartsWith(vBelow + "/", StringComparison.Ordinal)).ToList();
        return LocalModelGrouper.Group(vChosen, vPath[1], vRevision).Select(aVersion => aVersion with { ListAddress = aAddress.Trim() }).ToArray();
    }

    /// <summary>Completes a list that has no size, digest or revision: the same files, now exact. A file the source no longer has is an error, never left out.</summary>
    public async Task<LocalModelDefinition> CompleteAsync(LocalModelDefinition aVersion, CancellationToken aCancellationToken)
    {
        var vLists = new Dictionary<string, (string Revision, IReadOnlyList<ListedFile> Files)>();
        var vFiles = new List<LocalModelFile>();
        foreach (var vFile in aVersion.Files)
        {
            if (!NeedsList(vFile))
            {
                vFiles.Add(vFile);
                continue;
            }

            var (vRepository, vRevision, vBelow) = Place(vFile);
            if (!vLists.TryGetValue($"{vRepository}@{vRevision}", out var vList))
            {
                vLists[$"{vRepository}@{vRevision}"] = vList = await HuggingFaceAsync(vRepository, vRevision, aCancellationToken).ConfigureAwait(false);
            }

            if (vFile.FileName == LocalModelFile.WholeList)
            {
                // The whole folder is the version: every weight and every settings file below the address.
                var vBelowIt = vList.Files.Where(aFile => vBelow.Length == 0 || aFile.Path.StartsWith(vBelow + "/", StringComparison.Ordinal)).ToList();
                vFiles.AddRange(LocalModelGrouper.Group([.. vBelowIt], vRepository.Split('/')[^1], vList.Revision).SelectMany(aGroup => aGroup.Files).DistinctBy(aFile => aFile.FileName));
                continue;
            }

            var vListed = vList.Files.FirstOrDefault(aFile => aFile.Path == vBelow)
                ?? throw Failure(StudioErrorCode.NotFound, $"{vRepository} no longer has {vBelow}, so this version cannot be downloaded.");
            vFiles.Add(vFile with { SizeBytes = vListed.Size, Sha256 = vListed.Sha256, GitOid = vListed.GitOid, SourceAddress = vListed.Address, SourceRevision = vList.Revision });
        }

        if (vFiles.Count == 0)
        {
            throw Failure(StudioErrorCode.NotFound, "The source lists no model files there.");
        }

        return aVersion with { Files = vFiles, SourceRevision = aVersion.SourceRevision ?? vFiles[0].SourceRevision };
    }

    /// <summary>Whether a file's exact facts have to be asked for first.</summary>
    public static bool NeedsList(LocalModelFile aFile) =>
        aFile.SourceAddress is not null && (aFile.FileName == LocalModelFile.WholeList || aFile.SizeBytes is null || (aFile.Sha256 is null && aFile.GitOid is null && aFile.SourceAddress.Contains("/resolve/", StringComparison.Ordinal)));

    /// <summary>Sends one request. Where the answer sends it on, the next address is asked by hand, and the key goes only to an address it belongs to.</summary>
    public async Task<HttpResponseMessage> SendAsync(HttpClient aClient, string aAddress, long aFrom, CancellationToken aCancellationToken)
    {
        var vAddress = new Uri(aAddress);
        for (var vHop = 0; ; vHop++)
        {
            using var vRequest = new HttpRequestMessage(HttpMethod.Get, vAddress);
            vRequest.Headers.UserAgent.ParseAdd("TrStudio");
            if (aFrom > 0)
            {
                vRequest.Headers.Range = new RangeHeaderValue(aFrom, null);
            }

            if (aKeyFor is not null && await aKeyFor(vAddress.AbsoluteUri, aCancellationToken).ConfigureAwait(false) is { Length: > 0 } vKey)
            {
                vRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", vKey);
            }

            var vAnswer = await aClient.SendAsync(vRequest, HttpCompletionOption.ResponseHeadersRead, aCancellationToken).ConfigureAwait(false);
            if ((int)vAnswer.StatusCode is not (301 or 302 or 303 or 307 or 308) || vAnswer.Headers.Location is not { } vNext)
            {
                return vAnswer;
            }

            vAnswer.Dispose();
            vNext = vNext.IsAbsoluteUri ? vNext : new Uri(vAddress, vNext);
            if (vHop >= 5 || vNext.Scheme is not ("https" or "http") || (vAddress.Scheme == "https" && vNext.Scheme != "https"))
            {
                throw Failure(StudioErrorCode.NetworkFailed, $"{vAddress.Host} sent the request on to an address that is not used. Nothing was fetched.", true);
            }

            vAddress = vNext;
        }
    }

    /// <summary>What a refused request means, in one plain line.</summary>
    public static StudioContractException Refused(HttpStatusCode aStatus, string aAddress)
    {
        var vHost = new Uri(aAddress).Host;
        return aStatus switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => Failure(StudioErrorCode.PermissionDenied,
                $"{vHost} wants you to sign in for this model. Accept its licence on its page, save your key on RunPod & Ops, and try again.", true),
            HttpStatusCode.NotFound => Failure(StudioErrorCode.NotFound, $"{vHost} has nothing at that address."),
            _ => Failure(StudioErrorCode.NetworkFailed, $"{vHost} did not give the answer ({(int)aStatus}). What is here is kept; try again later.", true),
        };
    }

    /// <summary>Creates a failure.</summary>
    public static StudioContractException Failure(StudioErrorCode aCode, string aLine, bool aCanRetry = false, Exception? aInner = null) =>
        new(new StudioError(aCode, aLine, aCanRetry, aInner?.Message), aInner);

    private static StudioContractException Wrong() => Failure(StudioErrorCode.InvalidRequest, "Give the address of a model on huggingface.co or civitai.com, as the browser shows it.");

    private async Task<(string Revision, IReadOnlyList<ListedFile> Files)> HuggingFaceAsync(string aRepository, string aRevision, CancellationToken aCancellationToken)
    {
        var vHub = aOptions.HuggingFace.TrimEnd('/');
        using var vAbout = await JsonAsync($"{vHub}/api/models/{aRepository}/revision/{Uri.EscapeDataString(aRevision)}", aCancellationToken).ConfigureAwait(false);
        var vRevision = vAbout.Document.RootElement.TryGetProperty("sha", out var vSha) && vSha.GetString() is { Length: > 0 } vCommit ? vCommit
            : throw Failure(StudioErrorCode.NetworkFailed, "Hugging Face did not say which revision this is.", true);
        var vArchitecture = vAbout.Document.RootElement.TryGetProperty("gguf", out var vGguf) && vGguf.ValueKind == JsonValueKind.Object ? Text(vGguf, "architecture") : null;
        var vFiles = new List<ListedFile>();
        var vNext = $"{vHub}/api/models/{aRepository}/tree/{vRevision}?recursive=1";
        while (vNext is not null)
        {
            using var vPage = await JsonAsync(vNext, aCancellationToken).ConfigureAwait(false);
            foreach (var vEntry in vPage.Document.RootElement.EnumerateArray().Where(aEntry => aEntry.GetProperty("type").GetString() == "file"))
            {
                var vPath = vEntry.GetProperty("path").GetString() ?? string.Empty;
                if (!IsSafePath(vPath))
                {
                    continue;
                }

                var vDigest = vEntry.TryGetProperty("lfs", out var vLfs) && vLfs.TryGetProperty("oid", out var vOid) ? vOid.GetString() : null;
                vFiles.Add(new ListedFile(vPath, vEntry.GetProperty("size").GetInt64(), vDigest, vDigest is null && vEntry.TryGetProperty("oid", out var vGit) ? vGit.GetString() : null,
                    vPath.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && !vPath.Contains("mmproj", StringComparison.OrdinalIgnoreCase) ? vArchitecture : null,
                    Address: $"{vHub}/{aRepository}/resolve/{vRevision}/{string.Join('/', vPath.Split('/').Select(Uri.EscapeDataString))}"));
            }

            vNext = vPage.Next is { } vLink && vLink.StartsWith(vHub + "/", StringComparison.Ordinal) ? vLink : null;
        }

        return (vRevision, vFiles);
    }

    private async Task<IReadOnlyList<LocalModelDefinition>> CivitaiAsync(long aModel, long? aVersion, CancellationToken aCancellationToken)
    {
        var vSite = aOptions.Civitai.TrimEnd('/');
        using var vAbout = await JsonAsync($"{vSite}/api/v1/models/{aModel}", aCancellationToken).ConfigureAwait(false);
        var vModel = vAbout.Document.RootElement;
        var vType = Text(vModel, "type") ?? string.Empty;
        var vName = Text(vModel, "name") ?? $"Civitai {aModel}";
        var vFound = new List<LocalModelDefinition>();
        foreach (var vVersion in vModel.GetProperty("modelVersions").EnumerateArray())
        {
            var vId = vVersion.GetProperty("id").GetInt64();
            if ((aVersion is { } vWanted && vId != vWanted) || !vVersion.TryGetProperty("files", out var vFiles))
            {
                continue;
            }

            foreach (var vFile in vFiles.EnumerateArray())
            {
                var vLeaf = Text(vFile, "name") ?? string.Empty;
                var vAddress = Text(vFile, "downloadUrl");
                if (!ModelSearchParser.IsModelFile(vLeaf) || !IsSafePath(vLeaf) || vAddress is null || !Uri.TryCreate(vAddress, UriKind.Absolute, out var vUri) || !IsAt(vUri, aOptions.Civitai))
                {
                    continue;
                }

                var vRevision = vId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var vDigest = vFile.TryGetProperty("hashes", out var vHashes) ? Text(vHashes, "SHA256") : null;
                var vListed = new ListedFile(vLeaf, vFile.TryGetProperty("sizeKB", out var vSize) ? (long)Math.Round(vSize.GetDouble() * 1024) : null, vDigest, Address: vAddress);
                vFound.AddRange(LocalModelGrouper.Group([vListed], vName, vRevision).Select(aOne => aOne with
                {
                    ModelName = vName, VersionName = Text(vVersion, "name") ?? vRevision,
                    Kind = vType.ToUpperInvariant() switch { "LORA" or "LOCON" or "DORA" => StudioModelKind.Adapter, "CHECKPOINT" when aOne.Kind == StudioModelKind.Unknown => StudioModelKind.Picture, _ => aOne.Kind },
                    ListAddress = $"{vSite}/models/{aModel}?modelVersionId={vId}",
                }));
            }
        }

        return vFound;
    }

    private static (string Repository, string Revision, string Below) Place(LocalModelFile aFile)
    {
        var vPath = Uri.UnescapeDataString(new Uri(aFile.SourceAddress!).AbsolutePath).Split('/', StringSplitOptions.RemoveEmptyEntries);
        return ($"{vPath[0]}/{vPath[1]}", vPath.Length > 3 ? vPath[3] : aFile.SourceRevision ?? "main", vPath.Length > 4 ? string.Join('/', vPath[4..]) : string.Empty);
    }

    private async Task<Answer> JsonAsync(string aAddress, CancellationToken aCancellationToken)
    {
        try
        {
            using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vLimit.CancelAfter(aOptions.Stall);
            using var vClient = aHttp();
            using var vAnswer = await SendAsync(vClient, aAddress, 0, vLimit.Token).ConfigureAwait(false);
            if (!vAnswer.IsSuccessStatusCode)
            {
                throw Refused(vAnswer.StatusCode, aAddress);
            }

            if (vAnswer.Content.Headers.ContentLength > MostListBytes)
            {
                throw Failure(StudioErrorCode.NetworkFailed, "The list at that address is too long to be a model's.");
            }

            var vNext = vAnswer.Headers.TryGetValues("Link", out var vLinks) && NextLink().Match(string.Join(',', vLinks)) is { Success: true } vMatch ? vMatch.Groups[1].Value : null;
            await using var vStream = await vAnswer.Content.ReadAsStreamAsync(vLimit.Token).ConfigureAwait(false);
            return new Answer(await JsonDocument.ParseAsync(vStream, cancellationToken: vLimit.Token).ConfigureAwait(false), vNext);
        }
        catch (OperationCanceledException vLate) when (!aCancellationToken.IsCancellationRequested)
        {
            throw Failure(StudioErrorCode.NetworkFailed, $"{new Uri(aAddress).Host} did not answer in time. Try again.", true, vLate);
        }
        catch (Exception vGone) when (vGone is HttpRequestException or IOException or JsonException)
        {
            throw Failure(StudioErrorCode.NetworkFailed, $"{new Uri(aAddress).Host} could not be reached. Check the network and try again.", true, vGone);
        }
    }

    private static string? Text(JsonElement aElement, string aName) => aElement.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.String ? vValue.GetString() : null;

    /// <summary>The address must be exactly the source's own, port and scheme too.</summary>
    private static bool IsAt(Uri aUri, string aSource) => Uri.TryCreate(aSource, UriKind.Absolute, out var vSource) && string.IsNullOrEmpty(aUri.UserInfo)
        && aUri.Scheme == vSource.Scheme && aUri.Port == vSource.Port && (aUri.Host == vSource.Host || aUri.Host == "www." + vSource.Host);

    /// <summary>A path of a list that stays below its folder.</summary>
    internal static bool IsSafePath(string aPath) => aPath.Length is > 0 and < 500 && !aPath.StartsWith('/') && !aPath.Contains('\\') && !aPath.Contains('\0')
        && aPath.Split('/').All(aPiece => aPiece.Length > 0 && aPiece is not "." and not "..");

    [GeneratedRegex(@"^[A-Za-z0-9._ +()-]+$")]
    private static partial Regex SafeName();

    [GeneratedRegex(@"[?&]modelVersionId=(\d+)")]
    private static partial Regex VersionNumber();

    [GeneratedRegex(@"<([^>]+)>;\s*rel=""next""")]
    private static partial Regex NextLink();

    private sealed record Answer(JsonDocument Document, string? Next) : IDisposable
    {
        public void Dispose() => Document.Dispose();
    }
}
