using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Film;

/// <summary>
/// The person's look at the sheets before a film goes on. What was approved is kept beside the plan: each sheet's version, the picture it follows and the
/// fingerprint of every file. Another version, other bytes, another picture to follow or another story is not approved and is shown again.
/// </summary>
public sealed partial class FilmPlanner
{
    /// <summary>Said when the sheets are other ones than those the person saw.</summary>
    internal const string LookAgain = "The sheets are not the ones you looked at any more. Look at them again.";

    private const string cApproval = "approval.json";

    private sealed record ApprovedSheet(Guid Version, string Source, Dictionary<string, string> Files);

    private sealed record Approved(string Story, Dictionary<string, ApprovedSheet> Sheets);

    /// <summary>The sheets of a film for the person's look.</summary>
    /// <param name="aOwner">The user.</param>
    /// <param name="aRun">The film.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The sheets; null when this user has no such film or nothing of it was planned yet.</returns>
    public async Task<FilmSheetReview?> ReviewAsync(string aOwner, Guid aRun, CancellationToken aStop)
    {
        var vRoot = Folder(Key(aOwner, aRun));
        if (await ReadAsync(vRoot, aStop) is not { } vPlan)
        {
            return null;
        }

        var vApproved = await ReadApprovedAsync(vRoot, aStop);
        var vSame = vApproved is not null && vApproved.Story == Print(vPlan.Story);
        var vNames = Names(vPlan.Story);
        var vCards = new List<FilmSheetCard>();
        var vMissing = new List<string>();
        foreach (var vSubject in vPlan.Draft.Subjects)
        {
            var vTitle = vNames.GetValueOrDefault(vSubject.Name) ?? Title(vSubject);
            if (!vPlan.Versions.TryGetValue(vSubject.Name, out var vVersion) || Files(vRoot, vVersion, vSubject).Any(aFile => !File.Exists(aFile)))
            {
                vMissing.Add(vTitle);
                continue;
            }

            var vBefore = vApproved?.Sheets.GetValueOrDefault(vSubject.Name);
            var vIsApproved = vSame && vBefore is not null && await IsSameAsync(vRoot, vPlan, vSubject, vBefore, aStop);
            vCards.Add(new(vSubject.Name, vTitle, vPlan.Makers.GetValueOrDefault(vSubject.Name, string.Empty), Picture(vRoot, vVersion, vSubject.Name), Panels(vRoot, vVersion, vSubject), vVersion, vIsApproved, vBefore is not null && !vIsApproved));
        }

        var vChanged = vCards.Where(aCard => aCard.Changed).Select(aCard => aCard.Title).ToList();
        var vMessage = string.Join(" ", new[]
        {
            vMissing.Count == 0 ? string.Empty : $"Not there: {string.Join(", ", vMissing)}. Press Make the sheets first to draw what is missing.",
            vChanged.Count == 0 ? string.Empty : $"Not the one you approved any more: {string.Join(", ", vChanged)}. Look at it again.",
        }.Where(aLine => aLine.Length > 0));
        return new(aRun, vPlan.Revision, vCards, vCards.Count > 0 && vMissing.Count == 0 && vCards.All(aCard => aCard.Approved), vMessage);
    }

    /// <summary>One view's picture, only when it belongs to the sheet as it is in the plan now.</summary>
    /// <param name="aOwner">The user.</param>
    /// <param name="aRun">The film.</param>
    /// <param name="aSheet">The sheet's name.</param>
    /// <param name="aVersion">Its version.</param>
    /// <param name="aView">The view.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The PNG, or null.</returns>
    public async Task<byte[]?> SheetPictureAsync(string aOwner, Guid aRun, string aSheet, Guid aVersion, int aView, CancellationToken aStop)
    {
        var vRoot = Folder(Key(aOwner, aRun));
        // The path is built from the plan's own names, never from the words of the request.
        return await ReadAsync(vRoot, aStop) is { } vPlan && vPlan.Draft.Subjects.FirstOrDefault(aSubject => aSubject.Name == aSheet) is { } vSubject
            && vPlan.Versions.TryGetValue(vSubject.Name, out var vVersion) && vVersion == aVersion
            && Panels(vRoot, vVersion, vSubject).FirstOrDefault(aPanel => aPanel.Index == aView) is { } vPanel && File.Exists(vPanel.Path)
            ? await File.ReadAllBytesAsync(vPanel.Path, aStop) : null;
    }

