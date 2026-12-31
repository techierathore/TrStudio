// Ported from src/TrStudioApi/Endpoints/WorkspaceEndpoints.cs (phase 3, ADR-015): the same routes, answered in process.
using System.Security.Claims;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

using Microsoft.Extensions.DependencyInjection;
using TrStudio.InProcess.Hosting;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Endpoint mapping for the workspace cluster: the generated-asset gallery
/// (<c>/api/v1/assets</c> — browse/filter and reuse-as-input, REQ-FN-025) and creator projects
/// (<c>/api/v1/projects</c> — CRUD plus per-project generation history and one-click reproduce,
/// REQ-FN-026). EVERY handler resolves the caller's AppManager user id and passes it into the
/// owner-filtered repositories so a user can never read another user's assets or projects
/// (BRD-81 / REQ-FN-027).
/// </summary>
/// <remarks>
/// OWNED BY: cluster G (workspace). Only that cluster edits this file; other clusters map their
/// endpoints in their own file.
/// </remarks>
public static class WorkspaceEndpoints
{
    /// <summary>
    /// Maps the workspace endpoints (assets gallery + projects) onto the application pipeline.
    /// </summary>
    /// <param name="aApp">The web application to map endpoints onto.</param>
    /// <returns>The same application for chaining.</returns>
    public static WebApplication MapWorkspaceEndpoints(this WebApplication aApp)
    {
        var vAssets = aApp.MapGroup(ApiRoutes.Assets).WithTags("Assets");
        vAssets.MapGet("", ListAssetsAsync).WithName("ListAssets");
        vAssets.MapGet("{aAssetId:guid}", GetAssetAsync).WithName("GetAsset");
        vAssets.MapGet("{aAssetId:guid}/content", GetAssetContentAsync).WithName("GetAssetContent");
        vAssets.MapGet("{aAssetId:guid}/thumbnail", GetAssetThumbnailAsync).WithName("GetAssetThumbnail");
        vAssets.MapGet("{aAssetId:guid}/use", GetAssetUseAsync).WithName("GetAssetUse");
        vAssets.MapDelete("{aAssetId:guid}", DeleteAssetAsync).WithName("DeleteAsset");

        var vProjects = aApp.MapGroup(ApiRoutes.Projects).WithTags("Projects");
        vProjects.MapGet("", ListProjectsAsync).WithName("ListProjects");
        vProjects.MapPost("", CreateProjectAsync).WithName("CreateProject");
        vProjects.MapGet("{aProjectId:guid}", GetProjectAsync).WithName("GetProject");
        vProjects.MapPut("{aProjectId:guid}", UpdateProjectAsync).WithName("UpdateProject");
        vProjects.MapDelete("{aProjectId:guid}", ArchiveProjectAsync).WithName("ArchiveProject");
        vProjects.MapGet("{aProjectId:guid}/history", GetProjectHistoryAsync).WithName("GetProjectHistory");

        return aApp;
    }

    // ---- Assets (REQ-FN-025) --------------------------------------------------------------

    /// <summary>REQ-FN-136: what still uses one of the caller's Gallery items, for the confirmation.</summary>
    private static async Task<IResult> GetAssetUseAsync(
        Guid aAssetId,
        ClaimsPrincipal aUser,
        TrStudio.Engine.Domain.Library.LibraryDeletionService aDeletion,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vUse = await aDeletion.AssetUseAsync(aAssetId, vUserId, aCancellationToken);
        return vUse is null ? Results.NotFound() : Results.Ok(vUse);
    }

