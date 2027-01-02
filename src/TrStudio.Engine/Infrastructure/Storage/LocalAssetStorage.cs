using Microsoft.Extensions.Configuration;

namespace TrStudio.Engine.Infrastructure.Storage;

/// <summary>
/// Filesystem-backed <see cref="IAssetStorage"/> rooted at <c>Storage:AssetsRoot</c>
/// (default <c>~/.trstudio/assets</c>, with <c>~</c> expanded to the user profile
/// cross-platform).
/// </summary>
public class LocalAssetStorage : IAssetStorage
{
    /// <summary>How the name of a file ends that is still being written.</summary>
    public const string Unfinished = ".part";

    private readonly string objRootPath;

    /// <summary>
    /// Initialises the storage root from configuration.
    /// </summary>
    /// <param name="aConfiguration">The application configuration carrying <c>Storage:AssetsRoot</c>.</param>
    public LocalAssetStorage(IConfiguration aConfiguration)
    {
        var vConfigured = aConfiguration["Storage:AssetsRoot"];
        if (string.IsNullOrWhiteSpace(vConfigured))
        {
            vConfigured = "~/.trstudio/assets";
        }

        objRootPath = ExpandHome(vConfigured);
    }

    /// <summary>The absolute assets root directory in use.</summary>
    public string RootPath => objRootPath;

    /// <inheritdoc />
    public async Task<string> SaveAsync(string aRelativePath, byte[] aContent, CancellationToken aCancellationToken = default)
    {
        using var vContent = new MemoryStream(aContent, false);
        return await SaveAsync(aRelativePath, vContent, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string> SaveAsync(string aRelativePath, Stream aContent, CancellationToken aCancellationToken = default)
    {
        var vFullPath = Prepare(aRelativePath);
        try
        {
            await using (var vFile = new FileStream(vFullPath + Unfinished, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
            {
                await aContent.CopyToAsync(vFile, 1 << 20, aCancellationToken).ConfigureAwait(false);
            }

            File.Move(vFullPath + Unfinished, vFullPath, true);
        }
        catch
        {
            // Half a file is no file, and what was there before stays.
            TryDelete(vFullPath + Unfinished);
            throw;
        }

        return vFullPath;
    }

    private string Prepare(string aRelativePath)
    {
        var vFullPath = Path.GetFullPath(Path.Combine(objRootPath, aRelativePath));
        if (!vFullPath.StartsWith(Path.GetFullPath(objRootPath), StringComparison.Ordinal))
        {
            throw new ArgumentException("Relative path escapes the assets root.", nameof(aRelativePath));
        }

        var vDirectory = Path.GetDirectoryName(vFullPath);
        if (!string.IsNullOrEmpty(vDirectory))
        {
            Directory.CreateDirectory(vDirectory);
        }

        return vFullPath;
    }

    /// <inheritdoc />
    public bool TryDelete(string aFullPath)
    {
        if (string.IsNullOrWhiteSpace(aFullPath))
        {
            return false;
        }

        var vRoot = Path.GetFullPath(objRootPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var vFull = Path.GetFullPath(aFullPath);
        if (!vFull.StartsWith(vRoot, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            if (File.Exists(vFull))
            {
                File.Delete(vFull);
            }

            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string ExpandHome(string aPath)
    {
        if (!aPath.StartsWith('~'))
        {
            return Path.GetFullPath(aPath);
        }

        var vHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var vTail = aPath.TrimStart('~').TrimStart('/', '\\');
        return Path.GetFullPath(Path.Combine(vHome, vTail));
    }
}
