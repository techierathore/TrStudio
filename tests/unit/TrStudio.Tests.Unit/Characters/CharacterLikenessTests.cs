using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>REQ-FN-192 (BRD-379): a real person is shown realistically only as an adult who agreed to this very photo. Asked through the same routes the screens use.</summary>
public sealed class CharacterLikenessTests
{
    private const string cUser = "likeness-user";
    private static readonly byte[] cPhoto = Png(1);
    private static readonly byte[] cOther = Png(2);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task APhotoWithoutAdultAndAgreementGivesNoRealisticPersonAndKeepsNothing(bool aAdult, bool aAgreed)
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, cUser));

        foreach (var vResponse in new[]
        {
            await vClient.PostAsJsonAsync("/api/v1/characters/from-photo", new { name = "Asha", photoFileName = "asha.png", photoBase64 = Convert.ToBase64String(cPhoto), realism = 0, adult = aAdult, agreed = aAgreed }),
            await vClient.PostAsJsonAsync("/api/v1/characters/as-is", new { name = "Asha", look = "a blue sari", picture = cPhoto, realism = 0, isRealPersonPhoto = true, adult = aAdult, agreed = aAgreed }),
            await vClient.PostAsJsonAsync("/api/v1/characters", new { name = "Asha", realism = 0, isRealPerson = true, referenceAssets = new[] { Guid.NewGuid().ToString() } }),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, vResponse.StatusCode);
            Assert.Contains("Without both, choose Cartoon", await vResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Empty((await vClient.GetFromJsonAsync<List<CharacterResponse>>("/api/v1/characters"))!);
    }

    [Fact]
    public async Task WithBothThePhotoItselfIsThePictureAndNoPictureProgramIsAsked()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, cUser));

        var vMade = await PersonAsync(vClient, "Asha", cPhoto);

        Assert.Equal(CharacterRealism.Photoreal, vMade.Realism);
        Assert.True(vMade.FromPhoto);
        Assert.False(vMade.IsAdult);
        Assert.Equal(vMade.PhotoAssetId!.Value.ToString("D"), Assert.Single(vMade.ReferenceAssets));
        var vCard = await CardAsync(vClient, vMade.CharacterId);
        Assert.True(vCard.Allowed);
        Assert.NotNull(vCard.AgreedUtc);
        var vPeople = await vClient.GetFromJsonAsync<JsonElement>("/api/v1/characters/realistic");
        Assert.Equal("Asha", Assert.Single(vPeople.EnumerateArray()).GetProperty("character").GetProperty("name").GetString());
    }

    [Fact]
    public async Task ACartoonFromAPhotoBecomesRealisticOnlyThroughTheCardForThatPhoto()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, cUser));
        var vAdded = await (await vClient.PostAsJsonAsync("/api/v1/characters/as-is", new { name = "Asha", look = "a blue sari", picture = cPhoto, realism = 1, isRealPersonPhoto = true })).Content.ReadFromJsonAsync<CharacterResponse>();
        var vId = vAdded!.CharacterId;
        object Change(int aRealism) => new { name = "Asha", description = "a blue sari", realism = aRealism, isRealPerson = false, ageChoice = 1 };

        // Leaving the mark out of a save does not take it away, and the look cannot be changed around the card.
        var vRefused = await vClient.PutAsJsonAsync($"/api/v1/characters/{vId}", Change(0));
        Assert.Equal(HttpStatusCode.BadRequest, vRefused.StatusCode);
        Assert.Contains("only the cartoon look can be used", await vRefused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var vCard = await CardAsync(vClient, vId);
        Assert.False(vCard.Allowed);

        Assert.Equal(HttpStatusCode.Conflict, (await SaveAsync(vClient, vId, new string('0', 64), true, true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(vClient, vId, vCard.PhotoHash, false, true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(vClient, vId, vCard.PhotoHash, true, false)).StatusCode);
        Assert.False((await CardAsync(vClient, vId)).Allowed);

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(vClient, vId, vCard.PhotoHash, true, true)).StatusCode);
        Assert.True((await CardAsync(vClient, vId)).Allowed);
        var vNow = await vClient.GetFromJsonAsync<CharacterResponse>($"/api/v1/characters/{vId}");
        Assert.Equal(HttpStatusCode.OK, (await vClient.PutAsJsonAsync($"/api/v1/characters/{vId}", new { name = "Asha", realism = 0, ageChoice = (int)vNow!.AgeChoice })).StatusCode);
        Assert.True((await vClient.GetFromJsonAsync<CharacterResponse>($"/api/v1/characters/{vId}"))!.IsRealPerson);
    }

    [Fact]
    public async Task AnotherPhotoAnotherAgeAndAWithdrawalEachEndIt()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, cUser));
        var vCharacters = vEngine.Host.Services.GetRequiredService<ICharacterRepository>();

        // Another photo, and back again: the agreement belongs to the bytes.
        var vAsha = await PersonAsync(vClient, "Asha", cPhoto);
        var vOther = await PersonAsync(vClient, "Bela", cOther);
        await vCharacters.SetPhotoAsync(vAsha.CharacterId, vOther.PhotoAssetId!.Value, cUser);
        Assert.False((await CardAsync(vClient, vAsha.CharacterId)).Allowed);
        await vCharacters.SetPhotoAsync(vAsha.CharacterId, vAsha.PhotoAssetId!.Value, cUser);
        Assert.True((await CardAsync(vClient, vAsha.CharacterId)).Allowed);

        // Under 18 and Adult again: it is asked for again.
        foreach (var vAge in new[] { CharacterAge.Under18, CharacterAge.Adult })
        {
            Assert.Equal(HttpStatusCode.OK, (await vClient.PutAsJsonAsync($"/api/v1/characters/{vAsha.CharacterId}", new { name = "Asha", realism = 0, ageChoice = (int)vAge })).StatusCode);
            Assert.False((await CardAsync(vClient, vAsha.CharacterId)).Allowed);
        }

        Assert.True((await (await SaveAsync(vClient, vAsha.CharacterId, (await CardAsync(vClient, vAsha.CharacterId)).PhotoHash, true, true)).Content.ReadFromJsonAsync<CharacterLikeness>())!.Allowed);
        Assert.Equal(HttpStatusCode.OK, (await vClient.PostAsync($"/api/v1/characters/{vAsha.CharacterId}/photo-consent/withdraw", null)).StatusCode);
        Assert.False((await CardAsync(vClient, vAsha.CharacterId)).Allowed);
        Assert.True((await CardAsync(vClient, vOther.CharacterId)).Allowed);
        // The generation service reads the character's own subject: a withdrawal is there too, a grant for one photo is not.
        var vWhole = await vEngine.Host.Services.GetRequiredService<IConsentRepository>().LatestAsync(cUser, $"character:{vAsha.CharacterId:D}", ConsentModality.Face, CancellationToken.None);
        Assert.False(vWhole!.Value.Granted);
    }

    [Fact]
    public async Task TheSamePhotoOnAnotherCharacterAsksAgainEvenWhenNobodyMarkedIt()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, cUser));
        await PersonAsync(vClient, "Asha", cPhoto);

        var vCopy = await (await vClient.PostAsJsonAsync("/api/v1/characters/as-is", new { name = "Chitra", look = "a blue sari", picture = cPhoto, realism = 1, isRealPersonPhoto = false })).Content.ReadFromJsonAsync<CharacterResponse>();

        var vCard = await CardAsync(vClient, vCopy!.CharacterId);
        Assert.True(vCard.FromPhoto);
        Assert.False(vCard.Allowed);
        Assert.Equal(HttpStatusCode.BadRequest, (await vClient.PutAsJsonAsync($"/api/v1/characters/{vCopy.CharacterId}", new { name = "Chitra", realism = 0 })).StatusCode);
    }

    [Fact]
    public async Task SomeoneMadeUpFromWordsNeedsNoAgreementAndAnotherUsersCardIsNotShown()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, cUser));
        var vMade = await (await vClient.PostAsJsonAsync("/api/v1/characters", new { name = "Mira", description = "a woman of 34", realism = 0, isAdult = true })).Content.ReadFromJsonAsync<CharacterResponse>();

        var vCard = await CardAsync(vClient, vMade!.CharacterId);
        Assert.True(vCard.Allowed);
        Assert.False(vCard.FromPhoto);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(vClient, vMade.CharacterId, vCard.PhotoHash, true, true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vClient.GetAsync($"/api/v1/characters/{Guid.NewGuid()}/photo-consent")).StatusCode);
    }

    private static async Task<CharacterResponse> PersonAsync(HttpClient aClient, string aName, byte[] aPhoto)
    {
        var vResponse = await aClient.PostAsJsonAsync("/api/v1/characters/from-photo", new { name = aName, look = "a blue sari", photoFileName = "photo.png", photoBase64 = Convert.ToBase64String(aPhoto), realism = 0, adult = true, agreed = true });
        Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
        return (await vResponse.Content.ReadFromJsonAsync<CharacterFromPhotoStarted>())!.Character!;
    }

    private static async Task<CharacterLikeness> CardAsync(HttpClient aClient, Guid aId) => (await aClient.GetFromJsonAsync<CharacterLikeness>($"/api/v1/characters/{aId}/photo-consent"))!;

    private static Task<HttpResponseMessage> SaveAsync(HttpClient aClient, Guid aId, string aHash, bool aAdult, bool aAgreed)
        => aClient.PostAsJsonAsync($"/api/v1/characters/{aId}/photo-consent", new { photoHash = aHash, adult = aAdult, agreed = aAgreed });

    private static byte[] Png(byte aMark) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, aMark, 1, 2, 3];
}
