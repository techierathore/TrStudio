using ObjCRuntime;
using TrStudio.Engine.SelfCheck;
using UIKit;

namespace TrStudio;

public class Program
{
	// This is the main entry point of the application.
	static void Main(string[] args)
	{
		// REQ-NFR-028: the read-only check never starts the engine, opens a window or changes settings.
		if (LaunchSelfCheck.IsRequested(args))
		{
			// The saved addresses are read, never written, from the database the --data argument names (BRD-315, BRD-320).
			var vDataIndex = Array.IndexOf(args, "--data");
			var vDatabase = vDataIndex >= 0 && vDataIndex < args.Length - 1 ? args[vDataIndex + 1] : string.Empty;
			var vOptions = LaunchSelfCheck.Parse(args, LaunchSelfCheck.ReadSaved(vDatabase));
			var vOut = new StreamWriter(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)1, false), FileAccess.Write, 1, false)) { AutoFlush = true };
			var vCode = LaunchSelfCheck.RunAsync(vOptions, vOut).GetAwaiter().GetResult();
			vOut.Flush();
			Environment.Exit(vCode);
		}

		// REQ-NFR-026: before anything is written, a check gets a workspace of its own or the app ends here. No argument: the owner's own library.
		if (MauiProgram.PrepareWorkspace(args) is { } vEnd)
		{
			var vSay = new StreamWriter(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)1, false), FileAccess.Write, 1, false)) { AutoFlush = true };
			vSay.WriteLine(vEnd.Line);
			vSay.Flush();
			Environment.Exit(vEnd.Code);
		}

		// REQ-UI-190: the episode made without the screen; no window is opened and the process ends with the exit code.
		if (TrStudio.Engine.Domain.Episodes.EpisodeCommandOptions.IsRequested(args))
		{
			var vLog = new StreamWriter(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)1, false), FileAccess.Write, 1, false)) { AutoFlush = true };
			var vExit = MauiProgram.RunEpisodeCommand(args, vLog);
			vLog.Flush();
			Environment.Exit(vExit);
		}

		// BRD-337: one character added from a finished picture, without a window.
		if (TrStudio.Engine.Domain.Characters.CharacterCommand.IsRequested(args))
		{
			var vLog = new StreamWriter(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)1, false), FileAccess.Write, 1, false)) { AutoFlush = true };
			var vExit = MauiProgram.RunCharacterCommand(args, vLog);
			vLog.Flush();
			Environment.Exit(vExit);
		}

		// BRD-348: a finished film added to Cartoon reels, without a window.
		if (TrStudio.Engine.Domain.Cartoons.CartoonCommand.IsRequested(args))
		{
			var vLog = new StreamWriter(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)1, false), FileAccess.Write, 1, false)) { AutoFlush = true };
			var vExit = MauiProgram.RunCartoonCommand(args, vLog);
			vLog.Flush();
			Environment.Exit(vExit);
		}

		// BRD-321 to BRD-326: the RunPod commands of the app itself (connect with the key on standard input, the account check, the proof).
		if (TrStudio.InProcess.RunPodCommandHost.IsRequested(args))
		{
			var vLog = new StreamWriter(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)1, false), FileAccess.Write, 1, false)) { AutoFlush = true };
			var vIn = new StreamReader(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)0, false), FileAccess.Read, 1, false));
			var vExit = MauiProgram.RunRunPodCommand(args, vIn, vLog);
			vLog.Flush();
			Environment.Exit(vExit);
		}

		// if you want to use a different Application Delegate class from "AppDelegate"
		// you can specify it here.
		UIApplication.Main(args, null, typeof(AppDelegate));
	}
}
