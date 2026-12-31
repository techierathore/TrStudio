using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Film;

/// <summary>Owner-scoped film workspace. The manifest points only at complete, immutable sheet versions.</summary>
public sealed partial class FilmPlanner
{
    private sealed record Saved(Guid Revision, string Story, FilmDraft Draft, Dictionary<string, Guid> Versions);

    private readonly string objRoot;
    private readonly IFilmWriter objWriter;
    private readonly IFilmPictures objPictures;
    private readonly SemaphoreSlim objGate = new(1);
    private readonly ConcurrentDictionary<string, string> objProgress = new();

    private readonly IAppSettingStore? objStore;
    internal FilmPlanner(IConfiguration aSettings, IFilmWriter aWriter, IFilmPictures aPictures, IAppSettingStore? aStore = null)
    {
        objRoot = Path.Combine(aSettings["Storage:AssetsRoot"] ?? throw new InvalidOperationException("No library folder."), "film-plans");
        objWriter = aWriter;
        objPictures = aPictures;
        objStore = aStore;
    }

    private string Folder(string aOwner)
        => Path.Combine(objRoot, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(aOwner))));

    private static string Picture(string aRoot, Guid aVersion, string aName, int? aView = null)
        => Path.Combine(aRoot, aVersion.ToString("N"), aView is null ? $"{aName}.png" : $"{aName}-{aView}.png");

    private static async Task<Saved?> ReadAsync(string aRoot, CancellationToken aStop)
    {
        var vPath = Path.Combine(aRoot, "plan.json");
        if (!File.Exists(vPath))
            return null;
        return JsonSerializer.Deserialize<Saved>(await File.ReadAllBytesAsync(vPath, aStop));
    }

    private static async Task<Saved> SaveAsync(string aRoot, Saved aPlan, CancellationToken aStop)
    {
        Directory.CreateDirectory(aRoot);
        var vPlan = aPlan with { Revision = Guid.NewGuid() };
        var vPath = Path.Combine(aRoot, "plan.json");
        await File.WriteAllBytesAsync(vPath + ".new", JsonSerializer.SerializeToUtf8Bytes(vPlan), aStop);
        File.Move(vPath + ".new", vPath, true);
        return vPlan;
    }

    /// <summary>Status contains no prompt text or model address.</summary>
    public string Progress(string aOwner) => objProgress.GetValueOrDefault(aOwner, "");

    /// <summary>Resolve names from disk again on every open, including after an individual retake.</summary>
    public async Task<FilmResult?> OpenAsync(string aOwner, CancellationToken aStop)
    {
        var vRoot = Folder(aOwner);
        var vPlan = await ReadAsync(vRoot, aStop);
        return vPlan is null ? null : await ResultAsync(vRoot, vPlan, aStop);
    }

    private static async Task<FilmResult> ResultAsync(string aRoot, Saved aPlan, CancellationToken aStop)
    {
        var vSheets = new List<FilmSheet>();
        var vDraft = aPlan.Draft;
        var vMessage = "";
        foreach (var vSubject in vDraft.Subjects)
        {
            if (!aPlan.Versions.TryGetValue(vSubject.Name, out var vVersion))
                continue;
            var vFile = Picture(aRoot, vVersion, vSubject.Name);
            if (!File.Exists(vFile) || new FileInfo(vFile).Length == 0)
            {
                vMessage = $"Missing picture: {vSubject.Name}. Make the plan again to replace it.";
                continue;
            }
            string[] vLabels = IsKept(vSubject) ? ["Saved character"] : FilmPictures.Views(vSubject).Select(aView => aView.Label).ToArray();
            vSheets.Add(new(vSubject.Name, vLabels, await File.ReadAllBytesAsync(vFile, aStop)));
        }
        List<FilmJob> vJobs = vSheets.Count == vDraft.Subjects.Count
            ? vDraft.Sequences.Select(aSequence => FilmPrompt.Bind(FilmPrompt.Compile(vDraft, aSequence), vSheets, aSequence)).ToList()
            : [];
        var vShots = vDraft.Sequences.SelectMany((aSequence, aIndex) => aSequence.Shots.Select(aShot => (aShot, aIndex)))
            .Select((aPair, aIndex) => new FilmShotView(aIndex + 1, aPair.aIndex + 1, aPair.aShot.Seconds,
                aPair.aShot.Lens, aPair.aShot.Move, aPair.aShot.Angle, aPair.aShot.Action)).ToList();
        return new(aPlan.Revision, aPlan.Story, vDraft.Camera, vDraft.Subjects, vSheets, vJobs, vMessage, vDraft.Settings.Cartoon, vShots);
    }

    /// <summary>Make everything, stop after reading for corrections, or replace one view, sheet or prompt.</summary>
    internal async Task<FilmResult> RunAsync(string aOwner, FilmRequest aRequest, CancellationToken aStop,
        FilmSettings? aSettings = null, IReadOnlyDictionary<string, string>? aKept = null, CartoonStory? aFilm = null)
    {
        var vSettings = aSettings ?? new FilmSettings();
        if (string.IsNullOrWhiteSpace(aRequest.Story))
            throw new InvalidDataException("Enter a story.");
        if (aRequest.Camera.Length > 0 && !vSettings.Cameras.ContainsKey(aRequest.Camera))
            throw new InvalidDataException("Pick a camera from the list.");
        await objGate.WaitAsync(aStop);
        try
        {
            var vRoot = Folder(aOwner);
            var vOld = await ReadAsync(vRoot, aStop);
            if (aRequest.Revision is not null && vOld?.Revision != aRequest.Revision)
                throw new InvalidDataException("The film has changed. Reopen it.");
            if (aRequest.Operation is "sheet" or "prompt")
            {
                if (vOld is null || vOld.Story != aRequest.Story || aRequest.Revision != vOld.Revision)
                    throw new InvalidDataException("Open the saved plan before a retake.");
                var vPlan = await RetakeAsync(aOwner, vRoot, vOld, aRequest, aStop);
                return await ResultAsync(vRoot, vPlan, aStop);
            }
            if (aRequest.Operation is not ("read" or "make"))
                throw new InvalidDataException("Unknown film action.");
            objProgress[aOwner] = "Reading the story and choosing shots…";
            await objPictures.FreeAsync(aStop);
            var vSubjects = aRequest.Operation == "make" ? aRequest.Subjects : null;
            if (vSubjects is not null)
                FilmPrompt.CheckSubjects(vSubjects);
            var vSame = vOld is not null && vOld.Story == aRequest.Story && vOld.Draft.Settings.Cartoon == vSettings.Cartoon
                && (vSubjects is null || vOld.Draft.Subjects.SequenceEqual(vSubjects));
            var vDraft = vSame
                ? vOld!.Draft with { Camera = aRequest.Camera.Length > 0 ? aRequest.Camera : vOld.Draft.Camera }
                : await objWriter.WriteAsync(aRequest.Story, vSubjects, aRequest.Camera, null, aStop, vSettings);
            // The first and last picture of every shot are written once and kept, so a film goes on with the same ones after a stop.
            if (aFilm is not null && vDraft.Sequences.SelectMany(aSequence => aSequence.Shots).Any(aShot => aShot.Moment is null))
            {
                objProgress[aOwner] = "Choosing the first and last picture of every shot…";
                var vMoments = new Queue<FilmMoment>(await objWriter.MomentsAsync(aFilm, vDraft, aStop));
                vDraft = vDraft with { Sequences = vDraft.Sequences.Select(aSequence => aSequence with
                    { Shots = aSequence.Shots.Select(aShot => aShot with { Moment = vMoments.Dequeue() }).ToArray() }).ToList() };
            }

            // The pictures need the memory the text model holds.
            await objWriter.FreeAsync(aStop);
            // Also repair interrupted productions written with handling instructions on product sheets.
            vDraft = vDraft with { Subjects = vDraft.Subjects.Select(FilmLook.Product).ToList() };
            var vCurrent = new Saved(Guid.Empty, aRequest.Story, vDraft, new());
            foreach (var vSubject in vDraft.Subjects)
            {
                if (vOld?.Story == aRequest.Story && vOld.Draft.Settings.Cartoon == vSettings.Cartoon && vOld.Draft.Subjects.Contains(vSubject)
                    && vOld.Versions.TryGetValue(vSubject.Name, out var vVersion)
                    && new FileInfo(Picture(vRoot, vVersion, vSubject.Name)) is { Exists: true, Length: > 0 })
                    vCurrent.Versions.Add(vSubject.Name, vVersion);
            }
            vCurrent = await SaveAsync(vRoot, vCurrent, aStop);
            if (aRequest.Operation == "make")
            {
                foreach (var vSubject in vDraft.Subjects.Where(aItem => !vCurrent.Versions.ContainsKey(aItem.Name)))
                {
                    if (IsKept(vSubject))
                    {
                        if (aKept?.GetValueOrDefault(vSubject.Name) is not { } vPath || !File.Exists(vPath))
                            throw new InvalidDataException($"No saved character picture for {vSubject.Name}.");
                        var vVersion = Guid.NewGuid();
                        var vFile = Picture(vRoot, vVersion, vSubject.Name);
                        Directory.CreateDirectory(Path.GetDirectoryName(vFile)!);
                        File.Copy(vPath, vFile);
                        vCurrent.Versions.Add(vSubject.Name, vVersion);
                        vCurrent = await SaveAsync(vRoot, vCurrent, aStop);
                    }
                    else
                        vCurrent = await SheetAsync(aOwner, vRoot, vCurrent, vSubject, null, aStop);
                }
            }
            return await ResultAsync(vRoot, vCurrent, aStop);
        }
        finally
        {
            objProgress.TryRemove(aOwner, out _);
            objGate.Release();
        }
    }

    private async Task<Saved> RetakeAsync(string aOwner, string aRoot, Saved aOld, FilmRequest aRequest, CancellationToken aStop)
    {
        if (aRequest.Operation == "sheet")
        {
            var vSubject = aOld.Draft.Subjects.SingleOrDefault(aItem => aItem.Name == aRequest.Sheet)
                ?? throw new InvalidDataException("Choose a saved sheet.");
            return await SheetAsync(aOwner, aRoot, aOld, vSubject, aRequest.View, aStop);
        }
        if (aRequest.Sequence is not int vIndex || vIndex < 0 || vIndex >= aOld.Draft.Sequences.Count)
            throw new InvalidDataException("Choose a saved sequence.");
        objProgress[aOwner] = $"Rewriting sequence {vIndex + 1}…";
        var vDraft = aOld.Draft;
        var vNext = await objWriter.WriteAsync(aOld.Story, vDraft.Subjects, vDraft.Camera, vDraft.Sequences[vIndex], aStop, vDraft.Settings);
        vDraft.Sequences[vIndex] = vNext.Sequences.Single();
        return await SaveAsync(aRoot, aOld, aStop);
    }

    private async Task<Saved> SheetAsync(string aOwner, string aRoot, Saved aPlan, FilmSubject aSubject, int? aOnly, CancellationToken aStop)
    {
        if (IsKept(aSubject))
            throw new InvalidDataException("Change a saved cartoon character in Characters.");
        var vViews = FilmPictures.Views(aSubject);
        var vName = aSubject.Name;
        var vVersion = Guid.NewGuid();
        var vPanels = new byte[vViews.Length][];
        var vMain = vName.StartsWith("character_", StringComparison.Ordinal) ? 1 : 0;
        if (aOnly is not null)
        {
            if (aOnly < 0 || aOnly >= vViews.Length || !aPlan.Versions.TryGetValue(vName, out var vPrevious))
                throw new InvalidDataException("Choose a saved view.");
            for (var vIndex = 0; vIndex < vViews.Length; vIndex++)
                vPanels[vIndex] = await File.ReadAllBytesAsync(Picture(aRoot, vPrevious, vName, vIndex), aStop);
        }
        foreach (var vIndex in Enumerable.Range(0, vViews.Length).OrderByDescending(aIndex => aIndex == vMain))
        {
            if (aOnly is not null && aOnly != vIndex)
                continue;
            objProgress[aOwner] = $"{vName} · {vViews[vIndex].Label}";
            // When replacing the anchor, keep its old version as the identity reference.
            vPanels[vIndex] = await objPictures.MakeAsync(aSubject, vViews[vIndex], vPanels[vMain], aStop);
        }
        var vPng = FilmPictures.Join(vName, vPanels);
        Directory.CreateDirectory(Path.Combine(aRoot, vVersion.ToString("N")));
        for (var vIndex = 0; vIndex < vViews.Length; vIndex++)
            await File.WriteAllBytesAsync(Picture(aRoot, vVersion, vName, vIndex), vPanels[vIndex], aStop);
        await File.WriteAllBytesAsync(Picture(aRoot, vVersion, vName), vPng, aStop);
        aPlan.Versions[vName] = vVersion;
        return await SaveAsync(aRoot, aPlan, aStop);
    }
}
