using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// The models of the local studio (BRD-374, BRD-377): what is on this Mac, what can be downloaded, downloads and removal.
/// A call that cannot be done throws <see cref="StudioContractException"/>. Nothing here downloads unless the user asked for it.
/// </summary>
public interface IStudioModelLibrary
{
    /// <summary>Reads the catalogue from this Mac's disk and the app's own list. It never uses the network.</summary>
    /// <param name="aKind">Only this kind; null gives all.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The catalogue.</returns>
    Task<StudioModelCatalogue> GetCatalogueAsync(StudioModelKind? aKind = null, CancellationToken aCancellationToken = default);

    /// <summary>Reads one version afresh from disk. It never uses the network.</summary>
    /// <param name="aVersionId">The version.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The version; an unknown id throws NotFound.</returns>
    Task<StudioModelVersion> GetVersionAsync(string aVersionId, CancellationToken aCancellationToken = default);

    /// <summary>Says what is at an address. Nothing is downloaded.</summary>
    /// <param name="aRequest">The address.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>What was found.</returns>
    Task<StudioModelInspection> InspectAsync(StudioModelInspectRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Starts the download of the parts that are missing. A version that is downloading returns the download it has.</summary>
    /// <param name="aVersionId">The version.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels starting; a download that has started goes on.</param>
    /// <returns>The download.</returns>
    Task<StudioModelTransfer> StartGetAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Goes on with a cancelled or failed download from the bytes that are here.</summary>
    /// <param name="aTransferId">The download.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels resuming; a download that goes on again is not stopped.</param>
    /// <returns>The download.</returns>
    Task<StudioModelTransfer> ResumeGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Stops a download and keeps what is here for resume.</summary>
    /// <param name="aTransferId">The download.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The download; one that has ended stays as it ended.</returns>
    Task<StudioModelTransfer> CancelGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Lists the downloads, newest first. They survive a restart.</summary>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The downloads.</returns>
    Task<IReadOnlyList<StudioModelTransfer>> GetTransfersAsync(CancellationToken aCancellationToken = default);

    /// <summary>Says what removing a version would do. It removes nothing.</summary>
    /// <param name="aVersionId">The version.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The preview, with the refusal in it when it cannot be removed.</returns>
    Task<StudioModelRemovalPreview> PreviewRemovalAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Removes what a preview named, after checking all of it again. A changed file, use or share throws PreviewExpired or InUse.</summary>
    /// <param name="aPreviewId">The preview the user confirmed.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels before the first file goes; after that the removal finishes.</param>
    /// <returns>The removal.</returns>
    Task<StudioModelRemoval> ConfirmRemovalAsync(Guid aPreviewId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Brings a removed version back. It never writes over a file that is there now.</summary>
    /// <param name="aRemovalId">The removal.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels before the first file comes back.</param>
    /// <returns>The version as it stands then.</returns>
    Task<StudioModelVersion> UndoRemovalAsync(Guid aRemovalId, string aUserId, CancellationToken aCancellationToken = default);
}
