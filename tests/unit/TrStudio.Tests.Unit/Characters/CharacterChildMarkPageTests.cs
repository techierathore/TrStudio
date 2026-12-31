using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrBlazeUI.Primitives.Services;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// Review of 31 Dec 2026, point 1: whether a character is an adult or under 18 is the owner's explicit choice, never a guess. Until it is made
/// the Voice sample card asks for it and takes no consent; when it changes, an earlier consent no longer counts. The real page against the
/// real in-process engine; no browser and no window.
/// </summary>
public sealed class CharacterChildMarkPageTests
{
    private const string UserId = "user-a";
    private const string AdultWords = "This person agreed that I use their voice";
    private const string ParentWords = "I am the parent or guardian and agree";

    [Fact(DisplayName = "REQ-UI-212 a character that exists already starts at Not chosen yet: the card asks for the choice first and takes no consent, and the film check says so")]
    public async Task AnExistingCharacterAsksForTheChoiceFirst()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vId = await CharacterAsync(vEngine);

        var vPage = await OpenAsync(vContext, vEngine);

        Assert.Empty(vPage.FindAll("[data-testid=check-voice-consent]"));
        Assert.Empty(vPage.FindAll("[data-testid=btn-save-voice-consent]"));
        Assert.DoesNotContain(AdultWords, vPage.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(ParentWords, vPage.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(vPage.FindAll("[data-testid=text-voice-choose-first]"));
        Assert.True(vPage.Find("[data-testid=age-not-chosen]").HasAttribute("checked"));
        Assert.Contains("Adult or Under 18", await RefusalAsync(vEngine, vId), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-212 when the choice changes the earlier consent no longer counts and a new one with the right words is asked for; the old evidence stays")]
    public async Task AChangedChoiceAsksForANewConsent()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vId = await CharacterAsync(vEngine);
        var vPage = await OpenAsync(vContext, vEngine);

        await ChooseAsync(vPage, "age-adult", AdultWords);
        await GiveAsync(vPage);
        Assert.Null(await RefusalAsync(vEngine, vId));

        await ChooseAsync(vPage, "age-under-18", ParentWords);
        Assert.Empty(vPage.FindAll("[data-testid=text-voice-consent-given]"));
        Assert.DoesNotContain(AdultWords, vPage.Markup, StringComparison.Ordinal);
        Assert.NotNull(await RefusalAsync(vEngine, vId));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"ConsentGranted\" = 1 AND \"EvidenceType\" LIKE 'person agreed%'"));

        await GiveAsync(vPage);
        Assert.Null(await RefusalAsync(vEngine, vId));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"ConsentGranted\" = 1 AND \"EvidenceType\" LIKE 'parent or guardian agreed%'"));

        await ChooseAsync(vPage, "age-adult", AdultWords);
        Assert.Empty(vPage.FindAll("[data-testid=text-voice-consent-given]"));
        Assert.NotNull(await RefusalAsync(vEngine, vId));
        Assert.Equal(2L, vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"ConsentGranted\" = 1"));
    }

    [Fact(DisplayName = "REQ-UI-212 saving a character's look keeps the choice, the consent given after it, and the mark for a real person's likeness")]
    public async Task SavingTheLookKeepsTheChoice()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vId = await CharacterAsync(vEngine);
        var vPage = await OpenAsync(vContext, vEngine);
        await ChooseAsync(vPage, "age-under-18", ParentWords);
        await GiveAsync(vPage);

        await vPage.InvokeAsync(() => vPage.Find("[data-testid=btn-save-look]").Click());
        await Task.Delay(500);

        await using var vLater = new BunitContext();
        var vAgain = await OpenAsync(vLater, vEngine);
        Assert.True(vAgain.Find("[data-testid=age-under-18]").HasAttribute("checked"));
        vAgain.WaitForAssertion(() => Assert.NotEmpty(vAgain.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));
        Assert.Null(await RefusalAsync(vEngine, vId));
        Assert.True((await vEngine.Host.Services.GetRequiredService<ICharacterRepository>().GetAsync(vId, UserId))!.PhotorealOfRealPerson);
    }

    private static async Task ChooseAsync(IRenderedComponent<PageWithPortal> aPage, string aChoice, string aWords)
    {
        await Task.Delay(15);
        await aPage.InvokeAsync(() => aPage.Find($"[data-testid={aChoice}]").Change(true));
        aPage.WaitForAssertion(() => Assert.Contains(aWords, aPage.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
    }

    private static async Task GiveAsync(IRenderedComponent<PageWithPortal> aPage)
    {
        await Task.Delay(15);
        await aPage.InvokeAsync(() => aPage.Find("[data-testid=check-voice-consent]").Change(true));
        await aPage.InvokeAsync(() => aPage.Find("[data-testid=btn-save-voice-consent]").Click());
        aPage.WaitForAssertion(() => Assert.NotEmpty(aPage.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));
    }

    private static Task<string?> RefusalAsync(DesktopEngine aEngine, Guid aCharacter) => aEngine.Host.Services.GetRequiredService<TechieRagSafety>().RefusalAsync(
        new TechieRagAsk(UserId, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Picture 1 says: \"Namaste\"") { SpeakerCharacters = [aCharacter] }, CancellationToken.None);

    private static async Task<Guid> CharacterAsync(DesktopEngine aEngine)
    {
        var vVoice = Guid.NewGuid();
        var vPath = Path.Combine(aEngine.Folder, vVoice.ToString("N") + ".wav");
        await File.WriteAllBytesAsync(vPath, [1, 2, 3]);
        await aEngine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
        {
            AssetId = vVoice, JobId = Guid.NewGuid(), UserId = UserId, Kind = "audio", StoragePath = vPath, ParamsJson = "{}", ModelId = CharacterVoiceOrigin.RecordingModelId, CreatedUtc = DateTime.UtcNow,
        });
        var vCharacter = new Character
        {
            CharacterId = Guid.NewGuid(), UserId = UserId, Name = "Chintu", Description = "a made-up person", Realism = CharacterRealism.Stylized, IsAdult = false,
            IsRealPerson = true, PhotorealOfRealPerson = true, ReferenceAssetsJson = "[]", VoiceSampleAssetId = vVoice, VoiceSampleSeconds = 3, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
        };
        await aEngine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(vCharacter);
        return vCharacter.CharacterId;
    }

    /// <summary>The page with its place for sheets, and the made-up character's Bible open.</summary>
    private static async Task<IRenderedComponent<PageWithPortal>> OpenAsync(BunitContext aContext, DesktopEngine aEngine)
    {
        aContext.JSInterop.Mode = JSRuntimeMode.Loose;
        var vToken = aEngine.SignIn(UserRole.Creator, UserId);
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => aEngine.Client(vToken));
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        aContext.Services.AddSingleton(vFactory);
        aContext.Services.AddSingleton(vSession);
        aContext.Services.AddScoped<ToastService>();
        aContext.Services.AddTrBlazeUIPrimitives();
        var vPage = aContext.Render<PageWithPortal>();
        vPage.WaitForAssertion(() => Assert.Contains("Chintu", vPage.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(10));
        var vBible = vPage.FindAll("button").First(aButton => aButton.TextContent.Contains("Bible", StringComparison.Ordinal));
        await vPage.InvokeAsync(() => vBible.Click());
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=voice-consent]")), TimeSpan.FromSeconds(10));
        return vPage;
    }

    /// <summary>The page and the layout's place where sheets are drawn.</summary>
    private sealed class PageWithPortal : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder aBuilder)
        {
            aBuilder.OpenComponent<CharacterLibrary>(0);
            aBuilder.CloseComponent();
            aBuilder.OpenComponent<PortalHost>(1);
            aBuilder.CloseComponent();
        }
    }
}
