using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TrStudio.Models.Enums;

namespace TrStudio.InProcess;

/// <summary>
/// One library per signed-in user (BRD-212, owner run of 22 Nov 2026, point 6). Every user of this computer
/// who signs in to TrStudio gets a library of their own: a database, pictures, clips and provider keys in
/// <c>users/&lt;their AppManager id&gt;/</c> under the app's data folder, served by an engine of its own. The
/// library already in the data folder (every build before this one kept one library for everybody) stays
/// with the owner: the first user who signs in with the Owner role after this change. That choice is kept in
/// <see cref="OwnerFileName"/> and never made again. Signing in, the kept sign-in and the device id stay in
/// the data folder itself and are shared, so one session is answered by whichever library is its user's.
/// </summary>
public sealed class LibraryRouter : IAsyncDisposable
{
    /// <summary>The file in the data folder naming the user whose library the data folder itself is.</summary>
    public const string OwnerFileName = "library-owner.json";

    /// <summary>The folder under the data folder that holds every other user's library.</summary>
    public const string UsersFolderName = "users";

    private readonly EngineHostOptions objOptions;
    private readonly ConcurrentDictionary<string, Lazy<Task<EngineHost>>> objLibraries = new(StringComparer.Ordinal);
    private readonly object objOwnerLock = new();

    private LibraryRouter(EngineHostOptions aOptions, EngineHost aRoot)
    {
        objOptions = aOptions;
        Root = aRoot;
    }

    /// <summary>The engine over the data folder itself: sign-in, and the owner's library.</summary>
    public EngineHost Root { get; }

    /// <summary>The app's data folder.</summary>
    public string DataFolder => objOptions.DataFolder;

    /// <summary>Builds the router and its first engine; call <see cref="StartAsync"/> next.</summary>
    /// <param name="aOptions">The app's engine options (its data folder is the root).</param>
    /// <returns>The router.</returns>
    public static LibraryRouter Create(EngineHostOptions aOptions)
    {
        ArgumentNullException.ThrowIfNull(aOptions);
        return new LibraryRouter(aOptions, EngineHost.Create(aOptions));
    }

    /// <summary>Starts the first engine (migrates the data folder's own library).</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when it is ready.</returns>
    public Task<bool> StartAsync(CancellationToken aCancellationToken = default) => Root.StartAsync(aCancellationToken);

    /// <summary>The user whose library the data folder itself is, or null while no owner has signed in.</summary>
    /// <returns>The AppManager user id, or null.</returns>
    public string? OwnerUserId()
    {
        var vPath = Path.Combine(DataFolder, OwnerFileName);
        if (!File.Exists(vPath))
        {
            return null;
        }

        try
        {
            using var vDocument = JsonDocument.Parse(File.ReadAllText(vPath));
            return vDocument.RootElement.TryGetProperty("UserId", out var vId) && vId.ValueKind == JsonValueKind.String ? vId.GetString() : null;
        }
        catch (Exception vException) when (vException is IOException or JsonException or UnauthorizedAccessException)
        {
            Root.Logger.LogError(vException, "The library owner file could not be read");
            return null;
        }
    }

    /// <summary>The folder of a user's library (the data folder itself for the owner).</summary>
    /// <param name="aUserId">The AppManager user id.</param>
    /// <returns>The folder.</returns>
    public string LibraryFolderFor(string aUserId)
        => string.Equals(OwnerUserId(), aUserId, StringComparison.Ordinal)
            ? DataFolder
            : Path.Combine(DataFolder, UsersFolderName, SafeFolderName(aUserId));

    /// <summary>
    /// The engine that answers a request: the signed-in user's own library, or the first engine when
    /// nobody is signed in (sign-in, the kept sign-in, the start-up check).
    /// </summary>
    /// <param name="aUser">The request's user.</param>
    /// <returns>The engine.</returns>
    public async Task<EngineHost> HostForAsync(ClaimsPrincipal aUser)
    {
        ArgumentNullException.ThrowIfNull(aUser);
        var vUserId = aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (aUser.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(vUserId))
        {
            return Root;
        }

        if (IsOwner(vUserId, aUser.IsInRole(UserRole.Owner.ToString())))
        {
            return Root;
        }

        var vLibrary = objLibraries.GetOrAdd(vUserId, aId => new Lazy<Task<EngineHost>>(() => OpenLibraryAsync(aId)));
        return await vLibrary.Value.ConfigureAwait(false);
    }

    /// <summary>Stops every engine.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        // All at the same time: each engine keeps to EngineHost.CloseTime, and the app waits only that long for all of them.
        await Task.WhenAll(objLibraries.Values.Where(aLibrary => aLibrary.IsValueCreated).Select(CloseAsync).Append(Root.DisposeAsync().AsTask())).ConfigureAwait(false);

        static async Task CloseAsync(Lazy<Task<EngineHost>> aLibrary)
        {
            try
            {
                await (await aLibrary.Value.ConfigureAwait(false)).DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Closing.
            }
        }
    }

    /// <summary>A user id as a folder name: letters, digits, '-' and '_' kept; anything else hashed.</summary>
    /// <param name="aUserId">The user id.</param>
    /// <returns>The folder name.</returns>
    public static string SafeFolderName(string aUserId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(aUserId);
        if (aUserId.Length <= 64 && aUserId.All(aChar => char.IsAsciiLetterOrDigit(aChar) || aChar is '-' or '_'))
        {
            return aUserId;
        }

        return "u-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(aUserId)))[..32].ToLowerInvariant();
    }

    private bool IsOwner(string aUserId, bool aIsOwnerRole)
    {
        var vOwner = OwnerUserId();
        if (vOwner is not null)
        {
            return string.Equals(vOwner, aUserId, StringComparison.Ordinal);
        }

        if (!aIsOwnerRole)
        {
            return false;
        }

        lock (objOwnerLock)
        {
            vOwner = OwnerUserId();
            if (vOwner is null)
            {
                File.WriteAllText(
                    Path.Combine(DataFolder, OwnerFileName),
                    JsonSerializer.Serialize(new { UserId = aUserId, SinceUtc = DateTime.UtcNow.ToString("O") }));
                Root.Logger.LogInformation("The data folder's own library is kept for the first owner who signed in");
                return true;
            }

            return string.Equals(vOwner, aUserId, StringComparison.Ordinal);
        }
    }

    private async Task<EngineHost> OpenLibraryAsync(string aUserId)
    {
        var vFolder = Path.Combine(DataFolder, UsersFolderName, SafeFolderName(aUserId));
        var vHost = EngineHost.Create(objOptions.ForLibrary(vFolder, Root.Sessions, objOptions.SignInFolder ?? DataFolder));
        await vHost.StartAsync().ConfigureAwait(false);
        return vHost;
    }
}
