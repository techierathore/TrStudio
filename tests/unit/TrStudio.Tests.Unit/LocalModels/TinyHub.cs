using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>
/// TEST ONLY: a tiny Hugging Face and Civitai on a private port of this Mac, with files of a few kilobytes. It counts every request and every
/// byte it sends, honours a range, and can go slowly, break off or leave the range out.
/// </summary>
internal sealed class TinyHub : IDisposable
{
    public const string Revision = "0123456789abcdef0123456789abcdef01234567";

    private readonly HttpListener objListener;
    private readonly Dictionary<string, Dictionary<string, byte[]>> objRepositories = [];
    private readonly CancellationTokenSource objStop = new();

    public TinyHub()
    {
        var vSite = Cartoons.LocalListener.Start(() => Random.Shared.Next(42000, 48000));
        (objListener, Address) = (vSite.Listener, vSite.Root);
        _ = Task.Run(ServeAsync);
    }

    public string Address { get; }

    /// <summary>Every request: method, path and range.</summary>
    public ConcurrentQueue<string> Requests { get; } = new();

    /// <summary>The bytes sent for each file path.</summary>
    public ConcurrentDictionary<string, long> Sent { get; } = new();

    /// <summary>Waits this long after each piece of 1,024 bytes.</summary>
    public int PauseMilliseconds { get; set; }

    /// <summary>Breaks the connection after this many bytes of the next file.</summary>
    public long? BreakAfter { get; set; }

    /// <summary>Answers a range with the whole file.</summary>
    public bool IgnoresRange { get; set; }

    /// <summary>The paths that were asked for with a key.</summary>
    public ConcurrentQueue<string> WithKey { get; } = new();

    /// <summary>Sends every file request on to this other address, as Hugging Face does with its store.</summary>
    public string? SendsFilesTo { get; set; }

    /// <summary>The bytes a file is sent with instead of its own, to play a changed file.</summary>
    public Dictionary<string, byte[]> Swapped { get; } = [];

    public static byte[] Bytes(int aSeed, int aLength)
    {
        var vBytes = new byte[aLength];
        new Random(aSeed).NextBytes(vBytes);
        return vBytes;
    }

    public static string Sha(byte[] aBytes) => Convert.ToHexStringLower(SHA256.HashData(aBytes));

    public void Add(string aRepository, string aPath, byte[] aBytes)
    {
        if (!objRepositories.TryGetValue(aRepository, out var vFiles))
        {
            objRepositories[aRepository] = vFiles = [];
        }

        vFiles[aPath] = aBytes;
    }

    public void Dispose()
    {
        objStop.Cancel();
        objListener.Close();
    }