    /// <summary>REQ-FN-136: deletes one of the caller's Gallery items with its files (owner-filtered, BRD-81).</summary>
    private static async Task<IResult> DeleteAssetAsync(
        Guid aAssetId,
        ClaimsPrincipal aUser,
        TrStudio.Engine.Domain.Library.LibraryDeletionService aDeletion,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        return await aDeletion.DeleteAssetAsync(aAssetId, vUserId, aCancellationToken) ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> ListAssetsAsync(
        ClaimsPrincipal aUser,
        IAssetRepository aAssetRepository,
        IGenerationLogRepository aLogRepository,
        CancellationToken aCancellationToken,
        string? aSearch = null,
        string? aKind = null,
        string? aModelId = null,
        Guid? aProjectId = null,
        int aPage = 1,
        int aPageSize = 50)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vFilter = new AssetFilterRequest
        {
            Search = aSearch,
            Kind = aKind,
            ModelId = aModelId,
            ProjectId = aProjectId,
            Page = aPage,
            PageSize = aPageSize
        };

        var vPage = await aAssetRepository.ListAsync(vFilter, vUserId, aCancellationToken);
        return Results.Ok(new PagedResult<AssetResponse>
        {
            Items = await WithRunInfoAsync(vPage.Items.Select(ToAssetResponse).ToList(), vUserId, aLogRepository, aCancellationToken),
            TotalCount = vPage.TotalCount,
            Page = vPage.Page,
            PageSize = vPage.PageSize
        });
    }

    private static async Task<IResult> GetAssetAsync(
        Guid aAssetId,
        ClaimsPrincipal aUser,
        IAssetRepository aAssetRepository,
        IGenerationLogRepository aLogRepository,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vAsset = await aAssetRepository.GetAsync(aAssetId, vUserId, aCancellationToken);
        if (vAsset is null)
        {
            return Results.NotFound();
        }

        var vEnriched = await WithRunInfoAsync(new List<AssetResponse> { ToAssetResponse(vAsset) }, vUserId, aLogRepository, aCancellationToken);
        return Results.Ok(vEnriched[0]);
    }

    /// <summary>
    /// Returns the stored file of one of the caller's own assets (owner-filtered, BRD-81), so a studio
    /// can show the picture a provider returned (REQ-UI-086). 404 when the asset is not the caller's or
    /// its file is missing.
    /// </summary>
    private static async Task<IResult> GetAssetContentAsync(
        Guid aAssetId,
        ClaimsPrincipal aUser,
        IAssetRepository aAssetRepository,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vAsset = await aAssetRepository.GetAsync(aAssetId, vUserId, aCancellationToken);
        if (vAsset is null || string.IsNullOrWhiteSpace(vAsset.StoragePath) || !File.Exists(vAsset.StoragePath))
        {
            return Results.NotFound();
        }

        var vBytes = await File.ReadAllBytesAsync(vAsset.StoragePath, aCancellationToken);
        return Results.File(vBytes, AssetContentTypes.FromPath(vAsset.StoragePath));
    }

    /// <summary>
    /// A small preview of the caller's stored picture, or a poster frame taken from the caller's stored
    /// clip (REQ-UI-120), cached beside the asset. 404 when the asset is not the caller's, its file is
    /// missing, it is audio, or no frame can be taken on this computer.
    /// </summary>
    private static async Task<IResult> GetAssetThumbnailAsync(
        Guid aAssetId,
        ClaimsPrincipal aUser,
        IAssetRepository aAssetRepository,
        TrStudio.Engine.Domain.Media.IAssetThumbnailService aThumbnails,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vAsset = await aAssetRepository.GetAsync(aAssetId, vUserId, aCancellationToken);
        if (vAsset is null)
        {
            return Results.NotFound();
        }

        var vThumbnail = await aThumbnails.GetAsync(vAsset.StoragePath, vAsset.Kind, aCancellationToken);
        if (vThumbnail is null)
        {
            return Results.NotFound();
        }

        return Results.File(await File.ReadAllBytesAsync(vThumbnail.Path, aCancellationToken), vThumbnail.ContentType);
    }

    // ---- Projects (REQ-FN-026) ------------------------------------------------------------

