namespace TrStudio;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var vWindow = new Window(new MainPage()) { Title = MauiProgram.WorkspaceName is { } vWorkspace ? $"TrStudio TEST WORKSPACE ({vWorkspace})" : "TrStudio" };
#if MACCATALYST
		// BRD-323: closing TrStudio with a RunPod computer running warns the owner (RunPod still stops it at the idle time).
		RunPodCloseWarning.Watch(vWindow, activationState?.Context.Services);
#endif
		return vWindow;
	}
}
