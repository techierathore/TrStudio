using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>
/// Second review of 31 Dec 2026: Create clone decided by the recording's file name, which cannot say whose voice it is. A consent is bound to the
/// person (a character, or someone who is not one) and to the recording's own bytes. Over the app's own routes, against the real in-process
/// engine and its database; no browser and no window.
/// </summary>
public sealed class VoiceCloneOwnerTests
{
    private const string UserId = "user-a";
    private static readonly string RecordingA = HashOf("recording A");
    private static readonly string RecordingB = HashOf("recording B");

    private static string HashOf(string aSound) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(aSound)));

    [Fact(DisplayName = "REQ-FN-032 a consent bound only to a file name opens no clone, whether or not a character has that name; it stays as history")]
    public async Task AConsentByNameOpensNoClone()
    {
        await using var vKit = await Kit.StartAsync();
        await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        await vKit.ByNameAsync("nobody-here");
        await vKit.ByNameAsync("tara");

        Assert.True((await vKit.CloneAsync(new VoiceCloneRequest { SubjectReference = "nobody-here" })).Blocked, "no character has this name");
        Assert.True((await vKit.CloneAsync(new VoiceCloneRequest { SubjectReference = "tara" })).Blocked, "a name is not a person");
        Assert.Equal(2L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"VoiceConsentEvidence\" WHERE \"ConsentGranted\" = 1"));
    }

    [Fact(DisplayName = "REQ-FN-032 for a character at Not chosen yet no consent is recorded and no clone is made")]
    public async Task NotChosenYetIsRefused()
    {
        await using var vKit = await Kit.StartAsync();
        var vRavi = await vKit.CharacterAsync("Ravi", CharacterAge.NotChosen);
        await vKit.ByNameAsync("ravi");

        var vConsent = await vKit.ConsentAsync(vRavi, RecordingA);
        var vClone = await vKit.CloneAsync(vRavi, RecordingA);

        Assert.True((await vKit.CloneAsync(new VoiceCloneRequest { SubjectReference = "ravi" })).Blocked);
        Assert.False(vConsent.Recorded);
        Assert.True(vClone.Blocked);
        Assert.Contains("Adult or Under 18", vClone.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-032 for a character under 18 only the parent's words count, and for an adult only the person's")]
    public async Task UnderEighteenNeedsTheParent()
    {
        await using var vKit = await Kit.StartAsync();
        var vChild = await vKit.CharacterAsync("Chintu", CharacterAge.Under18);
        var vAdult = await vKit.CharacterAsync("Tara", CharacterAge.Adult);

        Assert.False((await vKit.ConsentAsync(vChild, RecordingA, aParent: false)).Recorded, "the person's words for a child");
        Assert.True((await vKit.CloneAsync(vChild, RecordingA)).Blocked);
        Assert.False((await vKit.ConsentAsync(vAdult, RecordingA, aParent: true)).Recorded, "the parent's words for an adult");

        Assert.True((await vKit.ConsentAsync(vChild, RecordingA, aParent: true)).Recorded);
        Assert.False((await vKit.CloneAsync(vChild, RecordingA)).Blocked);
        Assert.Equal(1L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"VoiceConsentEvidence\" WHERE \"EvidenceType\" LIKE 'parent or guardian agreed%'"));
    }

    [Fact(DisplayName = "REQ-FN-032 recording A taken back on the card, then a consent for recording B with the same file name: A stays refused, B is allowed, and no film uses A")]
    public async Task AnotherRecordingDoesNotBringTheFirstOneBack()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        var vCard = vKit.Service<CharacterVoiceConsentService>();
        await vCard.GiveAsync(vTara.CharacterId, vTara.VoiceSampleAssetId!.Value, UserId);
        await vKit.ConsentAsync(vTara, RecordingA);
        Assert.False((await vKit.CloneAsync(vTara, RecordingA)).Blocked);
        Assert.Null(await vKit.FilmRefusalAsync(vTara));

        await Task.Delay(15);
        await vCard.WithdrawAsync(vTara.CharacterId, vTara.VoiceSampleAssetId!.Value, UserId);
        await vKit.ByNameAsync("tara");
        await vKit.ConsentAsync(vTara, RecordingB);

        Assert.True((await vKit.CloneAsync(vTara, RecordingA)).Blocked, "A was taken back");
        Assert.False((await vKit.CloneAsync(vTara, RecordingB)).Blocked, "B has its own consent");
        Assert.NotNull(await vKit.FilmRefusalAsync(vTara));
        Assert.Null((await vCard.GetAsync(vTara.CharacterId, UserId)).GivenUtc);
    }

    [Fact(DisplayName = "REQ-FN-032 a clone's consent taken back in Voice studio ends the character's older consent on the card too")]
    public async Task AWithdrawalInVoiceStudioEndsTheCardsConsent()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        await vKit.Service<CharacterVoiceConsentService>().GiveAsync(vTara.CharacterId, vTara.VoiceSampleAssetId!.Value, UserId);
        await vKit.ConsentAsync(vTara, RecordingA);
        Assert.Null(await vKit.FilmRefusalAsync(vTara));

        await vKit.ConsentAsync(vTara, RecordingA, aGranted: false);

        Assert.True((await vKit.CloneAsync(vTara, RecordingA)).Blocked);
        Assert.NotNull(await vKit.FilmRefusalAsync(vTara));
    }

    [Fact(DisplayName = "REQ-FN-032 someone who is not a character: the consent holds for that recording only, and never for a character")]
    public async Task SomeoneWhoIsNotACharacter()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        Assert.True((await vKit.CloneAsync(null, RecordingA)).Blocked, "no consent yet");

        Assert.True((await vKit.ConsentAsync(null, RecordingA)).Recorded);

        Assert.False((await vKit.CloneAsync(null, RecordingA)).Blocked);
        Assert.True((await vKit.CloneAsync(null, RecordingB)).Blocked, "another recording");
        Assert.True((await vKit.CloneAsync(vTara, RecordingA)).Blocked, "another person");
    }

    [Fact(DisplayName = "REQ-FN-032 a clone names whose voice it is and which recording: without either, with both kinds of person, or with a character of someone else, it is refused")]
    public async Task TheOwnerAndTheRecordingAreRequired()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        var vTheirs = await vKit.CharacterAsync("Mina", CharacterAge.Adult, "user-b");
        await vKit.ConsentAsync(vTara, RecordingA);
        await vKit.ConsentAsync(null, RecordingA);

        Assert.True((await vKit.CloneAsync(new VoiceCloneRequest { RecordingHash = RecordingA })).Blocked, "nobody named");
        Assert.True((await vKit.CloneAsync(new VoiceCloneRequest { CharacterId = vTara.CharacterId })).Blocked, "no recording named");
        Assert.True((await vKit.CloneAsync(new VoiceCloneRequest { CharacterId = vTara.CharacterId, RecordingHash = "tara.wav" })).Blocked, "a file name is no recording");
        Assert.True((await vKit.CloneAsync(new VoiceCloneRequest { CharacterId = vTara.CharacterId, NotACharacter = true, RecordingHash = RecordingA })).Blocked, "two kinds of person");
        Assert.False((await vKit.ConsentAsync(vTheirs, RecordingA)).Recorded, "someone else's character");
        Assert.True((await vKit.CloneAsync(vTheirs, RecordingA)).Blocked);
        Assert.False((await vKit.PostAsync<VoiceConsentResponse>("consent", new VoiceConsentRequest { SubjectReference = $"character:{vTara.CharacterId:D}#sound:{RecordingB}" })).Recorded, "written by hand");
        Assert.True((await vKit.CloneAsync(vTara, RecordingB)).Blocked);
    }

    [Fact(DisplayName = "REQ-FN-032 when the choice Adult or Under 18 changes, the consent for a clone no longer counts")]
    public async Task AChangedChoiceEndsTheClonesConsent()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        await vKit.ConsentAsync(vTara, RecordingA);
        Assert.False((await vKit.CloneAsync(vTara, RecordingA)).Blocked);

        (vTara.AgeChoice, vTara.AgeChosenUtc) = (CharacterAge.Under18, DateTime.UtcNow);
        await vKit.Service<ICharacterRepository>().UpdateAsync(vTara, UserId);

        Assert.True((await vKit.CloneAsync(vTara, RecordingA)).Blocked);
    }

    /// <summary>Third review of 31 Dec 2026: a reference written by hand on another path counted as consent from the character's card.</summary>
    [Fact(DisplayName = "REQ-UI-212 a consent for a character's recording counts only from its own card: a reserved reference written by hand is refused on both consent routes, and an older one gives nothing")]
    public async Task OnlyTheCardGivesTheCardsConsent()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        var vCard = $"character:{vTara.CharacterId:D}#voice:{vTara.VoiceSampleAssetId:D}";
        var vClone = $"character:{vTara.CharacterId:D}#sound:{RecordingA}";

        // As it could be written until today: a row of the clone's table under the card's reference, and one of the card's table under the clone's.
        await vKit.Service<IVoiceConsentRepository>().InsertAsync(new VoiceConsentEvidence { EvidenceId = Guid.NewGuid(), UserId = UserId, SubjectReference = vCard, EvidenceType = "by hand", ConsentGranted = true, CreatedUtc = DateTime.UtcNow });
        await vKit.Service<IConsentRepository>().InsertAsync(new ConsentEvidence { EvidenceId = Guid.NewGuid(), UserId = UserId, SubjectReference = vClone, Modality = ConsentModality.Voice, EvidenceType = "by hand", ConsentGranted = true, CreatedUtc = DateTime.UtcNow });
        Assert.Null((await vKit.Service<CharacterVoiceConsentService>().GetAsync(vTara.CharacterId, UserId)).GivenUtc);
        Assert.NotNull(await vKit.FilmRefusalAsync(vTara));
        Assert.True((await vKit.CloneAsync(vTara, RecordingA)).Blocked);

        foreach (var vReference in new[] { vCard, vClone, "  " + vCard.ToUpperInvariant(), "someone#sound:" + RecordingA })
        {
            Assert.False((await vKit.PostAsync<VoiceConsentResponse>("consent", new VoiceConsentRequest { SubjectReference = vReference })).Recorded, vReference);
            Assert.False((await vKit.GeneralConsentAsync(vReference)).Recorded, vReference);
        }

        Assert.NotNull(await vKit.FilmRefusalAsync(vTara));
        Assert.True((await vKit.CloneAsync(vTara, RecordingA)).Blocked);
        Assert.True((await vKit.GeneralConsentAsync("Tara")).Recorded, "a plain name is still kept");
    }

    [Fact(DisplayName = "REQ-UI-212 a withdrawal counts from both tables, also an older one under the card's reference in the clone's table")]
    public async Task AWithdrawalCountsFromBothTables()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara", CharacterAge.Adult);
        await vKit.Service<CharacterVoiceConsentService>().GiveAsync(vTara.CharacterId, vTara.VoiceSampleAssetId!.Value, UserId);
        Assert.Null(await vKit.FilmRefusalAsync(vTara));
        await Task.Delay(15);

        await vKit.Service<IVoiceConsentRepository>().InsertAsync(new VoiceConsentEvidence
        {
            EvidenceId = Guid.NewGuid(), UserId = UserId, SubjectReference = $"character:{vTara.CharacterId:D}#voice:{vTara.VoiceSampleAssetId:D}", EvidenceType = "withdrawn", ConsentGranted = false, CreatedUtc = DateTime.UtcNow,
        });

        Assert.NotNull(await vKit.FilmRefusalAsync(vTara));

        // And the other way round: a clone's consent, taken back in the card's table.
        Assert.True((await vKit.PostAsync<VoiceConsentResponse>("consent", new VoiceConsentRequest { CharacterId = vTara.CharacterId, RecordingHash = RecordingA, ConsentGranted = true })).Recorded);
        Assert.False((await vKit.CloneAsync(vTara, RecordingA)).Blocked);
        await Task.Delay(15);
        await vKit.Service<IConsentRepository>().InsertAsync(new ConsentEvidence
        {
            EvidenceId = Guid.NewGuid(), UserId = UserId, SubjectReference = $"character:{vTara.CharacterId:D}#sound:{RecordingA}", Modality = ConsentModality.Voice, EvidenceType = "withdrawn", ConsentGranted = false, CreatedUtc = DateTime.UtcNow,
        });

        Assert.True((await vKit.CloneAsync(vTara, RecordingA)).Blocked);
    }

    /// <summary>The engine, its routes and made-up characters.</summary>
    private sealed class Kit : IAsyncDisposable
    {
        private Kit(DesktopEngine aEngine) => Engine = aEngine;

        public DesktopEngine Engine { get; }

        /// <summary>The engine with both disposable recordings kept, as the page keeps one before it asks for a clone.</summary>
        public static async Task<Kit> StartAsync()
        {
            var vKit = new Kit(await DesktopEngine.StartAsync());
            foreach (var vSound in new[] { "recording A", "recording B" })
            {
                Assert.Equal(HashOf(vSound), (await vKit.PostAsync<VoiceSampleKept>("samples", new VoiceSampleUpload { Content = System.Text.Encoding.UTF8.GetBytes(vSound) })).RecordingHash);
            }

            return vKit;
        }

        public T Service<T>()
            where T : notnull => Engine.Host.Services.GetRequiredService<T>();

        public async Task<Character> CharacterAsync(string aName, CharacterAge aAge, string aUser = UserId)
        {
            var vVoice = Guid.NewGuid();
            var vPath = Path.Combine(Engine.Folder, vVoice.ToString("N") + ".wav");
            await File.WriteAllBytesAsync(vPath, [1, 2, 3]);
            await Service<IAssetRepository>().InsertAsync(new GeneratedAsset
            {
                AssetId = vVoice, JobId = Guid.NewGuid(), UserId = aUser, Kind = "audio", StoragePath = vPath, ParamsJson = "{}", ModelId = CharacterVoiceOrigin.RecordingModelId, CreatedUtc = DateTime.UtcNow,
            });
            var vCharacter = new Character
            {
                CharacterId = Guid.NewGuid(), UserId = aUser, Name = aName, Description = "a made-up person", Realism = CharacterRealism.Stylized, AgeChoice = aAge,
                ReferenceAssetsJson = "[]", VoiceSampleAssetId = vVoice, VoiceSampleSeconds = 3, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            };
            await Service<ICharacterRepository>().InsertAsync(vCharacter);
            return vCharacter;
        }

        /// <summary>A consent as Voice studio recorded it until today: under the recording's file name only.</summary>
        public Task<VoiceConsentResponse> ByNameAsync(string aName)
            => PostAsync<VoiceConsentResponse>("consent", new VoiceConsentRequest { SubjectReference = aName, EvidenceType = "recorded-consent", ConsentGranted = true });

        /// <summary>A consent as Voice studio records it now; a null character is someone who is not one.</summary>
        public Task<VoiceConsentResponse> ConsentAsync(Character? aPerson, string aRecording, bool aParent = false, bool aGranted = true)
            => PostAsync<VoiceConsentResponse>("consent", new VoiceConsentRequest
            {
                CharacterId = aPerson?.CharacterId, NotACharacter = aPerson is null, RecordingHash = aRecording, ParentAgreed = aParent, ConsentGranted = aGranted,
            });

        public Task<VoiceCloneResponse> CloneAsync(Character? aPerson, string aRecording)
            => CloneAsync(new VoiceCloneRequest { CharacterId = aPerson?.CharacterId, NotACharacter = aPerson is null, RecordingHash = aRecording });

        public Task<VoiceCloneResponse> CloneAsync(VoiceCloneRequest aRequest)
        {
            (aRequest.VoiceName, aRequest.IsRealPerson) = ("tara", true);
            aRequest.SampleReference ??= VoiceSampleStore.Mark + aRequest.RecordingHash;
            return PostAsync<VoiceCloneResponse>("clone", aRequest);
        }

        /// <summary>The app's general consent route, for a voice.</summary>
        public async Task<ConsentRecordResponse> GeneralConsentAsync(string aReference)
        {
            using var vClient = Engine.Client(Engine.SignIn(UserRole.Creator, UserId));
            var vAnswer = await vClient.PostAsJsonAsync("/api/v1/consent", new ConsentRecordRequest { SubjectReference = aReference, Modality = ConsentModality.Voice, EvidenceType = "by hand", ConsentGranted = true });
            return (await vAnswer.Content.ReadFromJsonAsync<ConsentRecordResponse>())!;
        }

        public async Task<T> PostAsync<T>(string aRoute, object aBody)
        {
            await Task.Delay(15);
            using var vClient = Engine.Client(Engine.SignIn(UserRole.Creator, UserId));
            var vAnswer = await vClient.PostAsJsonAsync("/api/v1/voice/" + aRoute, aBody);
            return (await vAnswer.Content.ReadFromJsonAsync<T>())!;
        }

        public Task<string?> FilmRefusalAsync(Character aPerson) => Service<TechieRagSafety>().RefusalAsync(
            new TechieRagAsk(UserId, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Picture 1 says: \"Namaste\"") { SpeakerCharacters = [aPerson.CharacterId] }, CancellationToken.None);

        public ValueTask DisposeAsync() => Engine.DisposeAsync();
    }
}
