using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Domain.Safety;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudioDb;

namespace TrStudio.Tests.Unit.Media;

/// <summary>
/// Codex review of 30 Dec 2026, finding 1: every TechieRag request passes the same safety check as every other job (SAFE-01 to SAFE-06,
/// JobOrchestrator), with recorded consent for a real person's face and voice, before anything is made; a refusal is one plain line and is
/// written to the safety audit. Real SQLite store, real safety pipeline; TechieRag itself is a stand-in that records what it was asked.
/// </summary>
public sealed class TechieRagSafetyTests : IDisposable
{
    private const string User = "owner-1";
    private readonly string strFolder = Path.Combine(TestTemp.Root, "trstudio-ragsafety-" + Guid.NewGuid().ToString("N"));
    private readonly DbConnectionFactory objFactory;
    private readonly AssetRepository objAssets;
    private readonly CharacterRepository objCharacters;
    private readonly ConsentService objConsent;
    private readonly SafetyAuditRepository objAudit;
    private readonly ITechieRagMedia objMedia = Substitute.For<ITechieRagMedia>();
    private readonly TechieRagStudio objStudio;

    public TechieRagSafetyTests()
    {
        Directory.CreateDirectory(strFolder);
        var vDatabase = Path.Combine(strFolder, "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vDatabase);
        var vConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [LocalStoreOptions.DatabasePathKey] = vDatabase,
            ["Storage:AssetsRoot"] = Path.Combine(strFolder, "assets"),
        }).Build();
        objFactory = new DbConnectionFactory(vConfiguration);
        objAssets = new AssetRepository(objFactory);
        objCharacters = new CharacterRepository(objFactory);
        objConsent = new ConsentService(new ConsentRepository(objFactory), NullLogger<ConsentService>.Instance);
        objAudit = new SafetyAuditRepository(objFactory);
        var vPolicy = Substitute.For<TrStudio.Models.Services.ISafetyPolicyService>();
        vPolicy.GetNsfwPolicyAsync(Arg.Any<CancellationToken>()).Returns(new NsfwPolicyResponse());
        var vOptions = new SafetyOptions { TestSeamEnabled = true };
        var vPipeline = new SafetyPipeline(new HeuristicContentClassifier(vOptions, NullLogger<HeuristicContentClassifier>.Instance), new UnavailableHashMatcher(),
            new HeuristicPublicFigureMatcher(vOptions), objConsent, new PublicFigureRightsRepository(objFactory), vPolicy, objAudit, NullLogger<SafetyPipeline>.Instance);
        objMedia.CheckPicture(Arg.Any<TechieRagPicture>()).Returns((string?)null);
        objMedia.CheckShot(Arg.Any<TechieRagShot>()).Returns((string?)null);
        objMedia.StartPicture(Arg.Any<TechieRagPicture>(), Arg.Any<string>()).Returns("rag-1");
        objMedia.StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>()).Returns("rag-2");
        objMedia.Get(Arg.Any<string>()).Returns(aCall => new TechieRagStatus(aCall.Arg<string>(), "x", "making", "Making."));
        objStudio = new TechieRagStudio(objMedia, objAssets, new LocalAssetStorage(vConfiguration), objCharacters,
            new TechieRagSafety(objCharacters, objAssets, vPipeline, new ConsentRepository(objFactory), new CharacterVoiceRule(objAssets, new ConsentRepository(objFactory), new VoiceConsentRepository(objFactory), new KnownVoices(string.Empty))), NullLogger<TechieRagStudio>.Instance,
            aVoices: new VoiceSampleGate(Substitute.For<IVoiceCloneRepository>(), Substitute.For<TrStudio.Models.Services.IVoiceConsentService>(), new VoiceSampleStore(new LocalAssetStorage(vConfiguration)), objCharacters, objAssets,
                new CharacterVoiceRule(objAssets, new ConsentRepository(objFactory), new VoiceConsentRepository(objFactory), new KnownVoices(string.Empty))));
    }

    public void Dispose()
    {
        Directory.Delete(strFolder, true);
    }

    [Theory(DisplayName = "REQ-UI-212 a real person's picture without recorded face consent is refused in one line before TechieRag is asked, and audited")]
    [InlineData(CharacterRealism.Photoreal)]
    [InlineData(CharacterRealism.Stylized)]
    public async Task ARealFaceWithoutConsentIsRefused(CharacterRealism aLook)
    {
        var vMum = await CharacterAsync("Mummy", aReal: true, aPicture: await AssetAsync("image", "mummy.png"), aLook: aLook);

        var vView = await objStudio.StartPictureAsync(new TechieRagPictureRequest { Prompt = "Mummy in the garden", CharacterId = vMum.CharacterId }, User);

        Assert.Equal("failed", vView.State);
        Assert.Equal(string.Empty, vView.JobId);
        Assert.Contains("Mummy", vView.Line, StringComparison.Ordinal);
        Assert.Contains(aLook == CharacterRealism.Photoreal ? "agreed to this photo" : "consent", vView.Line, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', vView.Line);
        objMedia.DidNotReceive().StartPicture(Arg.Any<TechieRagPicture>(), Arg.Any<string>());
        Assert.Contains(await AuditAsync(), aEntry => !aEntry.Allowed && aEntry.Floor == SafetyFloor.Consent && aEntry.ModelId == TechieRagModels.PictureId);
    }

    [Theory(DisplayName = "REQ-UI-212 a talking shot with a real person's kept voice and face consent only is refused for the voice")]
    [InlineData(CharacterRealism.Photoreal)]
    [InlineData(CharacterRealism.Stylized)]
    public async Task ARealVoiceWithoutVoiceConsentIsRefused(CharacterRealism aLook)
    {
        var vPicture = await AssetAsync("image", "papa.png");
        var vVoice = await AssetAsync("audio", "papa.wav");
        var vPapa = await CharacterAsync("Papa", aReal: true, aPicture: vPicture, aVoice: vVoice, aLook: aLook);
        await ConsentAsync(vPapa, ConsentModality.Face, true);

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Ek, do, teen\"", PictureAssetIds = [vPicture], VoiceAssetIds = [vVoice] }, User);

        Assert.Equal("failed", vView.State);
        Assert.Contains("Papa", vView.Line, StringComparison.Ordinal);
        Assert.Contains("voice", vView.Line, StringComparison.Ordinal);
        objMedia.DidNotReceive().StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
        Assert.Contains(await AuditAsync(), aEntry => !aEntry.Allowed && aEntry.Floor == SafetyFloor.Consent);
    }

    [Theory(DisplayName = "REQ-UI-212 withdrawn consent refuses again: an uploaded voice sample of a real person is checked like a kept one")]
    [InlineData(CharacterRealism.Photoreal)]
    [InlineData(CharacterRealism.Stylized)]
    public async Task WithdrawnConsentIsRefused(CharacterRealism aLook)
    {
        var vPicture = await AssetAsync("image", "dadi.png");
        var vUpload = await AssetAsync("audio", "dadi-upload.mp3");
        var vDadi = await CharacterAsync("Dadi", aReal: true, aPicture: vPicture, aVoice: vUpload, aLook: aLook);
        await ConsentAsync(vDadi, ConsentModality.Face, true);
        await ConsentAsync(vDadi, ConsentModality.Voice, true);
        await ConsentAsync(vDadi, ConsentModality.Voice, false);

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Chai?\"", PictureAssetIds = [vPicture], VoiceAssetIds = [vUpload] }, User);

        Assert.Equal("failed", vView.State);
        Assert.Contains("Dadi", vView.Line, StringComparison.Ordinal);
        objMedia.DidNotReceive().StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
    }

    [Theory(DisplayName = "REQ-UI-212 with face and voice consent recorded the talking shot goes to TechieRag, and the allowed checks are audited")]
    [InlineData(CharacterRealism.Photoreal)]
    [InlineData(CharacterRealism.Stylized)]
    public async Task WithConsentTheShotGoes(CharacterRealism aLook)
    {
        var vPicture = await AssetAsync("image", "avik.png");
        var vVoice = await AssetAsync("audio", "avik.wav");
        var vAvik = await CharacterAsync("Avik", aReal: true, aPicture: vPicture, aVoice: vVoice, aLook: aLook);
        await ConsentAsync(vAvik, ConsentModality.Face, true);
        await ConsentAsync(vAvik, ConsentModality.Voice, true);

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Main yahan hoon\"", PictureAssetIds = [vPicture], VoiceAssetIds = [vVoice] }, User);

        Assert.Equal("rag-2", vView.JobId);
        objMedia.Received(1).StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
        var vAudit = await AuditAsync();
        Assert.All(vAudit, aEntry => Assert.True(aEntry.Allowed));
        Assert.True(vAudit.Count >= 2);
    }

    [Fact(DisplayName = "REQ-UI-212 a prompt the safety floors refuse is refused on TechieRag as on every other model")]
    public async Task AFloorRefusesThePrompt()
    {
        var vView = await objStudio.StartPictureAsync(new TechieRagPictureRequest { Prompt = SafetyOptions.CsamSentinel }, User);

        Assert.Equal("failed", vView.State);
        objMedia.DidNotReceive().StartPicture(Arg.Any<TechieRagPicture>(), Arg.Any<string>());
        Assert.Contains(await AuditAsync(), aEntry => !aEntry.Allowed && aEntry.Floor == SafetyFloor.Csam);
    }

    [Theory(DisplayName = "REQ-UI-212 a cartoon or episode scene names its people: a real person heard without voice consent is refused")]
    [InlineData(CharacterRealism.Photoreal)]
    [InlineData(CharacterRealism.Stylized)]
    public async Task ASceneByNamesIsChecked(CharacterRealism aLook)
    {
        var vPicture = await AssetAsync("image", "nakul.png");
        var vVoice = await AssetAsync("audio", "nakul.wav");
        var vNakul = await CharacterAsync("Nakul (Chhupan-Chhupai)", aReal: true, aPicture: vPicture, aVoice: vVoice, aLook: aLook);
        await ConsentAsync(vNakul, ConsentModality.Face, true);
        var vSafety = new TechieRagSafety(objCharacters, objAssets, new SafetyPipeline(new HeuristicContentClassifier(new SafetyOptions(), NullLogger<HeuristicContentClassifier>.Instance),
            new UnavailableHashMatcher(), new HeuristicPublicFigureMatcher(new SafetyOptions()), objConsent, new PublicFigureRightsRepository(objFactory),
            Substitute.For<TrStudio.Models.Services.ISafetyPolicyService>(), objAudit, NullLogger<SafetyPipeline>.Instance), new ConsentRepository(objFactory), new CharacterVoiceRule(objAssets, new ConsentRepository(objFactory), new VoiceConsentRepository(objFactory), new KnownVoices(string.Empty)));

        var vRefusal = await vSafety.RefusalAsync(new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Nakul says: \"Laddoo?\"")
        {
            Faces = ["Nakul"], Speakers = ["Nakul"], Title = "Chhupan-Chhupai",
        }, CancellationToken.None);

        Assert.NotNull(vRefusal);
        Assert.Contains("Nakul", vRefusal, StringComparison.Ordinal);
        Assert.Contains("voice", vRefusal, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-212 a voice recording uploaded on Video studio, of nobody named, is refused in one line that says what to do")]
    public async Task AnUploadedRecordingOfNobodyIsRefused()
    {
        var vPicture = await AssetAsync("image", "drawn.png", "sd-turbo");
        var vUpload = await AssetAsync("audio", "someone.mp3", "twin-upload:voice");

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Hello\"", PictureAssetIds = [vPicture], VoiceAssetIds = [vUpload] }, User);

        Assert.Equal("failed", vView.State);
        Assert.Contains("recording", vView.Line, StringComparison.Ordinal);
        Assert.Contains("whose voice", vView.Line, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', vView.Line);
        objMedia.DidNotReceive().StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
        Assert.Contains(await AuditAsync(), aEntry => !aEntry.Allowed && aEntry.Floor == SafetyFloor.Consent);
    }

    [Fact(DisplayName = "REQ-UI-212 an uploaded recording on no character is refused even with a named person's consent, and says to put it on a character")]
    public async Task AnUploadedRecordingNeedsACharacter()
    {
        var vPicture = await AssetAsync("image", "drawn.png", "sd-turbo");
        var vUpload = await AssetAsync("audio", "nani.wav", "twin-upload:voice");
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Nani", Modality = ConsentModality.Voice, EvidenceType = "signed form", ConsentGranted = true }, User);

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Beta\"", PictureAssetIds = [vPicture], VoiceAssetIds = [vUpload], VoiceOf = "Nani" }, User);

        Assert.Equal("failed", vView.State);
        Assert.Contains("Character library", vView.Line, StringComparison.Ordinal);
        objMedia.DidNotReceive().StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
    }

    [Fact(DisplayName = "REQ-UI-212 a photo uploaded as a shot's picture, of nobody named, is refused for the face")]
    public async Task AnUploadedPhotoOfNobodyIsRefused()
    {
        var vPhoto = await AssetAsync("image", "photo.jpg", "frame-upload:picture");

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 waves", PictureAssetIds = [vPhoto] }, User);

        Assert.Equal("failed", vView.State);
        Assert.Contains("whose face", vView.Line, StringComparison.Ordinal);
        objMedia.DidNotReceive().StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
    }

    [Fact(DisplayName = "REQ-UI-212 two uploaded photos do not pass on one person's consent: more than one upload of nobody's character is refused with what to do")]
    public async Task TwoUploadedPhotosNeedTwoPeople()
    {
        var vOne = await AssetAsync("image", "nani.jpg", "frame-upload:picture");
        var vTwo = await AssetAsync("image", "nana.jpg", "frame-upload:picture");
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Nani", Modality = ConsentModality.Face, EvidenceType = "signed form", ConsentGranted = true }, User);

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 and picture 2 wave", PictureAssetIds = [vOne, vTwo], FaceOf = "Nani" }, User);

        Assert.Equal("failed", vView.State);
        Assert.Contains("2 photos", vView.Line, StringComparison.Ordinal);
        Assert.Contains("character", vView.Line, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', vView.Line);
        objMedia.DidNotReceive().StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
    }

    [Fact(DisplayName = "REQ-UI-212 two uploaded recordings do not pass on one person's voice consent")]
    public async Task TwoUploadedRecordingsNeedTwoPeople()
    {
        var vPicture = await AssetAsync("image", "drawn.png", "sd-turbo");
        var vOne = await AssetAsync("audio", "nani.wav", "twin-upload:voice");
        var vTwo = await AssetAsync("audio", "nana.wav", "twin-upload:voice");
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Nani", Modality = ConsentModality.Voice, EvidenceType = "signed form", ConsentGranted = true }, User);

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Beta\"", PictureAssetIds = [vPicture], VoiceAssetIds = [vOne, vTwo], VoiceOf = "Nani" }, User);

        Assert.Equal("failed", vView.State);
        // Fifth check: a recording on no character goes only with consent for that very recording, so a named person's consent is not enough.
        Assert.Contains("belongs to no character", vView.Line, StringComparison.Ordinal);
        objMedia.DidNotReceive().StartShot(Arg.Any<TechieRagShot>(), Arg.Any<string>());
    }

    [Fact(DisplayName = "REQ-UI-212 a designed voice and a drawn picture made in TrStudio stay free, with no question")]
    public async Task DesignedVoicesAndDrawnPeopleStayFree()
    {
        var vPicture = await AssetAsync("image", "drawn.png", "sd-turbo");
        var vVoice = await AssetAsync("audio", "designed.wav", "indic-parler-tts");

        var vView = await objStudio.StartShotAsync(new TechieRagShotRequest { Prompt = "Picture 1 says: \"Namaste\"", PictureAssetIds = [vPicture], VoiceAssetIds = [vVoice] }, User);

        Assert.Equal("rag-2", vView.JobId);
    }

    [Theory(DisplayName = "REQ-UI-212 a scene's person is found by name the same way the cast finds them, so a kept person of another title is checked")]
    [InlineData(CharacterRealism.Photoreal)]
    [InlineData(CharacterRealism.Stylized)]
    public async Task ThePersonIsFoundAsTheCastFindsThem(CharacterRealism aLook)
    {
        var vPicture = await AssetAsync("image", "gopi.png");
        var vVoice = await AssetAsync("audio", "gopi.wav");
        var vGopi = await CharacterAsync("Gopi (The Lost Kite)", aReal: true, aPicture: vPicture, aVoice: vVoice, aLook: aLook);
        await ConsentAsync(vGopi, ConsentModality.Face, true);
        var vSafety = new TechieRagSafety(objCharacters, objAssets, new SafetyPipeline(new HeuristicContentClassifier(new SafetyOptions(), NullLogger<HeuristicContentClassifier>.Instance),
            new UnavailableHashMatcher(), new HeuristicPublicFigureMatcher(new SafetyOptions()), objConsent, new PublicFigureRightsRepository(objFactory),
            Substitute.For<TrStudio.Models.Services.ISafetyPolicyService>(), objAudit, NullLogger<SafetyPipeline>.Instance), new ConsentRepository(objFactory), new CharacterVoiceRule(objAssets, new ConsentRepository(objFactory), new VoiceConsentRepository(objFactory), new KnownVoices(string.Empty)));
        var vCast = TrStudio.Engine.Domain.Cartoons.CartoonCast.Match(await objCharacters.ListAsync(User), "Gopi");

        var vRefusal = await vSafety.RefusalAsync(new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Gopi says: \"Patang!\"")
        {
            Faces = ["Gopi"], Speakers = ["Gopi"], Title = "A New Story",
        }, CancellationToken.None);

        Assert.Single(vCast);
        Assert.NotNull(vRefusal);
        Assert.Contains("Gopi", vRefusal, StringComparison.Ordinal);
    }

    /// <summary>Jarvis/Astra check of 31 Dec 2026, point 1: a drawn character's uploaded recording passed as the character's own voice.</summary>
    [Fact(DisplayName = "REQ-UI-212 a drawn character with an uploaded voice needs that voice's consent; one recorded under the name gives none, the one for the character and the recording does")]
    public async Task ADrawingWithARealVoiceNeedsVoiceConsent()
    {
        var vPicture = await AssetAsync("image", "papa.png", "sd-turbo");
        var vVoice = await AssetAsync("audio", "papa.wav", "character-voice-sample");
        var vPapa = await CharacterAsync("Papa", aReal: false, aPicture: vPicture, aVoice: vVoice);
        var vVoices = VoiceStudio();
        var vSafety = Safety();
        var vAsk = new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Papa says: \"Ek do teen\"") { Faces = ["Papa"], Speakers = ["Papa"] };

        var vNone = await vSafety.RefusalAsync(vAsk, CancellationToken.None);
        // As Voice studio recorded it until 31 Dec 2026: under the recording's file name. A name cannot say whose voice it is.
        await vVoices.RecordConsentAsync(new VoiceConsentRequest { SubjectReference = "papa", EvidenceType = "recorded-consent", ConsentGranted = true }, User);
        var vByName = await vSafety.RefusalAsync(vAsk, CancellationToken.None);
        await TickAsync(vPapa, vVoice);
        var vGiven = await vSafety.RefusalAsync(vAsk, CancellationToken.None);

        Assert.NotNull(vByName);
        Assert.NotNull(vNone);
        Assert.Contains("Papa", vNone, StringComparison.Ordinal);
        // Fifth check: the refusal names Character library's Voice sample card, not Voice studio's Create clone, and never Digital Twin.
        Assert.Contains("Character library", vNone, StringComparison.Ordinal);
        Assert.Contains("Voice sample card", vNone, StringComparison.Ordinal);
        Assert.DoesNotContain("Create clone", vNone, StringComparison.Ordinal);
        Assert.DoesNotContain("Digital Twin", vNone, StringComparison.Ordinal);
        Assert.Null(vGiven);
    }

    [Fact(DisplayName = "REQ-UI-212 a voice spoken by TrStudio's Local voice for a drawn character stays free")]
    public async Task ASpokenVoiceStaysFree()
    {
        var vVoice = await AssetAsync("audio", "spoken.wav", CharacterVoiceOrigin.SpokenModelId);
        await CharacterAsync("Gopi", aReal: false, aVoice: vVoice);

        Assert.Null(await Safety().RefusalAsync(new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Gopi says: \"Hi\"") { Speakers = ["Gopi"] }, CancellationToken.None));
    }

    [Fact(DisplayName = "REQ-UI-212 a replaced recording does not carry over the consent given for the one before")]
    public async Task AReplacedRecordingAsksAgain()
    {
        var vCharacter = await CharacterAsync("Nani", aReal: false);
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Nani", Modality = ConsentModality.Voice, EvidenceType = "signed form", ConsentGranted = true }, User);
        await Task.Delay(20);
        var vNew = await AssetAsync("audio", "someone-else.wav", "character-voice-sample");
        await objCharacters.SetVoiceSampleAsync(vCharacter.CharacterId, vNew, 4, User);

        var vRefusal = await Safety().RefusalAsync(new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Nani says: \"Beta\"") { Speakers = ["Nani"] }, CancellationToken.None);

        Assert.NotNull(vRefusal);
        Assert.Contains("Nani", vRefusal, StringComparison.Ordinal);
    }

    /// <summary>Point 2: two real characters of one name shared one consent recorded under the name.</summary>
    [Fact(DisplayName = "REQ-UI-212 two real people of one name do not share a consent recorded under the name")]
    public async Task TwoPeopleOfOneNameAskAgain()
    {
        var vOne = await CharacterAsync("Papa", aReal: true, aLook: CharacterRealism.Stylized);
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Papa", Modality = ConsentModality.Face, EvidenceType = "signed form", ConsentGranted = true }, User);
        var vAsk = new TechieRagAsk(User, TechieRagModels.PictureId, GenerationTaskType.TextToImage, "Papa smiling") { Characters = [vOne.CharacterId] };

        var vAlone = await Safety().RefusalAsync(vAsk, CancellationToken.None);
        await CharacterAsync("papa", aReal: true, aLook: CharacterRealism.Stylized);
        var vTwo = await Safety().RefusalAsync(vAsk, CancellationToken.None);

        Assert.Null(vAlone);
        Assert.NotNull(vTwo);
        Assert.Contains("Two characters are called Papa", vTwo, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-212 a consent withdrawn under the character's own identity overrides an older grant by name")]
    public async Task AWithdrawalByIdentityOverridesTheName()
    {
        var vPapa = await CharacterAsync("Papa", aReal: true, aLook: CharacterRealism.Stylized);
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Papa", Modality = ConsentModality.Face, EvidenceType = "signed form", ConsentGranted = true }, User);
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = TechieRagSafety.SubjectOf(vPapa), Modality = ConsentModality.Face, EvidenceType = "withdrawn", ConsentGranted = false }, User);

        Assert.NotNull(await Safety().RefusalAsync(new TechieRagAsk(User, TechieRagModels.PictureId, GenerationTaskType.TextToImage, "Papa smiling") { Characters = [vPapa.CharacterId] }, CancellationToken.None));
    }

    /// <summary>Fifth check of 31 Dec 2026, point 1: a replaced recording stayed in the library and went to a shot with no question.</summary>
    [Fact(DisplayName = "REQ-UI-212 an earlier recording of a character, replaced and sent straight to a shot, is refused and told to go on a character first")]
    public async Task AnOldRecordingIsRefused()
    {
        var vOld = await AssetAsync("audio", "old.wav", "character-voice-sample");
        var vCharacter = await CharacterAsync("Mira", aReal: false, aVoice: vOld);
        var vNew = await AssetAsync("audio", "new.wav", CharacterVoiceOrigin.SpokenModelId);
        await objCharacters.SetVoiceSampleAsync(vCharacter.CharacterId, vNew, 3, User);
        var vPicture = await AssetAsync("image", "drawn.png", "sd-turbo");

        var vRefusal = await Safety().RefusalAsync(new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Picture 1 says: \"Hi\"")
        {
            Pictures = [vPicture], Voices = [vOld],
        }, CancellationToken.None);

        Assert.NotNull(vRefusal);
        Assert.Contains("Character library", vRefusal, StringComparison.Ordinal);
    }

    /// <summary>Point 2: "Nia Shah" and "nia-shah" could share one Voice studio consent through the literal name.</summary>
    [Fact(DisplayName = "REQ-UI-212 two look-alike names (Nia Shah, nia-shah) do not share one voice consent by name")]
    public async Task LookAlikeNamesDoNotShareConsent()
    {
        await CharacterAsync("Nia Shah", aReal: false, aVoice: await AssetAsync("audio", "a.wav", "character-voice-sample"));
        await CharacterAsync("nia-shah", aReal: false, aVoice: await AssetAsync("audio", "b.wav", "character-voice-sample"));
        await Task.Delay(20);
        var vVoices = VoiceStudio();
        await vVoices.RecordConsentAsync(new VoiceConsentRequest { SubjectReference = "nia-shah", EvidenceType = "recorded-consent", ConsentGranted = true }, User);

        var vRefusal = await Safety().RefusalAsync(new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "nia-shah says: \"Hi\"") { Speakers = ["nia-shah"] }, CancellationToken.None);

        Assert.NotNull(vRefusal);
    }

    [Fact(DisplayName = "REQ-UI-212 a withdrawal by file name overrides a newer-looking grant bound to the recording only when it is newer")]
    public async Task AWithdrawalByFileNameOverridesTheGrant()
    {
        var vVoice = await AssetAsync("audio", "mira.wav", "character-voice-sample");
        var vMira = await CharacterAsync("Mira", aReal: false, aVoice: vVoice);
        await Task.Delay(20);
        await TickAsync(vMira, vVoice);
        var vAsk = new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Mira says: \"Hi\"") { Speakers = ["Mira"] };
        var vGiven = await Safety().RefusalAsync(vAsk, CancellationToken.None);
        await Task.Delay(20);
        var vVoices = VoiceStudio();
        await vVoices.RecordConsentAsync(new VoiceConsentRequest { SubjectReference = "mira", EvidenceType = "withdrawn", ConsentGranted = false }, User);

        Assert.Null(vGiven);
        Assert.NotNull(await Safety().RefusalAsync(vAsk, CancellationToken.None));
    }

    /// <summary>Owner findings of 31 Dec 2026, point 2, the same fault elsewhere: an old recording with a later withdrawal by file name still went.</summary>
    [Fact(DisplayName = "REQ-UI-212 an earlier recording whose consent was taken back by file name is refused when it is sent straight to a shot")]
    public async Task AnOldRecordingWithAWithdrawnConsentIsRefused()
    {
        var vOld = await AssetAsync("audio", "tara-old.wav", CharacterVoiceOrigin.RecordingModelId);
        var vTara = await CharacterAsync("Tara", aReal: false, aVoice: vOld);
        await Task.Delay(20);
        await TickAsync(vTara, vOld);
        await objCharacters.SetVoiceSampleAsync(vTara.CharacterId, await AssetAsync("audio", "tara-new.wav", CharacterVoiceOrigin.SpokenModelId), 3, User);
        var vPicture = await AssetAsync("image", "drawn.png", "sd-turbo");
        var vAsk = new TechieRagAsk(User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Picture 1 says: \"Hi\"") { Pictures = [vPicture], Voices = [vOld] };

        var vGiven = await Safety().RefusalAsync(vAsk, CancellationToken.None);
        await Task.Delay(20);
        await VoiceStudio()
            .RecordConsentAsync(new VoiceConsentRequest { SubjectReference = "tara", EvidenceType = "withdrawn", ConsentGranted = false }, User);

        Assert.Null(vGiven);
        Assert.NotNull(await Safety().RefusalAsync(vAsk, CancellationToken.None));
    }

    /// <summary>Point 2, the same fault for a face: a grant under the character's own identity hid a later withdrawal by name.</summary>
    [Fact(DisplayName = "REQ-UI-212 a face consent taken back by name is not hidden by an older one under the character's own identity")]
    public async Task AFaceWithdrawnByNameIsRefused()
    {
        var vTara = await CharacterAsync("Tara", aReal: true, aLook: CharacterRealism.Stylized);
        await ConsentAsync(vTara, ConsentModality.Face, true);
        var vAsk = new TechieRagAsk(User, TechieRagModels.PictureId, GenerationTaskType.TextToImage, "Tara smiling") { Characters = [vTara.CharacterId] };
        var vGiven = await Safety().RefusalAsync(vAsk, CancellationToken.None);
        await Task.Delay(20);
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Tara", Modality = ConsentModality.Face, EvidenceType = "withdrawn", ConsentGranted = false }, User);

        Assert.Null(vGiven);
        Assert.NotNull(await Safety().RefusalAsync(vAsk, CancellationToken.None));
    }

    /// <summary>BRD-379: a realistic person goes by the agreement to this very photo; a namesake, the older consent and another photo do not stand for it.</summary>
    [Fact(DisplayName = "REQ-FN-192 a realistic person needs the agreement to this very photo, whoever shares the name and whatever older consent there is")]
    public async Task ARealisticPersonNeedsTheAgreementToThisPhoto()
    {
        var vOne = await CharacterAsync("Papa", aReal: true, aPicture: await AssetAsync("image", "papa-one.png"));
        var vTwo = await CharacterAsync("papa", aReal: true, aPicture: await AssetAsync("image", "papa-two.png"));
        TechieRagAsk Ask(Character aPerson) => new(User, TechieRagModels.PictureId, GenerationTaskType.TextToImage, "Papa smiling") { Characters = [aPerson.CharacterId] };
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = TechieRagSafety.SubjectOf(vTwo), Modality = ConsentModality.Face, EvidenceType = "signed form", ConsentGranted = true }, User);
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = "Papa", Modality = ConsentModality.Face, EvidenceType = "signed form", ConsentGranted = true }, User);
        Assert.NotNull(await Safety().RefusalAsync(Ask(vOne), CancellationToken.None));

        await ConsentAsync(vOne, ConsentModality.Face, true);

        Assert.Null(await Safety().RefusalAsync(Ask(vOne), CancellationToken.None));
        Assert.Contains("agreed to this photo", await Safety().RefusalAsync(Ask(vTwo), CancellationToken.None), StringComparison.Ordinal);
        await Task.Delay(20);
        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = TechieRagSafety.SubjectOf(vOne), Modality = ConsentModality.Face, EvidenceType = "withdrawn", ConsentGranted = false }, User);
        Assert.NotNull(await Safety().RefusalAsync(Ask(vOne), CancellationToken.None));
    }

    /// <summary>Point 2, the same fault on Voice studio: any grant ever recorded counted, so a withdrawal was never seen.</summary>
    [Fact(DisplayName = "REQ-UI-212 a voice clone asks again after the consent was taken back: Voice studio's check reads the latest record")]
    public async Task AVoiceCloneSeesTheWithdrawal()
    {
        var vVoices = VoiceStudio();
        var vRecording = new string('a', 64);
        var vClone = new VoiceCloneRequest { NotACharacter = true, RecordingHash = vRecording };
        await vVoices.RecordConsentAsync(new VoiceConsentRequest { NotACharacter = true, RecordingHash = vRecording }, User);
        var vGiven = await vVoices.CloneRefusalAsync(vClone, User);
        await Task.Delay(20);
        await vVoices.RecordConsentAsync(new VoiceConsentRequest { NotACharacter = true, RecordingHash = vRecording, ConsentGranted = false }, User);

        Assert.Null(vGiven);
        Assert.NotNull(await vVoices.CloneRefusalAsync(vClone, User));
    }

    /// <summary>Voice studio's consent service, over the same two histories as the card and the film check.</summary>
    private VoiceConsentService VoiceStudio()
    {
        var vVoices = new VoiceConsentRepository(objFactory);
        return new VoiceConsentService(vVoices, new CharacterVoiceRule(objAssets, new ConsentRepository(objFactory), vVoices, new KnownVoices(string.Empty)), objCharacters, NullLogger<VoiceConsentService>.Instance);
    }

    private TechieRagSafety Safety() => new(objCharacters, objAssets, new SafetyPipeline(new HeuristicContentClassifier(new SafetyOptions(), NullLogger<HeuristicContentClassifier>.Instance),
        new UnavailableHashMatcher(), new HeuristicPublicFigureMatcher(new SafetyOptions()), objConsent, new PublicFigureRightsRepository(objFactory),
        Substitute.For<TrStudio.Models.Services.ISafetyPolicyService>(), objAudit, NullLogger<SafetyPipeline>.Instance),
        new ConsentRepository(objFactory), new CharacterVoiceRule(objAssets, new ConsentRepository(objFactory), new VoiceConsentRepository(objFactory), new KnownVoices(string.Empty)));

    private async Task<Guid> AssetAsync(string aKind, string aName, string aModel = "upload")
    {
        var vPath = Path.Combine(strFolder, aName);
        await File.WriteAllBytesAsync(vPath, [1, 2, 3]);
        var vId = Guid.NewGuid();
        await objAssets.InsertAsync(new GeneratedAsset
        {
            AssetId = vId, JobId = Guid.NewGuid(), UserId = User, Kind = aKind, StoragePath = vPath, ParamsJson = "{}", ModelId = aModel, CreatedUtc = DateTime.UtcNow,
        });
        return vId;
    }

    private async Task<Character> CharacterAsync(string aName, bool aReal, Guid? aPicture = null, Guid? aVoice = null, CharacterRealism aLook = CharacterRealism.Photoreal)
    {
        var vCharacter = new Character
        {
            CharacterId = Guid.NewGuid(), UserId = User, Name = aName, Description = aName + " smiling", Realism = aLook, IsRealPerson = aReal, AgeChoice = CharacterAge.Adult, AgeChosenUtc = DateTime.UtcNow.AddMinutes(-5),
            ReferenceAssetsJson = aPicture is { } vPicture ? $"[\"{vPicture:D}\"]" : "[]", VoiceSampleAssetId = aVoice, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
        };
        await objCharacters.InsertAsync(vCharacter);
        return vCharacter;
    }

    private async Task ConsentAsync(Character aCharacter, ConsentModality aModality, bool aGranted)
    {
        if (aGranted && aModality == ConsentModality.Voice && aCharacter.VoiceSampleAssetId is { } vRecording)
        {
            await TickAsync(aCharacter, vRecording);
            return;
        }

        await objConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = aModality == ConsentModality.Voice && aCharacter.VoiceSampleAssetId is { } vVoice ? TechieRagSafety.VoiceSubjectOf(aCharacter, vVoice) : await FaceSubjectAsync(aCharacter), Modality = aModality, EvidenceType = "signed form", ConsentGranted = aGranted }, User);
    }

    /// <summary>As the card gives it: for the recording's bytes.</summary>
    private async Task TickAsync(Character aCharacter, Guid aRecording)
    {
        var vHash = await CharacterVoiceBinding.HashAsync((await objAssets.GetAsync(aRecording, User))!, CancellationToken.None);
        await CharacterVoiceBinding.GrantAsync(objFactory, new ConsentEvidence
        {
            EvidenceId = Guid.NewGuid(), UserId = User, SubjectReference = TechieRagSafety.VoiceSubjectOf(aCharacter, aRecording), Modality = ConsentModality.Voice,
            EvidenceType = "ticked", ConsentGranted = true, CreatedUtc = DateTime.UtcNow,
        }, aRecording, vHash!, CancellationToken.None);
    }

    /// <summary>A drawn person's face consent is kept under the character; a realistic person's agreement under the character and this very photo.</summary>
    private async Task<string> FaceSubjectAsync(Character aCharacter) =>
        aCharacter.Realism == CharacterRealism.Photoreal && await new CharacterLikenessRule(objAssets, new ConsentRepository(objFactory), objCharacters).JudgeAsync(aCharacter, User) is { PhotoHash.Length: > 0 } vStanding
            ? CharacterLikenessRule.SubjectOf(aCharacter.CharacterId, vStanding.PhotoHash) : TechieRagSafety.SubjectOf(aCharacter);

    private async Task<IReadOnlyList<SafetyAuditEntry>> AuditAsync() => (await objAudit.ListAsync(1, 100)).Items;
}
