using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>The files of one exact voice model, as a helper loads them.</summary>
/// <param name="VersionId">The exact version.</param>
/// <param name="Engine">The engine that runs it.</param>
/// <param name="Folder">The folder all its files are below.</param>
/// <param name="Files">The full path of each file, by its path below the version's folder.</param>
/// <param name="NeededBytes">The memory it needs; null when not known.</param>
/// <param name="ComponentRoot">The voice component's folder, for the tools in it.</param>
public sealed record VoiceModel(string VersionId, string Engine, string Folder, IReadOnlyDictionary<string, string> Files, long? NeededBytes, string ComponentRoot = "");

/// <summary>Finds the exact model a role uses.</summary>
public interface IVoiceModelSource
{
    /// <summary>The version asked for, or the one chosen in the app.</summary>
    /// <param name="aRole">One of <see cref="VoiceRoles"/>.</param>
    /// <param name="aVersionId">The exact version, or null for the chosen one.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The model; its files are all here.</returns>
    /// <exception cref="VoiceFaultException">It is not here, does not do this, or none is chosen.</exception>
    Task<VoiceModel> ResolveAsync(string aRole, string? aVersionId, CancellationToken aCancellationToken = default);
}

/// <summary>
/// The voice models of the app's own model library (BRD-377, BRD-378). A version is used exactly as asked. Without one, the version saved for the
/// role is used; without a saved one, the only one that is here. With more than one here and none saved nothing is guessed. Nothing is downloaded.
/// </summary>
/// <param name="aLibrary">The model library; null while the app has none.</param>
/// <param name="aSettings">The app's settings, or null.</param>
public sealed class LibraryVoiceModelSource(IStudioModelLibrary? aLibrary, IAppSettingStore? aSettings) : IVoiceModelSource
{
    /// <summary>The engine that speaks in preset voices.</summary>
    public const string SpeakEngine = "parler";

    /// <summary>The engine that speaks in the voice of a sample.</summary>
    public const string CopyEngine = "chatterbox";

    /// <summary>The engine that listens.</summary>
    public const string ListenEngine = "faster-whisper";

    /// <summary>The setting that keeps the chosen version of a role.</summary>
    /// <param name="aRole">The role.</param>
    /// <returns>The key.</returns>
    public static string SettingKey(string aRole) => $"LocalVoice:Version:{aRole}";

    /// <inheritdoc/>
    public async Task<VoiceModel> ResolveAsync(string aRole, string? aVersionId, CancellationToken aCancellationToken = default)
    {
        if (aLibrary is null)
        {
            throw VoiceFaultException.Of(StudioErrorCode.NotAvailable, "The model library is not in this build yet, so no voice model can be loaded.");
        }

        var vWanted = !string.IsNullOrWhiteSpace(aVersionId) ? aVersionId.Trim()
            : aSettings is null ? null : await aSettings.GetAsync(SettingKey(aRole), aCancellationToken).ConfigureAwait(false);
        StudioModelVersion vVersion;
        try
        {
            vVersion = string.IsNullOrWhiteSpace(vWanted)
                ? await OnlyOneAsync(aRole, aCancellationToken).ConfigureAwait(false)
                : await aLibrary.GetVersionAsync(vWanted, aCancellationToken).ConfigureAwait(false);
        }
        catch (StudioContractException vException)
        {
            throw new VoiceFaultException(vException.Error, vException);
        }

        if (!Does(vVersion, aRole))
        {
            throw VoiceFaultException.Of(StudioErrorCode.ModelIncompatible, $"{Name(vVersion)} cannot be used to {Doing(aRole)}.");
        }

        var vFiles = vVersion.Parts.Where(aPart => aPart.LocalPath is not null).ToDictionary(aPart => aPart.FileName, aPart => aPart.LocalPath!, StringComparer.Ordinal);
        if (vVersion.Readiness != StudioModelReadiness.Verified || vFiles.Count == 0 || vFiles.Count != vVersion.Parts.Count || !vFiles.Values.All(aPath => File.Exists(aPath) || Directory.Exists(aPath)))
        {
            throw VoiceFaultException.Of(StudioErrorCode.ModelNotReady, $"The files of {Name(vVersion)} are not all here and checked. Open Model Library; it says what is missing.");
        }

        return new VoiceModel(vVersion.VersionId, vVersion.Engine, FolderOf(vFiles), vFiles, vVersion.MemoryFit?.NeededBytes ?? vVersion.SizeBytes);
    }

    private async Task<StudioModelVersion> OnlyOneAsync(string aRole, CancellationToken aCancellationToken)
    {
        var vAll = await aLibrary!.GetCatalogueAsync(aRole == VoiceRoles.Listen ? StudioModelKind.SpeechIn : StudioModelKind.SpeechOut, aCancellationToken).ConfigureAwait(false);
        var vHere = vAll.Versions.Where(aVersion => aVersion.Readiness == StudioModelReadiness.Verified && Does(aVersion, aRole)).ToArray();
        return vHere.Length switch
        {
            1 => vHere[0],
            0 => throw VoiceFaultException.Of(StudioErrorCode.ModelNotReady, $"There is no model on this Mac to {Doing(aRole)}. Open Model Library and get one."),
            _ => throw VoiceFaultException.Of(StudioErrorCode.ModelNotReady, $"There is more than one model on this Mac to {Doing(aRole)}. Choose one in Model Library."),
        };
    }

    private static bool Does(StudioModelVersion aVersion, string aRole)
    {
        var (vTask, vEngine) = aRole switch
        {
            VoiceRoles.Speak => (GenerationTaskType.TextToSpeech, SpeakEngine),
            VoiceRoles.Copy => (GenerationTaskType.TextToSpeech, CopyEngine),
            _ => (GenerationTaskType.SpeechToText, ListenEngine),
        };
        var vDoes = aVersion.Tasks.FirstOrDefault(aTask => aTask.Task == vTask);
        return vDoes is not null && string.Equals(aVersion.Engine, vEngine, StringComparison.OrdinalIgnoreCase)
            && (aRole != VoiceRoles.Copy || vDoes.Inputs.Any(aInput => aInput.Role == StudioReferenceRole.VoiceSample && aInput.Maximum > 0));
    }

    private static string Doing(string aRole) => aRole switch
    {
        VoiceRoles.Speak => "speak",
        VoiceRoles.Copy => "speak in the voice of a recording",
        _ => "listen",
    };

    private static string Name(StudioModelVersion aVersion) => string.IsNullOrWhiteSpace(aVersion.ModelName) ? "This model" : $"{aVersion.ModelName} {aVersion.VersionName}".Trim();

    /// <summary>The folder the names in the version start from.</summary>
    private static string FolderOf(IReadOnlyDictionary<string, string> aFiles)
    {
        var (vName, vPath) = (aFiles.First().Key, aFiles.First().Value);
        return vPath.EndsWith(Path.DirectorySeparatorChar + vName.Replace('/', Path.DirectorySeparatorChar), StringComparison.Ordinal) ? vPath[..^(vName.Length + 1)] : Path.GetDirectoryName(vPath) ?? vPath;
    }
}
