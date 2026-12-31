using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using Xunit.Abstractions;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// The real proof of REQ-UI-183 (9 Dec 2026): the real engine and the owner's real ComfyUI make one 3D cartoon picture from a test photo
/// with the keep-the-face workflow (ComfyUI's own template image_flux2_klein_image_edit_4b_base). Opt-in: put ComfyUI's address in
/// tests/.artifacts/tmp/real-comfy-address.txt; with no file the test returns at once. It also waits while ComfyUI's /queue shows a job.
/// The caller checks that <c>pgrep -x h3</c> prints nothing before asking for it. The picture is kept under tests/.artifacts/live/.
/// The photo is the synthetic face tests/verify/fixtures/meera-test-picture.png (a made-up person, not a real one).
/// </summary>
public class CharacterFromPhotoLiveTests
{
    private readonly ITestOutputHelper objOutput;

    public CharacterFromPhotoLiveTests(ITestOutputHelper aOutput) => objOutput = aOutput;

    [Fact(DisplayName = "REQ-UI-183 LiveOnePictureFromATestPhotoOnTheRealComfyUi")]
    public async Task LiveOnePictureFromATestPhotoOnTheRealComfyUi()
    {
        var vAddressFile = Path.Combine(RepoPaths.Root, "tests", ".artifacts", "tmp", "real-comfy-address.txt");
        var vAddress = File.Exists(vAddressFile) ? File.ReadAllText(vAddressFile).Trim() : null;
        if (string.IsNullOrWhiteSpace(vAddress))
        {
            return; // not asked for: nothing is sent anywhere
        }

        using var vHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        for (var vWait = 0; vWait < 90; vWait++)
        {
            var vQueue = JsonNode.Parse(await vHttp.GetStringAsync(vAddress.TrimEnd('/') + "/queue"))!;
            if (vQueue["queue_running"]!.AsArray().Count == 0 && vQueue["queue_pending"]!.AsArray().Count == 0)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(20));
        }

        var vFolder = DesktopEngine.NewFolder();
        await using var vEngine = await DesktopEngine.StartAsync(aFolder: vFolder, aWorkers: 1, aConfigure: aServices => aServices.AddSingleton(new ComfyUiOptions { BaseUrl = vAddress, JobTimeoutMinutes = 40 }));
        var vToken = vEngine.SignIn(UserRole.Owner, "live-photo-proof");
        using var vClient = vEngine.Client(vToken);
        var vServices = vEngine.Host.Services;

        // 1) The owner's way to a keep-the-face model: ComfyUI Import takes ComfyUI's own template, fixes what this Mac needs, saves it with that purpose.
        var vPipeline = vServices.GetRequiredService<IComfyPipelineService>();
        var vFetched = await vPipeline.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "image_flux2_klein_image_edit_4b_base", Purpose = ComfyPurpose.KeepFacePicture });
        Assert.True(vFetched.Ok, vFetched.Error);
        var vChoices = await vPipeline.GetChoicesAsync(new ComfyChoicesRequest { WorkflowJson = vFetched.WorkflowJson, Purpose = ComfyPurpose.KeepFacePicture });
        Assert.True(vChoices.Connected, "ComfyUI did not answer.");
        var vGraph = JsonNode.Parse(vFetched.WorkflowJson)!.AsObject();
        foreach (var vInput in vChoices.Inputs.Where(aInput => aInput.Suggested is not null))
        {
            var vParts = vInput.NodeInput.Split('.', 2);
            vGraph[vParts[0]]!["inputs"]![vParts[1]] = vInput.Suggested;
            objOutput.WriteLine($"changed {vInput.NodeInput} to {vInput.Suggested}: {vInput.Reason}");
        }

        var vSaved = await vPipeline.SaveAsModelAsync(new ComfySaveAsModelRequest
        {
            ModelId = "comfy-keep-face-live",
            DisplayName = "FLUX.2 klein keep the face",
            Purpose = ComfyPurpose.KeepFacePicture,
            WorkflowJson = vGraph.ToJsonString(),
            Mappings = vChoices.Suggested,
            License = "Apache-2.0",
            IsEnabled = true
        }, "live-photo-proof");
        vSaved.IsReady = true; // the Operator's own test run on ComfyUI Import is what sets this; the proof does the same by hand
        await vServices.GetRequiredService<IRegistryRepository>().UpsertAsync(vSaved);

        // 2) Make from photo: the real route the screen calls.
        var vPhoto = await File.ReadAllBytesAsync(Path.Combine(RepoPaths.Root, "tests", "verify", "fixtures", "meera-test-picture.png"));
        var vStartResponse = await vClient.PostAsJsonAsync("/api/v1/characters/from-photo", new
        {
            name = "Meera Test",
            look = "Meera Test, a 3D cartoon of the person in the photo, in a mustard cotton kurta.",
            photoFileName = "meera-test-picture.png",
            photoBase64 = Convert.ToBase64String(vPhoto)
        });
        Assert.True(vStartResponse.IsSuccessStatusCode, await vStartResponse.Content.ReadAsStringAsync());
        var vStarted = JsonNode.Parse(await vStartResponse.Content.ReadAsStringAsync())!;
        var vCharacterId = Guid.Parse(vStarted["characterId"]!.ToString());
        var vJobId = Guid.Parse(vStarted["jobId"]!.ToString());
        Assert.True(vStarted["character"]!["fromPhoto"]!.GetValue<bool>());
        Assert.True(vStarted["character"]!["isRealPerson"]!.GetValue<bool>());
        Assert.False(vStarted["character"]!["isAdult"]!.GetValue<bool>());

        var vState = await vEngine.WaitForEndAsync(vJobId, 2400);
        objOutput.WriteLine("job ended: " + vState);
        Assert.Equal("Succeeded", vState);

        var vKeep = await vClient.PostAsJsonAsync($"/api/v1/characters/{vCharacterId}/picture/keep", new { jobId = vJobId });
        Assert.True(vKeep.IsSuccessStatusCode, await vKeep.Content.ReadAsStringAsync());
        var vCharacter = JsonNode.Parse(await vKeep.Content.ReadAsStringAsync())!;
        var vPictureId = Guid.Parse(vCharacter["referenceAssets"]![0]!.ToString());
        Assert.True(vCharacter["fromPhoto"]!.GetValue<bool>());

        var vBytes = await vClient.GetByteArrayAsync($"/api/v1/assets/{vPictureId}/content");
        var vOut = Path.Combine(RepoPaths.Root, "tests", ".artifacts", "live");
        Directory.CreateDirectory(vOut);
        var vFile = Path.Combine(vOut, "character-from-photo-meera-test.png");
        await File.WriteAllBytesAsync(vFile, vBytes);
        File.Copy(Path.Combine(RepoPaths.Root, "tests", "verify", "fixtures", "meera-test-picture.png"), Path.Combine(vOut, "character-from-photo-meera-test-source.png"), true);
        objOutput.WriteLine($"picture kept: {vFile} ({vBytes.Length} bytes)");
        Assert.True(vBytes.Length > 10_000);
    }
}