    /// <summary>Approves exactly the sheets the person looked at.</summary>
    /// <param name="aOwner">The user.</param>
    /// <param name="aRun">The film.</param>
    /// <param name="aApproval">What was looked at.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>One plain line when nothing was approved, else null.</returns>
    public async Task<string?> ApproveAsync(string aOwner, Guid aRun, FilmSheetApproval aApproval, CancellationToken aStop)
    {
        var vRoot = Folder(Key(aOwner, aRun));
        if (await ReadAsync(vRoot, aStop) is not { } vPlan || vPlan.Draft.Subjects.Count == 0)
        {
            return "There are no sheets yet. Press Make the sheets first.";
        }

        if (aApproval.Revision != vPlan.Revision || aApproval.Versions is not { } vSeen || vSeen.Count != vPlan.Draft.Subjects.Count
            || vPlan.Draft.Subjects.Any(aSubject => !vPlan.Versions.TryGetValue(aSubject.Name, out var vVersion) || vSeen.GetValueOrDefault(aSubject.Name) != vVersion
                || Files(vRoot, vVersion, aSubject).Any(aFile => !File.Exists(aFile))))
        {
            return LookAgain;
        }

        var vSheets = new Dictionary<string, ApprovedSheet>();
        foreach (var vSubject in vPlan.Draft.Subjects)
        {
            var vVersion = vPlan.Versions[vSubject.Name];
            vSheets[vSubject.Name] = new(vVersion, vPlan.Sources.GetValueOrDefault(vSubject.Name, string.Empty), await PrintsAsync(vRoot, vVersion, vSubject, aStop));
        }

        await SaveApprovedAsync(vRoot, new(Print(vPlan.Story), vSheets), aStop);
        return null;
    }

    /// <summary>Whether every sheet is, at this moment, the very one that was approved.</summary>
    /// <param name="aOwner">The user.</param>
    /// <param name="aRun">The film.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>True only then.</returns>
    public async Task<bool> ApprovedAsync(string aOwner, Guid aRun, CancellationToken aStop)
    {
        var vRoot = Folder(Key(aOwner, aRun));
        if (await ReadAsync(vRoot, aStop) is not { } vPlan || vPlan.Draft.Subjects.Count == 0 || await ReadApprovedAsync(vRoot, aStop) is not { } vApproved || vApproved.Story != Print(vPlan.Story))
        {
            return false;
        }

        foreach (var vSubject in vPlan.Draft.Subjects)
        {
            if (!vApproved.Sheets.TryGetValue(vSubject.Name, out var vSheet) || !await IsSameAsync(vRoot, vPlan, vSubject, vSheet, aStop))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Stops a film whose sheets are no longer the approved ones, right before its next scene.</summary>
    internal async Task StillApprovedAsync(string aOwner, Guid aRun, CancellationToken aStop)
    {
        if (!await ApprovedAsync(aOwner, aRun, aStop))
        {
            throw new InvalidDataException(LookAgain);
        }
    }

    /// <summary>Why a sheet cannot be made again, in one plain line; null when it can.</summary>
    internal async Task<string?> RetakeProblemAsync(string aOwner, Guid aRun, FilmSheetRetake aRetake, CancellationToken aStop)
    {
        if (await ReadAsync(Folder(Key(aOwner, aRun)), aStop) is not { } vPlan || vPlan.Revision != aRetake.Revision)
        {
            return LookAgain;
        }

        return vPlan.Draft.Subjects.FirstOrDefault(aSubject => aSubject.Name == aRetake.Sheet) is not { } vSubject ? "Choose a saved sheet."
            : IsKept(vSubject) ? "This is the saved picture from Characters. Change it there."
            : aRetake.View is { } vView && (vView < 0 || vView >= FilmPictures.Views(vSubject).Length) ? "Choose a saved view." : null;
    }

    /// <summary>Takes one sheet's approval back. It stays known that there was one, so the new sheet is shown as a changed one.</summary>
    internal async Task TakeBackAsync(string aOwner, Guid aRun, string aSheet, CancellationToken aStop)
    {
        var vRoot = Folder(Key(aOwner, aRun));
        if (await ReadApprovedAsync(vRoot, aStop) is { } vApproved && vApproved.Sheets.TryGetValue(aSheet, out var vSheet))
        {
            vApproved.Sheets[aSheet] = vSheet with { Version = Guid.Empty };
            await SaveApprovedAsync(vRoot, vApproved, aStop);
        }
    }

    /// <summary>
    /// A scene made, or begun, with another sheet than the one it has now is made again, so one film never shows two looks of a person. Each scene keeps
    /// which sheets it was made with.
    /// </summary>
    /// <param name="aScenes">The scenes as they are.</param>
    /// <param name="aTakes">What each is made with now.</param>
    /// <param name="aAlsoDone">Whether a finished scene is made again too; only where the person approved the new sheets.</param>
    internal static void StartOver(IReadOnlyList<CartoonSceneState> aScenes, IReadOnlyList<FilmTake> aTakes, bool aAlsoDone)
    {
        foreach (var vScene in aScenes)
        {
            var vSheets = string.Join('|', aTakes[vScene.Number - 1].Pictures.Select(aPath => $"{Path.GetFileName(Path.GetDirectoryName(aPath))}/{Path.GetFileName(aPath)}"));
            // A finished scene from before this was kept does not say what it was made with, so it stays.
            if (vScene.Sheets == vSheets || (vScene.State == CartoonStates.Done && (!aAlsoDone || vScene.Sheets.Length == 0)))
            {
                continue;
            }

            if (vScene.Sheets.Length > 0)
            {
                (vScene.State, vScene.ClipPath, vScene.CutAt, vScene.FirstPicture) = (CartoonStates.Waiting, null, null, null);
            }

            vScene.Sheets = vSheets;
        }
    }

    private static IReadOnlyList<FilmSheetPanel> Panels(string aRoot, Guid aVersion, FilmSubject aSubject) => IsKept(aSubject)
        ? [new(0, "Saved character", Picture(aRoot, aVersion, aSubject.Name))]
        : FilmPictures.Views(aSubject).Select((aView, aIndex) => new FilmSheetPanel(aIndex, aView.Label, Picture(aRoot, aVersion, aSubject.Name, aIndex))).ToList();

    private static IEnumerable<string> Files(string aRoot, Guid aVersion, FilmSubject aSubject)
        => Panels(aRoot, aVersion, aSubject).Select(aPanel => aPanel.Path).Append(Picture(aRoot, aVersion, aSubject.Name)).Distinct();

    private static async Task<Dictionary<string, string>> PrintsAsync(string aRoot, Guid aVersion, FilmSubject aSubject, CancellationToken aStop)
    {
        var vPrints = new Dictionary<string, string>();
        foreach (var vFile in Files(aRoot, aVersion, aSubject))
        {
            vPrints[Path.GetFileName(vFile)] = File.Exists(vFile) ? Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(vFile, aStop))) : string.Empty;
        }

        return vPrints;
    }