    private static async Task<IResult> ListProjectsAsync(
        ClaimsPrincipal aUser,
        IProjectRepository aProjectRepository,
        CancellationToken aCancellationToken,
        bool aIncludeArchived = false)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vProjects = await aProjectRepository.ListAsync(vUserId, aIncludeArchived, aCancellationToken);
        return Results.Ok(vProjects.Select(ToProjectResponse).ToList());
    }

    private static async Task<IResult> CreateProjectAsync(
        ProjectCreateRequest aRequest,
        ClaimsPrincipal aUser,
        IProjectRepository aProjectRepository,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(aRequest.Name))
        {
            return Results.BadRequest(new { error = "Project name is required." });
        }

        var vNow = DateTime.UtcNow;
        var vProject = new Project
        {
            ProjectId = Guid.NewGuid(),
            UserId = vUserId,
            Name = aRequest.Name.Trim(),
            Description = aRequest.Description,
            IsArchived = false,
            CreatedUtc = vNow,
            UpdatedUtc = vNow
        };

        await aProjectRepository.InsertAsync(vProject, aCancellationToken);
        return Results.Created($"{ApiRoutes.Projects}/{vProject.ProjectId}", ToProjectResponse(vProject));
    }

    private static async Task<IResult> GetProjectAsync(
        Guid aProjectId,
        ClaimsPrincipal aUser,
        IProjectRepository aProjectRepository,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vProject = await aProjectRepository.GetAsync(aProjectId, vUserId, aCancellationToken);
        return vProject is null ? Results.NotFound() : Results.Ok(ToProjectResponse(vProject));
    }

    private static async Task<IResult> UpdateProjectAsync(
        Guid aProjectId,
        ProjectUpdateRequest aRequest,
        ClaimsPrincipal aUser,
        IProjectRepository aProjectRepository,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        // Owner-filtered read first: a miss means "not found or not owned" — never leak existence.
        var vExisting = await aProjectRepository.GetAsync(aProjectId, vUserId, aCancellationToken);
        if (vExisting is null)
        {
            return Results.NotFound();
        }

        if (string.IsNullOrWhiteSpace(aRequest.Name))
        {
            return Results.BadRequest(new { error = "Project name is required." });
        }

        vExisting.Name = aRequest.Name.Trim();
        vExisting.Description = aRequest.Description;
        vExisting.IsArchived = aRequest.IsArchived;
        vExisting.UpdatedUtc = DateTime.UtcNow;

        await aProjectRepository.UpdateAsync(vExisting, vUserId, aCancellationToken);
        return Results.Ok(ToProjectResponse(vExisting));
    }

    private static async Task<IResult> ArchiveProjectAsync(
        Guid aProjectId,
        ClaimsPrincipal aUser,
        IProjectRepository aProjectRepository,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vExisting = await aProjectRepository.GetAsync(aProjectId, vUserId, aCancellationToken);
        if (vExisting is null)
        {
            return Results.NotFound();
        }

        await aProjectRepository.ArchiveAsync(aProjectId, vUserId, aCancellationToken);
        return Results.Ok(new { archived = true });
    }

    private static async Task<IResult> GetProjectHistoryAsync(
        Guid aProjectId,
        ClaimsPrincipal aUser,
        IProjectRepository aProjectRepository,
        IAssetRepository aAssetRepository,
        IGenerationLogRepository aLogRepository,
        CancellationToken aCancellationToken,
        int aPage = 1,
        int aPageSize = 50)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        // Owner-filtered project read first, so history of an unowned project is never revealed.
        var vProject = await aProjectRepository.GetAsync(aProjectId, vUserId, aCancellationToken);
        if (vProject is null)
        {
            return Results.NotFound();
        }

        // Per-project generation history = the project's assets (each carries the full params for
        // one-click reproduce via POST /api/v1/generation-log/{id}/reproduce on the spine).
        var vFilter = new AssetFilterRequest { ProjectId = aProjectId, Page = aPage, PageSize = aPageSize };
        var vHistory = await aAssetRepository.ListAsync(vFilter, vUserId, aCancellationToken);
        return Results.Ok(new PagedResult<AssetResponse>
        {
            Items = await WithRunInfoAsync(vHistory.Items.Select(ToAssetResponse).ToList(), vUserId, aLogRepository, aCancellationToken),
            TotalCount = vHistory.TotalCount,
            Page = vHistory.Page,
            PageSize = vHistory.PageSize
        });
    }

    /// <summary>
    /// Attaches each asset's run details from the generation log — provider kind, price, price source
    /// and failure text (phase 2, REQ-FN-082; owner-filtered, BRD-81). The latest log row per job wins.
    /// </summary>
    internal static async Task<List<AssetResponse>> WithRunInfoAsync(
        List<AssetResponse> aAssets,
        string aUserId,
        IGenerationLogRepository aLogRepository,
        CancellationToken aCancellationToken)
    {
        var vJobIds = aAssets.Select(aAsset => aAsset.JobId).Distinct().ToList();
        var vEntries = await aLogRepository.ListByJobsAsync(vJobIds, aUserId, aCancellationToken);
        var vByJob = new Dictionary<Guid, GenerationLogEntry>();
        foreach (var vEntry in vEntries)
        {
            vByJob[vEntry.JobId] = vEntry;
        }

        foreach (var vAsset in aAssets)
        {
            if (vByJob.TryGetValue(vAsset.JobId, out var vLog))
            {
                vAsset.ProviderKind = vLog.ProviderKind;
                vAsset.ActualCost = vLog.ActualCost;
                vAsset.PriceSource = vLog.PriceSource;
                vAsset.FailureMessage = vLog.FailureMessage;
                vAsset.PriceShownUsd = vLog.CostEstimate;
                vAsset.RequestSentUtc = vLog.RequestSentUtc;
                vAsset.AnswerReceivedUtc = vLog.AnswerReceivedUtc;
                vAsset.PeakMemoryGb = vLog.PeakMemoryGb;
                vAsset.TimeTakenMs = vLog.DurationMs;
                vAsset.BalanceBeforeUsd = vLog.BalanceBeforeUsd;
                vAsset.BalanceAfterUsd = vLog.BalanceAfterUsd;
            }
        }

        return aAssets;
    }

    internal static AssetResponse ToAssetResponse(GeneratedAsset aAsset)
    {
        // Codex check D (30 Dec 2026): a clip's shape and length come from the clip itself; what was saved with it is used only when the file
        // cannot be read here.
        var vClip = aAsset.Kind == "video";
        var vSize = vClip ? TrStudio.Engine.Infrastructure.Storage.Mp4Facts.Size(aAsset.StoragePath) : null;
        var vSeconds = vClip ? TrStudio.Engine.Infrastructure.Storage.Mp4Facts.Seconds(aAsset.StoragePath) : null;
        return new AssetResponse
        {
        AssetId = aAsset.AssetId,
        JobId = aAsset.JobId,
        Kind = aAsset.Kind,
        StoragePath = aAsset.StoragePath,
        ThumbnailPath = aAsset.ThumbnailPath,
        Width = vSize?.Width ?? aAsset.Width,
        Height = vSize?.Height ?? aAsset.Height,
        ModelId = aAsset.ModelId,
        ProjectId = aAsset.ProjectId,
        SeedUsed = aAsset.SeedUsed,
        ParamsJson = aAsset.ParamsJson,
        ProvenanceSigned = AssetResponse.IsSignedManifest(aAsset.ProvenanceJson),
        DurationSeconds = vSeconds ?? AssetResponse.ReadDurationSeconds(aAsset.ProvenanceJson),
        FileSizeBytes = FileSizeOrNull(aAsset.StoragePath),
        CreatedUtc = aAsset.CreatedUtc
        };
    }

    /// <summary>The stored file's size in bytes, or null when it is not on this computer (REQ-UI-154).</summary>
    /// <param name="aPath">The stored file path.</param>
    private static long? FileSizeOrNull(string? aPath) =>
        !string.IsNullOrWhiteSpace(aPath) && File.Exists(aPath) ? new FileInfo(aPath).Length : null;

    private static ProjectResponse ToProjectResponse(Project aProject) => new()
    {
        ProjectId = aProject.ProjectId,
        Name = aProject.Name,
        Description = aProject.Description,
        IsArchived = aProject.IsArchived,
        CreatedUtc = aProject.CreatedUtc,
        UpdatedUtc = aProject.UpdatedUtc
    };

    private static string? ResolveUserId(ClaimsPrincipal aUser)
        => aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value
           ?? aUser.FindFirst("sub")?.Value;
}
