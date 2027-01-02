using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Infrastructure.Security;

namespace TrStudio.InProcess;

/// <summary>
/// The AppManager sign-in settings put into the build from the git-ignored file
/// <c>appmanager.local.json</c> (phase 3, ADR-019): its address, the application id and one API key.
/// No API secret and no signing key exist.
/// </summary>
/// <param name="BaseUrl">The AppManager address.</param>
/// <param name="ApplicationId">The application id.</param>
/// <param name="ApiKey">The API key.</param>
public sealed record SignInSettings(string? BaseUrl, int? ApplicationId, string? ApiKey)
{
    /// <summary>True when the build carries an id and a key (REQ-UI-098).</summary>
    public bool IsConfigured => ApplicationId is > 0 && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(BaseUrl);

    /// <summary>No settings: the build was made without the file.</summary>
    public static SignInSettings None { get; } = new(null, null, null);
}

/// <summary>What the hosting app (desktop or test host) gives the engine host.</summary>
public sealed class EngineHostOptions
{
    /// <summary>The signed-in user's own TrStudio data folder.</summary>
    public required string DataFolder { get; init; }

    /// <summary>The sign-in settings built into the app.</summary>
    public SignInSettings SignIn { get; init; } = SignInSettings.None;

    /// <summary>TEST HOST ONLY: reads the sign-in settings on every request, so a check can switch them.</summary>
    public Func<SignInSettings>? SignInSource { get; init; }

    /// <summary>The operating system's protection for the key store's unlock key (ADR-020).</summary>
    public required IKeyProtector KeyProtector { get; init; }

    /// <summary>The clock for the kept sign-in's 30 days (tests move it forward); the system clock when null.</summary>
    public TimeProvider? Clock { get; init; }

    /// <summary>How many jobs run at once.</summary>
    public int WorkerCount { get; init; } = 2;

    /// <summary>Whether start-up recovers jobs and starts the workers (tests turn it off to look at a queued job).</summary>
    public bool StartWorkers { get; init; } = true;

    /// <summary>Logging for the engine (the desktop writes a file under its data folder).</summary>
    public ILoggerFactory? LoggerFactory { get; init; }

    /// <summary>Extra in-memory settings (tests only; never a key).</summary>
    public IDictionary<string, string?> ExtraSettings { get; init; } = new Dictionary<string, string?>();

    /// <summary>Extra service registrations (tests replace a provider with a fake here).</summary>
    public Action<IServiceCollection>? ConfigureServices { get; init; }

    /// <summary>Extra routes the host adds (the test host's own sign-in route).</summary>
    public Action<Hosting.WebApplication>? MapExtraRoutes { get; init; }

    /// <summary>
    /// The sign-in sessions to share (BRD-212): a user's own library engine answers the same signed-in
    /// sessions as the app's first engine. Null makes a store of its own.
    /// </summary>
    public Hosting.LocalSessionStore? Sessions { get; init; }

    /// <summary>
    /// Where the kept sign-in and this device's id live (BRD-212): the app's data folder itself, shared by
    /// every user's library. Null means <see cref="DataFolder"/>.
    /// </summary>
    public string? SignInFolder { get; init; }

    /// <summary>
    /// Why this app must not open any library (BRD-213: a test library name that is not allowed). When set,
    /// start-up touches nothing and every screen shows this reason.
    /// </summary>
    public string? StartupRefusal { get; init; }

    /// <summary>
    /// Where a whole copy of the library is kept before a version of the app opens it for the first time (REQ-NFR-026); null makes none. Another
    /// user's library lies inside the app's own and is copied with it, so its engine gets none of this.
    /// </summary>
    public LibraryCopies? Copies { get; init; }

    /// <summary>A copy of these options for another data folder, sharing the sessions given.</summary>
    /// <param name="aDataFolder">The other library's folder.</param>
    /// <param name="aSessions">The sessions to share.</param>
    /// <param name="aSignInFolder">The folder of the kept sign-in and the device id.</param>
    /// <returns>The copy.</returns>
    public EngineHostOptions ForLibrary(string aDataFolder, Hosting.LocalSessionStore aSessions, string aSignInFolder) => new()
    {
        DataFolder = aDataFolder,
        SignIn = SignIn,
        SignInSource = SignInSource,
        KeyProtector = KeyProtector,
        Clock = Clock,
        WorkerCount = WorkerCount,
        StartWorkers = StartWorkers,
        LoggerFactory = LoggerFactory,
        ExtraSettings = new Dictionary<string, string?>(ExtraSettings),
        ConfigureServices = ConfigureServices,
        MapExtraRoutes = MapExtraRoutes,
        Sessions = aSessions,
        SignInFolder = aSignInFolder,
        StartupRefusal = StartupRefusal
    };
}
