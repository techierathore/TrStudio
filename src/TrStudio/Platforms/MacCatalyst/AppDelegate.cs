using Foundation;

namespace TrStudio;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	// Quit: no helper of the Local voice outlives the app (BRD-380)
	public override void WillTerminate(UIKit.UIApplication application)
	{
		MauiProgram.Close();
		base.WillTerminate(application);
	}

	// View › Zoom In, Zoom Out, Actual Size (coding-standards-dotnet.md §9b; before macOS 26 only, see BlazorZoom)
	public override void BuildMenu(UIKit.IUIMenuBuilder builder)
	{
		base.BuildMenu(builder);
		BlazorZoom.BuildMenu(builder);
	}

	[Export("tfZoomIn:")]
	public void ZoomIn(NSObject aSender) => BlazorZoom.ZoomBy(1);

	[Export("tfZoomOut:")]
	public void ZoomOut(NSObject aSender) => BlazorZoom.ZoomBy(-1);

	[Export("tfZoomReset:")]
	public void ZoomReset(NSObject aSender) => BlazorZoom.Reset();
}
