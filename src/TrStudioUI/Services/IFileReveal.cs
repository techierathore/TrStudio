namespace TrStudioUI.Services;

/// <summary>
/// Shows a saved file in the Mac's Finder (REQ-UI-146, "Show in Finder"). The Mac app opens the file's
/// folder; the browser test host has no Finder, so its stand-in only reports that it did nothing.
/// </summary>
public interface IFileReveal
{
    /// <summary>Opens Finder at the folder holding the file.</summary>
    /// <param name="aPath">The full path of the saved file.</param>
    /// <returns>True when Finder was opened; false when this host cannot.</returns>
    Task<bool> RevealAsync(string aPath);
}

/// <summary>The browser-safe stand-in: there is no Finder, so nothing opens.</summary>
public sealed class NoFileReveal : IFileReveal
{
    /// <inheritdoc />
    public Task<bool> RevealAsync(string aPath) => Task.FromResult(false);
}
