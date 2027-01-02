using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Image;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Jobs;

/// <summary>
/// The files one call of a job made (REQ-NFR-007). Their names carry the job and the call: a later call never writes over them, and when the library could not
/// be written, or the app ended first, they are found again and nobody is asked a second time.
/// </summary>
public static partial class JobOutput
{
    private const string SmallMark = "_thumb";

    /// <summary>The name of a file this call makes. Without a call it is a name nothing else has.</summary>
    /// <param name="aJob">The job.</param>
    /// <param name="aExtension">The extension with its dot.</param>
    /// <param name="aNumber">Which file of the call it is, from 1.</param>
    /// <param name="aOf">How many files the call makes, so that a missing one is noticed.</param>
    /// <returns>The file name.</returns>
    public static string FileName(GenerationJob aJob, string aExtension, int aNumber = 1, int aOf = 1) =>
        $"{aJob.JobId}-{aJob.CallId ?? Guid.NewGuid():N}{(aOf > 1 ? $"-{aNumber}of{aOf}" : string.Empty)}{aExtension}";

    /// <summary>The name of the small picture beside a picture.</summary>
    /// <param name="aFileName">The picture's name.</param>
    /// <returns>The small one's name.</returns>
    public static string SmallName(string aFileName) => Path.GetFileNameWithoutExtension(aFileName) + SmallMark + Path.GetExtension(aFileName);

    /// <summary>Stores a file of a call. One that is there already is the finished file of this very call: it stays as it is.</summary>
    /// <param name="aStorage">Where files are stored.</param>
    /// <param name="aRelativePath">Its place below the root.</param>
    /// <param name="aBytes">Gives the bytes; not asked when the file is there.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The full path.</returns>
    public static async Task<string> SaveAsync(IAssetStorage aStorage, string aRelativePath, Func<Task<byte[]>> aBytes, CancellationToken aCancellationToken) =>
        aStorage.RootPath is { Length: > 0 } vRoot && Path.GetFullPath(Path.Combine(vRoot, aRelativePath)) is var vThere && File.Exists(vThere)
            ? vThere
            : await aStorage.SaveAsync(aRelativePath, await aBytes().ConfigureAwait(false), aCancellationToken).ConfigureAwait(false);

    /// <summary>The id of a file's row, always the same for the same file, so that it is never listed twice.</summary>
    /// <param name="aPath">The stored file.</param>
    /// <returns>The id.</returns>
    public static Guid AssetId(string aPath) => IdOf(Path.GetFileName(aPath));

    /// <summary>An id that is always the same for the same words.</summary>
    /// <param name="aWords">The words.</param>
    /// <returns>The id.</returns>
    public static Guid IdOf(string aWords) => new(SHA256.HashData(Encoding.UTF8.GetBytes(aWords)).AsSpan(0, 16));

