using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// The published TechieRag.Media 1.2.3 native H3 engine (<c>libtechierag_h3.dylib</c>, carried in the package and
/// bundled into the Mac app), called directly. Used only when <c>MediaGenerator.GenerateVideoAsync</c> refuses inside
/// the Mac app: it asks <c>OperatingSystem.IsMacOS()</c>, which is false under Mac Catalyst on the same Apple Silicon
/// Mac (TR-RAG-012, filed 29 Dec 2026). The call is the package's own (<c>trh3_generate</c>), with the same arguments;
/// the progress callback is a static unmanaged entry so it also works in the ahead-of-time compiled Release app.
/// </summary>
internal static unsafe class TechieRagNative
{
    private const string H3Library = "techierag_h3";
    private const int ErrorSize = 4096;

    [ThreadStatic]
    private static Func<string, int, int, bool>? tProgress;

    [DllImport(H3Library, EntryPoint = "trh3_generate", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Generate(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string aModelDirectory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string aPrompt,
        int aWidth,
        int aHeight,
        int aFrames,
        int aSteps,
        ulong aSeed,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string aOutputPath,
        IntPtr[] aImages,
        int aImageCount,
        IntPtr[] aAudios,
        int aAudioCount,
        int aLowMemory,
        delegate* unmanaged[Cdecl]<IntPtr, int, int, int> aProgress,
        byte[] aError,
        int aErrorSize);

    [DllImport(H3Library, EntryPoint = "trh3_check", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Check([MarshalAs(UnmanagedType.LPUTF8Str)] string aModelDirectory, byte[] aError, int aErrorSize);

    [DllImport("libc", EntryPoint = "setenv")]
    private static extern int SetEnv([MarshalAs(UnmanagedType.LPUTF8Str)] string aName, [MarshalAs(UnmanagedType.LPUTF8Str)] string aValue, int aOverwrite);

    /// <summary>Checks the talking-shot model folder's layout and file headers without reading the weights.</summary>
    /// <param name="aModelDirectory">The MiniMax-H3 folder.</param>
    /// <returns>Null when the folder can make a shot; otherwise the engine's reason.</returns>
    public static string? CheckH3(string aModelDirectory)
    {
        var vError = new byte[ErrorSize];
        var vCode = Check(aModelDirectory, vError, vError.Length);
        return vCode == 0 ? null : ReadError(vError);
    }

    /// <summary>Points the H3 engine at its shader source beside the library and at FFmpeg, as the package does.</summary>
    /// <param name="aFfmpeg">FFmpeg's path.</param>
    /// <param name="aFfprobe">FFprobe's path.</param>
    public static void PrepareH3(string aFfmpeg, string aFfprobe)
    {
        var vShader = Path.Combine(AppContext.BaseDirectory, "h3_shaders.metal");
        if (!File.Exists(vShader))
        {
            throw new TechieRagRefusal($"TechieRag's shot engine is missing from the app: {vShader}.");
        }

        Set("H3_SHADER_PATH", vShader);
        Set("H3_FFMPEG", aFfmpeg);
        Set("H3_FFPROBE", aFfprobe);
    }

    /// <summary>Makes one clip with the package's native engine on the calling thread.</summary>
    /// <returns>The engine's code and its message.</returns>
    public static (int Code, string Error) RunH3(
        string aModelDirectory, string aPrompt, int aWidth, int aHeight, int aFrames, int aSteps, ulong aSeed, string aOutput,
        IReadOnlyList<string> aPictures, IReadOnlyList<string> aVoices, bool aLowMemory, Func<string, int, int, bool> aProgress)
    {
        var vImages = aPictures.Select(p => Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(p))).ToArray();
        var vAudios = aVoices.Select(v => Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(v))).ToArray();
        tProgress = aProgress;
        try
        {
            var vError = new byte[ErrorSize];
            var vCode = Generate(aModelDirectory, aPrompt, aWidth, aHeight, aFrames, aSteps, aSeed, aOutput,
                vImages, vImages.Length, vAudios.Length == 0 ? [IntPtr.Zero] : vAudios, vAudios.Length,
                aLowMemory ? 1 : 0, &OnProgress, vError, vError.Length);
            return (vCode, ReadError(vError));
        }
        finally
        {
            tProgress = null;
            foreach (var vPointer in vImages.Concat(vAudios))
            {
                Marshal.FreeCoTaskMem(vPointer);
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnProgress(IntPtr aPhase, int aCompleted, int aTotal)
    {
        try
        {
            var vStop = tProgress?.Invoke(Marshal.PtrToStringUTF8(aPhase) ?? string.Empty, aCompleted, aTotal) ?? false;
            return vStop ? 1 : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static void Set(string aName, string aValue)
    {
        Environment.SetEnvironmentVariable(aName, aValue);
        _ = SetEnv(aName, aValue, 1);
    }

    private static string ReadError(byte[] aBuffer)
    {
        var vEnd = Array.IndexOf(aBuffer, (byte)0);
        return Encoding.UTF8.GetString(aBuffer, 0, vEnd < 0 ? aBuffer.Length : vEnd);
    }
}
