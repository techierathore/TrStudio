using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>A whole Local episode in a second language, and with music, against stand-ins for the voice and ComfyUI.</summary>
public class SecondLanguageRunTests
{
    private const string UserId = "user-a";

    /// <summary>The Local test script with a Bhojpuri line on each shot but the ones named in <paramref name="aWithout"/>.</summary>
    private static string BhojpuriScript(params int[] aWithout) => BhojpuriScript(true, aWithout);

    private static string BhojpuriScript(bool aSpoken, params int[] aWithout)
    {
        var vRoot = JsonNode.Parse(LocalEpisodeRunTests.Kit.Script("Hindi", aSpoken))!;
        foreach (var vShot in vRoot["parts"]![0]!["shots"]!.AsArray())
        {
            var vNumber = vShot!["shotNumber"]!.GetValue<int>();
            if (!aWithout.Contains(vNumber))
            {
                vShot["words"] = new JsonObject { ["Bhojpuri"] = $"भोजपुरी {vNumber}" };
            }

            if (vNumber == 1)
            {
                vShot["staging"] = "Meera holds one bag in her left hand; her right hand is on the door.";
            }
        }

        return vRoot.ToJsonString();
    }

    [Fact(DisplayName = "REQ-FN-163 ABhojpuriRunIsMadeFromTheBhojpuriLines")]
    public async Task ABhojpuriRunIsMadeFromTheBhojpuriLines()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vBody = new { files = new[] { new { name = "tea.json", text = BhojpuriScript() } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "local", language = "Bhojpuri" };

        await vKit.MakeAsync(vBody);
        await vKit.WaitAsync();

        // The run is made from the Bhojpuri lines (a ComfyUI video model cannot speak, so no line is voiced on this path; the H3 path voices them).
        var vStored = (await vKit.Engine.Host.Services.GetRequiredService<IEpisodeRepository>().ListAsync(UserId, 5))[0];
        Assert.Equal("Bhojpuri", vStored.Language);
        Assert.Contains("भोजपुरी".Select(aChar => ((int)aChar).ToString("X4")).First(), vStored.ScriptJson.ToUpperInvariant().Replace("\\U", string.Empty), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-163 ABhojpuriEpisodeHasItsOwnFileNamedWithTheLanguage")]
    public async Task ABhojpuriEpisodeHasItsOwnFileNamedWithTheLanguage()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vBody = new { files = new[] { new { name = "tea.json", text = BhojpuriScript(false) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "none", language = "Bhojpuri" };

        await vKit.MakeAsync(vBody);
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        Assert.Equal("Bhojpuri", vRun.GetProperty("language").GetString());
        Assert.Equal("Bhojpuri lines are checked as Hindi, the nearest language the speech check knows.", vRun.GetProperty("checkedAs").GetString());
        var vPath = vRun.GetProperty("outputPath").GetString()!;
        Assert.Contains(" - Part 1 - Bhojpuri - ", Path.GetFileName(vPath), StringComparison.Ordinal);
        Assert.Contains("(Bhojpuri)", await File.ReadAllTextAsync(Path.ChangeExtension(vPath, ".txt")), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-163 TheSecondLanguageReusesTheCharactersAndPictures")]
    public async Task TheSecondLanguageReusesTheCharactersAndPictures()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        await vKit.MakeAsync(new { files = new[] { new { name = "tea.json", text = BhojpuriScript(false) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "none" });
        await vKit.WaitAsync();
        var vFirstPictures = vKit.Orchestrator.Sent.Count(aSent => aSent.ModelId == "local-pic-a");

        await vKit.MakeAsync(new { files = new[] { new { name = "tea.json", text = BhojpuriScript(false) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "none", language = "Bhojpuri" });
        var vList = await vKit.WaitAsync();

        Assert.True(vList.GetProperty("state").GetString() == "Succeeded", vList.GetProperty("message").ToString());
        // The characters' two pictures were made once; the second language makes none of them again.
        var vCharacterPictures = vKit.Orchestrator.Sent.Where(aSent => aSent.ModelId == "local-pic-a").Select(aSent => aSent.Params.GetProperty("prompt").GetString()).Count(aPrompt => aPrompt!.Contains("Front-facing portrait", StringComparison.Ordinal));
        Assert.Equal(2, vCharacterPictures);
        Assert.True(vFirstPictures >= 2);
        var vRuns = JsonDocument.Parse(await vKit.Client.GetStringAsync("/api/v1/episodes")).RootElement.GetProperty("runs");
        Assert.Equal(2, vRuns.GetArrayLength());
        Assert.Equal(2, vRuns.EnumerateArray().Select(aRun => aRun.GetProperty("outputPath").GetString()).Distinct().Count());
    }

    [Fact(DisplayName = "REQ-FN-163 ALanguageWithMissingLinesIsRefusedAndNothingIsSent")]
    public async Task ALanguageWithMissingLinesIsRefusedAndNothingIsSent()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vBody = new { files = new[] { new { name = "tea.json", text = BhojpuriScript(2, 4) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "local", language = "Bhojpuri" };

        var vResponse = await vKit.Client.PostAsJsonAsyncForTest("/api/v1/episodes", vBody);

        var vText = await vResponse.Content.ReadAsStringAsync();
        Assert.False(vResponse.IsSuccessStatusCode, vText);
        Assert.Contains("Part 1, shot 2", vText, StringComparison.Ordinal);
        Assert.Contains("Part 1, shot 4", vText, StringComparison.Ordinal);
        Assert.DoesNotContain("shot 1", vText, StringComparison.Ordinal);
        Assert.Empty(vKit.Orchestrator.Sent);
        Assert.Empty(vKit.Voice.Lines);
    }

    [Fact(DisplayName = "REQ-UI-187 TheStagingReachesTheShotsPicturePrompt")]
    public async Task TheStagingReachesTheShotsPicturePrompt()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();

        await vKit.MakeAsync(new { files = new[] { new { name = "tea.json", text = BhojpuriScript(false) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "none" });
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        var vFacePrompts = vKit.Orchestrator.Sent.Where(aSent => aSent.ModelId == "local-face").Select(aSent => aSent.Params.GetProperty("prompt").GetString()!).ToList();
        Assert.Contains("Where things and hands are: Meera holds one bag in her left hand; her right hand is on the door.", vFacePrompts[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Where things and hands are", vFacePrompts[1], StringComparison.Ordinal);
    }

    private sealed class AceStepComfy : HttpMessageHandler
    {
        public List<string> Posted { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            HttpResponseMessage vAnswer = vPath switch
            {
                "/object_info" => Json("{\"CheckpointLoaderSimple\":{\"input\":{\"required\":{\"ckpt_name\":[[\"ace_step_1.5_turbo_aio.safetensors\"]]}}},\"TextEncodeAceStepAudio1.5\":{},\"EmptyAceStep1.5LatentAudio\":{}}"),
                "/prompt" => Json(RecordPost(aRequest)),
                "/queue" => Json("{\"queue_running\":[],\"queue_pending\":[]}"),
                "/view" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes("ID3-a-tune")) },
                _ when vPath.StartsWith("/history/", StringComparison.Ordinal) => Json("{\"p1\":{\"status\":{\"status_str\":\"success\",\"completed\":true},\"outputs\":{\"8\":{\"audio\":[{\"filename\":\"trstudio-music_00001_.mp3\",\"subfolder\":\"audio\",\"type\":\"output\"}]}}}}"),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            };
            return Task.FromResult(vAnswer);
        }

        private string RecordPost(HttpRequestMessage aRequest)
        {
            Posted.Add(aRequest.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return "{\"prompt_id\":\"p1\"}";
        }

        private static HttpResponseMessage Json(string aText) => new(HttpStatusCode.OK) { Content = new StringContent(aText, Encoding.UTF8, "application/json") };
    }

    [Fact(DisplayName = "REQ-UI-188 AnEpisodeWithMusicGetsOneTuneKeptForACarryOn")]
    public async Task AnEpisodeWithMusicGetsOneTuneKeptForACarryOn()
    {
        var vComfy = new AceStepComfy();
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync(aServices =>
        {
            aServices.AddSingleton(new ComfyUiOptions { BaseUrl = "http://comfy.test" });
            aServices.AddHttpClient(ComfyApiClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => vComfy);
        });

        await vKit.MakeAsync(new { files = new[] { new { name = "tea.json", text = LocalEpisodeRunTests.Kit.Script("Hindi", false) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "none", music = true });
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        Assert.True(vRun.GetProperty("music").GetBoolean());
        var vPost = Assert.Single(vComfy.Posted);
        Assert.Contains("TextEncodeAceStepAudio1.5", vPost, StringComparison.Ordinal);
        Assert.Contains("[Instrumental]", vPost, StringComparison.Ordinal);
        // The finished file is asked to carry the tune, ducked under the shots that have a line (none here).
        var vComposition = Assert.Single(vKit.Composer.Calls);
        Assert.NotNull(vComposition.Music);
        Assert.True(File.Exists(vComposition.Music!.AudioPath));
        Assert.Empty(vComposition.Music.Speech);
        // A carried-on run keeps its tune: the maker is asked again and sends nothing.
        var vServices = vKit.Engine.Host.Services;
        var vRepository = vServices.GetRequiredService<IEpisodeRepository>();
        var vStored = (await vRepository.ListAsync(UserId, 5))[0];
        var vCalls = (await vRepository.ListCallsAsync(vStored.EpisodeRunId, UserId)).ToList();
        var vAgain = await vServices.GetRequiredService<EpisodeMusicMaker>().EnsureAsync(vStored, vCalls, vComposition.Segments.Sum(aSegment => aSegment.Seconds), CancellationToken.None);
        Assert.Equal(vComposition.Music.AudioPath, vAgain.Path);
        Assert.Single(vComfy.Posted);
        Assert.Single(vCalls, aCall => aCall.StepKey == EpisodeMusicMaker.StepKey);
    }

    [Fact(DisplayName = "REQ-UI-188 NoMusicModelMeansNoTuneAndTheEpisodeStillFinishes")]
    public async Task NoMusicModelMeansNoTuneAndTheEpisodeStillFinishes()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync(aServices =>
        {
            aServices.AddSingleton(new ComfyUiOptions { BaseUrl = "http://comfy.test" });
            aServices.AddHttpClient(ComfyApiClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new NoAceStepComfy());
        });

        await vKit.MakeAsync(new { files = new[] { new { name = "tea.json", text = LocalEpisodeRunTests.Kit.Script("Hindi", false) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "horizontal", captions = false, voice = "none", music = true });
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        Assert.Contains("no music", vRun.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Null(Assert.Single(vKit.Composer.Calls).Music);
    }

    private sealed class NoAceStepComfy : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"CheckpointLoaderSimple\":{\"input\":{\"required\":{\"ckpt_name\":[[\"other.safetensors\"]]}}}}", Encoding.UTF8, "application/json") });
    }
}

internal static class HttpTestExtensions
{
    public static Task<HttpResponseMessage> PostAsJsonAsyncForTest(this HttpClient aClient, string aUrl, object aBody)
        => System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(aClient, aUrl, aBody);
}
