using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Infrastructure.ModelSources;

/// <summary>
/// Searches a saved model source by name, lists a model's files and reads a pasted address (REQ-UI-199,
/// BRD-333). A source's saved token goes only to that source's own address. Every failure is a
/// <see cref="ModelSearchException"/> with a plain sentence.
/// </summary>
public class ModelSearchService
{
    /// <summary>The name of the HTTP client the search uses.</summary>
    public const string HttpClientName = "ModelSearch";

    private readonly IModelSourceRepository objSources;
    private readonly IModelSourceTokenStore objTokens;
    private readonly IHttpClientFactory objHttp;
    private readonly ModelSourceOptions objOptions;

    /// <summary>Initialises the service.</summary>
    /// <param name="aSources">The saved sources.</param>
    /// <param name="aTokens">Their encrypted tokens.</param>
    /// <param name="aHttp">Factory of HTTP clients.</param>
    /// <param name="aOptions">The two known sources' default addresses.</param>
    public ModelSearchService(IModelSourceRepository aSources, IModelSourceTokenStore aTokens, IHttpClientFactory aHttp, ModelSourceOptions aOptions)
    {
        objSources = aSources;
        objTokens = aTokens;
        objHttp = aHttp;
        objOptions = aOptions;
    }

    /// <summary>The first twenty models of a source whose name matches.</summary>
    /// <param name="aSourceId">The source.</param>
    /// <param name="aQuery">The name typed.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The models.</returns>
    public async Task<List<FoundModel>> SearchAsync(Guid aSourceId, string? aQuery, CancellationToken aCancellationToken = default)
    {
        var vQuery = (aQuery ?? string.Empty).Trim();
        if (vQuery.Length == 0)
        {
            throw new ModelSearchException("Type a model's name, then press Search.");
        }

        var vSource = await RequireSourceAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        var vRoot = ApiRoot(vSource.BaseUrl);
        var (vUrl, vParse) = vSource.Kind switch
        {
            ModelSourceKind.HuggingFace => ($"{vRoot}/api/models?search={Uri.EscapeDataString(vQuery)}&limit=20", (Func<string, List<FoundModel>>)ModelSearchParser.HuggingFaceSearch),
            ModelSourceKind.Civitai => ($"{vRoot}/api/v1/models?query={Uri.EscapeDataString(vQuery)}&limit=20", ModelSearchParser.CivitaiSearch),
            _ => throw NotSearchable(vSource.Name)
        };
        var vToken = await objTokens.GetTokenAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        return Read(await GetAsync(vUrl, vToken, vSource.Name, aCancellationToken).ConfigureAwait(false), vSource.Name, vParse);
    }

    /// <summary>The model files of one search result.</summary>
    /// <param name="aSourceId">The source.</param>
    /// <param name="aModelId">The result's id.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The files.</returns>
    public async Task<ModelFilesResponse> FilesAsync(Guid aSourceId, string? aModelId, CancellationToken aCancellationToken = default)
    {
        var vSource = await RequireSourceAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        var vToken = await objTokens.GetTokenAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        var vId = (aModelId ?? string.Empty).Trim();
        return vSource.Kind switch
        {
            ModelSourceKind.HuggingFace => await HuggingFaceFilesAsync(vSource.SourceId, ApiRoot(vSource.BaseUrl), vId, vToken, vSource.Name, aCancellationToken).ConfigureAwait(false),
            ModelSourceKind.Civitai => await CivitaiFilesAsync(vSource.SourceId, ApiRoot(vSource.BaseUrl), vId, null, vToken, vSource.Name, aCancellationToken).ConfigureAwait(false),
            _ => throw NotSearchable(vSource.Name)
        };
    }

