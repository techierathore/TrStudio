using TrStudio.Engine.Domain.Media.TechieRag;

namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY: stands in for TechieRag's pictures and shots, so a check can press Make on the real screens. A request that arrives here has
/// passed the safety check; it ends in one line that says so. No model is looked for, fetched or loaded.
/// </summary>
public sealed class TestTechieRagMedia : ITechieRagMedia
{
    /// <summary>The line a request that passed the safety check ends with.</summary>
    public const string PassedLine = "Test stand-in: the safety check let this through. No model is used here.";

    /// <inheritdoc />
    public string ModelRoot => string.Empty;

    /// <inheritdoc />
    public string ModelFolder(TechieRagModel aModel) => string.Empty;

    /// <inheritdoc />
    public string? CheckOnDisk(TechieRagModel aModel) => "Test stand-in: no model here.";

    /// <inheritdoc />
    public string StartPicture(TechieRagPicture aRequest, string aLabel) => "stand-in";

    /// <inheritdoc />
    public string StartShot(TechieRagShot aRequest, string aLabel) => "stand-in";

    /// <inheritdoc />
    public string StartFetch(TechieRagModel aModel) => "stand-in";

    /// <inheritdoc />
    public Task<TechieRagStatus> MakePictureAsync(TechieRagPicture aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken) => Task.FromResult(Ended(aLabel));

    /// <inheritdoc />
    public Task<TechieRagStatus> MakeShotAsync(TechieRagShot aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken) => Task.FromResult(Ended(aLabel));

    /// <inheritdoc />
    public TechieRagStatus? Get(string aJobId) => aJobId == "stand-in" ? Ended("a test request") : null;

    /// <inheritdoc />
    public TechieRagStatus? LastFetch(TechieRagModel aModel) => null;

    /// <inheritdoc />
    public bool Cancel(string aJobId) => false;

    /// <inheritdoc />
    public string? CheckShot(TechieRagShot aRequest) => null;

    /// <inheritdoc />
    public string? CheckPicture(TechieRagPicture aRequest) => null;

    private static TechieRagStatus Ended(string aLabel) => new("stand-in", aLabel, "failed", PassedLine);
}
