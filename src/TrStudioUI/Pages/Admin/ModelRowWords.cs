using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudioUI.Services;

namespace TrStudioUI.Pages.Admin;

/// <summary>What the page says of a version in one word.</summary>
public enum ModelRowState
{
    /// <summary>It can be used.</summary>
    Ready,

    /// <summary>Its files are here and were not read through yet.</summary>
    NeedsChecking,

    /// <summary>Some of its files are missing.</summary>
    Incomplete,

    /// <summary>It cannot run on this Mac.</summary>
    Unavailable,

    /// <summary>It is not here and can be downloaded.</summary>
    ToGet,

    /// <summary>It is being fetched or checked now.</summary>
    Busy,
}

/// <summary>What a press in a row asks for.</summary>
public enum ModelRowAct
{
    /// <summary>Opens the studio with this version.</summary>
    Try,

    /// <summary>Fetches the version, or what is missing of it.</summary>
    Get,

    /// <summary>Reads the files through.</summary>
    Check,

    /// <summary>Stops a download or a check.</summary>
    Cancel,

    /// <summary>Opens or closes the row.</summary>
    Open,

    /// <summary>Asks whether the user's own file may be used.</summary>
    AskOwn,

    /// <summary>Yes, use the own file.</summary>
    OwnYes,

    /// <summary>No, do not use it.</summary>
    OwnNo,

    /// <summary>Shows what removing would do.</summary>
    AskRemove,

    /// <summary>Stops looking at what would be removed.</summary>
    StopLooking,

    /// <summary>Removes it.</summary>
    RemoveYes,

    /// <summary>Keeps it.</summary>
    RemoveNo,
}

/// <summary>A download or check on this Mac with its model's name, for the Downloads box.</summary>
/// <param name="Name">The model's name.</param>
/// <param name="Transfer">The download.</param>
public sealed record ModelDownload(string Name, StudioModelTransfer Transfer);

/// <summary>What the page's boxes need to know of the models on this Mac.</summary>
/// <param name="BuiltIn">How many versions the built-in list has.</param>
/// <param name="Downloads">What is fetched or checked now.</param>
public sealed record ModelsOverview(int BuiltIn, IReadOnlyList<ModelDownload> Downloads);

/// <summary>The plain words of one row of Model Library (owner, 1 January 2027).</summary>
public static class ModelRowWords
{
    /// <summary>The types of the filter, in the order of the table.</summary>
    public static IReadOnlyList<(string Key, string Title)> Types { get; } =
        [("text", "Text"), ("pictures", "Pictures"), ("video", "Video"), ("voice", "Voice"), ("music", "Music"), ("3d", "3D objects"), ("adapters", "Adapters"), ("other", "Other")];

    /// <summary>The filter key of a kind.</summary>
    /// <param name="aKind">The kind.</param>
    /// <returns>The key.</returns>
    public static string TypeKey(StudioModelKind aKind) => aKind switch
    {
        StudioModelKind.Text => "text",
        StudioModelKind.Picture => "pictures",
        StudioModelKind.Video => "video",
        StudioModelKind.SpeechIn or StudioModelKind.SpeechOut => "voice",
        StudioModelKind.Music => "music",
        StudioModelKind.ThreeD => "3d",
        StudioModelKind.Adapter => "adapters",
        _ => "other",
    };

    /// <summary>The type in words.</summary>
    /// <param name="aKind">The kind.</param>
    /// <returns>The words.</returns>
    public static string Type(StudioModelKind aKind) => Types.First(aType => aType.Key == TypeKey(aKind)).Title;

    /// <summary>Whether a download or check still goes on.</summary>
    /// <param name="aTransfer">The download.</param>
    /// <returns>True while it goes on.</returns>
    public static bool IsRunning(StudioModelTransfer aTransfer) => aTransfer.State is StudioTransferState.Waiting or StudioTransferState.Downloading or StudioTransferState.Checking;

    /// <summary>Whether the version can run on this Mac.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>False when nothing in the app runs it, or when it is too large for this Mac.</returns>
    public static bool CanRun(StudioModelVersion aVersion) => aVersion.CanRun && aVersion.MemoryFit.Fit != StudioFit.TooLarge;

