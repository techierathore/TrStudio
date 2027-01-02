using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// Characters saved before the bytes of a recording were noted with its consent (REQ-FN-194; second check of 1 Jan 2027): the sample is tied to the
/// consent on file once, by itself, when its bytes were checked from outside; any other recording gets nothing. Invented people, disposable files, the real in-process engine.
/// </summary>
public sealed class CharacterVoiceBindingTests
{
    private const string UserId = "user-a";
    private static readonly byte[] Sound = [1, 2, 3, 4];
    private static readonly byte[] Another = [9, 9, 9];

    [Fact(DisplayName = "REQ-FN-194 a character saved before today keeps its consent without the owner doing anything, and a recording put in its place does not get it")]
    public async Task AnOldConsentIsTiedToItsRecordingOnce()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: Listed);
        var vTara = await OldCharacterAsync(vEngine, "Tara");
        var vRecords = vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\"");

        var vStands = await GivenAsync(vEngine, vTara);
        Assert.True((vStands - vTara.GivenUtc)?.Duration() < TimeSpan.FromMilliseconds(2), $"the day of the old consent stays, and is {vStands}");
        Assert.Equal(HashOf(Sound), await NotedAsync(vEngine, vTara));
        Assert.Contains("a note from before", (await AssetAsync(vEngine, vTara))!.ProvenanceJson, StringComparison.Ordinal);
        Assert.Null(await RefusalAsync(vEngine, vTara));

        await File.WriteAllBytesAsync(vTara.Path, Another);
        Assert.Null(await GivenAsync(vEngine, vTara));
        Assert.NotNull(await RefusalAsync(vEngine, vTara));
        Assert.Equal(HashOf(Sound), await NotedAsync(vEngine, vTara));

        await File.WriteAllBytesAsync(vTara.Path, Sound);
        Assert.NotNull(await GivenAsync(vEngine, vTara));
        Assert.Equal(vRecords, vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\""));
    }

    [Fact(DisplayName = "REQ-FN-194 one who still holds the record from before the tie cannot use it for another recording, and twenty first looks at once tie one recording")]
    public async Task TheTieIsMadeOnce()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: Listed);
        var vTara = await OldCharacterAsync(vEngine, "Tara");
        var vRule = vEngine.Host.Services.GetRequiredService<CharacterVoiceRule>();
        var vPerson = (await vEngine.Host.Services.GetRequiredService<ICharacterRepository>().GetAsync(vTara.Id, UserId))!;
        var vFromBefore = await AssetAsync(vEngine, vTara);

        var vLooks = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => vRule.JudgeAsync(UserId, vPerson, vFromBefore, CancellationToken.None))));
        Assert.All(vLooks, aLook => Assert.NotNull(aLook.GivenUtc));

        await File.WriteAllBytesAsync(vTara.Path, Another);
        Assert.Null((await vRule.JudgeAsync(UserId, vPerson, vFromBefore, CancellationToken.None)).GivenUtc);
        Assert.Equal(HashOf(Sound), await NotedAsync(vEngine, vTara));
    }

    [Theory(DisplayName = "REQ-FN-194 a consent that was taken back before or after the tie stays taken back, and one that is not in force is not tied")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWithdrawalStays(bool aBefore)
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: Listed);
        var vTara = await OldCharacterAsync(vEngine, "Tara");
        if (!aBefore)
        {
            Assert.NotNull(await GivenAsync(vEngine, vTara));
        }

        await vEngine.Host.Services.GetRequiredService<CharacterVoiceConsentService>().WithdrawAsync(vTara.Id, vTara.Recording, UserId);

        Assert.Null(await GivenAsync(vEngine, vTara));
        Assert.NotNull(await RefusalAsync(vEngine, vTara));
        if (aBefore)
        {
            // Its own first look, inside the withdrawal, may tie it; what counts is that nothing brings the consent back.
            Assert.Null(await GivenAsync(vEngine, vTara));
        }

        var vNobody = await OldCharacterAsync(vEngine, "Mira", aGranted: false);
        Assert.Null(await GivenAsync(vEngine, vNobody));
        Assert.Null(await NotedAsync(vEngine, vNobody));
    }

    [Fact(DisplayName = "REQ-FN-194 no consent is taken for a recording whose file is missing: nothing is recorded and the message says what to do; it can still be withdrawn, and none is in force meanwhile")]
    public async Task AMissingFileGetsNoConsent()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: Listed);
        var vService = vEngine.Host.Services.GetRequiredService<CharacterVoiceConsentService>();
        var vMira = await OldCharacterAsync(vEngine, "Mira", aGranted: null);
        var vTara = await OldCharacterAsync(vEngine, "Tara");
        File.Delete(vMira.Path);
        File.Delete(vTara.Path);

        var vRefused = await Assert.ThrowsAsync<ArgumentException>(() => vService.GiveAsync(vMira.Id, vMira.Recording, UserId));
        Assert.Contains("Add the recording again", vRefused.Message, StringComparison.Ordinal);
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\""));
        Assert.Null(await NotedAsync(vEngine, vMira));

        Assert.Null(await GivenAsync(vEngine, vTara));
        Assert.Null(await NotedAsync(vEngine, vTara));

        // Another file that turns up later is not the recording that was checked; that one itself counts again.
        await File.WriteAllBytesAsync(vTara.Path, Another);
        Assert.Null(await GivenAsync(vEngine, vTara));
        Assert.NotNull(await RefusalAsync(vEngine, vTara));
        await File.WriteAllBytesAsync(vTara.Path, Sound);
        Assert.NotNull(await GivenAsync(vEngine, vTara));
        await vService.WithdrawAsync(vTara.Id, vTara.Recording, UserId);
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"ConsentGranted\" = 0"));
    }

    [Fact(DisplayName = "REQ-FN-194 a recording that is replaced between its reading and its first tie does not speak: the bytes in hand must be the noted ones")]
    public async Task TheBytesInHandAreTheNotedOnes()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: aServices => aServices.AddStudioVoiceModule());
        var vTara = await OldCharacterAsync(vEngine, "Tara");
        var vServices = vEngine.Host.Services;
        var vConsents = Substitute.For<IConsentRepository>();
        vConsents.LatestAsync(default!, default!, default, default).ReturnsForAnyArgs(_ =>
        {
            // Like a file that was moved there: its own date is older than the consent, so only its bytes give it away.
            File.WriteAllBytes(vTara.Path, Another);
            File.SetLastWriteTimeUtc(vTara.Path, vTara.GivenUtc.AddDays(-2));
            return ((bool, DateTime)?)(true, vTara.GivenUtc);
        });
        var vGate = ActivatorUtilities.CreateInstance<VoiceSampleGate>(vServices, new CharacterVoiceRule(vServices.GetRequiredService<IAssetRepository>(), vConsents, vServices.GetRequiredService<IVoiceConsentRepository>(),
            new KnownVoices($"{KnownVoices.MarkOf(vTara.Recording, HashOf(Sound))}\n{KnownVoices.MarkOf(vTara.Recording, HashOf(Another))}")));

        var vRefused = await Assert.ThrowsAsync<VoiceFaultException>(() => vGate.OpenCharacterAsync(vTara.Id, UserId));
        Assert.Equal(StudioErrorCode.BytesChanged, vRefused.Error.Code);
    }

    [Fact(DisplayName = "REQ-FN-194 when the app starts, every consent from before whose recording was checked is tied to it, also a former sample's and another user's; a missing file or a withdrawn consent stops none of the others")]
    public async Task TheStartTiesThemAll()
    {
        OldVoice vTara, vGone, vWithdrawn, vMira, vFormer;
        var vFolder = DesktopEngine.NewFolder();
        await using (var vBefore = await DesktopEngine.StartAsync(vFolder, aStartWorkers: false))
        {
            vBefore.KeepFolder = true;
            vGone = await OldCharacterAsync(vBefore, "Gone");
            vWithdrawn = await OldCharacterAsync(vBefore, "Withdrawn", aGranted: false);
            vTara = await OldCharacterAsync(vBefore, "Tara");
            vFormer = await OldCharacterAsync(vBefore, "Former");
            vMira = await OldCharacterAsync(vBefore, "Mira", aUser: "user-b");
            await vBefore.Host.Services.GetRequiredService<ICharacterRepository>().SetVoiceSampleAsync(vFormer.Id, vTara.Recording, 3, UserId);
            File.Delete(vGone.Path);
        }

        await using var vEngine = await DesktopEngine.StartAsync(vFolder, aStartWorkers: false, aConfigure: aServices => Listed(aServices.AddStudioVoiceModule()));

        // The start is over, so they are all tied, and nobody has opened a character yet: another recording put there now is refused.
        foreach (var vOne in new[] { vTara, vMira, vFormer })
        {
            Assert.Equal(HashOf(Sound), await NotedAsync(vEngine, vOne));
        }

        await File.WriteAllBytesAsync(vTara.Path, Another);
        Assert.Null(await GivenAsync(vEngine, vTara));
        Assert.NotNull(await GivenAsync(vEngine, vMira));
        Assert.Null(await NotedAsync(vEngine, vGone));
        await File.WriteAllBytesAsync(vGone.Path, Another);
        Assert.Null(await GivenAsync(vEngine, vGone));
        Assert.Null(await NotedAsync(vEngine, vWithdrawn));
    }

    [Fact(DisplayName = "REQ-FN-194 a recording that was changed after the consent from before and ahead of the first look is not tied; a new consent for it counts")]
    public async Task ARecordingChangedSinceIsNotTied()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: Listed);
        var vTara = await OldCharacterAsync(vEngine, "Tara");
        await File.WriteAllBytesAsync(vTara.Path, Another);

        Assert.Null(await GivenAsync(vEngine, vTara));
        Assert.NotNull(await RefusalAsync(vEngine, vTara));
        Assert.Null(await NotedAsync(vEngine, vTara));

        await vEngine.Host.Services.GetRequiredService<CharacterVoiceConsentService>().GiveAsync(vTara.Id, vTara.Recording, UserId);
        Assert.Equal(HashOf(Another), await NotedAsync(vEngine, vTara));
        Assert.NotNull(await GivenAsync(vEngine, vTara));
    }

    [Theory(DisplayName = "REQ-FN-194 when the bytes of a new consent cannot be saved, the consent is not saved either, so it can never pass for one from before")]
    [InlineData("CREATE TRIGGER \"NoNotes\" BEFORE UPDATE OF \"ProvenanceJson\" ON \"GeneratedAsset\" BEGIN SELECT RAISE(ABORT, 'disk full'); END")]
    [InlineData("CREATE TRIGGER \"NoNotes\" BEFORE INSERT ON \"ConsentEvidence\" BEGIN SELECT RAISE(ABORT, 'disk full'); END")]
    public async Task AConsentAndItsBytesAreSavedTogether(string aFault)
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        var vService = vEngine.Host.Services.GetRequiredService<CharacterVoiceConsentService>();
        var vMira = await OldCharacterAsync(vEngine, "Mira", aGranted: null);
        vEngine.Execute(aFault);

        await Assert.ThrowsAnyAsync<Exception>(() => vService.GiveAsync(vMira.Id, vMira.Recording, UserId));
        Assert.Equal(0L, vEngine.Scalar("SELECT COUNT(*) FROM \"ConsentEvidence\""));
        Assert.Null(await NotedAsync(vEngine, vMira));
        Assert.Null(await GivenAsync(vEngine, vMira));

        // Another recording is put there and the app looks again: there is nothing that could be tied to it.
        vEngine.Execute("DROP TRIGGER \"NoNotes\"");
        await File.WriteAllBytesAsync(vMira.Path, Another);
        Assert.Null(await GivenAsync(vEngine, vMira));
        Assert.Null(await NotedAsync(vEngine, vMira));

        await vService.GiveAsync(vMira.Id, vMira.Recording, UserId);
        Assert.Equal(HashOf(Another), await NotedAsync(vEngine, vMira));
        Assert.NotNull(await GivenAsync(vEngine, vMira));
    }

    [Fact(DisplayName = "REQ-FN-194 with a list of checked recordings only the listed bytes are tied, whatever the file's date; another one, an exchanged one and an unreadable list tie nothing and note nothing")]
    public async Task OnlyACheckedRecordingIsTied()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        var (vTara, vMeena) = (await OldCharacterAsync(vEngine, "Tara"), await OldCharacterAsync(vEngine, "Meena"));
        File.SetLastWriteTimeUtc(vTara.Path, vTara.GivenUtc.AddDays(1));
        var vOnlyTara = new KnownVoices($"{KnownVoices.MarkOf(vTara.Recording, HashOf(Sound))}\n{KnownVoices.MarkOf(vMeena.Recording, HashOf(Another))}\n");

        Assert.Null(await JudgedAsync(vEngine, vTara, new KnownVoices("not a list")));
        Assert.Null(await JudgedAsync(vEngine, vTara, new KnownVoices(string.Empty)));
        Assert.Null(await JudgedAsync(vEngine, vMeena, vOnlyTara));
        Assert.Null(await NotedAsync(vEngine, vTara));
        Assert.Null(await NotedAsync(vEngine, vMeena));

        await File.WriteAllBytesAsync(vTara.Path, Another);
        Assert.Null(await JudgedAsync(vEngine, vTara, vOnlyTara));
        Assert.Null(await NotedAsync(vEngine, vTara));

        await File.WriteAllBytesAsync(vTara.Path, Sound);
        Assert.NotNull(await JudgedAsync(vEngine, vTara, vOnlyTara));
        Assert.Equal(HashOf(Sound), await NotedAsync(vEngine, vTara));
        await File.WriteAllBytesAsync(vTara.Path, Another);
        Assert.Null(await JudgedAsync(vEngine, vTara, vOnlyTara));
    }

    [Fact(DisplayName = "REQ-FN-194 without evidence from outside no consent from before is tied, however old its file is: not on the card and not by the check before a film")]
    public async Task NothingIsTiedByItsDate()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        var vTara = await OldCharacterAsync(vEngine, "Tara");

        Assert.NotNull(await RefusalAsync(vEngine, vTara));
        Assert.Null(await GivenAsync(vEngine, vTara));
        Assert.Null(await NotedAsync(vEngine, vTara));

        // The card is told that it must ask once more; the answer is for these bytes, and it does not ask again.
        var vCard = vEngine.Host.Services.GetRequiredService<CharacterVoiceConsentService>();
        Assert.Equal(vTara.GivenUtc.Date, (await vCard.GetAsync(vTara.Id, UserId)).GivenBeforeUtc?.Date);
        var vNow = await vCard.GiveAsync(vTara.Id, vTara.Recording, UserId);
        Assert.Equal((true, null, HashOf(Sound)), (vNow.GivenUtc is not null, vNow.GivenBeforeUtc, await NotedAsync(vEngine, vTara)));
        Assert.Null(await RefusalAsync(vEngine, vTara));
    }

    [Fact(DisplayName = "REQ-FN-194 the check before a film asks the app's own rule with its list, so it ties nothing the card would not")]
    public async Task TheFilmCheckHasTheSameList()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: aServices => aServices.AddSingleton(new KnownVoices(string.Empty)));
        var vTara = await OldCharacterAsync(vEngine, "Tara");

        Assert.NotNull(await RefusalAsync(vEngine, vTara));
        Assert.Null(await NotedAsync(vEngine, vTara));
        Assert.Null(await GivenAsync(vEngine, vTara));
    }

    [Fact(DisplayName = "REQ-FN-194 no part of the app makes a voice rule of its own: there is the one that knows the list")]
    public void ThereIsOneVoiceRule()
    {
        var vFiles = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(static aPath => !aPath.Contains("/obj/", StringComparison.Ordinal) && !aPath.Contains("/bin/", StringComparison.Ordinal)).ToArray();
        Assert.True(vFiles.Length > 500, $"{vFiles.Length} files were read");
        Assert.Contains(vFiles, static aPath => aPath.EndsWith("TechieRagSafety.cs", StringComparison.Ordinal));
        var vOwn = vFiles.Where(static aPath => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(aPath), @"new\s+(\w+\.)*CharacterVoiceRule\s*\(|CharacterVoiceRule\??\s+\w+\s*=\s*new\b")).Select(Path.GetFileName);
        Assert.Empty(vOwn);
    }

    private static async Task<DateTime?> JudgedAsync(DesktopEngine aEngine, OldVoice aVoice, KnownVoices aKnown)
    {
        var vServices = aEngine.Host.Services;
        var vRule = new CharacterVoiceRule(vServices.GetRequiredService<IAssetRepository>(), vServices.GetRequiredService<IConsentRepository>(), vServices.GetRequiredService<IVoiceConsentRepository>(), aKnown);
        var vPerson = (await vServices.GetRequiredService<ICharacterRepository>().GetAsync(aVoice.Id, aVoice.User))!;
        return (await vRule.JudgeAsync(aVoice.User, vPerson, CancellationToken.None)).GivenUtc;
    }

    /// <summary>The list a build for one Mac may carry: each of the made-up people with the sound they had when it was checked.</summary>
    private static void Listed(IServiceCollection aServices) => aServices.AddSingleton(new KnownVoices(string.Join('\n',
        new[] { "Tara", "Mira", "Gone", "Withdrawn", "Former" }.Select(static aName => KnownVoices.MarkOf(RecordingOf(aName), HashOf(Sound))))));

    private static Guid RecordingOf(string aName) => new(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(aName)).AsSpan(0, 16));

    private static string HashOf(byte[] aSound) => Convert.ToHexStringLower(SHA256.HashData(aSound));

    private static async Task<DateTime?> GivenAsync(DesktopEngine aEngine, OldVoice aVoice)
        => (await aEngine.Host.Services.GetRequiredService<CharacterVoiceConsentService>().GetAsync(aVoice.Id, aVoice.User)).GivenUtc;

    private static Task<GeneratedAsset?> AssetAsync(DesktopEngine aEngine, OldVoice aVoice)
        => aEngine.Host.Services.GetRequiredService<IAssetRepository>().GetAsync(aVoice.Recording, aVoice.User);

    private static async Task<string?> NotedAsync(DesktopEngine aEngine, OldVoice aVoice) => CharacterVoiceOrigin.ConsentHash((await AssetAsync(aEngine, aVoice))!.ProvenanceJson);

    /// <summary>What the safety check before a film says.</summary>
    private static Task<string?> RefusalAsync(DesktopEngine aEngine, OldVoice aVoice) => aEngine.Host.Services.GetRequiredService<TechieRagSafety>().RefusalAsync(
        new TechieRagAsk(aVoice.User, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Picture 1 says: \"Namaste\"") { SpeakerCharacters = [aVoice.Id] }, CancellationToken.None);

    /// <summary>A character as the app saved it before the bytes were noted: a recording with other notes, and the card's consent, its withdrawal, or neither.</summary>
    private static async Task<OldVoice> OldCharacterAsync(DesktopEngine aEngine, string aName, bool? aGranted = true, string aUser = UserId)
    {
        var (vServices, vGiven) = (aEngine.Host.Services, DateTime.UtcNow.AddDays(-1));
        var (vId, vRecording) = (Guid.NewGuid(), RecordingOf(aName));
        var vPath = Path.Combine(aEngine.Folder, vRecording.ToString("N") + ".wav");
        await File.WriteAllBytesAsync(vPath, Sound);
        File.SetLastWriteTimeUtc(vPath, vGiven.AddDays(-1));
        await vServices.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
        {
            AssetId = vRecording, JobId = Guid.NewGuid(), UserId = aUser, Kind = "audio", StoragePath = vPath, ParamsJson = "{}", ModelId = CharacterVoiceOrigin.RecordingModelId,
            ProvenanceJson = """{"Generator":"a note from before"}""", CreatedUtc = vGiven.AddDays(-1),
        });
        await vServices.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
        {
            CharacterId = vId, UserId = aUser, Name = aName, Realism = CharacterRealism.Stylized, AgeChoice = CharacterAge.Adult, ReferenceAssetsJson = "[]", VoiceSampleAssetId = vRecording, VoiceSampleSeconds = 3,
            CreatedUtc = vGiven.AddDays(-1), UpdatedUtc = vGiven.AddDays(-1),
        });
        if (aGranted is { } vGranted)
        {
            await vServices.GetRequiredService<IConsentRepository>().InsertAsync(new ConsentEvidence
            {
                EvidenceId = Guid.NewGuid(), UserId = aUser, SubjectReference = TechieRagSafety.VoiceSubjectOf(vId, vRecording), Modality = ConsentModality.Voice, EvidenceType = "from before", ConsentGranted = vGranted, CreatedUtc = vGiven,
            });
        }

        return new OldVoice(vId, vRecording, vPath, aUser, vGiven);
    }

    private sealed record OldVoice(Guid Id, Guid Recording, string Path, string User, DateTime GivenUtc);
}
