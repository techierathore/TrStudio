using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using Serilog;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Auth;
using TrStudio.Dev;
using TrStudio.Engine;
using TrStudio.InProcess;
using TrStudioUI.Auth;
using TrStudioUI.Navigation;

namespace TrStudio;

/// <summary>
/// Builds the TrStudio desktop app (phase 3, ADR-015 to ADR-020): one process holding the
/// <c>TrStudioUI</c> screens, the engine, the local SQLite store and the in-app job runner. There is no
/// API process and no web server: the screens' named <c>TrStudioApi</c> client is answered in process
/// by <see cref="InProcessEngineHandler"/>. The data lives in the signed-in user's own app data folder;
/// sign-in uses the AppManager application id and key built into the app. Nothing is read from an
/// environment variable and no user edits a settings file.
/// </summary>
public static class MauiProgram
{
    /// <summary>Creates the MAUI app.</summary>
    /// <returns>The app.</returns>
    public static MauiApp CreateMauiApp()
    {
        var vBuilder = MauiApp.CreateBuilder();
        vBuilder
            .UseMauiApp<App>()
            .ConfigureFonts(aFonts =>
            {
                aFonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        vBuilder.Services.AddMauiBlazorWebView();

        vBuilder.Services.AddTrBlazeUIPrimitives();
        vBuilder.Services.AddScoped<ToastService>();

        var vSettings = DesktopSettings.Load();
        vBuilder.Configuration.AddInMemoryCollection(vSettings.ToConfiguration());

        // The app's data folder (Mac: the app's container; Windows: the user's local app data). A Debug build
        // started with --library test-<name> opens a test library instead, never this one (BRD-213).
#if DEBUG
        const bool cTestLibrariesAllowed = true;
#else
        const bool cTestLibrariesAllowed = false;
#endif
        var vLibrary = DesktopLibrary.Choose(FileSystem.AppDataDirectory, Environment.GetCommandLineArgs(), cTestLibrariesAllowed);
        var vDataFolder = vLibrary.DataFolder;
        var vLoggerFactory = CreateFileLogging(vDataFolder);
        vBuilder.Logging.AddSerilog(dispose: false);

        // The engine inside the app: one library per signed-in user (BRD-212); create the first engine,
        // then prepare its store and start the jobs. Each other user's library opens at their sign-in.
        var vLibraries = LibraryRouter.Create(new EngineHostOptions
        {
            DataFolder = vDataFolder,
            StartupRefusal = vLibrary.Refusal,
            SignIn = AppManagerBuildSettings.Load(),
            KeyProtector = new SecureStorageKeyProtector(),
            LoggerFactory = vLoggerFactory,
#if MACCATALYST
            // REQ-NFR-023: the Mac app joins clips with Apple's AVFoundation (ffmpeg cannot be relied on in the sandbox).
            ConfigureServices = aServices =>
            {
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.Replace(aServices, ServiceDescriptor.Singleton<TrStudio.Engine.Domain.Video.IClipJoiner, TrStudio.Platforms.MacCatalyst.AvFoundationClipJoiner>());
                // REQ-UI-120: previews and poster frames come from AVFoundation too.
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.Replace(aServices, ServiceDescriptor.Singleton<TrStudio.Engine.Domain.Media.IMediaThumbnailer, TrStudio.Platforms.MacCatalyst.AvFoundationMediaThumbnailer>());
                // BRD-263: Make episode joins with AVFoundation too (cards, captions and the 1920 by 1080 frame).
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.Replace(aServices, ServiceDescriptor.Singleton<TrStudio.Engine.Domain.Episodes.IEpisodeComposer, TrStudio.Platforms.MacCatalyst.AvFoundationEpisodeComposer>());
            },
            // BRD-263: finished episodes go to Movies/TrStudio; a test library keeps them in its own Exports folder.
            ExtraSettings = new Dictionary<string, string?>
            {
                // --episodes-to-movies (Debug, test library only): the paid trial of 30 Nov 2026 leaves its MP4s in Movies/TrStudio.
                [TrStudio.Engine.Domain.Episodes.EpisodeOutput.FolderKey] = vLibrary.EpisodesToMovies
                    ? Path.Combine(MoviesFolder(), "TrStudio")
                    : TrStudioUI.Services.ExportFolder.For(vLibrary.DataFolder, vLibrary.TestName, MoviesFolder())
            }
#endif
        });
        Task.Run(() => vLibraries.StartAsync()).GetAwaiter().GetResult();
        var vHost = vLibraries.Root;
        vBuilder.Services.AddSingleton(vLibraries);
        vBuilder.Services.AddSingleton(vHost);
        DesktopDevSession.Host = vHost;

        vBuilder.Services.AddSingleton<IAuthSession, MauiAuthSession>();
#if MACCATALYST
        // REQ-UI-146: "Show in Finder" opens the folder of a saved picture or clip.
        vBuilder.Services.AddSingleton<TrStudioUI.Services.IFileReveal, TrStudio.Platforms.MacCatalyst.FinderFileReveal>();
        // REQ-UI-153: Export MP4 writes to Movies/TrStudio; a test library exports to its own Exports folder instead.
        vBuilder.Services.AddSingleton<TrStudioUI.Services.IClipExport>(
            new TrStudioUI.Services.FolderClipExport(TrStudioUI.Services.ExportFolder.For(vLibrary.DataFolder, vLibrary.TestName, MoviesFolder())));
#else
        vBuilder.Services.AddSingleton<TrStudioUI.Services.IClipExport, TrStudioUI.Services.NoClipExport>();
        vBuilder.Services.AddSingleton<TrStudioUI.Services.IFileReveal, TrStudioUI.Services.NoFileReveal>();
#endif
        vBuilder.Services.AddTransient<MauiAuthTokenHandler>();

        vBuilder.Services.AddHttpClient("TrStudioApi", aClient => aClient.BaseAddress = InProcessEngineHandler.BaseAddress)
            .ConfigurePrimaryHttpMessageHandler(aProvider => new InProcessEngineHandler(aProvider.GetRequiredService<LibraryRouter>()))
            .AddHttpMessageHandler<MauiAuthTokenHandler>();

        vBuilder.Services.AddTrStudioRoleBasedNavigation(
            TrStudioNavSets.CreateCreatorNavigation(),
            TrStudioNavSets.CreateManagementNavigation());

#if DEBUG
        vBuilder.Services.AddBlazorWebViewDeveloperTools();
        vBuilder.Logging.AddDebug();
#endif

        var vApp = vBuilder.Build();

        // DEBUG developer session (REQ-NFR-015): opens already signed in with a chosen role, registered
        // with the in-process engine (no signed token, no signing key).
        if (DesktopDevSession.IsEnabled)
        {
            var vRequestedRole = vSettings.DevRole;
            if (!string.IsNullOrWhiteSpace(vRequestedRole))
            {
                var vRole = DesktopDevSession.ParseRole(vRequestedRole);
                if (vApp.Services.GetService<IAuthSession>() is MauiAuthSession vSession)
                {
                    vSession.Seed(DesktopDevSession.BuildDevState(vRole));
                }

                var vStartPath = vSettings.DevStartPath;
                DesktopDevSession.RequestedNavPath = string.IsNullOrWhiteSpace(vStartPath)
                    ? DesktopDevSession.LandingFor(vRole)
                    : vStartPath;
            }
        }

        return vApp;
    }

    private static ILoggerFactory CreateFileLogging(string aDataFolder)
    {
        // Logs go under the user's data folder, never the repository; no key is ever logged.
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(Path.Combine(aDataFolder, "logs", "trstudio-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
            .CreateLogger();
        return LoggerFactory.Create(aLogging => aLogging.AddSerilog(Log.Logger, dispose: false));
    }

    /// <summary>
    /// The Mac's Movies folder as the sandboxed app reaches it (owner run of 30 Nov 2026): the container's <c>Movies</c>
    /// link, which the movies entitlement opens to ~/Movies. <c>SpecialFolder.MyVideos</c> is the container's own
    /// Documents/Videos in Mac Catalyst, a folder the owner never sees, so exports and episodes never reached ~/Movies.
    /// </summary>
    /// <returns>The folder.</returns>
    private static string MoviesFolder() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Movies");

}