    private async Task ServeAsync()
    {
        while (!objStop.IsCancellationRequested)
        {
            HttpListenerContext vContext;
            try
            {
                vContext = await objListener.GetContextAsync();
            }
            catch (Exception vStopped) when (vStopped is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await AnswerAsync(vContext);
                }
                catch (Exception vGone) when (vGone is HttpListenerException or IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
                {
                    try { vContext.Response.Abort(); } catch (ObjectDisposedException) { }
                }
            });
        }
    }

    private async Task AnswerAsync(HttpListenerContext aContext)
    {
        var vPath = Uri.UnescapeDataString(aContext.Request.Url!.AbsolutePath);
        var vRange = aContext.Request.Headers["Range"];
        Requests.Enqueue($"{aContext.Request.HttpMethod} {vPath}{(vRange is null ? "" : $" {vRange}")}");
        if (aContext.Request.Headers["Authorization"] is not null)
        {
            WithKey.Enqueue(vPath);
        }

        if (SendsFilesTo is { } vStore && vPath.Contains("/resolve/", StringComparison.Ordinal))
        {
            aContext.Response.Redirect(vStore + vPath);
            aContext.Response.Close();
            return;
        }

        if (vPath.StartsWith("/api/v1/models/", StringComparison.Ordinal))
        {
            await JsonAsync(aContext, new
            {
                id = 7, name = "Paper Kites", type = "Checkpoint",
                modelVersions = new[] { new { id = 71, name = "v1", files = objRepositories["civitai"].Select(aFile => new { name = aFile.Key, sizeKB = aFile.Value.Length / 1024.0, type = "Model", downloadUrl = $"{Address}/api/download/{aFile.Key}", hashes = new { SHA256 = Sha(aFile.Value).ToUpperInvariant() } }) } },
            });
            return;
        }

        if (vPath.StartsWith("/api/download/", StringComparison.Ordinal))
        {
            await FileAsync(aContext, vPath["/api/download/".Length..], objRepositories["civitai"], vRange);
            return;
        }

        foreach (var (vRepository, vFiles) in objRepositories)
        {
            if (vPath == $"/api/models/{vRepository}/revision/main" || vPath == $"/api/models/{vRepository}/revision/{Revision}")
            {
                await JsonAsync(aContext, new { id = vRepository, sha = Revision, gguf = vFiles.Keys.Any(aName => aName.EndsWith(".gguf", StringComparison.Ordinal)) ? new { architecture = "llama" } : null });
                return;
            }

            if (vPath == $"/api/models/{vRepository}/tree/{Revision}")
            {
                await JsonAsync(aContext, vFiles.Select(aFile => aFile.Value.Length > 900
                    ? (object)new { type = "file", path = aFile.Key, size = aFile.Value.Length, oid = "0", lfs = new { oid = Sha(aFile.Value), size = aFile.Value.Length } }
                    : new { type = "file", path = aFile.Key, size = aFile.Value.Length, oid = GitOid(aFile.Value) }));
                return;
            }

            var vResolve = $"/{vRepository}/resolve/{Revision}/";
            if (vPath.StartsWith(vResolve, StringComparison.Ordinal))
            {
                await FileAsync(aContext, vPath[vResolve.Length..], vFiles, vRange);
                return;
            }
        }

        aContext.Response.StatusCode = 404;
        aContext.Response.Close();
    }

    private async Task FileAsync(HttpListenerContext aContext, string aName, Dictionary<string, byte[]> aFiles, string? aRange)
    {
        if (!aFiles.TryGetValue(aName, out var vBytes))
        {
            aContext.Response.StatusCode = 404;
            aContext.Response.Close();
            return;
        }

        vBytes = Swapped.GetValueOrDefault(aName, vBytes);
        var vFrom = 0;
        if (aRange is not null && !IgnoresRange)
        {
            vFrom = int.Parse(aRange["bytes=".Length..].TrimEnd('-'));
            aContext.Response.StatusCode = 206;
            aContext.Response.Headers["Content-Range"] = $"bytes {vFrom}-{vBytes.Length - 1}/{vBytes.Length}";
        }

        aContext.Response.ContentLength64 = vBytes.Length - vFrom;
        var vSent = 0L;
        for (var vAt = vFrom; vAt < vBytes.Length; vAt += 1024)
        {
            var vPiece = Math.Min(1024, vBytes.Length - vAt);
            if (BreakAfter is { } vBreak && vSent + vPiece > vBreak)
            {
                BreakAfter = null;
                aContext.Response.Abort();
                return;
            }

            await aContext.Response.OutputStream.WriteAsync(vBytes.AsMemory(vAt, vPiece), objStop.Token);
            await aContext.Response.OutputStream.FlushAsync(objStop.Token);
            vSent += vPiece;
            Sent.AddOrUpdate(aName, vPiece, (_, aOld) => aOld + vPiece);
            if (PauseMilliseconds > 0)
            {
                await Task.Delay(PauseMilliseconds, objStop.Token);
            }
        }

        aContext.Response.Close();
    }

    private static async Task JsonAsync(HttpListenerContext aContext, object aValue)
    {
        var vBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(aValue));
        aContext.Response.ContentType = "application/json";
        aContext.Response.ContentLength64 = vBytes.Length;
        await aContext.Response.OutputStream.WriteAsync(vBytes);
        aContext.Response.Close();
    }

    private static string GitOid(byte[] aBytes) => Convert.ToHexStringLower(SHA1.HashData([.. Encoding.ASCII.GetBytes($"blob {aBytes.Length}\0"), .. aBytes]));
}
