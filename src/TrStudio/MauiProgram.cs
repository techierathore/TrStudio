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

        var vLibrary = ChooseLibrary(Environment.GetCommandLineArgs());
#if MACCATALYST && (DEBUG || TRSTUDIO_TEST_LIBRARIES)
        MacTestDriver.Folder = vLibrary.TestName is null ? null : vLibrary.DataFolder;
#endif
        var vDataFolder = vLibrary.DataFolder;
        var vLoggerFactory = CreateFileLogging(vDataFolder);
        vBuilder.Logging.AddSerilog(dispose: false);

        // The engine inside the app: one library per signed-in user (BRD-212); create the first engine,
        // then prepare its store and start the jobs. Each other user's library opens at their sign-in.
        var vLibraries = CreateLibraries(vLibrary, vLoggerFactory);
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

    internal static DesktopLibrary ChooseLibrary(string[] aArguments)
    {
#if DEBUG || TRSTUDIO_TEST_LIBRARIES
        var vRepoRoot = System.Reflection.CustomAttributeExtensions
            .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(MauiProgram).Assembly)
            .FirstOrDefault(aAttribute => aAttribute.Key == "TrStudioRepoRoot")?.Value;
        return DesktopLibrary.Choose(FileSystem.AppDataDirectory, aArguments, true, vRepoRoot);
#else
        return DesktopLibrary.Choose(FileSystem.AppDataDirectory, aArguments, false);
#endif
    }

    /// <summary>
    /// The engine of the app's data folder, built but not started. The window and the episode command (REQ-UI-190) both open it here, so
    /// an episode made by the command is made by the same engine, with the same settings and the same output folder, as one made on screen.
    /// </summary>
    /// <param name="vLibrary">The chosen library.</param>
    /// <param name="vLoggerFactory">The logging.</param>
    /// <param name="aStartWorkers">Whether waiting jobs are worked on.</param>
    /// <returns>The router; call its StartAsync next.</returns>
    internal static LibraryRouter CreateLibraries(DesktopLibrary vLibrary, ILoggerFactory vLoggerFactory, bool aStartWorkers = true)
    {
        var vDataFolder = vLibrary.DataFolder;
        // BRD-329: RunPod's addresses, cards and image come from the app's settings file, so a fresh library has them.
        var vEngineSettings = DesktopSettings.Load().ToEngineSettings();
#if MACCATALYST
        // BRD-263: finished episodes go to Movies/TrStudio; a test library keeps them in its own Exports folder.
        // --episodes-to-movies (Debug, test library only): the paid trial of 30 Nov 2026 leaves its MP4s in Movies/TrStudio.
        vEngineSettings[TrStudio.Engine.Domain.Episodes.EpisodeOutput.FolderKey] = vLibrary.EpisodesToMovies
            ? Path.Combine(MoviesFolder(), "TrStudio")
            : TrStudioUI.Services.ExportFolder.For(vLibrary.DataFolder, vLibrary.TestName, MoviesFolder());
#endif
        return LibraryRouter.Create(new EngineHostOptions
        {
            DataFolder = vDataFolder,
            StartWorkers = aStartWorkers,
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
                // BRD-342: Cartoon reels opens, measures and hears its files with AVFoundation as well.
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.Replace(aServices, ServiceDescriptor.Singleton<TrStudio.Engine.Domain.Cartoons.ICartoonMedia, TrStudio.Platforms.MacCatalyst.AvFoundationCartoonMedia>());
            },
#endif
            ExtraSettings = vEngineSettings
        });
    }

    /// <summary>
    /// REQ-UI-190: the episode made without the screen. Called before any window exists when the app is started with
    /// the argument <c>--make-episode</c> and a folder of scripts; makes the next script not yet made and returns the exit code.
    /// </summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <returns>The exit code.</returns>
    public static int RunEpisodeCommand(string[] aArguments, TextWriter aLog)
    {
        var vOptions = TrStudio.Engine.Domain.Episodes.EpisodeCommandOptions.Parse(aArguments);
        if (vOptions is null)
        {
            aLog.WriteLine($"TrStudio make-episode exit={TrStudio.Engine.Domain.Episodes.EpisodeCommandExit.CouldNotStart} {TrStudio.Engine.Domain.Episodes.EpisodeCommandOptions.Argument} needs the folder of scripts after it");
            aLog.Flush();
            return TrStudio.Engine.Domain.Episodes.EpisodeCommandExit.CouldNotStart;
        }

#if DEBUG || TRSTUDIO_TEST_LIBRARIES
        const bool cTestLibrariesAllowed = true;
#else
        const bool cTestLibrariesAllowed = false;
#endif
        var vRepoRoot = System.Reflection.CustomAttributeExtensions
            .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(MauiProgram).Assembly)
            .FirstOrDefault(aAttribute => aAttribute.Key == "TrStudioRepoRoot")?.Value;
        var vLibrary = DesktopLibrary.Choose(FileSystem.AppDataDirectory, aArguments, cTestLibrariesAllowed, cTestLibrariesAllowed ? vRepoRoot : null);
        return EpisodeCommandHost.RunProcess(CreateLibraries(vLibrary, CreateFileLogging(vLibrary.DataFolder)), vOptions, aLog);
    }

    /// <summary>BRD-337: one character added from a finished picture without the screen; the library is opened only after the files are read.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <returns>The exit code.</returns>
    public static int RunCharacterCommand(string[] aArguments, TextWriter aLog)
    {
#if DEBUG || TRSTUDIO_TEST_LIBRARIES
        const bool cTestLibrariesAllowed = true;
#else
        const bool cTestLibrariesAllowed = false;
#endif
        var vRepoRoot = System.Reflection.CustomAttributeExtensions
            .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(MauiProgram).Assembly)
            .FirstOrDefault(aAttribute => aAttribute.Key == "TrStudioRepoRoot")?.Value;
        return CharacterCommandHost.RunProcess(() =>
        {
            var vLibrary = DesktopLibrary.Choose(FileSystem.AppDataDirectory, aArguments, cTestLibrariesAllowed, cTestLibrariesAllowed ? vRepoRoot : null);
            // No job workers: a waiting (perhaps paid) job must not start in a command that only adds a character.
            return CreateLibraries(vLibrary, CreateFileLogging(vLibrary.DataFolder), aStartWorkers: false);
        }, aArguments, aLog);
    }

    /// <summary>BRD-348: one finished film added to Cartoon reels without the screen; the library is opened only after the file is.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <returns>The exit code.</returns>
    public static int RunCartoonCommand(string[] aArguments, TextWriter aLog)
    {
#if DEBUG || TRSTUDIO_TEST_LIBRARIES
        var vRepoRoot = System.Reflection.CustomAttributeExtensions
            .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(MauiProgram).Assembly)
            .FirstOrDefault(aAttribute => aAttribute.Key == "TrStudioRepoRoot")?.Value;
        DesktopLibrary Choose() => DesktopLibrary.Choose(FileSystem.AppDataDirectory, aArguments, true, vRepoRoot);
        // On a test library the owner's open app is no reason to wait: it has another library open.
        Func<bool> vOtherApp = Choose().TestName is null ? EpisodeCommandHost.AnotherAppProcessRunning : () => false;
