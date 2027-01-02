using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using LocalKit = TrStudio.Tests.Unit.Cartoons.LocalFilmTests.LocalKit;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// Make the sheets first: the film draws its sheets and waits. Nothing that makes a voice, a first picture or a clip starts before the person approved
/// exactly the sheets that are there, whichever button is pressed and also after TrStudio was closed.
/// </summary>
public sealed class FilmSheetReviewTests
{
    private const string cUser = CartoonKit.UserId;

    [Fact(DisplayName = "REQ-UI-223 the sheets are made, each with its own model, views and files, and the film waits: no voice, no first picture, no clip")]
    public async Task TheSheetsAreMadeAndTheFilmWaits()
    {
        await using var vKit = await LocalKit.StartAsync();

        Assert.Empty((await SheetsFirstAsync(vKit)).Problem);

        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.SheetsReady, vReel.State);
        Assert.Equal(CartoonMaker.SheetsReadyLine, vReel.Message);
        OnlySheets(vKit);
        var vReview = await ReviewAsync(vKit);
        Assert.Equal(vReel.Id, vReview.ReelId);
        Assert.False(vReview.Approved);
        Assert.Empty(vReview.Message);
        Assert.Equal(["character_mira", "character_dev", "location_empty_tram_stop_at_night", "location_river_path_with_street_lamps"], vReview.Sheets.Select(aSheet => aSheet.Name).Order(StringComparer.Ordinal).OrderBy(aName => aName.StartsWith("location", StringComparison.Ordinal)).ThenByDescending(aName => aName is "character_mira"));
        Assert.Equal("Mira", vReview.Sheets.Single(aSheet => aSheet.Name == "character_mira").Title);
        Assert.Equal("An empty tram stop at night, one yellow lamp", vReview.Sheets.Single(aSheet => aSheet.Name.StartsWith("location_empty", StringComparison.Ordinal)).Title);
        Assert.Equal(["Face", "Front", "Back"], vReview.Sheets.Single(aSheet => aSheet.Name == "character_mira").Views.Select(aView => aView.Label));
        Assert.All(vReview.Sheets, aSheet =>
        {
            Assert.Equal("Test Pictures Test", aSheet.Model);
            Assert.False(aSheet.Approved);
            Assert.False(aSheet.Changed);
            Assert.All(aSheet.Views.Select(aView => aView.Path).Append(aSheet.Path), aPath => Assert.True(Path.IsPathFullyQualified(aPath) && File.Exists(aPath), aPath));
        });
    }

    [Theory(DisplayName = "REQ-UI-223 no other button and no restart goes past the sheets before they are approved")]
    [InlineData("make")]
    [InlineData("again")]
    [InlineData("sheets")]
    [InlineData("closed and make")]
    public async Task NothingGoesPastTheLook(string aHow)
    {
        var vFirst = await LocalKit.StartAsync();
        await SheetsFirstAsync(vFirst);
        var vBefore = await ReviewAsync(vFirst);
        LocalKit vKit = vFirst;
        if (aHow == "closed and make")
        {
            vFirst.Films.Engine.KeepFolder = true;
            await vFirst.DisposeAsync();
            vKit = await LocalKit.StartAsync(vFirst.Films.Engine.Folder);
            Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        }

        await using var vClose = vKit;
        var vAsked = vKit.Generation.Asked.Count;
        await (aHow switch
        {
            "again" => AgainAsync(vKit, 1),
            "sheets" => SheetsFirstAsync(vKit),
            _ => vKit.MakeAsync(LocalFilmTests.SixShots, false),
        });

        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        // Not one more picture either: the sheets are there.
        Assert.Equal(vAsked, vKit.Generation.Asked.Count);
        OnlySheets(vKit);
        Assert.Equal(vBefore.Sheets.Select(aSheet => aSheet.Version), (await ReviewAsync(vKit)).Sheets.Select(aSheet => aSheet.Version));
    }

    [Theory(DisplayName = "REQ-UI-223 after the approval the film goes on with exactly the approved files, also after TrStudio was closed")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFilmGoesOnWithTheApprovedFiles(bool aClosed)
    {
        var vKit = await LocalKit.StartAsync();
        await SheetsFirstAsync(vKit);
        if (aClosed)
        {
            vKit.Films.Engine.KeepFolder = true;
            await vKit.DisposeAsync();
            vKit = await LocalKit.StartAsync(vKit.Films.Engine.Folder);
        }

        await using var vClose = vKit;
        var vSeen = await ReviewAsync(vKit);
        var vFiles = await HashesAsync(vSeen);
        var vAsked = vKit.Generation.Asked.Count;

        Assert.Empty((await UseAsync(vKit, vSeen)).Problem);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        var vMade = vKit.Generation.Asked.Skip(vAsked).ToList();
        Assert.DoesNotContain(vMade, aRequest => IsSheet(aRequest));
        var vFirst = vMade.Where(aRequest => aRequest.Label.EndsWith("first picture", StringComparison.Ordinal)).ToList();
        Assert.Equal(6, vFirst.Count);
        Assert.All(vFirst.SelectMany(aRequest => aRequest.References), aReference => Assert.Contains(aReference.Sha256!, vFiles));
        var vNow = await ReviewAsync(vKit);
        Assert.True(vNow.Approved);
        Assert.Equal(vSeen.Sheets.Select(aSheet => aSheet.Version), vNow.Sheets.Select(aSheet => aSheet.Version));
    }

    [Fact(DisplayName = "REQ-UI-223 one sheet made again is a new one to look at; the others stay, and an approval of what was seen before is refused")]
    public async Task OneSheetAgain()
    {
        await using var vKit = await LocalKit.StartAsync();
        await SheetsFirstAsync(vKit);
        var vSeen = await ReviewAsync(vKit);

        Assert.Empty((await SheetAgainAsync(vKit, new(vSeen.Revision, "character_mira", null))).Problem);

        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        OnlySheets(vKit);
        var vNow = await ReviewAsync(vKit);
        Assert.Equal(["character_mira"], vNow.Sheets.Where(aSheet => vSeen.Sheets.Single(aOld => aOld.Name == aSheet.Name).Version != aSheet.Version).Select(aSheet => aSheet.Name));
        Assert.NotEqual(vSeen.Revision, vNow.Revision);

        Assert.Equal(FilmPlanner.LookAgain, (await UseAsync(vKit, vSeen)).Problem);
        // Also when only the number of the state is the new one and the versions are those from before.
        Assert.Equal(FilmPlanner.LookAgain, (await UseAsync(vKit, vSeen with { Revision = vNow.Revision })).Problem);
        Assert.Equal(FilmPlanner.LookAgain, (await SheetAgainAsync(vKit, new(vSeen.Revision, "character_dev", null))).Problem);
        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        OnlySheets(vKit);

        Assert.Empty((await UseAsync(vKit, vNow)).Problem);
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
    }

    [Fact(DisplayName = "REQ-UI-223 one view made again keeps the other views of its sheet")]
    public async Task OneViewAgain()
    {
        await using var vKit = await LocalKit.StartAsync();
        await SheetsFirstAsync(vKit);
        var vSeen = await ReviewAsync(vKit);
        var vMira = vSeen.Sheets.Single(aSheet => aSheet.Name == "character_mira");

        Assert.Empty((await SheetAgainAsync(vKit, new(vSeen.Revision, "character_mira", 0))).Problem);

        var vNow = (await ReviewAsync(vKit)).Sheets.Single(aSheet => aSheet.Name == "character_mira");
        Assert.NotEqual(vMira.Version, vNow.Version);
        Assert.Equal([false, true, true], vMira.Views.Zip(vNow.Views, (aOld, aNew) => File.ReadAllBytes(aOld.Path).AsSpan().SequenceEqual(File.ReadAllBytes(aNew.Path))));
        Assert.Equal("Choose a saved view.", (await SheetAgainAsync(vKit, new((await ReviewAsync(vKit)).Revision, "character_mira", 7))).Problem);
        Assert.Equal("Choose a saved sheet.", (await SheetAgainAsync(vKit, new((await ReviewAsync(vKit)).Revision, "character_nobody", null))).Problem);
    }

    [Fact(DisplayName = "REQ-UI-223 a film that stopped after the approval goes on; when a file of a sheet is not the approved one any more, it is shown again first")]
    public async Task OtherBytesAreShownAgain()
    {
        await using var vKit = await LocalKit.StartAsync();
        await SheetsFirstAsync(vKit);
        var vStop = true;
        vKit.Generation.Fails = aRequest => vStop && aRequest.Label.Contains("scene 3", StringComparison.Ordinal) ? new(StudioErrorCode.Unknown, "The engine ended.") : null;
        await UseAsync(vKit, await ReviewAsync(vKit));
        Assert.Equal(CartoonStates.Failed, (await vKit.OnlyAsync()).State);
        vStop = false;

        var vFace = (await ReviewAsync(vKit)).Sheets.Single(aSheet => aSheet.Name == "character_mira").Views[0].Path;
        var vKept = await File.ReadAllBytesAsync(vFace);
        await File.WriteAllBytesAsync(vFace, [.. vKept, 0]);
        var vAsked = vKit.Generation.Asked.Count;
        await vKit.MakeAsync(LocalFilmTests.SixShots, false);

        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        Assert.Equal(vAsked, vKit.Generation.Asked.Count);
        var vReview = await ReviewAsync(vKit);
        Assert.False(vReview.Approved);
        Assert.Equal(["character_mira"], vReview.Sheets.Where(aSheet => aSheet.Changed).Select(aSheet => aSheet.Name));
        Assert.Equal(3, vReview.Sheets.Count(aSheet => aSheet.Approved));
        Assert.Contains("Mira", vReview.Message, StringComparison.Ordinal);

        // The approved bytes again: nothing to look at, and the film goes on where it stopped.
        await File.WriteAllBytesAsync(vFace, vKept);
        await vKit.MakeAsync(LocalFilmTests.SixShots, false);
        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
    }

    [Fact(DisplayName = "REQ-UI-223 a sheet changed while the film is being made stops it before the next scene")]
    public async Task AChangeInTheMiddleStopsTheFilm()
    {
        await using var vKit = await LocalKit.StartAsync();
        await SheetsFirstAsync(vKit);
        var vSeen = await ReviewAsync(vKit);
        var vFace = vSeen.Sheets.Single(aSheet => aSheet.Name == "character_dev").Views[0].Path;
        vKit.Generation.Before = async (aRequest, _) =>
        {
            if (aRequest.Label.EndsWith("scene 2", StringComparison.Ordinal))
            {
                await File.WriteAllBytesAsync(vFace, [1, 2, 3]);
            }
        };

        await UseAsync(vKit, vSeen);

        Assert.Contains(FilmPlanner.LookAgain, (await vKit.OnlyAsync()).Message, StringComparison.Ordinal);
        Assert.Equal(CartoonStates.Failed, (await vKit.OnlyAsync()).State);
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Label.Contains("scene 3", StringComparison.Ordinal));
        await vKit.MakeAsync(LocalFilmTests.SixShots, false);
        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
    }

    [Fact(DisplayName = "REQ-UI-223 another reference picture means another sheet to look at, and the scenes made with the old one are made again")]
    public async Task AnotherReferencePictureIsShownAgain()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vMira = await vKit.AddInventedAsync("Mira", CharacterRealism.Photoreal);
        await SheetsFirstAsync(vKit);
        var vStop = true;
        vKit.Generation.Fails = aRequest => vStop && aRequest.Label.Contains("scene 6", StringComparison.Ordinal) ? new(StudioErrorCode.Unknown, "The engine ended.") : null;
        await UseAsync(vKit, await ReviewAsync(vKit));
        Assert.Equal(CartoonStates.Done, (await vKit.OnlyAsync()).Scenes[0].State);
        vStop = false;

        await OtherPictureAsync(vKit, vMira);
        await vKit.MakeAsync(LocalFilmTests.SixShots, false);

        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        var vReview = await ReviewAsync(vKit);
        Assert.Equal(["character_mira"], vReview.Sheets.Where(aSheet => aSheet.Changed).Select(aSheet => aSheet.Name));
        var vAsked = vKit.Generation.Asked.Count;
        await UseAsync(vKit, vReview);
        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        var vFiles = await HashesAsync(vReview);
        var vFirst = vKit.Generation.Asked.Skip(vAsked).Where(aRequest => aRequest.Label.EndsWith("first picture", StringComparison.Ordinal)).ToList();
        // Scene 5 shows only Dev, so it stays; every scene with Mira is made with the sheet that was approved now.
        Assert.Equal([1, 2, 3, 4, 6], vFirst.Select(aRequest => int.Parse(aRequest.Label.Split("scene ")[1].Split(',')[0], System.Globalization.CultureInfo.InvariantCulture)));
        Assert.All(vFirst.SelectMany(aRequest => aRequest.References), aReference => Assert.Contains(aReference.Sha256!, vFiles));
    }

    [Fact(DisplayName = "REQ-UI-223 a scene that is cut into parts after the approval does not ask for the sheets again")]
    public async Task ACutSceneKeepsTheApproval()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vLong = LocalFilmTests.SixShots.Replace("Mira: \"The last tram left a minute ago.\"", "Mira: \"" + string.Join(' ', Enumerable.Range(1, 3).Select(aPart => $"Part {aPart} of what I want to tell you tonight is a little longer than one short line of a film.")) + "\"", StringComparison.Ordinal);
        await vKit.MakeAsync(LocalKit.Ask(vLong, false) with { ReviewSheets = true });
        var vSeen = await ReviewAsync(vKit);
        Assert.Equal(6, (await vKit.OnlyAsync()).Scenes.Count);

        await UseAsync(vKit, vSeen);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        Assert.True((await vKit.OnlyAsync()).Scenes.Count > 6);
        Assert.Equal(vSeen.Sheets.Select(aSheet => aSheet.Version), (await ReviewAsync(vKit)).Sheets.Select(aSheet => aSheet.Version));
        // Every part is in the place of its scene.
        Assert.All(vKit.Generation.Of(GenerationTaskType.LipSync).Take(2), aRequest => Assert.Contains("An empty tram stop at night, one yellow lamp.", aRequest.Prompt, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-UI-223 Make film stays one press: no look is asked, and Make the sheets first on a film begun that way shows its sheets")]
    public async Task OnePressStays()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vStop = true;
        vKit.Generation.Fails = aRequest => vStop && aRequest.Label.Contains("scene 2", StringComparison.Ordinal) ? new(StudioErrorCode.Unknown, "The engine ended.") : null;
        await vKit.MakeAsync(LocalFilmTests.SixShots, false);
        Assert.Equal(CartoonStates.Failed, (await vKit.OnlyAsync()).State);
        Assert.Equal(5, vKit.Voice.Spoken.Count);
        vStop = false;

        var vAsked = vKit.Generation.Asked.Count;
        await SheetsFirstAsync(vKit);
        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        Assert.Equal(vAsked, vKit.Generation.Asked.Count);

        // Approved once, a second press of Make the sheets first still only shows them.
        var vReview = await ReviewAsync(vKit);
        vStop = true;
        await UseAsync(vKit, vReview);
        vStop = false;
        await SheetsFirstAsync(vKit);
        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        Assert.True((await ReviewAsync(vKit)).Approved);
        await vKit.MakeAsync(LocalFilmTests.SixShots, false);
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
    }

    [Fact(DisplayName = "REQ-UI-223 a finished film's scene is made again without a new look while its sheets are the approved ones")]
    public async Task ASceneAgainAfterTheApproval()
    {
        await using var vKit = await LocalKit.StartAsync();
        await SheetsFirstAsync(vKit);
        await UseAsync(vKit, await ReviewAsync(vKit));
        var vAsked = vKit.Generation.Asked.Count;

        await AgainAsync(vKit, 5);

        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.All(vKit.Generation.Asked.Skip(vAsked), aRequest => Assert.Contains("scene 5", aRequest.Label, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-UI-223 in the cartoon look the saved pictures are looked at too; they are changed in Characters and not drawn again")]
    public async Task TheCartoonLookWaitsToo()
    {
        await using var vKit = await LocalKit.StartAsync();

        await vKit.MakeAsync(LocalKit.Ask(LocalFilmTests.SixShots, true) with { ReviewSheets = true });

        Assert.Equal(CartoonStates.SheetsReady, (await vKit.OnlyAsync()).State);
        OnlySheets(vKit);
        var vReview = await ReviewAsync(vKit);
        var vMira = vReview.Sheets.Single(aSheet => aSheet.Name == "character_mira");
        Assert.Equal("Saved character", Assert.Single(vMira.Views).Label);
        Assert.Contains("Characters", vMira.Model, StringComparison.Ordinal);
        Assert.Equal("This is the saved picture from Characters. Change it there.", (await SheetAgainAsync(vKit, new(vReview.Revision, "character_mira", null))).Problem);
        Assert.Empty((await UseAsync(vKit, vReview)).Problem);
        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
    }

    [Fact(DisplayName = "REQ-UI-223 a film made on ComfyUI waits at its sheets too, before its first voice, and goes on after the approval")]
    public async Task TheComfyWayWaitsToo()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a boy in a blue shirt");
        await vKit.AddAsync("Tara", "a girl with two plaits");
        var vAsk = new FilmMakeRequest { Text = CartoonKit.TwoScenes(), FileName = "kite.json", Cartoon = true, MadeOn = "mac", ReviewSheets = true };

        Assert.Empty((await vKit.Maker.MakeAsync(vAsk, cUser)).Problem);
        await vKit.Maker.IdleAsync();

        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.SheetsReady, vReel.State);
        Assert.Empty(vKit.Studio.Spoken);
        Assert.Empty(vKit.Studio.Clips);
        Assert.Empty(vKit.Studio.FirstPictures);
        // Words without scenes have no sheets to look at; the button that writes the scenes is named.
        Assert.Equal(FilmMakeRequest.NeedsScenes, (await vKit.Maker.MakeAsync(vAsk with { Text = "Gopi lost his kite.", FileName = "" }, cUser)).Problem);

        var vReview = (await vKit.Engine.Host.Services.GetRequiredService<FilmPlanner>().ReviewAsync(cUser, vReel.Id, CancellationToken.None))!;
        Assert.Empty((await vKit.Maker.UseSheetsAsync(vReel.Id, Approval(vReview), cUser)).Problem);
        await vKit.Maker.IdleAsync();
        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        Assert.Equal(3, vKit.Studio.Spoken.Count);
    }

    [Fact(DisplayName = "REQ-UI-223 only the owner reads the sheets and their pictures, asks for one again and approves")]
    public async Task OnlyTheOwnerReachesTheSheets()
    {
        await using var vKit = await LocalKit.StartAsync();
        await SheetsFirstAsync(vKit);
        var vReel = await vKit.OnlyAsync();
        var vEngine = vKit.Films.Engine;
        var vMine = vEngine.Client(vEngine.SignIn(UserRole.Creator, cUser));
        var vOther = vEngine.Client(vEngine.SignIn(UserRole.Creator, "someone-else"));
        var vUrl = $"{ApiRoutes.FilmSheets}/{vReel.Id:D}";

        var vReview = (await vMine.GetFromJsonAsync<FilmSheetReview>(vUrl))!;
        var vMira = vReview.Sheets.Single(aSheet => aSheet.Name == "character_mira");
        string Picture(FilmSheetCard aCard, int aView) => $"{vUrl}/pictures/{aCard.Name}/{aCard.Version:D}/{aView}";
        Assert.Equal(await File.ReadAllBytesAsync(vMira.Views[1].Path), await vMine.GetByteArrayAsync(Picture(vMira, 1)));
        Assert.Equal(HttpStatusCode.NotFound, (await vMine.GetAsync(Picture(vMira, 9))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vMine.GetAsync(Picture(vMira with { Version = Guid.NewGuid() }, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vMine.GetAsync(Picture(vMira with { Name = "..%2Fcharacter_mira" }, 1))).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await vOther.GetAsync(vUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vOther.GetAsync(Picture(vMira, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await vEngine.Client().GetAsync(vUrl)).StatusCode);
        Assert.Equal("That film was not found.", (await AnswerAsync(vOther, $"{vUrl}/approve", Approval(vReview))).Problem);
        Assert.Equal("That film was not found.", (await AnswerAsync(vOther, $"{vUrl}/again", new FilmSheetRetake(vReview.Revision, "character_mira", null))).Problem);
        OnlySheets(vKit);

        Assert.Empty((await AnswerAsync(vMine, $"{vUrl}/approve", Approval(vReview))).Problem);
        await vKit.Films.Maker.IdleAsync();
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal("The sheets are made again only while the film waits for your look.", (await AnswerAsync(vMine, $"{vUrl}/again", new FilmSheetRetake((await ReviewAsync(vKit)).Revision, "character_mira", null))).Problem);
    }

    private static async Task<CartoonAnswer> AnswerAsync<T>(HttpClient aClient, string aUrl, T aBody) => (await (await aClient.PostAsJsonAsync(aUrl, aBody)).Content.ReadFromJsonAsync<CartoonAnswer>())!;

    private static Task<CartoonAnswer> SheetsFirstAsync(LocalKit aKit) => aKit.MakeAsync(LocalKit.Ask(LocalFilmTests.SixShots, false) with { ReviewSheets = true });

    private static async Task<FilmSheetReview> ReviewAsync(LocalKit aKit)
    {
        var vReview = await aKit.Films.Engine.Host.Services.GetRequiredService<FilmPlanner>().ReviewAsync(cUser, (await aKit.OnlyAsync()).Id, CancellationToken.None);
        Assert.NotNull(vReview);
        return vReview;
    }

    private static FilmSheetApproval Approval(FilmSheetReview aSeen) => new(aSeen.Revision, aSeen.Sheets.ToDictionary(aSheet => aSheet.Name, aSheet => aSheet.Version));

    private static async Task<CartoonAnswer> UseAsync(LocalKit aKit, FilmSheetReview aSeen)
    {
        var vAnswer = await aKit.Films.Maker.UseSheetsAsync(aSeen.ReelId, Approval(aSeen), cUser);
        await aKit.Films.Maker.IdleAsync();
        return vAnswer;
    }

    private static async Task<CartoonAnswer> SheetAgainAsync(LocalKit aKit, FilmSheetRetake aRetake)
    {
        var vAnswer = await aKit.Films.Maker.SheetAgainAsync((await aKit.OnlyAsync()).Id, aRetake, cUser);
        await aKit.Films.Maker.IdleAsync();
        return vAnswer;
    }

    private static async Task<CartoonAnswer> AgainAsync(LocalKit aKit, int aScene)
    {
        var vAnswer = await aKit.Films.Maker.AgainAsync((await aKit.OnlyAsync()).Id, aScene, "the cup is missing", cUser, aMadeOn: "local");
        await aKit.Films.Maker.IdleAsync();
        return vAnswer;
    }

    private static bool IsSheet(StudioGenerationRequest aRequest) => aRequest.Label.Contains("character_", StringComparison.Ordinal) || aRequest.Label.Contains("location_", StringComparison.Ordinal) || aRequest.Label.Contains("prop_", StringComparison.Ordinal);

    /// <summary>Nothing but sheets was asked of the engines, and no voice.</summary>
    private static void OnlySheets(LocalKit aKit)
    {
        Assert.Empty(aKit.Voice.Spoken);
        Assert.All(aKit.Generation.Asked, aRequest => Assert.True(IsSheet(aRequest), aRequest.Label));
    }

    private static async Task<HashSet<string>> HashesAsync(FilmSheetReview aReview)
    {
        var vHashes = new HashSet<string>();
        foreach (var vPath in aReview.Sheets.SelectMany(aSheet => aSheet.Views.Select(aView => aView.Path)))
        {
            vHashes.Add(LocalFakes.HashOf(await File.ReadAllBytesAsync(vPath)));
        }

        return vHashes;
    }

    private static async Task OtherPictureAsync(LocalKit aKit, Guid aCharacter)
    {
        var vServices = aKit.Films.Engine.Host.Services;
        var vId = Guid.NewGuid();
        var vPath = Path.Combine(aKit.Films.Engine.Folder, vId.ToString("N") + ".png");
        await File.WriteAllTextAsync(vPath, "another made-up picture of Mira");
        await vServices.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vId, UserId = cUser, Kind = "image", StoragePath = vPath, ModelId = "character-picture", CreatedUtc = DateTime.UtcNow });
        await vServices.GetRequiredService<ICharacterRepository>().SetReferenceAssetsAsync(aCharacter, JsonSerializer.Serialize(new[] { vId }), cUser);
    }
}