    /// <summary>
    /// Reads a pasted address: a model file's address is offered as it is; a Hugging Face or Civitai model page
    /// lists its files.
    /// </summary>
    /// <param name="aRequest">The address and the source picked on the screen.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The files.</returns>
    public async Task<ModelFilesResponse> LookAsync(ModelAddressRequest aRequest, CancellationToken aCancellationToken = default)
    {
        var vText = (aRequest.Address ?? string.Empty).Trim();
        if (!Uri.TryCreate(vText, UriKind.Absolute, out var vAddress) || (vAddress.Scheme != Uri.UriSchemeHttp && vAddress.Scheme != Uri.UriSchemeHttps))
        {
            throw new ModelSearchException("That is not a web address. Paste one that starts with https://");
        }

        var vEnabled = (await objSources.ListAsync(aCancellationToken).ConfigureAwait(false)).Where(aSource => aSource.IsEnabled).ToList();
        if (vEnabled.Count == 0)
        {
            throw new ModelSearchException("Switch on a source on Model Sources first.");
        }

        // The saved source of the same website, so its token is used; else the picked one, whose token stays at home.
        var vMatch = vEnabled.FirstOrDefault(aSource => SameHost(aSource.BaseUrl, vAddress));
        var vSource = vMatch ?? vEnabled.FirstOrDefault(aSource => aSource.SourceId == aRequest.SourceId) ?? vEnabled[0];
        var vToken = vMatch is null ? null : await objTokens.GetTokenAsync(vMatch.SourceId, aCancellationToken).ConfigureAwait(false);
        ModelSourceKind? vKind = vMatch?.Kind is ModelSourceKind.HuggingFace or ModelSourceKind.Civitai ? vMatch.Kind
            : SameHost(objOptions.HuggingFaceBaseUrl, vAddress) ? ModelSourceKind.HuggingFace
            : SameHost(objOptions.CivitaiBaseUrl, vAddress) ? ModelSourceKind.Civitai
            : null;
        var vRoot = vMatch is not null ? ApiRoot(vMatch.BaseUrl) : vAddress.GetLeftPart(UriPartial.Authority);
        var vPath = vAddress.AbsolutePath.Trim('/');
        var vSegments = vPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        var vDownload = Regex.Match(vPath, @"(^|/)api/download/models/(\d+)$");
        if (vKind == ModelSourceKind.Civitai && vDownload.Success)
        {
            return await CivitaiDownloadAsync(vSource.SourceId, vRoot, vText, vDownload.Groups[2].Value, vToken, aCancellationToken).ConfigureAwait(false);
        }

        if (ModelSearchParser.IsModelFile(vAddress.AbsolutePath))
        {
            // Hugging Face's "blob" address is the file's web page; "resolve" is the file.
            var vFileUrl = vKind == ModelSourceKind.HuggingFace ? vText.Replace("/blob/", "/resolve/", StringComparison.Ordinal) : vText;
            var vName = Uri.UnescapeDataString(vSegments[^1]);
            var vFile = new FoundModelFile
            {
                FileName = vName,
                Label = vName,
                DownloadUrl = vFileUrl,
                Folder = ModelSearchParser.SuggestFolder(Uri.UnescapeDataString(vPath))
            };
            return Single(vSource.SourceId, vFile);
        }

        if (vKind == ModelSourceKind.HuggingFace && vSegments.Length >= 2 && (vSegments.Length == 2 || vSegments[2] == "tree"))
        {
            return await HuggingFaceFilesAsync(vSource.SourceId, vRoot, $"{vSegments[0]}/{vSegments[1]}", vToken, "Hugging Face", aCancellationToken).ConfigureAwait(false);
        }

        var vPage = Regex.Match(vPath, @"^models/(\d+)(/|$)");
        if (vKind == ModelSourceKind.Civitai && vPage.Success)
        {
            var vVersion = Regex.Match(vAddress.Query, @"[?&]modelVersionId=(\d+)");
            long? vVersionId = vVersion.Success && long.TryParse(vVersion.Groups[1].Value, out var vNumber) ? vNumber : null;
            return await CivitaiFilesAsync(vSource.SourceId, vRoot, vPage.Groups[1].Value, vVersionId, vToken, "Civitai", aCancellationToken).ConfigureAwait(false);
        }

        throw new ModelSearchException("That address is not a model file, a Hugging Face model page or a Civitai model page.");
    }

    /// <summary>A source's address without a trailing slash or an <c>/api</c> ending, ready for an API path.</summary>
    /// <param name="aBaseUrl">The saved address.</param>
    /// <returns>The root.</returns>
    public static string ApiRoot(string aBaseUrl) => Regex.Replace(aBaseUrl.Trim().TrimEnd('/'), "/api(/v1)?$", string.Empty, RegexOptions.IgnoreCase);

    private static bool SameHost(string aBaseUrl, Uri aAddress) =>
        Uri.TryCreate(aBaseUrl, UriKind.Absolute, out var vBase) && string.Equals(vBase.Authority, aAddress.Authority, StringComparison.OrdinalIgnoreCase);

    private static ModelSearchException NotSearchable(string aName) =>
        new($"{aName} is a Custom URL, which cannot be searched. Paste the model's address instead.");

    private static ModelFilesResponse Single(Guid aSourceId, FoundModelFile aFile) =>
        new() { SourceId = aSourceId, ModelName = aFile.FileName, Files = new() { aFile } };

    private async Task<ModelFilesResponse> HuggingFaceFilesAsync(Guid aSourceId, string aRoot, string aModelId, string? aToken, string aSite, CancellationToken aCancellationToken)
    {
        if (!Regex.IsMatch(aModelId, @"^[\w.\-]+(/[\w.\-]+)?$") || aModelId.Contains("..", StringComparison.Ordinal))
        {
            throw new ModelSearchException("That is not a Hugging Face model name.");
        }

        var vJson = await GetAsync($"{aRoot}/api/models/{aModelId}/tree/main?recursive=true", aToken, aSite, aCancellationToken).ConfigureAwait(false);
        var vFiles = Read(vJson, aSite, aText => ModelSearchParser.HuggingFaceFiles(aText, aRoot, aModelId));
        return new ModelFilesResponse { SourceId = aSourceId, ModelName = aModelId, Files = vFiles };
    }

