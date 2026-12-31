using Serilog.Core;
using Serilog.Events;

namespace TrStudio;

/// <summary>
/// Copies the log to the process's error output when the app is started with <c>--log-to-output</c>. The log
/// file is inside the app's sandbox, which Terminal may not read, so the start check
/// (tests/verify/mac-release-start.sh) reads this copy. No key is ever logged.
/// </summary>
internal sealed class OutputLogSink : ILogEventSink
{
    /// <summary>The launch argument that turns the copy on.</summary>
    public const string Argument = "--log-to-output";

    // File descriptor 2 directly: Console is redirected to the system log in a Mac Catalyst app.
    private readonly StreamWriter objOutput = new(new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)2, false), FileAccess.Write, 1, false)) { AutoFlush = true };

    /// <inheritdoc />
    public void Emit(LogEvent aEvent)
    {
        lock (objOutput)
        {
            objOutput.WriteLine($"{aEvent.Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{aEvent.Level}] {aEvent.RenderMessage()}");
            if (aEvent.Exception is not null)
            {
                objOutput.WriteLine(aEvent.Exception.ToString());
            }
        }
    }
}
