using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using TrStudioUI.Components;
using TrStudioUI.Pages.Episodes;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>
/// Owner brief of 30 Nov 2026 (BRD-269 to BRD-276): the record of every call (price shown, price paid, sent, received,
/// time taken), the provider's balance before and after, the refusal of a call above the balance, the table of calls
/// with its .csv beside the MP4, and the three resolutions.
/// </summary>
public class CallRecordTests
{
    private const string UserId = "user-a";

    private static string Balances(decimal aBundled, decimal aUsd = 0m)
        => JsonSerializer.Serialize(new { data = new { accessPermitted = true, balances = new { USD = aUsd, DIEM = 0, BUNDLED_CREDITS = aBundled } } });

    private static FakeVeniceHandler Venice(decimal aBalance, int aClips = 4)
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("api_keys/rate_limits", Balances(aBalance));
        vVenice.Json("video/quote", "{\"quote\":0.98}");
        vVenice.Json("video/queue", "{\"model\":\"wan-3-0-reference-to-video\",\"queue_id\":\"q-ep\"}");
        for (byte vClip = 1; vClip <= aClips; vClip++)
        {
            vVenice.Binary("video/retrieve", new byte[] { 0, 0, 0, 24, 102, 116, 121, 112, vClip }, "video/mp4");
        }