#else
        DesktopLibrary Choose() => DesktopLibrary.Choose(FileSystem.AppDataDirectory, aArguments, false);
        Func<bool> vOtherApp = EpisodeCommandHost.AnotherAppProcessRunning;
#endif
        return CartoonCommandHost.RunProcess(() =>
        {
            var vLibrary = Choose();
            // No job workers: a waiting (perhaps paid) job must not start in a command that only adds a film.
            return CreateLibraries(vLibrary, CreateFileLogging(vLibrary.DataFolder), aStartWorkers: false);
        }, aArguments, vOtherApp, aLog);
    }

    /// <summary>The RunPod commands (BRD-321 to BRD-326): the same library and engine as the window, without one.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aInput">Standard input (the key, for connect).</param>
    /// <param name="aLog">Standard output.</param>
    /// <returns>The exit code.</returns>
    public static int RunRunPodCommand(string[] aArguments, TextReader aInput, TextWriter aLog)
    {
#if DEBUG || TRSTUDIO_TEST_LIBRARIES
        const bool cTestLibrariesAllowed = true;
#else
        const bool cTestLibrariesAllowed = false;
#endif
        var vRepoRoot = System.Reflection.CustomAttributeExtensions
            .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(MauiProgram).Assembly)
            .FirstOrDefault(aAttribute => aAttribute.Key == "TrStudioRepoRoot")?.Value;
        var vLibrary = DesktopLibrary.Choose(FileSystem.AppDataDirectory, aArguments, cTestLibrariesAllowed, cTestLibrariesAllowed ? vRepoRoot : null);
        return TrStudio.InProcess.RunPodCommandHost.RunProcess(CreateLibraries(vLibrary, CreateFileLogging(vLibrary.DataFolder)), aArguments, aInput, aLog);
    }

    private static ILoggerFactory CreateFileLogging(string aDataFolder)
    {
        // Logs go under the user's data folder, never the repository; no key is ever logged.
        var vConfiguration = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(Path.Combine(aDataFolder, "logs", "trstudio-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7);
        if (Environment.GetCommandLineArgs().Contains(OutputLogSink.Argument))
        {
            vConfiguration.WriteTo.Sink(new OutputLogSink());
        }

        Log.Logger = vConfiguration.CreateLogger();
        // A fault nobody caught is written to the log before the process ends.
        AppDomain.CurrentDomain.UnhandledException += (_, aEvent) =>
        {
            Log.Fatal(aEvent.ExceptionObject as Exception, "Unhandled exception");
            Log.CloseAndFlush();
        };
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
