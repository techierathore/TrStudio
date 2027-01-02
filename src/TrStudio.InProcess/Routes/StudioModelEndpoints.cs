using System.Security.Claims;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// The models on this Mac (BRD-377, BRD-385). Every signed-in user may look; only an owner or operator may get, stop or remove, as on
/// today's Model Library. A failure is a <see cref="StudioError"/> with its code.
/// </summary>
public static class StudioModelEndpoints
{
    /// <summary>Models, POST: compares the files that are here with their digests, without a network. Answers a StudioModelTransfer.</summary>
    public const string ModelCheck = "versions/{aVersionId}/check";

    /// <summary>Models, POST: starts to check what lies in the model folder and was never compared, without a network. Answers how many checks were started.</summary>
    public const string ModelCheckFound = "check-found";

    /// <summary>Models, POST: the yes to the user's own text files that no list names. They are read through once, without a network. Answers a StudioModelTransfer.</summary>
    public const string ModelUseOwn = "versions/{aVersionId}/use-own";

    /// <summary>Models, GET: the user's removals that can still be undone, newest first. Answers a list of StudioModelRemoval.</summary>
    public const string ModelRemovals = "removals";

    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapStudioModelEndpoints(this WebApplication aApp)
    {
        var vLook = aApp.MapGroup(ApiRoutes.StudioModels).RequireAuthorization().WithTags("StudioModels");
        vLook.MapGet(StudioRoutes.ModelCatalogue, ([FromQuery(Name = "kind")] string? aKind, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) => StudioAnswer.Of(async () =>
            await aLibrary.GetCatalogueAsync(string.IsNullOrWhiteSpace(aKind) ? null : Enum.TryParse<StudioModelKind>(aKind, true, out var vKind) ? vKind
                : throw new StudioContractException(new StudioError(StudioErrorCode.InvalidRequest, "There is no such kind of model.")), aCancellationToken))).WithName("StudioModelCatalogue");
        vLook.MapGet(StudioRoutes.ModelVersion, (string aVersionId, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.Of(() => aLibrary.GetVersionAsync(aVersionId, aCancellationToken))).WithName("StudioModelVersion");
        vLook.MapGet(StudioRoutes.ModelTransfers, (IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) => StudioAnswer.Of(() => aLibrary.GetTransfersAsync(aCancellationToken))).WithName("StudioModelTransfers");
        vLook.MapGet(StudioRoutes.ModelQueue, (ClaimsPrincipal aUser, IHeavyModelQueue aQueue) => StudioAnswer.For(aUser, aId => Task.FromResult(aQueue.GetEntries(aId)))).WithName("StudioModelQueue");

        var vChange = aApp.MapGroup(ApiRoutes.StudioModels).RequireAuthorization(SpineModule.AdminOnlyPolicy).WithTags("StudioModels");
        vChange.MapPost(StudioRoutes.ModelInspect, (StudioModelInspectRequest aRequest, ClaimsPrincipal aUser, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.InspectAsync(StudioAnswer.Given(aRequest), aId, aCancellationToken))).WithName("StudioModelInspect");
        vChange.MapPost(StudioRoutes.ModelGet, (string aVersionId, ClaimsPrincipal aUser, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.StartGetAsync(aVersionId, aId, aCancellationToken))).WithName("StudioModelGet");
        vChange.MapPost(ModelCheck, (string aVersionId, ClaimsPrincipal aUser, LocalModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.StartCheckAsync(aVersionId, aId, aCancellationToken))).WithName("StudioModelCheck");
        vChange.MapPost(ModelCheckFound, (ClaimsPrincipal aUser, LocalModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.CheckFoundAsync(aId, aCancellationToken))).WithName("StudioModelCheckFound");
        vChange.MapPost(ModelUseOwn, (string aVersionId, ClaimsPrincipal aUser, LocalModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.AllowOwnAsync(aVersionId, aId, aCancellationToken))).WithName("StudioModelUseOwn");
        vChange.MapGet(ModelRemovals, (ClaimsPrincipal aUser, LocalModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.GetRemovalsAsync(aId, aCancellationToken))).WithName("StudioModelRemovals");
        vChange.MapPost(StudioRoutes.ModelTransferResume, (Guid aTransferId, ClaimsPrincipal aUser, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.ResumeGetAsync(aTransferId, aId, aCancellationToken))).WithName("StudioModelResume");
        vChange.MapPost(StudioRoutes.ModelTransferCancel, (Guid aTransferId, ClaimsPrincipal aUser, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.CancelGetAsync(aTransferId, aId, aCancellationToken))).WithName("StudioModelCancel");
        vChange.MapPost(StudioRoutes.ModelRemovalPreview, (string aVersionId, ClaimsPrincipal aUser, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.PreviewRemovalAsync(aVersionId, aId, aCancellationToken))).WithName("StudioModelRemovalPreview");
        vChange.MapPost(StudioRoutes.ModelRemovalConfirm, (Guid aPreviewId, ClaimsPrincipal aUser, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.ConfirmRemovalAsync(aPreviewId, aId, aCancellationToken))).WithName("StudioModelRemovalConfirm");
        vChange.MapPost(StudioRoutes.ModelRemovalUndo, (Guid aRemovalId, ClaimsPrincipal aUser, IStudioModelLibrary aLibrary, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aLibrary.UndoRemovalAsync(aRemovalId, aId, aCancellationToken))).WithName("StudioModelRemovalUndo");
        return aApp;
    }
}

/// <summary>Making pictures, clips, music, 3D objects and adapters on this Mac (BRD-378). A job belongs to the user who asked for it.</summary>
public static class StudioGenerationEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapStudioGenerationEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.StudioGenerations).RequireAuthorization().WithTags("StudioGenerations");
        vGroup.MapPost(StudioRoutes.GenerationCheck, (StudioGenerationRequest aRequest, ClaimsPrincipal aUser, IStudioGenerationService aService, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aService.CheckAsync(StudioAnswer.Given(aRequest), aId, aCancellationToken))).WithName("StudioGenerationCheck");
        vGroup.MapPost(StudioRoutes.GenerationStart, (StudioGenerationRequest aRequest, ClaimsPrincipal aUser, IStudioGenerationService aService, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aService.StartAsync(StudioAnswer.Given(aRequest), aId, aCancellationToken))).WithName("StudioGenerationStart");
        vGroup.MapGet(StudioRoutes.GenerationJob, (Guid aJobId, ClaimsPrincipal aUser, IStudioGenerationService aService, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aService.GetAsync(aJobId, aId, aCancellationToken))).WithName("StudioGenerationJob");
        vGroup.MapGet(StudioRoutes.GenerationEvents, (Guid aJobId, [FromQuery(Name = "after")] long? aAfter, ClaimsPrincipal aUser, IStudioGenerationService aService, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => PageAsync(aService.WatchAsync(aJobId, aId, aAfter ?? 0, aCancellationToken), aAfter ?? 0))).WithName("StudioGenerationEvents");
        vGroup.MapPost(StudioRoutes.GenerationCancel, (Guid aJobId, ClaimsPrincipal aUser, IStudioGenerationService aService, CancellationToken aCancellationToken) =>
            StudioAnswer.For(aUser, aId => aService.CancelAsync(aJobId, aId, aCancellationToken))).WithName("StudioGenerationCancel");
        return aApp;
    }

    /// <summary>Takes the events that are there now and does not wait for the next one.</summary>
    private static async Task<StudioEventPage<StudioGenerationEvent>> PageAsync(IAsyncEnumerable<StudioGenerationEvent> aEvents, long aAfter)
    {
        var vEvents = new List<StudioGenerationEvent>();
        using var vStop = new CancellationTokenSource();
        await using var vReader = aEvents.GetAsyncEnumerator(vStop.Token);
        while (true)
        {
            var vNext = vReader.MoveNextAsync().AsTask();
            if (!vNext.IsCompleted)
            {
                await vStop.CancelAsync();
                try
                {
                    // An event that came at this very moment is still taken.
                    if (!await vNext)
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
            else if (!await vNext)
            {
                // The stream is over: the last event was given now or before.
                return new StudioEventPage<StudioGenerationEvent>(vEvents, vEvents.Count > 0 ? vEvents[^1].Sequence : aAfter, true);
            }

            vEvents.Add(vReader.Current);
            if (vReader.Current.IsLast || vStop.IsCancellationRequested)
            {
                break;
            }
        }

        return new StudioEventPage<StudioGenerationEvent>(vEvents, vEvents.Count > 0 ? vEvents[^1].Sequence : aAfter, vEvents.Count > 0 && vEvents[^1].IsLast);
    }
}

/// <summary>Turns an answer or a <see cref="StudioContractException"/> into the route's answer.</summary>
internal static class StudioAnswer
{
    public static async Task<IResult> Of<T>(Func<Task<T>> aWork)
    {
        try
        {
            return Results.Ok(await aWork());
        }
        catch (StudioContractException vRefused)
        {
            return Refused(vRefused.Error);
        }
    }

    public static Task<IResult> For<T>(ClaimsPrincipal aUser, Func<string, Task<T>> aWork) =>
        (aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value) is { Length: > 0 } vUser ? Of(() => aWork(vUser)) : Task.FromResult(Results.Unauthorized());

    public static async Task<IResult> Done(ClaimsPrincipal aUser, Func<string, Task> aWork)
    {
        var vIsDone = false;
        var vAnswer = await For<object?>(aUser, async aId =>
        {
            await aWork(aId);
            vIsDone = true;
            return null;
        });
        return vIsDone ? Results.NoContent() : vAnswer;
    }

    public static T Given<T>(T? aBody) where T : class => aBody ?? throw new StudioContractException(new StudioError(StudioErrorCode.InvalidRequest, "The request is empty."));

    private static IResult Refused(StudioError aError) => Results.Json(aError, statusCode: aError.Code switch
    {
        StudioErrorCode.NotFound => 404,
        StudioErrorCode.PermissionDenied => 403,
        StudioErrorCode.InvalidRequest => 400,
        _ => 409,
    });
}
