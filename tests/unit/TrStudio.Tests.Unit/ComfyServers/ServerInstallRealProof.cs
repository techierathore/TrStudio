using System.Net.Http.Json;
using System.Text.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>
/// The real run of 10 Dec 2026 for REQ-FN-166: through the app's own install route, a model is downloaded by a server's TrStudio
/// helper into that server's ComfyUI models folder, and a server with no helper downloads nothing. It runs only while
/// <c>tests/.artifacts/tmp/install-proof/real-proof.on</c> exists (JSON: comfy, helper, key, url, folder, file); the file is removed
/// as the run starts.
/// </summary>
public sealed class ServerInstallRealProof
{
    [Fact(DisplayName = "REQ-FN-166 RealModelDownloadedOntoTheServerThroughTheApp")]
    public async Task RealModelDownloadedOntoTheServerThroughTheApp()
    {
        var vRoot = Venice.RepoPaths.Root;
        var vSwitch = Path.Combine(vRoot, "tests", ".artifacts", "tmp", "install-proof", "real-proof.on");
        if (!File.Exists(vSwitch))
        {
            return;
        }

        var vGiven = JsonDocument.Parse(await File.ReadAllTextAsync(vSwitch)).RootElement.Clone();
        File.Delete(vSwitch);
        var vOut = Path.Combine(vRoot, "tests", ".artifacts", "install-proof");
        Directory.CreateDirectory(vOut);
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vAdmin = vEngine.Client(vEngine.SignIn(UserRole.Owner, "owner-a"));

        var vSource = await (await vAdmin.PostAsJsonAsync(ApiRoutes.Sources, new ModelSourceUpsertRequest { Name = "Hugging Face", Kind = ModelSourceKind.HuggingFace, BaseUrl = "https://huggingface.co", IsEnabled = true }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var vSourceId = vSource.GetProperty("sourceId").GetGuid();
        async Task<Guid> AddAsync(string aName, string aHelper, string aKey)
        {
            var vSaved = await (await vAdmin.PostAsJsonAsync(ApiRoutes.ComfyServers, new ComfyServerSaveRequest { Name = aName, Address = vGiven.GetProperty("comfy").GetString()!, HelperAddress = aHelper, HelperKey = aKey }))
                .Content.ReadFromJsonAsync<ComfyServerSaveResult>();
            Assert.True(vSaved!.Saved, vSaved.Message);
            return vSaved.Server!.ServerId;
        }

        var vMini = await AddAsync("Mini", vGiven.GetProperty("helper").GetString()!, vGiven.GetProperty("key").GetString()!);
        var vBare = await AddAsync("Mini (home)", string.Empty, string.Empty);
        var vFolder = vGiven.GetProperty("folder").GetString()!;
        var vFile = vGiven.GetProperty("file").GetString()!;
        var vLog = new List<string>();

        // A server with no helper: nothing is downloaded and the plain message says why.
        var vRefused = await vAdmin.PostAsJsonAsync(ApiRoutes.Installs, new ModelInstallStartRequest { ModelName = vGiven.GetProperty("url").GetString()!, SourceId = vSourceId, ServerId = vBare, Folder = vFolder });
        var vRefusedText = await vRefused.Content.ReadAsStringAsync();
        vLog.Add($"no helper: {(int)vRefused.StatusCode} {vRefusedText}");
        Assert.Contains("has no TrStudio helper; nothing was downloaded", vRefusedText, StringComparison.Ordinal);

        var vStart = await vAdmin.PostAsJsonAsync(ApiRoutes.Installs, new ModelInstallStartRequest { ModelName = vGiven.GetProperty("url").GetString()!, SourceId = vSourceId, ServerId = vMini, Folder = vFolder });
        var vStarted = await vStart.Content.ReadAsStringAsync();
        Assert.True(vStart.IsSuccessStatusCode, vStarted);
        var vInstallId = JsonDocument.Parse(vStarted).RootElement.GetProperty("installId").GetGuid();
        JsonElement vRow = default;
        for (var vLook = 0; vLook < 600; vLook++)
        {
            await Task.Delay(1000);
            var vList = await vAdmin.GetFromJsonAsync<JsonElement>(ApiRoutes.Installs);
            vRow = vList.EnumerateArray().First(aRow => aRow.GetProperty("installId").GetGuid() == vInstallId);
            vLog.Add($"{vRow.GetProperty("state").GetString()} {vRow.GetProperty("downloadedBytes").GetInt64()} / {vRow.GetProperty("totalBytes")} on {vRow.GetProperty("serverName")}");
            if (vRow.GetProperty("state").GetString() is "completed" or "failed" or "cancelled")
            {
                break;
            }
        }

        await File.WriteAllLinesAsync(Path.Combine(vOut, "install-log.txt"), vLog);
        await File.WriteAllTextAsync(Path.Combine(vOut, "install-row.json"), vRow.GetRawText());
        Assert.Equal("completed", vRow.GetProperty("state").GetString());
        Assert.Equal("Mini", vRow.GetProperty("serverName").GetString());

        // On the server: the helper lists the file in that models folder.
        using var vHelper = new HttpClient();
        vHelper.DefaultRequestHeaders.Add("X-TrStudio-Key", vGiven.GetProperty("key").GetString());
        var vFiles = await vHelper.GetStringAsync(vGiven.GetProperty("helper").GetString()!.TrimEnd('/') + "/models/" + vFolder);
        await File.WriteAllTextAsync(Path.Combine(vOut, "server-folder.json"), vFiles);
        Assert.Contains(vFile, vFiles, StringComparison.Ordinal);
    }
}
