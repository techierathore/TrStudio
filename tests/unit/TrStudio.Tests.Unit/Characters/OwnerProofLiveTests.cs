using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// The owner's proof of 27 Nov 2026 (REQ-FN-124, REQ-FN-125, REQ-FN-042): the real engine, the real
/// Venice, the owner's key. Create character makes the picture on a connected Venice picture model
/// (price first), then a three-shot multi-shot of 2 s at 480p starts from that picture and is joined on
/// this Mac. Paid, so it runs only on request (<c>--filter Category=Live</c>) and skips without a key.
/// The key comes from the integration test settings file and is never printed. Data lives under
/// tests/.artifacts/tmp and is deleted at the end; the clip is kept in tests/.artifacts/live/ for the report.
/// </summary>
[Trait("Category", "Live")]
public class OwnerProofLiveTests
{
    private const string PictureModel = "venice-sd35";

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact(DisplayName = "REQ-FN-125 LiveThreeShotsOfACharacterWithItsOwnPicture")]
    public async Task ThreeShotsOfACharacterWithItsOwnPicture()
    {
        var vKey = VeniceKey();
        if (string.IsNullOrWhiteSpace(vKey))
        {
            return; // no key in the settings file: nothing is paid, nothing is proven
        }

        var vFolder = DesktopEngine.NewFolder();
        try
        {
            await using var vEngine = await DesktopEngine.StartAsync(aFolder: vFolder, aWorkers: 1, aRealConnectionCheck: true);
            using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner, "owner-proof"));
            var vSetup = vEngine.Host.Services.GetRequiredService<ProviderSetupService>();

            var vConnected = await vSetup.ConnectAsync("venice", new ProviderConnectRequest { ApiKey = vKey });
            Assert.True(vConnected.Connected, vConnected.Message);
            var (vPictureRow, vPictureProblem) = await vSetup.AddModelAsync("venice", new ProviderModelAddRequest { ProviderModelId = PictureModel });
            Assert.True(vPictureRow is not null, vPictureProblem);
            var (vVideoRow, vVideoProblem) = await vSetup.AddModelAsync("venice", new ProviderModelAddRequest { RegistryId = "venice-wan3-i2v" });
            Assert.True(vVideoRow is not null, vVideoProblem);

            // Create character: name typed, picture made from the prompt after its price is shown.
            var vCreated = await vClient.PostAsJsonAsync("/api/v1/characters", new CharacterUpsertRequest
            {
                Name = "Arjun",
                Description = "Arjun, a friendly Indian man in his thirties, short black hair, blue shirt, plain studio background, looking at the camera",
                Realism = CharacterRealism.Photoreal
            });
            Assert.True(vCreated.IsSuccessStatusCode, await vCreated.Content.ReadAsStringAsync());
            var vCharacter = (await vCreated.Content.ReadFromJsonAsync<CharacterResponse>(WebJson))!;
            var vQuote = await PostAsync(vClient, "/api/v1/characters/picture/quote", new { });
            Assert.True(vQuote["available"]!.GetValue<bool>(), vQuote.ToJsonString());
            var vPicturePrice = vQuote["priceUsd"]?.GetValue<decimal>() ?? 0m;
            var vStarted = await PostAsync(vClient, $"/api/v1/characters/{vCharacter.CharacterId}/picture", new { });
            var vJob = vStarted["jobId"]!.GetValue<Guid>();
            Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob, 300));
            var vKept = await PostAsync(vClient, $"/api/v1/characters/{vCharacter.CharacterId}/picture/keep", new { jobId = vJob });
            Assert.Single(vKept["referenceAssets"]!.AsArray());

            // Multi-shot: three shots, 2 s, 480p; price first, then the run.
            var vBody = new
            {
                characterId = vCharacter.CharacterId,
                duration = "2s",
                resolution = "480p",
                shots = new[]
                {
                    new { prompt = "Arjun looks at the camera and holds up a phone that shows a chat bubble" },
                    new { prompt = "Arjun turns to a laptop on the desk where a small robot arm is typing" },
                    new { prompt = "Arjun smiles at the camera and gives a thumbs up" }
                }
            };
            var vSequenceQuote = await PostAsync(vClient, "/api/v1/avatar/sequences/quote", vBody);
            var vSequence = await PostAsync(vClient, "/api/v1/avatar/sequences", vBody);
            var vId = vSequence["sequenceId"]!.GetValue<Guid>();
            JsonNode vState = vSequence;
            var vUntil = DateTime.UtcNow.AddMinutes(45);
            while (DateTime.UtcNow < vUntil)
            {
                vState = JsonNode.Parse(await vClient.GetStringAsync($"/api/v1/avatar/sequences/{vId}"))!;
                if (vState["state"]!.GetValue<string>() is "Succeeded" or "Failed")
                {
                    break;
                }

                await Task.Delay(TimeSpan.FromSeconds(10));
            }

            var vOut = Path.Combine(Live(), "owner-proof-27nov.json");
            await File.WriteAllTextAsync(vOut, new JsonObject
            {
                ["picturePriceUsd"] = vPicturePrice,
                ["sequenceQuote"] = vSequenceQuote.DeepClone(),
                ["sequence"] = vState.DeepClone()
            }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Assert.Equal("Succeeded", vState["state"]!.GetValue<string>());

            var vJoined = vEngine.Scalar("SELECT \"StoragePath\" FROM \"GeneratedAsset\" WHERE \"Kind\" = 'video' ORDER BY \"CreatedUtc\" DESC LIMIT 1") as string;
            Assert.False(string.IsNullOrEmpty(vJoined));
            File.Copy(vJoined!, Path.Combine(Live(), "owner-proof-27nov.mp4"), true);
            var vPicture = vEngine.Scalar("SELECT \"StoragePath\" FROM \"GeneratedAsset\" WHERE \"Kind\" = 'image' ORDER BY \"CreatedUtc\" LIMIT 1") as string;
            if (!string.IsNullOrEmpty(vPicture))
            {
                File.Copy(vPicture, Path.Combine(Live(), "owner-proof-27nov-arjun" + Path.GetExtension(vPicture)), true);
            }
        }
        finally
        {
            try { Directory.Delete(vFolder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task<JsonNode> PostAsync(HttpClient aClient, string aUrl, object aBody)
    {
        var vResponse = await aClient.PostAsJsonAsync(aUrl, aBody);
        var vText = await vResponse.Content.ReadAsStringAsync();
        Assert.True(vResponse.IsSuccessStatusCode, $"{aUrl} answered {(int)vResponse.StatusCode}: {vText}");
        return JsonNode.Parse(vText)!;
    }

    private static string Live()
    {
        var vFolder = Path.Combine(TestTemp.Root, "..", "live");
        Directory.CreateDirectory(vFolder);
        return Path.GetFullPath(vFolder);
    }

    private static string? VeniceKey()
    {
        var vFile = Path.Combine(TestTemp.Root, "..", "..", "integration", "TrStudio.Tests.Integration", "testsettings.Local.json");
        if (!File.Exists(vFile))
        {
            return null;
        }

        return JsonNode.Parse(File.ReadAllText(vFile))?["Venice"]?["ApiKey"]?.GetValue<string>();
    }
}
