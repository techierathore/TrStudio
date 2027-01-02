using System.Net.Http.Json;
using Bunit;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// Fifth check of 31 Dec 2026, point 3: Character library's Voice sample card is the place to give voice consent for exactly this character
/// and this recording. The card talks to the real in-process engine, so the records are read back from the database: no clone, no job,
/// no face consent. No browser and no app window.
/// </summary>
public sealed class VoiceConsentPanelTests
{
    private const string UserId = "user-a";

    [Fact(DisplayName = "REQ-UI-212 the Voice sample card gives voice consent for this character and recording, shows the date and Withdraw, and makes no clone and no face consent")]
    public async Task ConsentThenWithdraw()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.RecordingModelId, aAdult: true);
        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.Contains("This person agreed that I use their voice", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=check-voice-consent]").Change(true));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-save-voice-consent]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=alert-voice-consent-saved]")), TimeSpan.FromSeconds(5));
        Assert.Contains(DateTime.Now.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture), vCard.Find("[data-testid=text-voice-consent-given]").TextContent, StringComparison.Ordinal);
        Assert.Null(await vKit.RefusalAsync());
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"VoiceConsentEvidence\""));
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"Modality\" = 'Face'"));
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"GenerationJob\""));
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"VoiceClone\""));

        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-withdraw-voice-consent]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
    }

    [Fact(DisplayName = "REQ-UI-212 a replaced recording starts without consent, and Save checks the recording still belongs to the character")]
    public async Task AReplacementStartsWithoutConsent()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.RecordingModelId, aAdult: true);
        var vCard = vKit.Render();
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=check-voice-consent]").Change(true));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-save-voice-consent]").Click());
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));

        await vKit.ReplaceAsync();
        var vStale = vKit.Render(vKit.OldRecording);
        vStale.WaitForAssertion(() => Assert.NotEmpty(vStale.FindAll("[data-testid=text-voice-consent-changed]")), TimeSpan.FromSeconds(5));
        var vFresh = vKit.Render();

        vFresh.WaitForAssertion(() => Assert.NotEmpty(vFresh.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
    }

    [Fact(DisplayName = "REQ-FN-194 an agreement from before that cannot be tied to the recording: the card plays it and asks once, and the voice is not used until then")]
    public async Task AnUnclearAgreementIsAskedForOnce()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.RecordingModelId, aAdult: true);
        await vKit.Engine.Host.Services.GetRequiredService<IConsentRepository>().InsertAsync(new ConsentEvidence
        {
            EvidenceId = Guid.NewGuid(), UserId = UserId, SubjectReference = TechieRagSafety.VoiceSubjectOf(vKit.Character.CharacterId, vKit.Character.VoiceSampleAssetId!.Value),
            Modality = ConsentModality.Voice, EvidenceType = "ticked", ConsentGranted = true, CreatedUtc = DateTime.UtcNow,
        });
        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=text-voice-consent-hear]")), TimeSpan.FromSeconds(5));
        var vSaid = vCard.Find("[data-testid=text-voice-consent-hear]").TextContent;
        Assert.Contains(DateTime.Now.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture), vSaid, StringComparison.Ordinal);
        Assert.Contains("Listen to it", vSaid, StringComparison.Ordinal);
        Assert.NotEmpty(vCard.FindAll("[data-testid=player-voice-consent]"));
        Assert.DoesNotContain("<assetmedia", vCard.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(vCard.FindAll("[data-testid=player-voice-consent] *"));
        Assert.Empty(vCard.FindAll("[data-testid=text-voice-consent-given]"));
        Assert.NotNull(await vKit.RefusalAsync());

        await vKit.GiveOnCardAsync(vCard);

        Assert.Empty(vCard.FindAll("[data-testid=text-voice-consent-hear]"));
        Assert.Null(await vKit.RefusalAsync());
        var vAgain = vKit.Render();
        vAgain.WaitForAssertion(() => Assert.NotEmpty(vAgain.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));
        Assert.Empty(vAgain.FindAll("[data-testid=text-voice-consent-hear]"));
    }

    [Fact(DisplayName = "REQ-FN-194 when the recording's file is missing the card says so and what to do, and records nothing")]
    public async Task AMissingFileIsSaid()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.RecordingModelId, aAdult: true);
        File.Delete((await vKit.Engine.Host.Services.GetRequiredService<IAssetRepository>().GetAsync(vKit.Character.VoiceSampleAssetId!.Value, UserId))!.StoragePath);
        var vCard = vKit.Render();
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=check-voice-consent]")), TimeSpan.FromSeconds(5));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=check-voice-consent]").Change(true));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-save-voice-consent]").Click());

        vCard.WaitForAssertion(() => Assert.Contains("Add the recording again under Voice sample", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"ConsentEvidence\""));
    }

    [Fact(DisplayName = "REQ-UI-212 a name in Hindi letters gets voice consent on the card; a child asks the parent or guardian")]
    public async Task AHindiNameAndAChild()
    {
        await using var vKit = await Kit.StartAsync("मीरा", CharacterVoiceOrigin.RecordingModelId, aAdult: false, aMinor: true);
        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.Contains("I am the parent or guardian and agree", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=check-voice-consent]").Change(true));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-save-voice-consent]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));
        Assert.Null(await vKit.RefusalAsync());
    }

    [Fact(DisplayName = "REQ-UI-212 an old recording of unknown origin says so, and \"TrStudio made this voice\" marks it made here; nothing decides that by itself")]
    public async Task AnUnknownOriginCanBeMarkedMadeHere()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.UploadedModelId, aAdult: true);
        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.Contains("We cannot tell whether this is a real person's voice", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-voice-made-here]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=text-voice-made-here]")), TimeSpan.FromSeconds(5));
        Assert.Null(await vKit.RefusalAsync());
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"ConsentEvidence\""));
    }

    /// <summary>Owner findings of 31 Dec 2026, point 1: a character made from a photo is never marked adult, so an adult's card asked for a parent.</summary>
    [Fact(DisplayName = "REQ-UI-212 an adult's card shows the adult's words even when made from a photo; only the character's own mark for a child brings the parent's words")]
    public async Task TheMarkForAChildDecidesTheWords()
    {
        await using var vAdult = await Kit.StartAsync("Tara", CharacterVoiceOrigin.RecordingModelId, aAdult: false, aMinor: false, aReal: true);
        var vAdultCard = vAdult.Render();
        vAdultCard.WaitForAssertion(() => Assert.NotEmpty(vAdultCard.FindAll("[data-testid=check-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.Contains("This person agreed that I use their voice", vAdultCard.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("parent or guardian", vAdultCard.Markup, StringComparison.Ordinal);
        await vAdult.GiveOnCardAsync(vAdultCard);
        Assert.Equal(1, vAdult.Count("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"EvidenceType\" LIKE 'person agreed%'"));

        await using var vChild = await Kit.StartAsync("Chintu", CharacterVoiceOrigin.RecordingModelId, aAdult: true, aMinor: true, aReal: true);
        var vChildCard = vChild.Render();
        vChildCard.WaitForAssertion(() => Assert.NotEmpty(vChildCard.FindAll("[data-testid=check-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.Contains("I am the parent or guardian and agree", vChildCard.Markup, StringComparison.Ordinal);
        await vChild.GiveOnCardAsync(vChildCard);
        Assert.Equal(1, vChild.Count("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"EvidenceType\" LIKE 'parent or guardian agreed%'"));
    }

    /// <summary>Point 2: the card read only the consent bound to the recording, so a later withdrawal under the voice's file name was not seen.</summary>
    [Fact(DisplayName = "REQ-UI-212 a consent taken back under the voice's file name is not shown as given on the card, also when the card is opened again")]
    public async Task AWithdrawalByFileNameShowsOnTheCard()
    {
        await using var vKit = await Kit.StartAsync("Tara", CharacterVoiceOrigin.RecordingModelId, aAdult: true, aReal: true);
        var vCard = vKit.Render();
        await vKit.GiveOnCardAsync(vCard);
        await vKit.ByFileNameAsync("tara", aGranted: false);

        var vAgain = vKit.Render();

        vAgain.WaitForAssertion(() => Assert.NotEmpty(vAgain.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.Empty(vAgain.FindAll("[data-testid=text-voice-consent-given]"));
        Assert.NotNull(await vKit.RefusalAsync());
    }

    /// <summary>Second review of 31 Dec 2026: a file name cannot say whose voice a recording is, so a consent under one gives nothing here.</summary>
    [Fact(DisplayName = "REQ-UI-212 a consent recorded under a file name is not shown as given on the card and lets no film through, also after the card's own was taken back")]
    public async Task AConsentByFileNameIsHistoryOnly()
    {
        await using var vKit = await Kit.StartAsync("Tara", CharacterVoiceOrigin.RecordingModelId, aAdult: true, aReal: true);
        await vKit.ByFileNameAsync("tara", aGranted: true);
        var vCard = vKit.Render();
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());

        await vKit.GiveOnCardAsync(vCard);
        Assert.Null(await vKit.RefusalAsync());
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-withdraw-voice-consent]").Click());
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        await vKit.ByFileNameAsync("tara", aGranted: true);

        var vAgain = vKit.Render();
        vAgain.WaitForAssertion(() => Assert.NotEmpty(vAgain.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.Empty(vAgain.FindAll("[data-testid=text-voice-consent-given]"));
        Assert.NotNull(await vKit.RefusalAsync());
    }

    /// <summary>Review of 31 Dec 2026, point 1: Voice studio's words are not the parent's, so for a character under 18 only the card's consent counts.</summary>
    [Fact(DisplayName = "REQ-UI-212 for a character under 18 a consent recorded in Voice studio does not stand in for the parent's: the card still asks")]
    public async Task AConsentByFileNameIsNotAParentsConsent()
    {
        await using var vKit = await Kit.StartAsync("Chintu", CharacterVoiceOrigin.RecordingModelId, aAdult: false, aMinor: true, aReal: true);
        await vKit.ByFileNameAsync("chintu", aGranted: true);

        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.Contains("I am the parent or guardian and agree", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
        await vKit.GiveOnCardAsync(vCard);
        Assert.Null(await vKit.RefusalAsync());
    }

    /// <summary>A withdrawal is looked for in the whole history: a newer grant that belongs to a look-alike name does not hide it.</summary>
    [Fact(DisplayName = "REQ-UI-212 a consent taken back stays taken back when a look-alike name is given one later")]
    public async Task ALookAlikesConsentDoesNotHideAWithdrawal()
    {
        await using var vKit = await Kit.StartAsync("Tara Devi", CharacterVoiceOrigin.RecordingModelId, aAdult: true, aReal: true);
        await vKit.GiveOnCardAsync(vKit.Render());
        await vKit.ByFileNameAsync("tara-devi", aGranted: false);
        await vKit.AddLookAlikeAsync("tara-devi");
        await vKit.ByFileNameAsync("tara-devi", aGranted: true);

        var vAgain = vKit.Render();

        vAgain.WaitForAssertion(() => Assert.NotEmpty(vAgain.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
    }

    /// <summary>Point 3: the film check asked for a real person's voice consent whatever voice was kept; the card had no box for a voice TrStudio made.</summary>
    [Theory(DisplayName = "REQ-UI-212 the card and the film check use one rule for where a voice comes from: a voice TrStudio made needs no consent, a recording or one of unknown origin does")]
    [InlineData(CharacterVoiceOrigin.SpokenModelId, true, false)]
    [InlineData(CharacterVoiceOrigin.SpokenModelId, false, false)]
    [InlineData("indic-parler-tts", true, false)]
    [InlineData(null, true, false)]
    [InlineData(CharacterVoiceOrigin.RecordingModelId, true, true)]
    [InlineData(CharacterVoiceOrigin.RecordingModelId, false, true)]
    [InlineData(CharacterVoiceOrigin.UploadedModelId, true, true)]
    [InlineData(CharacterVoiceOrigin.UploadedModelId, false, true)]
    [InlineData("twin-upload:voice", true, true)]
    public async Task TheCardAndTheFilmCheckAgree(string? aVoiceModel, bool aReal, bool aNeedsConsent)
    {
        await using var vKit = await Kit.StartAsync("Tara", aVoiceModel, aAdult: true, aReal: aReal);
        var vState = await vKit.StateAsync();
        var vCard = vKit.Render();
        if (aNeedsConsent)
        {
            vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=check-voice-consent]")), TimeSpan.FromSeconds(5));
        }
        else
        {
            await Task.Delay(300);
        }

        var vBox = vCard.FindAll("[data-testid=check-voice-consent]").Count > 0;
        var vRefused = await vKit.RefusalAsync();

        Assert.Equal(aNeedsConsent, vBox);
        Assert.Equal(aNeedsConsent, vRefused is not null);
        Assert.Equal(aNeedsConsent, vState.Origin is "recording" or "unknown");
    }

    /// <summary>Review of 31 Dec 2026, point 2: Voice studio and the character's card kept two histories, so a clone did not see the card's Withdraw.</summary>
    [Fact(DisplayName = "REQ-UI-212 a consent given in Voice studio ends with Withdraw on the character's card: a clone asked for without a new consent is refused")]
    public async Task AClonesConsentEndsWithTheCardsWithdrawal()
    {
        await using var vKit = await Kit.StartAsync("Tara", CharacterVoiceOrigin.RecordingModelId, aAdult: true, aReal: true);
        var vCard = vKit.Render();
        await vKit.GiveOnCardAsync(vCard);
        await vKit.InVoiceStudioAsync(aGranted: true);
        Assert.False((await vKit.CloneAsync()).Blocked);
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-withdraw-voice-consent]").Click());
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));

        var vAfter = await vKit.CloneAsync();
        await vKit.ReplaceAsync();
        var vAfterReplacing = await vKit.CloneAsync();
        await vKit.InVoiceStudioAsync(aGranted: true);
        var vGivenAgain = await vKit.CloneAsync();

        Assert.True(vAfter.Blocked, "taken back on the card");
        Assert.True(vAfterReplacing.Blocked, "still taken back when the card has another recording");
        Assert.False(vGivenAgain.Blocked, "a new consent opens it again");
    }

    [Fact(DisplayName = "REQ-UI-212 the other way round: a consent taken back in Voice studio is gone on the character's card, for a film and for a clone")]
    public async Task ACardsConsentEndsWithVoiceStudiosWithdrawal()
    {
        await using var vKit = await Kit.StartAsync("Tara", CharacterVoiceOrigin.RecordingModelId, aAdult: true, aReal: true);
        await vKit.GiveOnCardAsync(vKit.Render());
        await vKit.InVoiceStudioAsync(aGranted: true);
        await vKit.InVoiceStudioAsync(aGranted: false);

        var vAgain = vKit.Render();
        vAgain.WaitForAssertion(() => Assert.NotEmpty(vAgain.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.Empty(vAgain.FindAll("[data-testid=text-voice-consent-given]"));
        Assert.NotNull(await vKit.RefusalAsync());
        Assert.True((await vKit.CloneAsync()).Blocked);
    }

    /// <summary>The engine with one character and its recording, and the card rendered against it.</summary>
    private sealed class Kit : IAsyncDisposable
    {
        private readonly BunitContext objContext = new();

        private Kit(DesktopEngine aEngine) => Engine = aEngine;

        public DesktopEngine Engine { get; }

        public Character Character { get; private set; } = null!;

        public Guid OldRecording { get; private set; }

        public static async Task<Kit> StartAsync(string aName, string? aVoiceModel, bool aAdult, bool aMinor = false, bool aReal = false)
        {
            var vKit = new Kit(await DesktopEngine.StartAsync());
            vKit.objContext.JSInterop.Mode = JSRuntimeMode.Loose;
            var vToken = vKit.Engine.SignIn(UserRole.Creator, UserId);
            var vFactory = Substitute.For<IHttpClientFactory>();
            vFactory.CreateClient(Arg.Any<string>()).Returns(_ => vKit.Engine.Client(vToken));
            vKit.objContext.Services.AddSingleton(vFactory);
            vKit.objContext.Services.AddTrBlazeUIPrimitives();
            Guid? vRecording = aVoiceModel is null ? null : await vKit.AssetAsync(aVoiceModel);
            vKit.Character = new Character
            {
                CharacterId = Guid.NewGuid(), UserId = UserId, Name = aName, Description = "a made-up person", Realism = CharacterRealism.Stylized, IsAdult = aAdult, AgeChoice = aMinor ? CharacterAge.Under18 : CharacterAge.Adult, IsRealPerson = aReal,
                ReferenceAssetsJson = "[]", VoiceSampleAssetId = vRecording, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            };
            await vKit.Engine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(vKit.Character);
            return vKit;
        }

        public IRenderedComponent<VoiceConsentPanel> Render(Guid? aRecording = null) => objContext.Render<VoiceConsentPanel>(aParameters => aParameters
            .Add(aPanel => aPanel.CharacterId, Character.CharacterId)
            .Add(aPanel => aPanel.RecordingId, aRecording ?? Character.VoiceSampleAssetId));

        public async Task ReplaceAsync()
        {
            OldRecording = Character.VoiceSampleAssetId!.Value;
            var vNew = await AssetAsync(CharacterVoiceOrigin.RecordingModelId);
            await Engine.Host.Services.GetRequiredService<ICharacterRepository>().SetVoiceSampleAsync(Character.CharacterId, vNew, 4, UserId);
            Character.VoiceSampleAssetId = vNew;
        }

        /// <summary>Ticks the box and saves on the card, and waits until the card says it is given.</summary>
        public async Task GiveOnCardAsync(IRenderedComponent<VoiceConsentPanel> aCard)
        {
            aCard.WaitForAssertion(() => Assert.NotEmpty(aCard.FindAll("[data-testid=check-voice-consent]")), TimeSpan.FromSeconds(5));
            await aCard.InvokeAsync(() => aCard.Find("[data-testid=check-voice-consent]").Change(true));
            await aCard.InvokeAsync(() => aCard.Find("[data-testid=btn-save-voice-consent]").Click());
            aCard.WaitForAssertion(() => Assert.NotEmpty(aCard.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));
            await Task.Delay(15);
        }

        /// <summary>A consent, or its withdrawal, recorded the way Voice studio does it: under the recording's file name.</summary>
        public async Task ByFileNameAsync(string aFileName, bool aGranted)
        {
            await Task.Delay(15);
            await Engine.Host.Services.GetRequiredService<TrStudio.Models.Services.IVoiceConsentService>().RecordConsentAsync(
                new VoiceConsentRequest { SubjectReference = aFileName, EvidenceType = aGranted ? "recorded-consent" : "withdrawn", ConsentGranted = aGranted }, UserId);
            await Task.Delay(15);
        }

        private static readonly byte[] ClonedSound = [7, 7, 7];
        private static readonly string ClonedRecording = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(ClonedSound));

        /// <summary>Asks Voice studio's clone of this character over its own route, without recording a consent first.</summary>
        public async Task<VoiceCloneResponse> CloneAsync()
        {
            await Task.Delay(15);
            using var vClient = Engine.Client(Engine.SignIn(UserRole.Creator, UserId));
            var vKept = await (await vClient.PostAsJsonAsync("/api/v1/voice/samples", new TrStudio.Engine.Domain.Voice.VoiceSampleUpload { Content = ClonedSound })).Content.ReadFromJsonAsync<TrStudio.Engine.Domain.Voice.VoiceSampleKept>();
            var vResponse = await vClient.PostAsJsonAsync("/api/v1/voice/clone", new VoiceCloneRequest { VoiceName = "tara", IsRealPerson = true, CharacterId = Character.CharacterId, RecordingHash = ClonedRecording, SampleReference = vKept!.SampleReference });
            return (await vResponse.Content.ReadFromJsonAsync<VoiceCloneResponse>())!;
        }

        /// <summary>A clone's consent for this character, or its withdrawal, as Voice studio records it.</summary>
        public async Task InVoiceStudioAsync(bool aGranted)
        {
            await Task.Delay(15);
            Assert.True((await Engine.Host.Services.GetRequiredService<TrStudio.Models.Services.IVoiceConsentService>().RecordConsentAsync(
                new VoiceConsentRequest { CharacterId = Character.CharacterId, RecordingHash = ClonedRecording, ConsentGranted = aGranted }, UserId)).Recorded);
            await Task.Delay(15);
        }

        public Task AddLookAlikeAsync(string aName) => Engine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
        {
            CharacterId = Guid.NewGuid(), UserId = UserId, Name = aName, Realism = CharacterRealism.Stylized, ReferenceAssetsJson = "[]", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
        });

        public Task<VoiceConsentState> StateAsync() => Engine.Host.Services.GetRequiredService<CharacterVoiceConsentService>().GetAsync(Character.CharacterId, UserId);

        public Task<string?> RefusalAsync() => Engine.Host.Services.GetRequiredService<TechieRagSafety>().RefusalAsync(
            new TechieRagAsk(UserId, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Picture 1 says: \"Namaste\"") { SpeakerCharacters = [Character.CharacterId] }, CancellationToken.None);

        public long Count(string aSql)
        {
            using var vConnection = Engine.OpenDatabase();
            using var vCommand = vConnection.CreateCommand();
            vCommand.CommandText = aSql;
            return Convert.ToInt64(vCommand.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        }

        private async Task<Guid> AssetAsync(string aModel)
        {
            await Task.Delay(15);
            var vId = Guid.NewGuid();
            var vPath = Path.Combine(Engine.Folder, vId.ToString("N") + ".wav");
            await File.WriteAllBytesAsync(vPath, [1, 2, 3]);
            await Engine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
            {
                AssetId = vId, JobId = Guid.NewGuid(), UserId = UserId, Kind = "audio", StoragePath = vPath, ParamsJson = "{}", ModelId = aModel, CreatedUtc = DateTime.UtcNow,
            });
            return vId;
        }

        public async ValueTask DisposeAsync()
        {
            await objContext.DisposeAsync();
            await Engine.DisposeAsync();
        }
    }
}
