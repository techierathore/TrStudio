using Microsoft.Extensions.Configuration;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Registry;

/// <summary>
/// The one definition of "connected" and "test row" (REQ-FN-118, REQ-UI-115, REQ-UI-116). A model is
/// connected when its provider is: a key provider needs a stored key AND to be switched on; a text-chat
/// row needs the key stored under its own id; a local or ComfyUI row follows its own readiness
/// (<see cref="RegistryModel.IsReady"/>). Test rows (the stub echo and stub voice rows) are never shown in
/// the shipped app; the test host and the unit tests turn them on with <c>Registry:ShowTestRows</c>.
/// </summary>
public interface IProviderConnectionService
{
    /// <summary>Reads the stored provider keys once and returns the answers for any number of rows.</summary>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    /// <returns>The snapshot.</returns>
    Task<ProviderConnectionSnapshot> SnapshotAsync(CancellationToken aCancellationToken = default);
}

/// <summary>Default <see cref="IProviderConnectionService"/> over the provider-key store.</summary>
public class ProviderConnectionService : IProviderConnectionService
{
    /// <summary>The setting that shows test rows (true in the test host and unit tests only).</summary>
    public const string ShowTestRowsSetting = "Registry:ShowTestRows";

    private readonly IProviderKeyRepository objKeys;
    private readonly bool objShowTestRows;
    private readonly bool objAssumeConnected;

    /// <summary>Test-only: every row counts as connected (the unit tests of the pipelines run without real keys).</summary>
    public const string AssumeConnectedSetting = "Registry:AssumeConnected";

    /// <summary>Creates the service.</summary>
    /// <param name="aKeys">The provider-key metadata store.</param>
    /// <param name="aConfiguration">The configuration (for <see cref="ShowTestRowsSetting"/>).</param>
    public ProviderConnectionService(IProviderKeyRepository aKeys, IConfiguration aConfiguration)
    {
        objKeys = aKeys;
        objShowTestRows = bool.TryParse(aConfiguration[ShowTestRowsSetting], out var vShow) && vShow;
        objAssumeConnected = bool.TryParse(aConfiguration[AssumeConnectedSetting], out var vAssume) && vAssume;
    }

    /// <inheritdoc />
    public async Task<ProviderConnectionSnapshot> SnapshotAsync(CancellationToken aCancellationToken = default)
        => new(await objKeys.ListAsync(aCancellationToken).ConfigureAwait(false), objShowTestRows, objAssumeConnected);
}

/// <summary>The answers for one moment: which rows are test rows, which are connected, and why not.</summary>
public sealed class ProviderConnectionSnapshot
{
    /// <summary>The stub voice row's id (a test row besides every StubEcho row).</summary>
    public const string StubVoiceId = "stub-voice";

    private readonly Dictionary<string, ProviderKeyInfo> objKeys;
    private readonly bool objAssumeConnected;

    /// <summary>Creates the snapshot.</summary>
    /// <param name="aKeys">The stored provider-key rows.</param>
    /// <param name="aShowTestRows">True only in the test host and unit tests.</param>
    /// <param name="aAssumeConnected">Test-only: every row counts as connected.</param>
    public ProviderConnectionSnapshot(IEnumerable<ProviderKeyInfo> aKeys, bool aShowTestRows, bool aAssumeConnected = false)
    {
        objAssumeConnected = aAssumeConnected;
        objKeys = aKeys.GroupBy(aKey => aKey.ProviderName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(aGroup => aGroup.Key, aGroup => aGroup.First(), StringComparer.OrdinalIgnoreCase);
        ShowTestRows = aShowTestRows;
    }

    /// <summary>True when test rows are shown (never in the shipped app).</summary>
    public bool ShowTestRows { get; }

    /// <summary>True for a row that exists only for tests.</summary>
    /// <param name="aModel">The registry row.</param>
    public static bool IsTestRow(RegistryModel aModel)
        => aModel.ProviderKind == ProviderKind.StubEcho
            || string.Equals(aModel.Id, StubVoiceId, StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the id of a test model (the stub echo and the stub voice).</summary>
    /// <param name="aModelId">The registry id.</param>
    public static bool IsTestModelId(string? aModelId)
        => string.Equals(aModelId, "stub-echo", StringComparison.OrdinalIgnoreCase)
            || string.Equals(aModelId, StubVoiceId, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the row must be left out of every listing (a test row in the shipped app).</summary>
    /// <param name="aModel">The registry row.</param>
    public bool IsHidden(RegistryModel aModel) => !ShowTestRows && IsTestRow(aModel);

    /// <summary>True when the row's provider is connected.</summary>
    /// <param name="aModel">The registry row.</param>
    public bool IsConnected(RegistryModel aModel) => NotConnectedReason(aModel) is null;

    /// <summary>Why the row cannot be used now, in plain words; null when it can.</summary>
    /// <param name="aModel">The registry row.</param>
    public string? NotConnectedReason(RegistryModel aModel)
    {
        if (objAssumeConnected)
        {
            return null;
        }

        switch (aModel.ProviderKind)
        {
            case ProviderKind.StubEcho:
                return null;
            case ProviderKind.HeyGen:
                return KeyReason("HeyGen", "HeyGen", "HeyGen");
            case ProviderKind.RunPod:
                return KeyReason("RunPod", "RunPod", "RunPod");
            case ProviderKind.Venice:
                return KeyReason("Venice", "Venice", "Venice");
            case ProviderKind.ClosedApi:
                var vClosed = objKeys.ContainsKey("ClosedApi") ? "ClosedApi" : "fal.ai";
                return KeyReason(vClosed, "the closed-API video provider", "fal.ai");
            case ProviderKind.TextLlm:
                return KeyReason(aModel.Id, "this text model", aModel.DisplayName);
            case ProviderKind.OnnxLocal when OperatingSystem.IsMacCatalyst():
                // ONNX Runtime ships no Mac Catalyst library, so a local ONNX job fails in the Mac app
                // (owner decision 10 open); it is not something the person can use now (owner run, 21 Nov 2026).
                return "provider not connected (local ONNX models do not run in the Mac app yet)";
            default:
                return aModel.IsReady || IsTestRow(aModel)
                    ? null
                    : "provider not connected (not installed on this computer)";
        }
    }

    private string? KeyReason(string aKeyName, string aLabel, string aShort)
    {
        if (!objKeys.TryGetValue(aKeyName, out var vInfo) || !vInfo.HasKey)
        {
            return $"provider not connected (no {aShort} key saved)";
        }

        return vInfo.IsEnabled ? null : $"provider not connected ({aShort} is switched off)";
    }
}