    private async Task<ModelFilesResponse> CivitaiFilesAsync(Guid aSourceId, string aRoot, string aModelId, long? aVersionId, string? aToken, string aSite, CancellationToken aCancellationToken)
    {
        if (!Regex.IsMatch(aModelId, @"^\d+$"))
        {
            throw new ModelSearchException("That is not a Civitai model number.");
        }

        var vJson = await GetAsync($"{aRoot}/api/v1/models/{aModelId}", aToken, aSite, aCancellationToken).ConfigureAwait(false);
        return Read(vJson, aSite, aText => new ModelFilesResponse
        {
            SourceId = aSourceId,
            ModelName = (string?)JsonNode.Parse(aText)?["name"] ?? $"Model {aModelId}",
            Files = ModelSearchParser.CivitaiFiles(aText, aVersionId)
        });
    }

    /// <summary>A Civitai download address ends in a number, so the version is asked for the file's real name.</summary>
    private async Task<ModelFilesResponse> CivitaiDownloadAsync(Guid aSourceId, string aRoot, string aAddress, string aVersionId, string? aToken, CancellationToken aCancellationToken)
    {
        var vFile = new FoundModelFile
        {
            FileName = $"civitai-{aVersionId}.safetensors",
            Label = $"civitai-{aVersionId}.safetensors",
            DownloadUrl = aAddress
        };
        try
        {
            var vVersion = JsonNode.Parse(await GetAsync($"{aRoot}/api/v1/model-versions/{aVersionId}", aToken, "Civitai", aCancellationToken).ConfigureAwait(false));
            var vFiles = vVersion is null ? new List<FoundModelFile>() : ModelSearchParser.CivitaiVersionFiles(vVersion, (string?)vVersion["model"]?["type"], null);
            if (vFiles.Count > 0)
            {
                // The pasted address keeps its own choice of file; only the name, size and folder are borrowed.
                var vKnown = vFiles.FirstOrDefault(aFound => string.Equals(aFound.DownloadUrl, aAddress, StringComparison.OrdinalIgnoreCase)) ?? vFiles[0];
                vKnown.DownloadUrl = aAddress;
                vFile = vKnown;
            }
        }
        catch (Exception vException) when (vException is ModelSearchException or JsonException or InvalidOperationException)
        {
            // Civitai did not describe the version: the address is still offered, under a plain name.
        }

        return Single(aSourceId, vFile);
    }

    private async Task<ModelSource> RequireSourceAsync(Guid aSourceId, CancellationToken aCancellationToken)
    {
        var vSource = await objSources.GetAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        if (vSource is null || !vSource.IsEnabled)
        {
            throw new ModelSearchException("That source is not switched on. Switch it on on Model Sources.");
        }

        return vSource;
    }

    private static T Read<T>(string aJson, string aSite, Func<string, T> aParse)
    {
        try
        {
            return aParse(aJson);
        }
        catch (Exception vException) when (vException is JsonException or InvalidOperationException)
        {
            throw new ModelSearchException($"{aSite} answered with something TrStudio cannot read. Check the source's address on Model Sources.");
        }
    }

    private async Task<string> GetAsync(string aUrl, string? aToken, string aSite, CancellationToken aCancellationToken)
    {
        using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vLimit.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var vRequest = new HttpRequestMessage(HttpMethod.Get, aUrl);
            if (!string.IsNullOrWhiteSpace(aToken))
            {
                vRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", aToken);
            }

            var vClient = objHttp.CreateClient(HttpClientName);
            using var vResponse = await vClient.SendAsync(vRequest, vLimit.Token).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                throw new ModelSearchException(vResponse.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => $"{aSite} refused. Add or check the source's API token on Model Sources.",
                    HttpStatusCode.NotFound => $"{aSite} has no model there.",
                    HttpStatusCode.TooManyRequests => $"{aSite} says too many requests. Wait a minute and try again.",
                    _ => $"{aSite} answered {(int)vResponse.StatusCode}. Try again in a moment."
                });
            }

            return await vResponse.Content.ReadAsStringAsync(vLimit.Token).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is HttpRequestException or UriFormatException or InvalidOperationException
            || (vException is OperationCanceledException && !aCancellationToken.IsCancellationRequested))
        {
            throw new ModelSearchException($"{aSite} did not answer. Check the internet connection and the source's address.");
        }
    }
}