    /// <summary>Why it cannot run, in one line.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>The line.</returns>
    public static string WhyNot(StudioModelVersion aVersion) => aVersion.CanRun ? aVersion.MemoryFit.Line.TrimEnd('.')
        : aVersion.Kind == StudioModelKind.Unknown ? "TrStudio cannot tell what it is for" : "Nothing in this app can run it yet";

    /// <summary>How a version stands.</summary>
    /// <param name="aVersion">The version.</param>
    /// <param name="aGoing">Its download or check that goes on; null when there is none.</param>
    /// <returns>The state.</returns>
    public static ModelRowState StateOf(StudioModelVersion aVersion, StudioModelTransfer? aGoing) => aGoing is not null ? ModelRowState.Busy
        : !CanRun(aVersion) ? ModelRowState.Unavailable
        : aVersion.Readiness switch
        {
            StudioModelReadiness.Verified => ModelRowState.Ready,
            StudioModelReadiness.Available => ModelRowState.ToGet,
            StudioModelReadiness.Incomplete => ModelRowState.Incomplete,
            StudioModelReadiness.Incompatible => ModelRowState.Unavailable,
            _ => aVersion is { IsOwnFile: true, IsAccepted: true } ? ModelRowState.Ready : ModelRowState.NeedsChecking,
        };

    /// <summary>The state in words, its sign and its colour.</summary>
    /// <param name="aState">The state.</param>
    /// <param name="aGoing">The download or check that goes on.</param>
    /// <returns>The words, the icon's name and the tone.</returns>
    public static (string Words, string Sign, string Tone) Say(ModelRowState aState, StudioModelTransfer? aGoing) => aState switch
    {
        ModelRowState.Ready => ("Ready", "check", "ok"),
        ModelRowState.NeedsChecking => ("Needs checking", "circle-help", "warn"),
        ModelRowState.Incomplete => ("Incomplete", "circle-alert", "warn"),
        ModelRowState.ToGet => ("Can be downloaded", "arrow-down", "plain"),
        ModelRowState.Busy => (aGoing?.State switch
        {
            StudioTransferState.Waiting => aGoing.BytesLeft == 0 ? "Checking" : "Waiting",
            StudioTransferState.Checking => $"Checking{Share(aGoing)}",
            _ => $"Downloading{(aGoing is null ? string.Empty : Share(aGoing))}",
        }, "loader-circle", "busy"),
        _ => ("Unavailable", "minus", "off"),
    };

    private static string Share(StudioModelTransfer aTransfer) => aTransfer.BytesLeft is not null && Percent(aTransfer) is var vShare and > 0 ? $" {vShare}%" : string.Empty;

    /// <summary>How far a download is.</summary>
    /// <param name="aTransfer">The download.</param>
    /// <returns>0 to 99.</returns>
    public static int Percent(StudioModelTransfer aTransfer) =>
        aTransfer.BytesLeft is { } vLeft && aTransfer.BytesHere + vLeft > 0 ? (int)Math.Clamp(aTransfer.BytesHere * 100 / (aTransfer.BytesHere + vLeft), 0, 99) : 0;

    /// <summary>The one line of details.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>The line.</returns>
    public static string Details(StudioModelVersion aVersion)
    {
        if (!CanRun(aVersion))
        {
            return WhyNot(aVersion);
        }

        if (aVersion.IsOwnFile)
        {
            return aVersion.IsAccepted ? "You said yes to it" : "Not compared with a list";
        }

        return aVersion.Kind switch
        {
            StudioModelKind.SpeechIn => "Writes down what is said",
            StudioModelKind.Adapter => "Changes the look of the model it belongs to",
            _ => StudioModelsClient.Takes(aVersion) is { Length: > 0 } vTakes ? $"Takes {vTakes}" : string.Empty,
        };
    }

