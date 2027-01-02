using System.Security.Cryptography;
using System.Text;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// The recordings that were checked against files from outside the library before their consents from before may be tied (REQ-FN-194). A build for one
/// Mac may carry such a list. Only a recording whose bytes are on it is tied; every other consent from before stays without effect until it is given
/// again on the card, and a build without a list ties none. The list holds one mark for each recording, from which neither
/// the recording nor its hash can be read.
/// </summary>
/// <param name="aList">The marks, one a line. Without a readable mark nothing is known, so nothing is tied.</param>
public sealed class KnownVoices(string aList)
{
    private readonly HashSet<string> objMarks = aList.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(aLine => aLine.Length == 64 && aLine.All(char.IsAsciiHexDigitLower)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The mark of one recording with these bytes.</summary>
    /// <param name="aRecordingId">The recording.</param>
    /// <param name="aHash">The SHA-256 of its bytes in lower-case hex.</param>
    /// <returns>Lower-case hex.</returns>
    public static string MarkOf(Guid aRecordingId, string aHash) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{aRecordingId:D}:{aHash}")));

    /// <summary>Whether this recording was checked with these very bytes.</summary>
    /// <param name="aRecordingId">The recording.</param>
    /// <param name="aHash">The SHA-256 of its bytes now; null when it cannot be read.</param>
    /// <returns>True when it is on the list.</returns>
    public bool Has(Guid aRecordingId, string? aHash) => aHash is not null && objMarks.Contains(MarkOf(aRecordingId, aHash));
}
