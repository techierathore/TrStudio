using System.Security.Cryptography;
using System.Text;
using TrStudio.Engine.Infrastructure.Storage;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>A recording the page sends to be kept for a clone.</summary>
public sealed class VoiceSampleUpload
{
    /// <summary>The file's bytes.</summary>
    public byte[] Content { get; set; } = [];
}

/// <summary>A kept recording.</summary>
/// <param name="SampleReference">What a clone request names it by.</param>
/// <param name="RecordingHash">The SHA-256 of the bytes that were kept, in lower-case hex.</param>
/// <param name="Bytes">Its size.</param>
public sealed record VoiceSampleKept(string SampleReference, string RecordingHash, long Bytes);

/// <summary>
/// Keeps the recordings clones are made from (BRD-382). A recording is kept once, per user, under the SHA-256 of its own bytes, and is never written
/// again. Whoever uses one gets the bytes and the hash of those very bytes, so what is checked is what is used.
/// </summary>
/// <param name="aStorage">The app's own file folder.</param>
public sealed class VoiceSampleStore(IAssetStorage aStorage)
{
    /// <summary>The largest recording that is taken.</summary>
    public const int MostBytes = 48 * 1024 * 1024;

    /// <summary>What a reference starts with. A file name never does, so a name alone finds nothing.</summary>
    public const string Mark = "sample:";

    /// <summary>Keeps a recording.</summary>
    /// <param name="aContent">The bytes.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Its reference and hash.</returns>
    /// <exception cref="ArgumentException">It is empty or too large.</exception>
    public async Task<VoiceSampleKept> KeepAsync(byte[] aContent, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (aContent.Length is 0 or > MostBytes)
        {
            throw new ArgumentException(aContent.Length == 0 ? "The recording is empty." : "The recording is larger than 48 MB. Choose a shorter one.");
        }

        var vHash = Convert.ToHexStringLower(SHA256.HashData(aContent));
        var vPath = PathOf(aUserId, vHash);
        if (!File.Exists(vPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
            var vNew = $"{vPath}.{Guid.NewGuid():N}";
            try
            {
                await File.WriteAllBytesAsync(vNew, aContent, aCancellationToken).ConfigureAwait(false);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(vNew, UnixFileMode.UserRead);
                }

                File.Move(vNew, vPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(vPath))
            {
                // The same bytes were kept in the same moment.
            }
            finally
            {
                File.Delete(vNew);
            }
        }

        return new VoiceSampleKept(Mark + vHash, vHash, aContent.Length);
    }

    /// <summary>Reads a kept recording once, and says what its bytes really are.</summary>
    /// <param name="aReference">The reference <see cref="KeepAsync"/> gave.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The bytes and their SHA-256; null when this user has no such recording.</returns>
    public async Task<(byte[] Content, string Hash)?> ReadAsync(string? aReference, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vHash = aReference is not null && aReference.StartsWith(Mark, StringComparison.Ordinal) ? aReference[Mark.Length..] : string.Empty;
        if (vHash.Length != 64 || !vHash.All(char.IsAsciiHexDigitLower))
        {
            return null;
        }

        try
        {
            var vContent = await File.ReadAllBytesAsync(PathOf(aUserId, vHash), aCancellationToken).ConfigureAwait(false);
            return (vContent, Convert.ToHexStringLower(SHA256.HashData(vContent)));
        }
        catch (Exception vException) when (vException is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The user's part is a hash of the whole id, so two users can never share a folder.</summary>
    private string PathOf(string aUserId, string aHash)
        => Path.Combine(aStorage.RootPath, "voice-samples", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(aUserId)))[..32], aHash + ".sound");
}
