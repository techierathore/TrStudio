using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// REQ-UI-157: <c>GET /api/v1/account/library-size</c> tells Account how much room the signed-in user's library
/// takes. The route is answered by the signed-in user's own library engine, so it counts only that library.
/// </summary>
public static class LibrarySizeEndpoints
{
    /// <summary>The setting that names the folder of the library's copies; only the app's own library has one.</summary>
    public const string CopiesFolderKey = "LocalStore:CopiesFolder";

    /// <summary>Maps the library-size route.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same application for chaining.</returns>
    public static WebApplication MapLibrarySizeEndpoints(this WebApplication aApp)
    {
        aApp.MapGet($"{ApiRoutes.Account}/library-size", (IConfiguration aConfiguration) =>
        {
            var vFolder = aConfiguration[LocalStoreOptions.DataFolderKey] ?? string.Empty;
            var vCopy = aConfiguration[CopiesFolderKey] is { Length: > 0 } vCopies ? LibraryCopy.Last(vCopies) : null;
            return Results.Ok(new LibrarySizeResponse { Bytes = LibrarySize.MeasureBytes(vFolder, aSkipOtherLibraries: true), CopyFolder = vCopy?.Folder, CopyMadeUtc = vCopy?.MadeUtc });
        }).WithName("GetLibrarySize");
        return aApp;
    }
}