    /// <summary>The files the job's present call has made, in their order; none when one of them is missing.</summary>
    /// <param name="aStorage">Where files are stored.</param>
    /// <param name="aJob">The job.</param>
    /// <returns>The full paths.</returns>
    public static IReadOnlyList<string> Find(IAssetStorage? aStorage, GenerationJob aJob)
    {
        if (aJob.CallId is not { } vCall || aStorage is null || !Directory.Exists(aStorage.RootPath))
        {
            return [];
        }

        var vFound = Directory.EnumerateFiles(aStorage.RootPath, $"{aJob.JobId}-{vCall:N}*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Where(aPath => !aPath.EndsWith(LocalAssetStorage.Unfinished, StringComparison.Ordinal) && !Path.GetFileNameWithoutExtension(aPath).EndsWith(SmallMark, StringComparison.Ordinal))
            .Select(aPath => (Path: aPath, Part: NumberOf().Match(Path.GetFileName(aPath))))
            .Select(aOne => (aOne.Path, Number: aOne.Part.Success ? int.Parse(aOne.Part.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : 1, Of: aOne.Part.Success ? int.Parse(aOne.Part.Groups[2].ValueSpan, CultureInfo.InvariantCulture) : 1))
            .OrderBy(aOne => aOne.Number)
            .ToArray();
        return vFound.Length > 0 && vFound.Length == vFound[0].Of ? [.. vFound.Select(aOne => aOne.Path)] : [];
    }

    /// <summary>The number a call of an earlier version counts under: there the job and the second it was sent told its amounts apart.</summary>
    /// <param name="aJob">The job.</param>
    /// <returns>The number.</returns>
    public static Guid OldCall(GenerationJob aJob) => IdOf($"{aJob.JobId:N}|{(aJob.StartedUtc ?? aJob.CreatedUtc).Ticks / TimeSpan.TicksPerSecond}");

    /// <summary>Whether the job may have been sent by an earlier version, whose files and call carry no number.</summary>
    /// <param name="aJob">The job.</param>
    /// <returns>True when it may.</returns>
    public static bool IsOld(GenerationJob aJob) => aJob.CallId is null || aJob.CallId == OldCall(aJob);

    /// <summary>
    /// The whole files an earlier version stored for a job, in the order they were written: the job's number alone, or with a hyphen and the file's own number.
    /// Small pictures and the stand-in picture RunPod's direct way saved then are no results. None when one was cut off: then the set is not whole.
    /// </summary>
    /// <param name="aStorage">Where files are stored.</param>
    /// <param name="aAssets">The rows of stored files. The version before wrote a row only behind a whole file.</param>
    /// <param name="aJob">The job.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The full paths.</returns>
    public static async Task<IReadOnlyList<string>> FindOldAsync(IAssetStorage? aStorage, IAssetRepository aAssets, GenerationJob aJob, CancellationToken aCancellationToken)
    {
        var vFound = OldFiles(aStorage, aJob);
        if (vFound.Count == 0)
        {
            return [];
        }

        var vRows = await aAssets.ListByJobAsync(aJob.JobId, aJob.UserId, aCancellationToken).ConfigureAwait(false);
        return vFound.All(aPath => StoredFile.IsWhole(aPath) ?? vRows.Any(aRow => IsSameFile(aRow, aPath))) ? vFound : [];
    }

    /// <summary>The whole file of an earlier version with exactly these bytes, or null.</summary>
    /// <param name="aStorage">Where files are stored.</param>
    /// <param name="aJob">The job.</param>
    /// <param name="aBytes">What the provider gave for the same run now.</param>
    /// <returns>The full path.</returns>
    public static string? OldFileWith(IAssetStorage? aStorage, GenerationJob aJob, byte[] aBytes) =>
        OldFiles(aStorage, aJob).FirstOrDefault(aPath => new FileInfo(aPath).Length == aBytes.Length && File.ReadAllBytes(aPath).AsSpan().SequenceEqual(aBytes));

    private static List<string> OldFiles(IAssetStorage? aStorage, GenerationJob aJob)
    {
        if (!IsOld(aJob) || aStorage is null || !Directory.Exists(aStorage.RootPath))
        {
            return [];
        }

        var vName = aJob.JobId.ToString();
        return [.. Directory.EnumerateFiles(aStorage.RootPath, $"{vName}*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Where(aPath => Path.GetFileNameWithoutExtension(aPath) is var vStem && (vStem == vName || (vStem.Length == vName.Length + 33 && vStem[vName.Length] == '-' && Guid.TryParseExact(vStem[(vName.Length + 1)..], "N", out var vFile) && vFile != aJob.CallId)))
            .Where(aPath => !IsStandIn(aPath))
            .OrderBy(File.GetLastWriteTimeUtc).ThenBy(aPath => aPath, StringComparer.Ordinal)];
    }

    /// <summary>The picture of one dot that stood for every result of RunPod's direct way.</summary>
    private static bool IsStandIn(string aPath) => new FileInfo(aPath).Length == StandIn.Length && File.ReadAllBytes(aPath).AsSpan().SequenceEqual(StandIn);

    private static readonly byte[] StandIn = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static bool IsSameFile(GeneratedAsset aRow, string aPath) => string.Equals(Path.GetFileName(aRow.StoragePath), Path.GetFileName(aPath), StringComparison.Ordinal);

    /// <summary>Gives every file of a call its row, when it has none yet. A row that is there stays as it is, with its id.</summary>
    /// <param name="aAssets">The rows of stored files.</param>
    /// <param name="aJob">The job.</param>
    /// <param name="aPaths">The files, from <see cref="Find"/>.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The rows, in the order of the files.</returns>
    public static async Task<IReadOnlyList<GeneratedAsset>> KeepAsync(IAssetRepository aAssets, GenerationJob aJob, IReadOnlyList<string> aPaths, CancellationToken aCancellationToken)
    {
        var vRows = await RowsAsync(aAssets, aJob, aPaths, aCancellationToken).ConfigureAwait(false);
        foreach (var vNew in vRows.Where(aOne => !aOne.IsListed))
        {
            await aAssets.InsertAsync(vNew.Row, aCancellationToken).ConfigureAwait(false);
        }

        return [.. vRows.Select(aOne => aOne.Row)];
    }

    /// <summary>The row of every file: the one it has, or a new one that is not written yet.</summary>
    internal static async Task<IReadOnlyList<(GeneratedAsset Row, bool IsListed)>> RowsAsync(IAssetRepository aAssets, GenerationJob aJob, IReadOnlyList<string> aPaths, CancellationToken aCancellationToken)
    {
        var vRows = await aAssets.ListByJobAsync(aJob.JobId, aJob.UserId, aCancellationToken).ConfigureAwait(false);
        var vAll = new List<(GeneratedAsset Row, bool IsListed)>();
        foreach (var vPath in aPaths)
        {
            var vRow = vRows.FirstOrDefault(aRow => aRow.AssetId == AssetId(vPath) || IsSameFile(aRow, vPath));
            vAll.Add(vRow is null ? (await RowAsync(aJob, vPath, aCancellationToken).ConfigureAwait(false), false) : (vRow, true));
        }

        return vAll;
    }

    /// <summary>The result of a job that made several files: the clip of a video job, else the first picture, else the first clip or file.</summary>
    /// <typeparam name="T">What stands for a file.</typeparam>
    /// <param name="aTask">The job's task.</param>
    /// <param name="aAll">The files.</param>
    /// <param name="aKind">The kind of a file.</param>
    /// <returns>The result; null when there is none.</returns>
    public static T? MainOf<T>(GenerationTaskType aTask, IReadOnlyList<T> aAll, Func<T, string> aKind)
        where T : class =>
        (aTask is GenerationTaskType.ImageToVideo or GenerationTaskType.TextToVideo ? aAll.FirstOrDefault(aOne => aKind(aOne) == "video") : null)
        ?? aAll.FirstOrDefault(aOne => aKind(aOne) == "image")
        ?? aAll.FirstOrDefault(aOne => aKind(aOne) == "video")
        ?? aAll.FirstOrDefault();

    private static async Task<GeneratedAsset> RowAsync(GenerationJob aJob, string aPath, CancellationToken aCancellationToken)
    {
        var vKind = ComfyAssetIo.KindOf(aPath);
        (int Width, int Height)? vSize = null;
        if (vKind == "image")
        {
            try
            {
                vSize = new ImageProcessor().Probe(await File.ReadAllBytesAsync(aPath, aCancellationToken).ConfigureAwait(false));
            }
            catch (Exception vException) when (vException is not OperationCanceledException)
            {
                // A picture that cannot be read still is the one that was made; only its size is unknown.
            }
        }

        var vSmall = Path.Combine(Path.GetDirectoryName(aPath)!, SmallName(Path.GetFileName(aPath)));
        return new GeneratedAsset
        {
            AssetId = AssetId(aPath),
            JobId = aJob.JobId,
            UserId = aJob.UserId,
            ProjectId = aJob.ProjectId,
            Kind = vKind,
            StoragePath = aPath,
            ThumbnailPath = vKind != "image" ? null : File.Exists(vSmall) ? vSmall : aPath,
            Width = vSize?.Width,
            Height = vSize?.Height,
            SeedUsed = aJob.SeedUsed,
            ParamsJson = aJob.ParamsJson,
            ModelId = aJob.ModelId,
            ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio", aJob.ModelId, aJob.JobId, CreatedUtc = DateTime.UtcNow }),
            CreatedUtc = DateTime.UtcNow
        };
    }

    [GeneratedRegex(@"-(\d+)of(\d+)\.[^.]*$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberOf();
}
