using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>What the head of a model file says about it, read without its weights.</summary>
/// <param name="Architecture">The architecture a GGUF names; null when none is named.</param>
/// <param name="WholeSize">The size the whole file has by its own head; null when the head does not say.</param>
public sealed record ModelFileHead(string? Architecture, long? WholeSize);

/// <summary>Facts about model files on this Mac, read from their heads and the file system only.</summary>
internal static class ModelFileFacts
{
    private const int MostHeadBytes = 100_000_000;
    private static readonly ConcurrentDictionary<(string, long, long), ModelFileHead> cHeads = new();

    /// <summary>Reads the head of a GGUF or safetensors file; anything else gives nothing. A file that did not change is read once.</summary>
    public static ModelFileHead Head(string aPath, long aSize, long aTicks)
    {
        if (cHeads.Count > 5_000)
        {
            cHeads.Clear();
        }

        return cHeads.GetOrAdd((aPath, aSize, aTicks), static aKey => ReadHead(aKey.Item1));
    }

    /// <summary>The file's identity on its disk: two names or links of one file have the same.</summary>
    public static string Identity(string aPath)
    {
        try
        {
            var vStat = new byte[512];
            if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
            {
                // struct stat on macOS with 64-bit inodes: device at 0, inode at 8.
                var vCode = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? StatX64(aPath, vStat) : Stat(aPath, vStat);
                if (vCode == 0)
                {
                    return $"{BinaryPrimitives.ReadInt32LittleEndian(vStat)}:{BinaryPrimitives.ReadUInt64LittleEndian(vStat.AsSpan(8))}";
                }
            }
        }
        catch (Exception vMissing) when (vMissing is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        return RealPath(aPath);
    }

    /// <summary>
    /// The file's own number on its disk, or nothing where a disk does not keep one. It stays when the file is renamed and when the Mac is restarted;
    /// the number of the disk itself may change then, so it is not part of it.
    /// </summary>
    public static string DiskId(string aPath) => KeepsNumbers(aPath) && Identity(aPath) is var vId && vId != RealPath(aPath) ? vId[(vId.LastIndexOf(':') + 1)..] : string.Empty;

    /// <summary>Whether the file at a path is the very one whose number was kept. Nothing kept says nothing against it; an earlier version kept the number of the disk before it.</summary>
    public static bool IsSame(string aKept, string aPath) => aKept.Length == 0 || aKept[(aKept.LastIndexOf(':') + 1)..] == DiskId(aPath);

    private static bool KeepsNumbers(string aPath)
    {
        try
        {
            return new DriveInfo(aPath).DriveFormat is "apfs" or "hfs";
        }
        catch (Exception)
        {
            // Whatever the system says instead: then no number is kept, and size and date decide as before.
            return false;
        }
    }

    /// <summary>How many names the file has on its disk; more than one means that something else may use it too.</summary>
    public static int Names(string aPath)
    {
        try
        {
            var vStat = new byte[512];
            if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
            {
                // struct stat on macOS with 64-bit inodes: the number of names is the 16 bits at 6.
                var vCode = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? StatX64(aPath, vStat) : Stat(aPath, vStat);
                return vCode == 0 ? BinaryPrimitives.ReadUInt16LittleEndian(vStat.AsSpan(6)) : 1;
            }
        }
        catch (Exception vMissing) when (vMissing is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        return 1;
    }

    /// <summary>The path with every link followed.</summary>
    public static string RealPath(string aPath)
    {
        try
        {
            var vPointer = RealPathNative(aPath, IntPtr.Zero);
            if (vPointer != IntPtr.Zero)
            {
                try
                {
                    return Marshal.PtrToStringUTF8(vPointer) ?? aPath;
                }
                finally
                {
                    Free(vPointer);
                }
            }
        }
        catch (Exception vMissing) when (vMissing is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        return Path.GetFullPath(aPath);
    }

    /// <summary>Gives a file a second name on the same disk, or copies it when it is on another.</summary>
    /// <param name="aFrom">The file that is here.</param>
    /// <param name="aTo">The new name.</param>
    /// <param name="aHalf">Called before bytes are copied; it gives the new name the copy has until it is whole, and throws when there is no room.</param>
    /// <param name="aCanLink">False copies at once, as on another disk.</param>
    public static void LinkOrCopy(string aFrom, string aTo, Func<string>? aHalf = null, bool aCanLink = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(aTo)!);
        try
        {
            if (aCanLink && LinkNative(RealPath(aFrom), aTo) == 0)
            {
                return;
            }
        }
        catch (Exception vMissing) when (vMissing is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        // The copy gets its real name only when it is whole, so an interrupted one never stands in the way.
        var vCopy = aHalf?.Invoke() ?? $"{aTo}.{Guid.NewGuid():N}.trstudio-copy";
        File.Copy(aFrom, vCopy, false);
        File.SetLastWriteTimeUtc(vCopy, File.GetLastWriteTimeUtc(aFrom));
        File.Move(vCopy, aTo, false);
    }

    /// <summary>The SHA-256 of a file in lower-case hex.</summary>
    public static async Task<string> Sha256Async(string aPath, CancellationToken aCancellationToken)
    {
        await using var vStream = new FileStream(aPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan | FileOptions.Asynchronous);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(vStream, aCancellationToken).ConfigureAwait(false));
    }

    /// <summary>The git object id of a small file.</summary>
    public static string GitOid(string aPath)
    {
        var vBytes = File.ReadAllBytes(aPath);
        return Convert.ToHexStringLower(SHA1.HashData([.. Encoding.ASCII.GetBytes($"blob {vBytes.Length}\0"), .. vBytes]));
    }

    private static ModelFileHead ReadHead(string aPath)
    {
        try
        {
            using var vStream = File.OpenRead(aPath);
            var vFirst = new byte[8];
            if (vStream.ReadAtLeast(vFirst, 8, false) < 8)
            {
                return new ModelFileHead(null, null);
            }

            if (vFirst.AsSpan(0, 4).SequenceEqual("GGUF"u8))
            {
                vStream.Position = 4;
                return new ModelFileHead(GgufArchitecture(vStream), null);
            }

            var vLength = BinaryPrimitives.ReadInt64LittleEndian(vFirst);
            if (!aPath.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) || vLength is < 2 or > MostHeadBytes)
            {
                return new ModelFileHead(null, null);
            }

            var vHead = new byte[vLength];
            return vStream.ReadAtLeast(vHead, vHead.Length, false) < vHead.Length ? new ModelFileHead(null, 8 + vLength + 1) : new ModelFileHead(null, 8 + vLength + LastOffset(vHead));
        }
        catch (Exception vUnreadable) when (vUnreadable is IOException or UnauthorizedAccessException or JsonException or EndOfStreamException)
        {
            return new ModelFileHead(null, null);
        }
    }

    private static long LastOffset(byte[] aHead)
    {
        var vReader = new Utf8JsonReader(aHead);
        long vLast = 0;
        var vInOffsets = false;
        while (vReader.Read())
        {
            if (vReader.TokenType == JsonTokenType.PropertyName)
            {
                vInOffsets = vReader.ValueTextEquals("data_offsets"u8);
            }
            else if (vInOffsets && vReader.TokenType == JsonTokenType.Number && vReader.TryGetInt64(out var vOffset))
            {
                vLast = Math.Max(vLast, vOffset);
            }
        }

        return vLast;
    }

    /// <summary>Reads the keys of a GGUF until the one that names the architecture; it stands first in practice, so a few are enough.</summary>
    private static string? GgufArchitecture(Stream aStream)
    {
        using var vReader = new BinaryReader(aStream, Encoding.UTF8, true);
        if (vReader.ReadInt32() < 2)
        {
            return null;
        }

        vReader.ReadInt64();
        var vKeys = vReader.ReadInt64();
        for (var vKey = 0L; vKey < Math.Min(vKeys, 16); vKey++)
        {
            var vName = Text(vReader);
            var vType = vReader.ReadInt32();
            if (vName is null)
            {
                return null;
            }

            if (vType == 8)
            {
                var vValue = Text(vReader);
                if (vName == "general.architecture")
                {
                    return vValue;
                }

                continue;
            }

            var vSize = vType switch { 0 or 1 or 7 => 1, 2 or 3 => 2, 4 or 5 or 6 => 4, 10 or 11 or 12 => 8, _ => 0 };
            if (vSize == 0)
            {
                return null;
            }

            aStream.Position += vSize;
        }

        return null;

        static string? Text(BinaryReader aReader)
        {
            var vLength = aReader.ReadInt64();
            return vLength is < 0 or > 65_536 ? null : Encoding.UTF8.GetString(aReader.ReadBytes((int)vLength));
        }
    }

    [DllImport("libc", EntryPoint = "stat")]
    private static extern int Stat([MarshalAs(UnmanagedType.LPUTF8Str)] string aPath, byte[] aBuffer);

    [DllImport("libc", EntryPoint = "stat$INODE64")]
    private static extern int StatX64([MarshalAs(UnmanagedType.LPUTF8Str)] string aPath, byte[] aBuffer);

    [DllImport("libc", EntryPoint = "realpath")]
    private static extern IntPtr RealPathNative([MarshalAs(UnmanagedType.LPUTF8Str)] string aPath, IntPtr aBuffer);

    [DllImport("libc", EntryPoint = "free")]
    private static extern void Free(IntPtr aPointer);

    [DllImport("libc", EntryPoint = "link")]
    private static extern int LinkNative([MarshalAs(UnmanagedType.LPUTF8Str)] string aFrom, [MarshalAs(UnmanagedType.LPUTF8Str)] string aTo);
}