        vVenice.Json("video/complete", "{\"success\":true}");
        return vVenice;
    }

    private static async Task<(DesktopEngine Engine, HttpClient Client)> StartAsync(FakeVeniceHandler aVenice)
    {
        var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices =>
        {
            aServices.AddHttpClient(VeniceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => aVenice);
            aServices.AddSingleton<IEpisodeComposer>(new FakeEpisodeComposer());
            aServices.AddSingleton(new InAppJobRunnerOptions { WorkerCount = 1, RetryDelays = Array.Empty<TimeSpan>() });
        });
        await vEngine.Host.Services.GetRequiredService<IKeyStore>().StoreAsync("Venice", VeniceTestKit.StoredKey);
        await vEngine.Host.Services.GetRequiredService<IProviderKeyRepository>().SetBaseUrlAsync("Venice", VeniceTestKit.StoredBaseUrl);
        vEngine.Scalar("UPDATE \"RegistryModel\" SET \"IsEnabled\" = 1 WHERE \"RegistryModelId\" IN ('venice-wan3-r2v', 'venice-wan3-i2v')");
        return (vEngine, vEngine.Client(vEngine.SignIn(UserRole.Creator, UserId)));
    }

    private static object Body(string aResolution = "720p") => new
    {
        files = new[] { new { name = "tea.json", text = LekhakSamples.Json(false) } },
        videoModelId = EpisodeService.ReferenceModelId,
        orientation = "horizontal",
        resolution = aResolution
    };

    private static async Task<JsonElement> MakeAndWaitAsync(DesktopEngine aEngine, HttpClient aClient, object aBody)
    {
        var vResponse = await aClient.PostAsJsonAsync("/api/v1/episodes", aBody);
        Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
        await aEngine.Host.Services.GetRequiredService<EpisodeRunner>().IdleAsync();
        return JsonDocument.Parse(await aClient.GetStringAsync("/api/v1/episodes")).RootElement.GetProperty("runs")[0].Clone();
    }

    /// <summary>REQ-UI-167: every video call of an episode keeps price shown, price paid, sent, received and time taken.</summary>
    [Fact(DisplayName = "REQ-UI-167 EveryCallKeepsPriceShownPaidSentReceivedAndTimeTaken")]
    public async Task EveryCallKeepsPriceShownPaidSentReceivedAndTimeTaken()
    {
        var (vEngine, vClient) = await StartAsync(Venice(50m));
        await using var _ = vEngine;
        using var __ = vClient;

        var vRun = await MakeAndWaitAsync(vEngine, vClient, Body());

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        var vCalls = vRun.GetProperty("calls").EnumerateArray().ToList();
        Assert.Equal(2, vCalls.Count);
        foreach (var vCall in vCalls)
        {
            Assert.Equal(0.98m, vCall.GetProperty("priceShownUsd").GetDecimal());
            Assert.Equal(0.98m, vCall.GetProperty("pricePaidUsd").GetDecimal());
            var vSent = vCall.GetProperty("requestSentUtc").GetDateTime();
            var vReceived = vCall.GetProperty("answerReceivedUtc").GetDateTime();
            Assert.True(vReceived >= vSent);
            Assert.True(vCall.GetProperty("timeTakenMs").GetInt64() >= 0);
            Assert.Equal("succeeded", vCall.GetProperty("outcome").GetString());
        }
    }

    /// <summary>REQ-UI-167: a Local (free) call is recorded with 0 paid, never left blank.</summary>
    [Fact(DisplayName = "REQ-UI-167 LocalCallIsRecordedAsZeroPaid")]
    public async Task LocalCallIsRecordedAsZeroPaid()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        vEngine.Scalar("UPDATE \"RegistryModel\" SET \"IsEnabled\" = 1 WHERE \"RegistryModelId\" = 'stub-echo'");
        var vOrchestrator = vEngine.Host.Services.GetRequiredService<IJobOrchestrator>();
        var vSubmit = await vOrchestrator.SubmitAsync(new JobSubmitRequest { ModelId = "stub-echo", Task = GenerationTaskType.TextToImage, Tier = GenerationTier.Fast, ParamsJson = "{\"prompt\":\"a cup of tea\"}" }, UserId);

        for (var vTry = 0; vTry < 100 && (await vOrchestrator.GetStatusAsync(vSubmit.JobId, UserId))?.State is not JobState.Succeeded; vTry++)
        {
            await Task.Delay(100);
        }

        var vLog = vEngine.Host.Services.GetRequiredService<IGenerationLogRepository>();
        var vRecord = Assert.Single(await vLog.ListByJobsAsync(new[] { vSubmit.JobId }, UserId));
        Assert.Equal(0m, vRecord.ActualCost);
        Assert.NotNull(vRecord.RequestSentUtc);
        Assert.NotNull(vRecord.AnswerReceivedUtc);
        Assert.NotNull(vRecord.DurationMs);
        Assert.Null(vRecord.BalanceBeforeUsd);
    }

    /// <summary>REQ-UI-167: a chat call's record holds the time taken from its sent and received moments.</summary>
    [Fact(DisplayName = "REQ-UI-167 ChatCallTimingGivesTimeTaken")]
    public void ChatCallTimingGivesTimeTaken()
    {
        var vSent = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
        var vTiming = new LlmCallTiming(vSent, vSent.AddSeconds(2.5), null, 126.14m, 126.13m);
        Assert.Equal(2500, vTiming.DurationMs);
    }

    /// <summary>REQ-FN-147: a paid Venice call keeps the balance read before and after it.</summary>
    [Fact(DisplayName = "REQ-FN-147 PaidCallKeepsTheBalanceBeforeAndAfter")]
    public async Task PaidCallKeepsTheBalanceBeforeAndAfter()
    {
        var (vEngine, vClient) = await StartAsync(Venice(50m));
        await using var _ = vEngine;
        using var __ = vClient;

        var vRun = await MakeAndWaitAsync(vEngine, vClient, Body());

        var vCall = vRun.GetProperty("calls")[0];
        Assert.Equal(50m, vCall.GetProperty("balanceBeforeUsd").GetDecimal());
        Assert.Equal(50m, vCall.GetProperty("balanceAfterUsd").GetDecimal());
        Assert.Equal("balance went down $1.30", CallRecordFormat.Difference(126.14m, 124.84m));
        Assert.Equal("$126.14 → $124.84 (went down $1.30)", CallRecordFormat.Balance(126.14m, 124.84m));
    }

    /// <summary>REQ-UI-168: run details and Gallery details carry the record and name the clip's length "Clip length".</summary>
    [Fact(DisplayName = "REQ-UI-168 DetailsShowTheRecordAndClipLength")]
    public void DetailsShowTheRecordAndClipLength()
    {
        var vRoot = Path.GetFullPath(Path.Combine(TestTemp.Root, "..", "..", ".."));
        var vProjects = File.ReadAllText(Path.Combine(vRoot, "src/TrStudioUI/Pages/Projects/Projects.razor"));
        var vGallery = File.ReadAllText(Path.Combine(vRoot, "src/TrStudioUI/Pages/Gallery/Gallery.razor"));
        Assert.Contains("<CallRecordLines", vProjects);
        Assert.Contains("<CallRecordLines", vGallery);
        Assert.Contains(">Clip length<", vProjects);
        Assert.DoesNotContain(">Duration<", vProjects);
        Assert.Equal("none shown", CallRecordFormat.PriceShown(null));
        Assert.Equal("$0.00", CallRecordFormat.Money(0m));
        Assert.Equal("3 min 12 s", CallRecordFormat.Taken(192_000));
        Assert.Equal(CallRecordFormat.NotGiven, CallRecordFormat.Balance(null, null));
    }

    /// <summary>REQ-UI-169: the finished episode writes a .csv of every call beside the MP4; each name carries the resolution.</summary>
    [Fact(DisplayName = "REQ-UI-169 CsvOfEveryCallIsWrittenBesideTheMp4")]
    public async Task CsvOfEveryCallIsWrittenBesideTheMp4()
    {
        var (vEngine, vClient) = await StartAsync(Venice(50m));
        await using var _ = vEngine;
        using var __ = vClient;

        var vRun = await MakeAndWaitAsync(vEngine, vClient, Body("480p"));

        var vOutput = vRun.GetProperty("outputPath").GetString()!;
        Assert.Equal("The Tea Stall - Part 1 - 480p.mp4", Path.GetFileName(vOutput));
        Assert.True(File.Exists(Path.ChangeExtension(vOutput, ".txt")));
        var vCsv = File.ReadAllLines(Path.ChangeExtension(vOutput, ".csv"));
        Assert.StartsWith("Call,Kind,What,Attempt,Model,Price shown USD,Price paid USD", vCsv[0]);
        Assert.Equal(2, vCsv.Skip(1).TakeWhile(aLine => aLine.Length > 0).Count());
        Assert.Contains(vCsv, aLine => aLine == "Total price paid USD,1.96");
        Assert.Contains(vCsv, aLine => aLine.StartsWith("First request to finished file,", StringComparison.Ordinal) && aLine.Length > "First request to finished file,".Length);
        Assert.Contains(vCsv, aLine => aLine.StartsWith("Longest call,", StringComparison.Ordinal));
        var vTotals = vRun.GetProperty("totals");
        Assert.Equal(2, vTotals.GetProperty("calls").GetInt32());
        Assert.Equal(1.96m, vTotals.GetProperty("pricePaidUsd").GetDecimal());
    }

    /// <summary>REQ-UI-170: Venice's balance is USD + DIEM + bundled credits; a provider that gives none says so, never zero.</summary>
    [Fact(DisplayName = "REQ-UI-170 VeniceBalanceIsAddedUpAndOthersAreNotGiven")]
    public void VeniceBalanceIsAddedUpAndOthersAreNotGiven()
    {
        var vVenice = ProviderBalanceReader.FromVenice(VeniceClient.ParseBalances(Balances(121.14477909m, 5m)));
        Assert.Equal(126.1448m, vVenice.AmountUsd);
        Assert.Equal("Venice balance: 126.14 USD", vVenice.Label());
        Assert.Equal("USD 5.00 · bundled credits 121.14 · DIEM 0.00", vVenice.Parts);
        var vComfy = ProviderBalanceResponse.NotGiven("ComfyUi");
        Assert.Null(vComfy.AmountUsd);
        Assert.Equal("ComfyUi balance: not given by the provider", vComfy.Label());
    }

    /// <summary>REQ-UI-171: the price before sending comes with the balance and what is missing.</summary>
    [Fact(DisplayName = "REQ-UI-171 QuoteCarriesTheBalanceAndWhatIsMissing")]
    public async Task QuoteCarriesTheBalanceAndWhatIsMissing()
    {
        var (vEngine, vClient) = await StartAsync(Venice(1.50m));
        await using var _ = vEngine;
        using var __ = vClient;

        var vQuote = JsonDocument.Parse(await (await vClient.PostAsJsonAsync("/api/v1/episodes/quote", Body())).Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(1.96m, vQuote.GetProperty("totalUsd").GetDecimal());
        Assert.Equal(1.50m, vQuote.GetProperty("balance").GetProperty("amountUsd").GetDecimal());
        Assert.Equal(0.46m, vQuote.GetProperty("missingUsd").GetDecimal());
        Assert.Equal("−$0.98 (left $9.02)", EpisodeScreenRules.BalanceCell(10m, 9.02m));
        Assert.Equal("not given", EpisodeScreenRules.BalanceCell(null, null));
    }

    /// <summary>REQ-UI-172: a call above the balance is not sent; the episode pauses with how much is missing and carries on later.</summary>
    [Fact(DisplayName = "REQ-UI-172 CallAboveTheBalanceIsNotSentAndTheEpisodePauses")]
    public async Task CallAboveTheBalanceIsNotSentAndTheEpisodePauses()
    {
        var vVenice = Venice(0.50m);
        var (vEngine, vClient) = await StartAsync(vVenice);
        await using var _ = vEngine;
        using var __ = vClient;

        var vRun = await MakeAndWaitAsync(vEngine, vClient, Body());

        Assert.Equal("Stopped", vRun.GetProperty("state").GetString());
        var vMessage = vRun.GetProperty("message").GetString()!;
        Assert.Contains("Paused before a call", vMessage);
        Assert.Contains("0.48 USD is missing", vMessage);
        Assert.Empty(vVenice.To("video/queue"));
        Assert.Equal(0, vRun.GetProperty("takes")[0].GetProperty("attempts").GetInt32());
        Assert.Contains("is missing", BalanceShortException.MessageFor("Venice", 0.98m, 0.50m));
    }

    /// <summary>REQ-FN-148: the price is offered at 480p, 720p and 1080p, and the clips are asked at the one chosen.</summary>
    [Fact(DisplayName = "REQ-FN-148 ThreeResolutionsArePricedAndTheChosenOneIsAsked")]
    public async Task ThreeResolutionsArePricedAndTheChosenOneIsAsked()
    {
        var vVenice = Venice(50m);
        var (vEngine, vClient) = await StartAsync(vVenice);
        await using var _ = vEngine;
        using var __ = vClient;

        var vQuote = JsonDocument.Parse(await (await vClient.PostAsJsonAsync("/api/v1/episodes/quote", Body("1080p"))).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(new[] { "480p", "720p", "1080p" }, vQuote.GetProperty("resolutions").EnumerateArray().Select(aPrice => aPrice.GetProperty("resolution").GetString()));
        Assert.Equal("1080p", vQuote.GetProperty("resolution").GetString());

        await MakeAndWaitAsync(vEngine, vClient, Body("1080p"));
        var vQueued = vVenice.To("video/queue").Select(aRequest => JsonDocument.Parse(aRequest.Body!).RootElement).ToList();
        Assert.NotEmpty(vQueued);
        Assert.All(vQueued, aBody => Assert.Equal("1080p", aBody.GetProperty("resolution").GetString()));
        Assert.Equal("720p", EpisodeResolutions.Normalise("4k"));
    }

    /// <summary>REQ-UI-169 (found in the paid trial, 30 Nov): a call still working shows its price shown, balance before and sent time at once.</summary>
    [Fact(DisplayName = "REQ-UI-169 CallStillWorkingShowsItsPriceAndBalance")]
    public void CallStillWorkingShowsItsPriceAndBalance()
    {
        var vJobId = Guid.NewGuid();
        var vSent = new DateTime(2026, 11, 30, 5, 58, 10, DateTimeKind.Utc);
        var vCalls = new[] { new EpisodeCall { CallIndex = 1, JobId = vJobId, Kind = "video", Label = "shots 1, 2", Attempt = 1 } };
        var vJobs = new[] { new TrStudio.Models.Entities.GenerationJob { JobId = vJobId, ModelId = "venice-wan3-r2v", CostEstimate = 1.95m, BalanceBeforeUsd = 94.74m, StartedUtc = vSent } };

        var vRow = Assert.Single(EpisodeCallTable.Rows(vCalls, Array.Empty<TrStudio.Models.Entities.GenerationLogEntry>(), vJobs));

        Assert.Equal(1.95m, vRow.PriceShownUsd);
        Assert.Equal(94.74m, vRow.BalanceBeforeUsd);
        Assert.Equal(vSent, vRow.RequestSentUtc);
        Assert.Null(vRow.PricePaidUsd);
    }

    /// <summary>REQ-FN-148 (found in the paid trial, 30 Nov): after 480p is finished, 720p and 1080p still show their own price, not $0.00.</summary>
    [Fact(DisplayName = "REQ-FN-148 FinishedResolutionDoesNotMakeTheOthersFree")]
    public async Task FinishedResolutionDoesNotMakeTheOthersFree()
    {
        var (vEngine, vClient) = await StartAsync(Venice(50m));
        await using var _ = vEngine;
        using var __ = vClient;

        await MakeAndWaitAsync(vEngine, vClient, Body("480p"));
        var vQuote = JsonDocument.Parse(await (await vClient.PostAsJsonAsync("/api/v1/episodes/quote", Body("480p"))).Content.ReadAsStringAsync()).RootElement;
        var vPrices = vQuote.GetProperty("resolutions").EnumerateArray().ToDictionary(aPrice => aPrice.GetProperty("resolution").GetString()!, aPrice => aPrice.GetProperty("totalUsd").GetDecimal());

        Assert.Equal(0m, vQuote.GetProperty("totalUsd").GetDecimal());
        Assert.Equal(0m, vPrices["480p"]);
        Assert.Equal(1.96m, vPrices["720p"]);
        Assert.Equal(1.96m, vPrices["1080p"]);
    }
}

/// <summary>Owner brief of 30 Nov 2026: this month's money limit is set in the app (Account) and replaces the configured cap for this month only.</summary>
public class MonthlyLimitTests
{
    /// <summary>REQ-UI-171: a limit saved for this month is the cap the price checks use; the route refuses nonsense.</summary>
    [Fact(DisplayName = "REQ-UI-171 MonthlyLimitSetInTheAppIsTheCapThisMonth")]
    public async Task MonthlyLimitSetInTheAppIsTheCapThisMonth()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner, "admin-a"));

        var vBefore = await vClient.GetFromJsonAsync<SpendSummaryResponse>("/api/v1/admin/spend");
        Assert.Equal(100m, vBefore!.MonthlyCapUsd);

        var vSaved = await vClient.PostAsJsonAsync("/api/v1/admin/spend/limit", new { monthlyCapUsd = 300m });
        Assert.True(vSaved.IsSuccessStatusCode, await vSaved.Content.ReadAsStringAsync());
        Assert.Equal(300m, (await vClient.GetFromJsonAsync<SpendSummaryResponse>("/api/v1/admin/spend"))!.MonthlyCapUsd);
        Assert.Equal(300m, (await vEngine.Host.Services.GetRequiredService<ISpendLedger>().EvaluateAsync(250m)).Cap);

        var vRefused = await vClient.PostAsJsonAsync("/api/v1/admin/spend/limit", new { monthlyCapUsd = 0m });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, vRefused.StatusCode);
        Assert.StartsWith("Cost:MonthlyCapUsd:", SpendLedger.MonthKey(DateTime.UtcNow));
    }
}
