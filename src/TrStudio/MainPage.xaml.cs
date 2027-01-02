#if MACCATALYST
using UIKit;
#endif

namespace TrStudio;

/// <summary>
/// Hosts the BlazorWebView that renders the shared TrStudioUI shell, with OS zoom (REQ-FN-072 UAT;
/// coding-standards-dotnet.md §9b): Cmd/Ctrl+= in, Cmd/Ctrl+- out, Cmd/Ctrl+0 actual size, 50% to 300%,
/// the level kept across restarts. On a Mac, before anyone has zoomed, the app opens at a level sized to
/// the screen: 150% on a 4K panel driven at native resolution, 100% on a laptop's own screen. Owner run of
/// 21 Nov 2026: with text now growing with the zoom (base.css text-size-adjust), body text (15 px) draws
/// about 22 points tall on the 4K panel, the size macOS's own "looks like 2560" setting gives it.
/// </summary>
public partial class MainPage : ContentPage
{
	/// <summary>The logical point width that opens at 100%. A 4K panel at native resolution (3840 points)
	/// opens at 1.5; a laptop's own screen (1512 or 1728 points), a 1440p or a HiDPI display at 1.0.</summary>
	private const double ReferenceWidthPoints = 2560.0;

#if MACCATALYST
	private Platforms.MacCatalyst.MicrophoneAnswer? objMicrophone;
#endif

	/// <summary>Initialises the page and hands the web view to <see cref="BlazorZoom"/>.</summary>
	public MainPage()
	{
		InitializeComponent();
#if MACCATALYST
		BlazorZoom.FirstLevel = ScreenBaseline();
#endif
#if MACCATALYST
		// REQ-UI-122 (owner run of 23 Nov 2026, part 6): one press on a clip's play button loads the clip and
		// starts it. The play() comes after the clip is fetched, outside the click itself, and WKWebView's
		// default refuses that; clips play only when the person presses a play button, so allow it.
		blazorWebView.BlazorWebViewInitializing += (aSender, aArgs) =>
		{
			aArgs.Configuration.AllowsInlineMediaPlayback = true;
			aArgs.Configuration.MediaTypesRequiringUserActionForPlayback = WebKit.WKAudiovisualMediaTypes.None;
			if (MauiProgram.WorkspaceName is not null)
			{
				// REQ-NFR-026: the page's own store (theme, zoom, last choices) is the owner's; a test workspace keeps nothing.
				aArgs.Configuration.WebsiteDataStore = WebKit.WKWebsiteDataStore.NonPersistentDataStore;
			}
		};
#endif
		blazorWebView.BlazorWebViewInitialized += (aSender, aArgs) => BlazorZoom.Attach(aArgs.WebView);
#if MACCATALYST
		blazorWebView.BlazorWebViewInitialized += (aSender, aArgs) => objMicrophone = Platforms.MacCatalyst.MicrophoneAnswer.Attach(aArgs.WebView);
#endif
#if MACCATALYST && (DEBUG || TRSTUDIO_TEST_LIBRARIES)
		blazorWebView.BlazorWebViewInitialized += (aSender, aArgs) => Dev.MacTestDriver.Attach(aArgs.WebView);
#endif
	}

#if MACCATALYST
	/// <summary>
	/// The first-run level for this display: its logical point width over <see cref="ReferenceWidthPoints"/>,
	/// never below 1.0, at most 3.0. Keyed off point width, not backing scale: a 4K panel at native
	/// resolution reports scale 1.0 yet draws everything tiny. 1.0 when the screen is not known.
	/// </summary>
	/// <returns>The level to open at until one is saved.</returns>
	private static double ScreenBaseline()
	{
		var vWidthPoints = (double)(UIScreen.MainScreen?.Bounds.Width ?? 0);
		return vWidthPoints <= 0 ? 1.0 : Math.Clamp(Math.Round(vWidthPoints / ReferenceWidthPoints, 1), 1.0, BlazorZoom.Max);
	}
#endif
}