    private static async Task<bool> IsSameAsync(string aRoot, Saved aPlan, FilmSubject aSubject, ApprovedSheet aSheet, CancellationToken aStop)
        => aPlan.Versions.TryGetValue(aSubject.Name, out var vVersion) && vVersion == aSheet.Version && aPlan.Sources.GetValueOrDefault(aSubject.Name, string.Empty) == aSheet.Source
            && await PrintsAsync(aRoot, vVersion, aSubject, aStop) is var vNow && vNow.Count == aSheet.Files.Count
            && vNow.All(aFile => aFile.Value.Length > 0 && aSheet.Files.GetValueOrDefault(aFile.Key) == aFile.Value);

    private static async Task<Approved?> ReadApprovedAsync(string aRoot, CancellationToken aStop)
    {
        var vPath = Path.Combine(aRoot, cApproval);
        try
        {
            return File.Exists(vPath) ? JsonSerializer.Deserialize<Approved>(await File.ReadAllBytesAsync(vPath, aStop)) : null;
        }
        catch (JsonException)
        {
            // A file that cannot be read approves nothing.
            return null;
        }
    }

    private static async Task SaveApprovedAsync(string aRoot, Approved aApproved, CancellationToken aStop)
    {
        var vPath = Path.Combine(aRoot, cApproval);
        await File.WriteAllBytesAsync(vPath + ".new", JsonSerializer.SerializeToUtf8Bytes(aApproved), aStop);
        File.Move(vPath + ".new", vPath, true);
    }

    private static bool IsSameStory(string aOne, string aOther) => aOne == aOther || Print(aOne) == Print(aOther);

    /// <summary>
    /// A fingerprint of the story as the sheets see it. Speaking may cut a long scene into parts, or a line at its sentences; that is still the same story
    /// with the same people and places, so the parts count as the one scene they were.
    /// </summary>
    private static string Print(string aStory)
    {
        var vText = new StringBuilder();
        try
        {
            using var vJson = JsonDocument.Parse(aStory);
            vText.Append(vJson.RootElement.GetProperty("language")).Append(vJson.RootElement.GetProperty("characters"));
            var (vBefore, vBy) = (string.Empty, string.Empty);
            foreach (var vScene in vJson.RootElement.GetProperty("scenes").EnumerateArray())
            {
                var vSeen = string.Join('\n', new[] { "people", "place", "hands", "props", "action" }.Select(aPart => vScene.GetProperty(aPart).ToString()));
                if (vSeen != vBefore)
                {
                    vText.Append("\n\n").Append(vSeen);
                    (vBefore, vBy) = (vSeen, string.Empty);
                }

                foreach (var vLine in vScene.GetProperty("lines").EnumerateArray())
                {
                    var vName = vLine.GetProperty("by").ToString();
                    vText.Append(vName == vBy ? " " : $"\n{vName}: ").Append(vLine.GetProperty("words").ToString().Trim());
                    vBy = vName;
                }
            }
        }
        catch (Exception vException) when (vException is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            vText.Clear().Append(aStory);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(vText.ToString())));
    }

    /// <summary>Each person's name as the story writes it, by the sheet's name.</summary>
    private static Dictionary<string, string> Names(string aStory)
    {
        try
        {
            using var vJson = JsonDocument.Parse(aStory);
            return vJson.RootElement.GetProperty("characters").EnumerateArray().ToDictionary(aOne => aOne.GetProperty("sheet").ToString(), aOne => aOne.GetProperty("name").ToString());
        }
        catch (Exception vException) when (vException is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return [];
        }
    }

    private static string Title(FilmSubject aSubject)
    {
        var vText = aSubject.Description.Trim().TrimEnd('.');
        return vText.Length == 0 ? aSubject.Name : vText.Length <= 90 ? vText : vText[..90].TrimEnd() + "…";
    }
}
