using System.Security.Cryptography;
using System.Text.Json;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>The three kinds of work the voice has a helper for.</summary>
public static class VoiceRoles
{
    /// <summary>Speaks in a preset voice.</summary>
    public const string Speak = "speak";

    /// <summary>Speaks in the voice of a sample.</summary>
    public const string Copy = "copy";

    /// <summary>Turns speech into text.</summary>
    public const string Listen = "listen";

    /// <summary>All of them.</summary>
    public static IReadOnlyList<string> All { get; } = [Speak, Copy, Listen];
}

/// <summary>
/// The private voice component that ships inside the app (BRD-380): a folder with its own runtime, its worker and a manifest. Nothing outside
/// that folder is ever started, and before every start the files that decide what runs are compared with the manifest.
/// </summary>
public sealed class VoiceComponent
{
    /// <summary>The manifest's file name.</summary>
    public const string ManifestName = "voice-component.json";

    /// <summary>The name the manifest and the helper must both give.</summary>
    public const string ComponentName = "trstudio-voice";

    /// <summary>The version of the talk between the app and the helper.</summary>
    public const int Protocol = 1;

    /// <summary>The words when the build carries no voice.</summary>
    public const string MissingMessage = "This build of TrStudio has no Local voice in it.";

    /// <summary>The words when a file is not the one the app was made with.</summary>
    public const string ChangedMessage = "The Local voice inside TrStudio is damaged or was changed, so it was not started. Install TrStudio again.";

    private VoiceComponent(string aRoot, string aVersion, string aProgram, IReadOnlyList<string> aArguments)
        => (Root, Version, Program, Arguments) = (aRoot, aVersion, aProgram, aArguments);

    /// <summary>The component's folder.</summary>
    public string Root { get; }

    /// <summary>The component's version.</summary>
    public string Version { get; }

    /// <summary>The program that is started, inside <see cref="Root"/>.</summary>
    public string Program { get; }

    /// <summary>The arguments before the role.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>Where the component is in a finished app: Contents/Resources/voice, or a voice folder beside the program on another build.</summary>
    /// <param name="aBaseDirectory">The folder of the app's managed code.</param>
    /// <returns>The folder; it may not exist.</returns>
    public static string DefaultFolder(string aBaseDirectory)
    {
        var vInApp = Path.GetFullPath(Path.Combine(aBaseDirectory, "..", "Resources", "voice"));
        return File.Exists(Path.Combine(vInApp, ManifestName)) ? vInApp : Path.Combine(aBaseDirectory, "voice");
    }

    /// <summary>Opens the component and checks every file the manifest marks for the start.</summary>
    /// <param name="aRoot">The component's folder.</param>
    /// <returns>The component.</returns>
    /// <exception cref="VoiceFaultException">There is none, or it is not the one the app was made with.</exception>
    public static VoiceComponent Open(string aRoot)
    {
        var vRoot = Path.GetFullPath(aRoot);
        var vManifest = Path.Combine(vRoot, ManifestName);
        if (!File.Exists(vManifest))
        {
            throw VoiceFaultException.Of(StudioErrorCode.NotAvailable, MissingMessage, aDetail: "No " + ManifestName);
        }

        try
        {
            using var vDocument = JsonDocument.Parse(File.ReadAllBytes(vManifest));
            var vHead = vDocument.RootElement;
            if (vHead.GetProperty("name").GetString() != ComponentName || vHead.GetProperty("protocol").GetInt32() != Protocol)
            {
                throw Changed("The manifest names another component or another protocol.");
            }

            var vProgram = Inside(vRoot, vHead.GetProperty("program").GetString());
            var vChecked = new HashSet<string>(StringComparer.Ordinal);
            foreach (var vFile in vHead.GetProperty("startFiles").EnumerateArray())
            {
                var vPath = Inside(vRoot, vFile.GetProperty("path").GetString());
                using var vStream = File.OpenRead(vPath);
                if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(vStream)), vFile.GetProperty("sha256").GetString(), StringComparison.Ordinal))
                {
                    throw Changed(Path.GetRelativePath(vRoot, vPath) + " has other bytes than the manifest.");
                }

                vChecked.Add(vPath);
            }

            if (!vChecked.Contains(vProgram))
            {
                throw Changed("The program is not among the checked files.");
            }

            var vArguments = vHead.GetProperty("arguments").EnumerateArray().Select(aOne => (aOne.GetString() ?? string.Empty).Replace("{root}", vRoot, StringComparison.Ordinal)).ToArray();
            return new VoiceComponent(vRoot, vHead.GetProperty("version").GetString() ?? string.Empty, vProgram, vArguments);
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw Changed(vException.GetType().Name, vException);
        }
    }

    /// <summary>A path of the manifest, only when it stays inside the component, links followed.</summary>
    private static string Inside(string aRoot, string? aPath)
    {
        var vPath = string.IsNullOrWhiteSpace(aPath) || Path.IsPathRooted(aPath) ? null : Path.GetFullPath(Path.Combine(aRoot, aPath));
        if (vPath is null || !vPath.StartsWith(aRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw Changed("The manifest names a file outside the component.");
        }

        var vTarget = File.ResolveLinkTarget(vPath, returnFinalTarget: true)?.FullName;
        return vTarget is null || Path.GetFullPath(vTarget).StartsWith(aRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? vPath
            : throw Changed("A file of the component is a link to somewhere else.");
    }

    private static VoiceFaultException Changed(string aDetail, Exception? aInner = null) => VoiceFaultException.Of(StudioErrorCode.VoiceNotReady, ChangedMessage, aDetail: aDetail, aInner: aInner);
}
