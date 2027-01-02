using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// The picture engine carried in TechieRag.Media 1.2.3 (<c>libtechierag_sd.dylib</c>), called directly with the path of one exact file. The package's own
/// call reads the file list from Hugging Face first (TR-RAG-013), and a version that is on this Mac must work with no network (REQ-NFR-039).
/// </summary>
internal static unsafe class TechieRagPictureNative
{
    private const int ErrorSize = 4096;

    [ThreadStatic]
    private static Func<string, int, int, bool>? tProgress;

    [DllImport("techierag_sd", EntryPoint = "trsd_txt2img", CallingConvention = CallingConvention.Cdecl)]
    private static extern int TextToImage(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string aModelPath, [MarshalAs(UnmanagedType.LPUTF8Str)] string aPrompt, int aWidth, int aHeight, int aSteps, float aGuidance, long aSeed,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string aOutputPath, delegate* unmanaged[Cdecl]<IntPtr, int, int, int> aProgress, byte[] aError, int aErrorSize);

    /// <summary>Loads the file, makes one picture on the calling thread and writes it as PNG.</summary>
    /// <returns>The engine's code, 0 when it is made, and its message.</returns>
    public static (int Code, string Error) Run(string aModelPath, string aPrompt, int aWidth, int aHeight, int aSteps, long aSeed, string aOutput, Func<string, int, int, bool> aProgress)
    {
        tProgress = aProgress;
        try
        {
            var vError = new byte[ErrorSize];
            var vCode = TextToImage(aModelPath, aPrompt, aWidth, aHeight, aSteps, 1, aSeed, aOutput, &OnProgress, vError, vError.Length);
            var vEnd = Array.IndexOf(vError, (byte)0);
            return (vCode, Encoding.UTF8.GetString(vError, 0, vEnd < 0 ? vError.Length : vEnd));
        }
        finally
        {
            tProgress = null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnProgress(IntPtr aPhase, int aCompleted, int aTotal)
    {
        try
        {
            return tProgress?.Invoke(Marshal.PtrToStringUTF8(aPhase) ?? string.Empty, aCompleted, aTotal) == true ? 1 : 0;
        }
        catch
        {
            return 0;
        }
    }
}
