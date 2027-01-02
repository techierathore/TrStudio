using System.Text;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using LocalKit = TrStudio.Tests.Unit.Cartoons.LocalFilmTests.LocalKit;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// A second agreed picture of a person (2 January 2027): the sheet's standing and back views follow the full-length picture together with the face, another
/// picture means a new sheet, and every picture that reaches the engine says from which photos it comes. Where the picture is kept and agreed to is not here.
/// </summary>
public sealed class FilmMorePicturesTests
{
    private const string cUser = CartoonKit.UserId;

    private const string cStory = """
        Title: The Cup
        Language: English
        Characters:
        Mira: a woman of 34 with a short black bob

        Scene 1
        People: Mira
        Place: A narrow kitchen at night, one lamp over the table.
        Action: Mira puts a cup on the table.
        Seconds: 4
        """;

    private static readonly Guid cMira = Guid.NewGuid();

    [Fact(DisplayName = "REQ-UI-224 the face view follows the first picture; the standing and the back view follow the full-length picture together with the face")]
    public async Task TheStandingViewsFollowTheFullLengthPicture()
    {
        await using var vKit = await LocalKit.StartAsync();

        await PrepareAsync(vKit, Guid.NewGuid(), await PersonAsync(vKit, "full-length"));

        Assert.Equal(["first"], await FollowedAsync(vKit, "Face"));
        Assert.Equal(["full-length", "first"], await FollowedAsync(vKit, "Front"));
        Assert.Equal(["full-length", "first"], await FollowedAsync(vKit, "Back"));
        // The words say which picture is which, and only where there are two.
        Assert.All(["Front", "Back"], aView => Assert.Contains("Image 1 is this person from head to shoes, for the build and the height. Image 2 is this person, for the face.", View(vKit, aView).Prompt, StringComparison.Ordinal));
        Assert.DoesNotContain("Image 1", View(vKit, "Face").Prompt, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-224 another picture of the face goes along with the first one, and is the face beside a full-length picture")]
    public async Task AnotherFacePictureGoesAlong()
    {
        await using var vKit = await LocalKit.StartAsync();

        await PrepareAsync(vKit, Guid.NewGuid(), await PersonAsync(vKit, "face"));
        Assert.Equal(["first", "face"], await FollowedAsync(vKit, "Face"));
        Assert.Equal(["first", "face"], await FollowedAsync(vKit, "Front"));
        Assert.Equal(["a view"], await FollowedAsync(vKit, "Back"));

        await PrepareAsync(vKit, Guid.NewGuid(), await PersonAsync(vKit, "face", "full-length"));
        Assert.Equal(["first", "face"], await FollowedAsync(vKit, "Face"));
        Assert.Equal(["full-length", "face"], await FollowedAsync(vKit, "Front"));
        Assert.Equal(["full-length", "face"], await FollowedAsync(vKit, "Back"));
    }

    [Fact(DisplayName = "REQ-UI-224 with one picture only everything is asked as before")]
    public async Task OnePictureStaysAsItWas()
    {
        await using var vKit = await LocalKit.StartAsync();

        await PrepareAsync(vKit, Guid.NewGuid(), await PersonAsync(vKit));

        Assert.Equal(["first"], await FollowedAsync(vKit, "Face"));
        Assert.Equal(["first"], await FollowedAsync(vKit, "Front"));
        Assert.Equal(["a view"], await FollowedAsync(vKit, "Back"));
        Assert.All(["Face", "Front", "Back"], aView => Assert.DoesNotContain("Image 1", View(vKit, aView).Prompt, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-UI-224 another second picture means a new sheet of that person, and the look before does not count for it")]
    public async Task AnotherSecondPictureMeansANewSheet()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vPlanner = vKit.Films.Engine.Host.Services.GetRequiredService<FilmPlanner>();
        var vRun = Guid.NewGuid();
        // Nobody real: a real person's film is not gone on with after another photo, which has a test of its own.
        var vOne = await PersonAsync(vKit, false, "full-length");
        await PrepareAsync(vKit, vRun, vOne);
        Assert.Null(await vPlanner.ApproveAsync(cUser, vRun, Approval((await vPlanner.ReviewAsync(cUser, vRun, CancellationToken.None))!), CancellationToken.None));
        Assert.Equal(5, vKit.Generation.Asked.Count);

        await PrepareAsync(vKit, vRun, vOne);
        Assert.Equal(5, vKit.Generation.Asked.Count);
        Assert.True(await vPlanner.ApprovedAsync(cUser, vRun, CancellationToken.None));

        await PrepareAsync(vKit, vRun, vOne with { MorePictures = [await PictureAsync(vKit, "full-length", "another full-length", false)] });

        Assert.Equal(["Front", "Face", "Back"], vKit.Generation.Asked.Skip(5).Select(aRequest => aRequest.Label.Split(", ")[^1]));
        Assert.False(await vPlanner.ApprovedAsync(cUser, vRun, CancellationToken.None));
        Assert.Contains("Mira", (await vPlanner.ReviewAsync(cUser, vRun, CancellationToken.None))!.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-192 every picture that goes to the engine says from which photos it comes, the second one too")]
    public async Task EveryPictureNamesBothPhotos()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vPerson = await PersonAsync(vKit, "full-length");
        var vRun = Guid.NewGuid();
        var (vTakes, vLocal, vStory) = await PrepareAsync(vKit, vRun, vPerson);
        string[] vBoth = [.. new[] { vPerson.PhotoHash, vPerson.MorePictures[0].Shows!.PhotoHash }.Order()];

        // Each photo itself says its own photo only.
        var vFront = View(vKit, "Front");
        Assert.Equal([vPerson.MorePictures[0].Shows!.PhotoHash], await PhotosAsync(vKit, vFront.References[0].AssetId));
        Assert.Equal([vPerson.PhotoHash], await PhotosAsync(vKit, vFront.References[1].AssetId));
        Assert.All(vFront.References, aReference => Assert.Equal((cMira, "Mira"), (aReference.CharacterId, aReference.PersonName)));

        // The sheet's views and the first picture come from both.
        var vScene = vStory.Scenes[0];
        await vLocal.SceneAsync(new LocalScene(vScene, [], [], vTakes[0].Cast, vTakes[0].Shown, false, "English", null,
            new ClipRequest(vTakes[0].Direction, vTakes[0].Pictures, [], 480, 864, 96, 7, Path.Combine(vKit.Films.Engine.Folder, "clip.mp4")) { Opening = "Mira stands at the table." },
            vKit.Films.Engine.Folder, "The Cup: scene 1"), _ => Task.CompletedTask, CancellationToken.None);
        var vPicture = vKit.Generation.Asked.Single(aRequest => aRequest.Label.EndsWith("first picture", StringComparison.Ordinal));
        Assert.Equal(vBoth, await PhotosAsync(vKit, vPicture.References[0].AssetId));
        Assert.Equal(vBoth, await PhotosAsync(vKit, Assert.Single(Assert.Single(vKit.Generation.Of(GenerationTaskType.ImageToVideo)).References).AssetId));
    }

    [Theory(DisplayName = "REQ-FN-192 a film begun with a real person's second photo is not gone on with when that photo is another one or gone")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherSecondPhotoOfARealPersonStopsTheFilm(bool aGone)
    {
        await using var vKit = await LocalKit.StartAsync();
        var vPerson = await PersonAsync(vKit, "full-length");
        var vRun = Guid.NewGuid();
        await PrepareAsync(vKit, vRun, vPerson);
        await PrepareAsync(vKit, vRun, vPerson);
        var vNow = vPerson with { MorePictures = aGone ? [] : [await PictureAsync(vKit, "full-length", "another full-length", true)] };

        var vWhy = await Assert.ThrowsAsync<InvalidDataException>(() => PrepareAsync(vKit, vRun, vNow));

        Assert.StartsWith("This was begun with another photo of Mira than the one in Characters now", vWhy.Message, StringComparison.Ordinal);
        Assert.Equal(5, vKit.Generation.Asked.Count);
    }

    [Fact(DisplayName = "REQ-UI-224 a second picture whose file is gone stops with a plain line; the sheet is not drawn without it")]
    public async Task AMissingSecondPictureStops()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vPerson = await PersonAsync(vKit, "full-length");
        File.Delete(vPerson.MorePictures[0].Path);

        var vWhy = await Assert.ThrowsAsync<InvalidDataException>(() => PrepareAsync(vKit, Guid.NewGuid(), vPerson));

        Assert.Equal("The full-length picture of Mira is not there any more. Add it again in Characters. Nothing new was made.", vWhy.Message);
        Assert.Empty(vKit.Generation.Asked);
    }

    [Fact(DisplayName = "REQ-FN-192 the agreement to the first photo does not count for the second: the real safety check refuses the sheet that follows both")]
    public async Task TheAgreementToTheFirstPhotoDoesNotCoverTheSecond()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vServices = vKit.Films.Engine.Host.Services;
        var vId = await vKit.AddRealAsync("Mira", "photo: first", true);
        var vPhoto = (await vServices.GetRequiredService<CharacterLikenessService>().GetAsync(vId, cUser)).PhotoHash;
        var vPath = Path.Combine(vKit.Films.Engine.Folder, "first.png");
        await File.WriteAllTextAsync(vPath, "photo: first");
        var vSecond = await PictureAsync(vKit, "full-length", "full-length", true);
        var vPerson = new CartoonPerson("Mira", "a woman of 34", vPath, null)
            { CharacterId = vId, IsRealPerson = true, PhotoHash = vPhoto, MorePictures = [vSecond with { Shows = vSecond.Shows! with { CharacterId = vId } }] };
        Task<string?> AskAsync(string aView) => vServices.GetRequiredService<TechieRagSafety>().RefusalAsync(new TechieRagAsk(cUser, LocalFakes.Picture.VersionId, GenerationTaskType.ImageToImage, View(vKit, aView).Prompt)
            { Pictures = [.. View(vKit, aView).References.Select(aReference => aReference.AssetId)], Characters = [vId] }, CancellationToken.None);

        await PrepareAsync(vKit, Guid.NewGuid(), vPerson);

        Assert.Null(await AskAsync("Face"));
        Assert.Contains("made from another photo than the one Mira agreed to, so nothing was made", await AskAsync("Front"), StringComparison.Ordinal);
    }

    private static FilmSheetApproval Approval(FilmSheetReview aReview) => new(aReview.Revision, aReview.Sheets.ToDictionary(aSheet => aSheet.Name, aSheet => aSheet.Version));

    private static StudioGenerationRequest View(LocalKit aKit, string aView) => aKit.Generation.Asked.Last(aRequest => aRequest.Label.EndsWith($"character_mira, {aView}", StringComparison.Ordinal));

    /// <summary>The pictures a view followed, in their order: a made photo by its words, anything drawn as "a view".</summary>
    private static async Task<List<string>> FollowedAsync(LocalKit aKit, string aView)
    {
        var vAssets = aKit.Films.Engine.Host.Services.GetRequiredService<IAssetRepository>();
        var vNames = new List<string>();
        foreach (var vReference in View(aKit, aView).References)
        {
            var vText = Encoding.UTF8.GetString(await File.ReadAllBytesAsync((await vAssets.GetAsync(vReference.AssetId, cUser))!.StoragePath));
            vNames.Add(vText.StartsWith("photo: ", StringComparison.Ordinal) ? vText["photo: ".Length..] : "a view");
        }

        return vNames;
    }

    private static async Task<string[]> PhotosAsync(LocalKit aKit, Guid aAsset)
        => [.. DepictedPeople.Of(await aKit.Films.Engine.Host.Services.GetRequiredService<IAssetRepository>().GetAsync(aAsset, cUser)).Select(aOne => aOne.PhotoHash).Order()];

    private static Task<CartoonPerson> PersonAsync(LocalKit aKit, params string[] aMore) => PersonAsync(aKit, true, aMore);

    private static async Task<CartoonPerson> PersonAsync(LocalKit aKit, bool aReal, params string[] aMore)
    {
        var vFirst = await PictureAsync(aKit, "face", "first", aReal);
        var vMore = new List<CartoonPicture>();
        foreach (var vKind in aMore)
        {
            vMore.Add(await PictureAsync(aKit, vKind, vKind, aReal));
        }

        return new CartoonPerson("Mira", "a woman of 34 with a short black bob", vFirst.Path, null)
            { CharacterId = cMira, IsRealPerson = aReal, PhotoHash = vFirst.Shows!.PhotoHash, MorePictures = vMore };
    }

    private static async Task<CartoonPicture> PictureAsync(LocalKit aKit, string aKind, string aWords, bool aReal)
    {
        var vPath = Path.Combine(aKit.Films.Engine.Folder, $"{Guid.NewGuid():N}.png");
        await File.WriteAllTextAsync(vPath, "photo: " + aWords);
        return new(vPath, aKind, new(cMira, aReal ? LocalFakes.HashOf(await File.ReadAllBytesAsync(vPath)) : string.Empty, aReal));
    }

    private static async Task<(List<FilmTake> Takes, LocalFilmRun Local, CartoonStory Story)> PrepareAsync(LocalKit aKit, Guid aRun, CartoonPerson aPerson)
    {
        var vServices = aKit.Films.Engine.Host.Services;
        var vStory = CartoonStoryReader.Read(cStory, null).Story!;
        var vCast = new Dictionary<string, CartoonPerson>(StringComparer.OrdinalIgnoreCase) { ["Mira"] = aPerson };
        var vLocal = vServices.GetRequiredService<LocalFilmStudio>().Open(aRun, cUser, "The Cup", new(LocalFakes.Picture, LocalFakes.Picture, LocalFakes.Talking, LocalFakes.Moving, null), vCast, "en");
        return (await vServices.GetRequiredService<FilmPlanner>().PrepareAsync(cUser, aRun, vStory, false, vCast, CancellationToken.None, vLocal), vLocal, vStory);
    }
}
