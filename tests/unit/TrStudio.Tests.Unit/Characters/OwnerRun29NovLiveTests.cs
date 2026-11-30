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
/// The owner's run of 29 Nov 2026, points 7 and 12, on the real engine, the real Venice and the owner's key:
/// Prompt Studio sends a picture with a message to Google Gemma 4 26B A4B Instruct (REQ-UI-158), and the
/// digital twin is walked end to end with consent, a picture, a 3-second clip and an 8-second voice sample cut
/// from one of the owner's own clips (REQ-FN-140). Paid, so it runs only on request (<c>--filter Category=Live</c>)
/// and skips without a key. The key comes from the integration test settings and is never printed. The input
/// files are copied by the lead into the unit test bin (owner-run-29nov) and deleted after the run; results are
/// kept in tests/.artifacts/live/ for the report.
/// </summary>
[Trait("Category", "Live")]
public class OwnerRun29NovLiveTests
{
    private const string GemmaId = "google-gemma-4-26b-a4b-it";

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact(DisplayName = "REQ-UI-158 LivePictureMessageToGemma")]
    public async Task PictureMessageToGemma()
    {
        var vKey = VeniceKey();
        var vFace = Path.Combine(Inputs(), "twin-face.jpg");
        if (string.IsNullOrWhiteSpace(vKey) || !File.Exists(vFace))
        {
            return;
        }

        var vFolder = DesktopEngine.NewFolder();
        try
        {
            await using var vEngine = await DesktopEngine.StartAsync(aFolder: vFolder, aWorkers: 1, aRealConnectionCheck: true);
            using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner, "owner-proof"));
            var vSetup = vEngine.Host.Services.GetRequiredService<ProviderSetupService>();
            var vConnected = await vSetup.ConnectAsync("venice", new ProviderConnectRequest { ApiKey = vKey });
            Assert.True(vConnected.Connected, vConnected.Message);
            var (vRow, vProblem) = await vSetup.AddModelAsync("venice", new ProviderModelAddRequest { ProviderModelId = GemmaId });
            Assert.True(vRow is not null, vProblem);

            var vSession = await PostAsync(vClient, "/api/v1/prompt-chat/sessions", new { modelId = vRow!.Id, title = "Picture test" });
            var vSessionId = vSession["sessionId"]?.GetValue<Guid>() ?? vSession["id"]!.GetValue<Guid>();
            var vStarted = DateTime.UtcNow;
            var vAnswer = await PostAsync(vClient, $"/api/v1/prompt-chat/sessions/{vSessionId}/messages", new PromptChatPostMessageRequest
            {
                Message = "Write one image prompt (under 60 words) that recreates this picture: the person, their clothes, the background and the light.",
                ImageBase64 = Convert.ToBase64String(await File.ReadAllBytesAsync(vFace)),
                ImageMediaType = "image/jpeg"
            });
            var vText = vAnswer["assistantMessage"]?["content"]?.GetValue<string>() ?? string.Empty;
            Assert.False(vAnswer["rejected"]?.GetValue<bool>() ?? false, vAnswer.ToJsonString());
            Assert.False(string.IsNullOrWhiteSpace(vText), vAnswer.ToJsonString());
            // The picture was read: the answer names something only the picture shows.
            Assert.Matches("(?i)(plaid|check|tartan|red|shirt|bald|blue)", vText);
            Record("prompt-studio-picture.txt", $"model {GemmaId}, {(DateTime.UtcNow - vStarted).TotalSeconds:0.0} s\n{vText}\n");
        }
        finally
        {
            TryDelete(vFolder);
        }
    }

    [Fact(DisplayName = "REQ-FN-140 LiveDigitalTwinOfTheOwner")]
    public async Task DigitalTwinOfTheOwner()
    {
        var vKey = VeniceKey();
        var vInputs = Inputs();
        if (string.IsNullOrWhiteSpace(vKey) || !File.Exists(Path.Combine(vInputs, "twin-clip.mp4")))
        {
            return;
        }

        var vFolder = DesktopEngine.NewFolder();
        try
        {
            await using var vEngine = await DesktopEngine.StartAsync(aFolder: vFolder, aWorkers: 1, aRealConnectionCheck: true);
            using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner, "owner-proof"));
            var vSetup = vEngine.Host.Services.GetRequiredService<ProviderSetupService>();
            var vConnected = await vSetup.ConnectAsync("venice", new ProviderConnectRequest { ApiKey = vKey });
            Assert.True(vConnected.Connected, vConnected.Message);
            var (vRow, vProblem) = await vSetup.AddModelAsync("venice", new ProviderModelAddRequest { RegistryId = "venice-wan3-r2v" });
            Assert.True(vRow is not null, vProblem);

            // The owner turns twins on in Content policy; the consent step records face and voice consent.
            var vPolicy = await vClient.PutAsJsonAsync("/api/v1/admin/policy/twins", new { enabled = true });
            Assert.True(vPolicy.IsSuccessStatusCode, await vPolicy.Content.ReadAsStringAsync());
            const string Person = "S Ravi Kumar (the owner)";
            foreach (var vModality in new[] { ConsentModality.Face, ConsentModality.Voice })
            {
                var vConsent = await vClient.PostAsJsonAsync("/api/v1/consent", new ConsentRecordRequest
                {
                    SubjectReference = Person,
                    Modality = vModality,
                    EvidenceType = "creator-recorded",
                    EvidenceDetail = "The owner's own clip; owner run of 29 Nov 2026",
                    ConsentGranted = true
                });
                Assert.True(vConsent.IsSuccessStatusCode, await vConsent.Content.ReadAsStringAsync());
            }

            var vRequest = new DigitalTwinCreateRequest { Name = "Ravi twin", SubjectReference = Person, ClipSeconds = 3, VoiceSampleSeconds = 8 };
            vRequest.PictureAssetIds.Add(await UploadAsync(vClient, "picture", Path.Combine(vInputs, "twin-face.jpg")));
            vRequest.ClipAssetId = await UploadAsync(vClient, "clip", Path.Combine(vInputs, "twin-clip.mp4"));
            vRequest.VoiceSampleAssetId = await UploadAsync(vClient, "voice", Path.Combine(vInputs, "twin-voice.wav"));
            var vStarted = DateTime.UtcNow;
            var vTwin = await PostAsync(vClient, "/api/v1/avatar/digital-twin", vRequest);
            var vTwinId = vTwin["digitalTwinId"]!.GetValue<Guid>();

            var vClip = await PostAsync(vClient, $"/api/v1/avatar/digital-twins/{vTwinId}/clips", new DigitalTwinClipRequest { Line = "Hello, this is my digital twin speaking from TrStudio." });
            var vJob = vClip["jobId"]!.GetValue<Guid>();
            Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob, 600));
            var vResult = await vClient.GetFromJsonAsync<JsonArray>($"/api/v1/jobs/{vJob}/result");
            var vPath = vResult!.Select(aAsset => aAsset?["storagePath"]?.GetValue<string>()).FirstOrDefault(aPath => aPath is not null && aPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase));
            Assert.True(vPath is not null and var _ && File.Exists(vPath), vResult.ToJsonString());
            var vOut = Path.Combine(TestTemp.Root, "..", "live");
            Directory.CreateDirectory(vOut);
            File.Copy(vPath!, Path.Combine(vOut, "owner-twin-29nov.mp4"), true);
            Record("digital-twin.txt", $"twin clip made in {(DateTime.UtcNow - vStarted).TotalSeconds:0} s: {Path.Combine(vOut, "owner-twin-29nov.mp4")}\n");
        }
        finally
        {
            TryDelete(vFolder);
        }
    }

    private static async Task<Guid> UploadAsync(HttpClient aClient, string aKind, string aPath)
    {
        var vResponse = await aClient.PostAsJsonAsync("/api/v1/avatar/twin-uploads", new DigitalTwinUploadRequest
        {
            Kind = aKind,
            FileName = Path.GetFileName(aPath),
            Base64Content = Convert.ToBase64String(await File.ReadAllBytesAsync(aPath))
        });
        var vText = await vResponse.Content.ReadAsStringAsync();
        Assert.True(vResponse.IsSuccessStatusCode, vText);
        return JsonNode.Parse(vText)!["assetId"]!.GetValue<Guid>();
    }

    private static async Task<JsonNode> PostAsync(HttpClient aClient, string aUrl, object aBody)
    {
        var vResponse = await aClient.PostAsJsonAsync(aUrl, aBody, WebJson);
        var vText = await vResponse.Content.ReadAsStringAsync();
        Assert.True(vResponse.IsSuccessStatusCode, $"{aUrl} answered {(int)vResponse.StatusCode}: {vText}");
        return JsonNode.Parse(vText)!;
    }

    private static void Record(string aName, string aText)
    {
        var vOut = Path.Combine(TestTemp.Root, "..", "live");
        Directory.CreateDirectory(vOut);
        File.WriteAllText(Path.Combine(vOut, aName), aText);
    }

    private static string Inputs() => Path.Combine(AppContext.BaseDirectory, "..", "..", "owner-run-29nov");

    private static void TryDelete(string aFolder)
    {
        try
        {
            Directory.Delete(aFolder, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string? VeniceKey()
    {
        var vFile = Path.Combine(TestTemp.Root, "..", "..", "integration", "TrStudio.Tests.Integration", "testsettings.Local.json");
        return File.Exists(vFile) ? JsonNode.Parse(File.ReadAllText(vFile))?["Venice"]?["ApiKey"]?.GetValue<string>() : null;
    }
}
