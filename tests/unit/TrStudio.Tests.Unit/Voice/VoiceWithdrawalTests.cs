using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>
/// Withdraw in Voice studio (REQ-FN-194), over the app's own routes against the real in-process engine and its database. Only names of the frozen
/// contract and plain JSON are used, so the same file also runs against the code from before the change.
/// </summary>
public sealed class VoiceWithdrawalTests
{
    private const string UserId = "user-a";
    private static readonly byte[] Sound = Encoding.UTF8.GetBytes("a disposable recording");
    private static readonly string Hash = Convert.ToHexStringLower(SHA256.HashData(Sound));

    [Fact(DisplayName = "REQ-FN-194 a clone is refused when the app does not have the recording's bytes, whatever hash and file name the request gives")]
    public async Task AClaimedHashAloneIsRefused()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, UserId));
        await ConsentAsync(vClient, null, Hash);

        Assert.True((await CloneAsync(vClient, null, Hash, "tara.wav")).Blocked, "a file name");
        Assert.True((await CloneAsync(vClient, null, Hash, null)).Blocked, "nothing at all");
        Assert.True((await CloneAsync(vClient, null, Hash, "sample:" + Hash)).Blocked, "a reference nobody kept");
        Assert.Equal(0L, vEngine.Scalar("SELECT COUNT(*) FROM \"VoiceClone\""));
    }

    [Fact(DisplayName = "REQ-FN-194 the bytes that are used are the ones the consent is for: another recording under the agreed hash is refused, and another user's recording is not found")]
    public async Task OtherBytesAreRefused()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, UserId));
        using var vTheirs = vEngine.Client(vEngine.SignIn(UserRole.Creator, "user-b"));
        await ConsentAsync(vClient, null, Hash);
        await ConsentAsync(vTheirs, null, Hash);
        var vAgreed = await KeepAsync(vClient, Sound);
        var vOther = await KeepAsync(vClient, Encoding.UTF8.GetBytes("somebody else"));
        Assert.Equal(Hash, vAgreed.Hash);

        Assert.True((await CloneAsync(vClient, null, Hash, vOther.Reference)).Blocked, "other bytes under the agreed hash");
        Assert.True((await CloneAsync(vClient, null, vOther.Hash, vOther.Reference)).Blocked, "no consent for these");
        Assert.True((await CloneAsync(vTheirs, null, Hash, vAgreed.Reference)).Blocked, "another user's recording");
        Assert.False((await CloneAsync(vClient, null, Hash, vAgreed.Reference)).Blocked);
    }

    [Fact(DisplayName = "REQ-FN-194 Voice studio lists every consent, also of someone who is not a character; Withdraw ends it, the history stays, and only the user's own are listed")]
    public async Task EveryConsentCanBeWithdrawn()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, UserId));
        using var vTheirs = vEngine.Client(vEngine.SignIn(UserRole.Creator, "user-b"));
        var vTara = await CharacterAsync(vEngine, "Tara");
        var vKept = await KeepAsync(vClient, Sound);
        await ConsentAsync(vClient, null, Hash);
        await ConsentAsync(vClient, vTara, Hash);
        Assert.False((await CloneAsync(vClient, null, Hash, vKept.Reference)).Blocked);

        var vList = await ListAsync(vClient);
        Assert.Equal(["Someone who is not a character", "Tara"], vList.Select(aEntry => aEntry.GetProperty("personName").GetString()).Order(StringComparer.Ordinal));
        Assert.All(vList, aEntry => Assert.True(aEntry.GetProperty("inForce").GetBoolean()));
        Assert.Equal("a voice", vList.Single(aEntry => aEntry.GetProperty("notACharacter").GetBoolean()).GetProperty("voiceNames")[0].GetString());
        Assert.Empty(await ListAsync(vTheirs));

        await ConsentAsync(vClient, null, Hash, aGranted: false);

        var vSomeone = (await ListAsync(vClient)).Single(aEntry => aEntry.GetProperty("notACharacter").GetBoolean());
        Assert.False(vSomeone.GetProperty("inForce").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, vSomeone.GetProperty("withdrawnUtc").ValueKind);
        Assert.Equal(2, vSomeone.GetProperty("records").GetInt32());
        Assert.True((await CloneAsync(vClient, null, Hash, vKept.Reference)).Blocked);
        Assert.False((await CloneAsync(vClient, vTara, Hash, vKept.Reference)).Blocked, "the character's own consent stays");
        Assert.Equal(2L, vEngine.Scalar("SELECT COUNT(*) FROM \"VoiceClone\""));
    }

    [Fact(DisplayName = "REQ-FN-194 a consent can still be withdrawn after its character was deleted, but never one that this user did not give")]
    public async Task ADeletedCharactersConsentCanBeWithdrawn()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, UserId));
        using var vTheirs = vEngine.Client(vEngine.SignIn(UserRole.Creator, "user-b"));
        var vTara = await CharacterAsync(vEngine, "Tara");
        await ConsentAsync(vClient, vTara, Hash);
        await vEngine.Host.Services.GetRequiredService<ICharacterRepository>().DeleteAsync(vTara, UserId);

        Assert.False((await SendConsentAsync(vTheirs, vTara, Hash, false)).Recorded);
        Assert.True((await SendConsentAsync(vClient, vTara, Hash, false)).Recorded);
        Assert.False((await SendConsentAsync(vClient, vTara, Hash, true)).Recorded, "a deleted character gets no new consent");
        Assert.Equal(2L, vEngine.Scalar("SELECT COUNT(*) FROM \"VoiceConsentEvidence\""));
    }

    [Theory(DisplayName = "REQ-FN-194 a withdrawal that comes between a clone's last check and the clone waits for it, in Voice studio and on the character's card, and then ends its use")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALateWithdrawalIsNeverOvertaken(bool aOnTheCard)
    {
        var vRows = new HeldClones();
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: aServices => aServices.AddSingleton<IVoiceCloneRepository>(vRows));
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, UserId));
        var vTara = await CharacterAsync(vEngine, "Tara", aWithSample: true);
        var vKept = await KeepAsync(vClient, Sound);
        await ConsentAsync(vClient, vTara, Hash);
        await Task.Delay(15);
        var vTable = aOnTheCard ? "ConsentEvidence" : "VoiceConsentEvidence";
        long Withdrawn() => (long)vEngine.Scalar($"SELECT COUNT(*) FROM \"{vTable}\" WHERE \"ConsentGranted\" = 0")!;

        Task? vWithdrawal = null;
        vRows.BeforeInsert = async () =>
        {
            vWithdrawal = Task.Run(async () =>
            {
                if (aOnTheCard)
                {
                    var vCard = vEngine.Host.Services.GetRequiredService<CharacterVoiceConsentService>();
                    await vCard.WithdrawAsync(vTara, (await vCard.GetAsync(vTara, UserId)).RecordingId!.Value, UserId);
                }
                else
                {
                    await ConsentAsync(vClient, vTara, Hash, aGranted: false);
                }
            });
            await Task.Delay(300);
            Assert.Equal(0L, Withdrawn());
        };

        Assert.False((await CloneAsync(vClient, vTara, Hash, vKept.Reference)).Blocked);
        await vWithdrawal!;
        vRows.BeforeInsert = null;

        Assert.Equal(1L, Withdrawn());
        Assert.True((await CloneAsync(vClient, vTara, Hash, vKept.Reference)).Blocked);
        Assert.Single(vRows.Clones);
    }

    /// <summary>Clones in memory, with a stop just before one is written.</summary>
    private sealed class HeldClones : IVoiceCloneRepository
    {
        public Func<Task>? BeforeInsert { get; set; }

        public List<VoiceClone> Clones { get; } = [];

        public async Task InsertAsync(VoiceClone aClone, CancellationToken aCancellationToken = default)
        {
            if (BeforeInsert is not null)
            {
                await BeforeInsert();
            }

            Clones.Add(aClone);
        }

        public Task<IReadOnlyList<VoiceClone>> ListAsync(string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult<IReadOnlyList<VoiceClone>>(Clones);
    }

    private static async Task ConsentAsync(HttpClient aClient, Guid? aPerson, string aHash, bool aGranted = true)
        => Assert.True((await SendConsentAsync(aClient, aPerson, aHash, aGranted)).Recorded);

    private static async Task<VoiceConsentResponse> SendConsentAsync(HttpClient aClient, Guid? aPerson, string aHash, bool aGranted)
        => (await (await aClient.PostAsJsonAsync("/api/v1/voice/consent", new VoiceConsentRequest { CharacterId = aPerson, NotACharacter = aPerson is null, RecordingHash = aHash, ConsentGranted = aGranted })).Content.ReadFromJsonAsync<VoiceConsentResponse>())!;

    private static async Task<VoiceCloneResponse> CloneAsync(HttpClient aClient, Guid? aPerson, string aHash, string? aReference)
        => (await (await aClient.PostAsJsonAsync("/api/v1/voice/clone", new VoiceCloneRequest
        {
            VoiceName = "a voice", IsRealPerson = true, CharacterId = aPerson, NotACharacter = aPerson is null, RecordingHash = aHash, SampleReference = aReference,
        })).Content.ReadFromJsonAsync<VoiceCloneResponse>())!;

    private static async Task<(string Reference, string Hash)> KeepAsync(HttpClient aClient, byte[] aSound)
    {
        var vResponse = await aClient.PostAsJsonAsync("/api/v1/voice/samples", new { content = aSound });
        Assert.True(vResponse.IsSuccessStatusCode, $"the recording was not kept: {(int)vResponse.StatusCode}");
        using var vKept = JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync());
        return (vKept.RootElement.GetProperty("sampleReference").GetString()!, vKept.RootElement.GetProperty("recordingHash").GetString()!);
    }

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(HttpClient aClient)
    {
        var vResponse = await aClient.GetAsync("/api/v1/voice/consents");
        Assert.True(vResponse.IsSuccessStatusCode, $"the consents were not listed: {(int)vResponse.StatusCode}");
        return JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync()).RootElement.EnumerateArray().ToArray();
    }

    private static async Task<Guid> CharacterAsync(DesktopEngine aEngine, string aName, bool aWithSample = false)
    {
        var (vId, vVoice) = (Guid.NewGuid(), aWithSample ? Guid.NewGuid() : (Guid?)null);
        if (vVoice is { } vAsset)
        {
            await aEngine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
            {
                AssetId = vAsset, JobId = Guid.NewGuid(), UserId = UserId, Kind = "audio", StoragePath = "/nowhere", ParamsJson = "{}", ModelId = CharacterVoiceOrigin.RecordingModelId, CreatedUtc = DateTime.UtcNow,
            });
        }

        await aEngine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
        {
            CharacterId = vId, UserId = UserId, Name = aName, Realism = CharacterRealism.Stylized, AgeChoice = CharacterAge.Adult, ReferenceAssetsJson = "[]", VoiceSampleAssetId = vVoice, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
        });
        return vId;
    }
}