    /// <summary>Where a version truly comes from: the source's name and its place there.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>For example Hugging Face and stabilityai/sd-turbo.</returns>
    public static (string Name, string Place) Source(StudioModelVersion aVersion)
    {
        var vMain = aVersion.Parts.Where(aPart => aPart.SourceAddress is not null).MaxBy(aPart => aPart.SizeBytes ?? 0);
        if (vMain is null || !Uri.TryCreate(vMain.SourceAddress, UriKind.Absolute, out var vAddress))
        {
            return aVersion.IsOwnFile ? ("Your own file", string.Empty) : aVersion.Keeper == StudioModelKeeper.TrStudio ? ("Made on this Mac", string.Empty) : ("Found on this Mac", string.Empty);
        }

        var vSteps = vAddress.AbsolutePath.Trim('/').Split('/');
        var vIsCivitai = vAddress.Host.EndsWith("civitai.com", StringComparison.OrdinalIgnoreCase);
        return (vIsCivitai ? "Civitai" : vAddress.Host.EndsWith("huggingface.co", StringComparison.OrdinalIgnoreCase) ? "Hugging Face" : vAddress.Host, vIsCivitai || vSteps.Length < 2 ? string.Empty : $"{vSteps[0]}/{vSteps[1]}");
    }

    /// <summary>The number of parts and the size.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>For example 3 parts and 16.1 GB.</returns>
    public static (string Parts, string Size) Size(StudioModelVersion aVersion) => aVersion.SizeBytes is { } vSize
        ? (Count(aVersion.Parts.Count, "part"), StudioModelsClient.Size(vSize))
        : (string.Empty, "Not known yet");

    /// <summary>The one main button of a row.</summary>
    /// <param name="aVersion">The version.</param>
    /// <param name="aState">How it stands.</param>
    /// <returns>What it asks for and its words; null when the row has none.</returns>
    public static (ModelRowAct Act, string Words)? Main(StudioModelVersion aVersion, ModelRowState aState) => aState switch
    {
        ModelRowState.Busy => (ModelRowAct.Cancel, "Cancel"),
        ModelRowState.ToGet => (ModelRowAct.Get, aVersion.BytesLeft switch { null => "Download", 0 => "Use the files here", var vLeft => $"Download {StudioModelsClient.Size(vLeft.Value)}" }),
        ModelRowState.Incomplete when aVersion.Keeper != StudioModelKeeper.Linked || aVersion.Parts.All(aPart => aPart.SourceAddress is not null) =>
            (ModelRowAct.Get, aVersion.BytesLeft is > 0 and var vLeft ? $"Finish download {StudioModelsClient.Size(vLeft)}" : "Finish download"),
        ModelRowState.NeedsChecking => aVersion is { IsOwnFile: true } ? (ModelRowAct.AskOwn, "Use in Chat") : (ModelRowAct.Check, "Check files"),
        ModelRowState.Ready when StudioModelsClient.IsReady(aVersion) && StudioModelsClient.TryAddress(aVersion) is not null => (ModelRowAct.Try, "Try it"),
        _ => null,
    };

    /// <summary>Whether the source's list must still be read, because a digest is missing.</summary>
    /// <param name="aVersion">The version.</param>
    /// <param name="aState">How it stands.</param>
    /// <returns>True when the list can be read.</returns>
    public static bool NeedsList(StudioModelVersion aVersion, ModelRowState aState) => aState == ModelRowState.NeedsChecking && !aVersion.IsOwnFile
        && aVersion.Parts.Any(aPart => aPart.Sha256 is null) && aVersion.Parts.All(aPart => aPart.SourceAddress is not null);

    /// <summary>The folder all files of a version are below.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>The folder; null when no file is here.</returns>
    public static string? FolderOf(StudioModelVersion aVersion)
    {
        var vFolders = aVersion.Parts.Select(aPart => Path.GetDirectoryName(aPart.LocalPath)).OfType<string>().Distinct().ToArray();
        if (vFolders.Length == 0)
        {
            return null;
        }

        var vTop = vFolders[0];
        while (vTop.Length > 1 && !Array.TrueForAll(vFolders, aFolder => aFolder == vTop || aFolder.StartsWith(vTop + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            vTop = Path.GetDirectoryName(vTop) ?? "/";
        }

        return vTop;
    }

    /// <summary>A number with its word.</summary>
    /// <param name="aNumber">The number.</param>
    /// <param name="aWord">The word for one.</param>
    /// <returns>For example 3 parts.</returns>
    public static string Count(int aNumber, string aWord) => aNumber == 1 ? $"1 {aWord}" : $"{aNumber} {aWord}s";
}
