using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Security;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.RunPod.Pods;

/// <summary>
/// A RunPod computer running ComfyUI, started, watched and stopped from TrStudio (BRD-321 to BRD-324, BRD-326, owner of 10 Dec 2026).
/// Start finds RunPod's official ComfyUI template in RunPod's own list, makes a password for its ComfyUI, and asks RunPod for a pod on
/// the card picked with only ComfyUI's port open and no storage that outlives it. Once its ComfyUI answers with that password, the
/// computer joins the ComfyUI server list. It is stopped (removed, so nothing keeps billing) by Stop, after the idle minutes, or when the
/// month's cap is reached, and RunPod itself stops it at the idle time if TrStudio is closed. Its cost goes into the month's spend.
/// Nothing here is an address, a card name or a price: each comes from RunPod or from the settings (what was saved in the library,
/// else the app's settings file, BRD-329).
/// </summary>
public sealed class RunPodComputerService
{
    /// <summary>What is shown while no RunPod key is connected.</summary>
    public const string NotConfiguredMessage = "RunPod is not connected: paste your RunPod key on RunPod & Ops and press Connect.";

    /// <summary>What is shown when the settings hold no address for a port on a computer.</summary>
    public const string NoPortAddressMessage = "The app's settings have no address for a port on a RunPod computer, so nothing can be started.";

    /// <summary>The setting that keeps the idle minutes.</summary>
    public const string IdleMinutesKey = "RunPod:IdleMinutes";

    /// <summary>The setting that keeps the address form of a port on a computer.</summary>
    public const string PortAddressKey = "RunPod:PortAddress";

    /// <summary>The setting that keeps the cards to try when the key may not read RunPod's card list.</summary>
    public const string FallbackCardsKey = "RunPod:FallbackCards";

    /// <summary>The setting that keeps the ComfyUI image used when the key may not read RunPod's template list.</summary>
    public const string FallbackImageKey = "RunPod:FallbackImage";

    /// <summary>The name every computer TrStudio starts begins with.</summary>
    public const string PodNamePrefix = "trstudio-comfyui";

    /// <summary>The idle minutes until the owner sets others.</summary>
    public const int DefaultIdleMinutes = 15;

    /// <summary>The words looked for in RunPod's template list.</summary>
    public const string TemplateSearch = "comfyui";

    /// <summary>ComfyUI's own port inside the computer (the template's).</summary>
    public const int ComfyPort = 8188;

    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly IRunPodPodApi objApi;
    private readonly IDbConnectionFactory objDb;
    private readonly IKeyProtector? objProtector;
    private readonly IAppSettingStore objSettings;
    private readonly ComfyServerStore? objServers;
    private readonly ISpendLedger? objLedger;
    private readonly RunPodOptions? objOptions;
    private readonly IHttpClientFactory objHttp;
    private readonly ILogger<RunPodComputerService> objLogger;
    private readonly SemaphoreSlim objGate = new(1, 1);

    /// <summary>Creates the service.</summary>
    public RunPodComputerService(
        IRunPodPodApi aApi,
        IDbConnectionFactory aDb,
        IAppSettingStore aSettings,
        IHttpClientFactory aHttp,
        ILogger<RunPodComputerService> aLogger,
        IKeyProtector? aProtector = null,
        IComfyServerStore? aServers = null,
        ISpendLedger? aLedger = null,
        RunPodOptions? aOptions = null)
    {
        objApi = aApi;
        objDb = aDb;
        objSettings = aSettings;
        objHttp = aHttp;
        objLogger = aLogger;
        objProtector = aProtector;
        objServers = aServers as ComfyServerStore;
        objLedger = aLedger;
        objOptions = aOptions;
    }

    /// <summary>
    /// Run once for a computer's server row when it reaches Running: the server's Test, so what is on it is read (set by the module
    /// to <see cref="ComfyServerService.TestAsync"/>).
    /// </summary>
    public Func<Guid, CancellationToken, Task>? ServerJoined { get; set; }

    /// <summary>The time now; tests move it.</summary>
    public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

    /// <summary>The user the computer's spend is recorded for.</summary>
    public string SpendUserId { get; set; } = "owner";

    private sealed class Row
    {
        public string PodId { get; set; } = string.Empty;
        public string CardId { get; set; } = string.Empty;
        public string CardName { get; set; } = string.Empty;
        public double PricePerHour { get; set; }
        public string? PasswordEnc { get; set; }
        public string? ServerId { get; set; }
        public DateTime StartedUtc { get; set; }
        public DateTime LastUsedUtc { get; set; }
        public DateTime? EndedUtc { get; set; }
        public string EndNote { get; set; } = string.Empty;
        public double CostUsd { get; set; }
        public long SpendRecorded { get; set; }
    }

    /// <summary>The idle minutes and the port address form kept in settings.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The values.</returns>
    public async Task<(int IdleMinutes, string PortAddress)> ReadSettingsAsync(CancellationToken aCancellationToken = default)
    {
        var vIdle = int.TryParse(await objSettings.GetAsync(IdleMinutesKey, aCancellationToken).ConfigureAwait(false), out var vMinutes) && vMinutes > 0 ? vMinutes : DefaultIdleMinutes;
        var vPort = await SavedOrDefaultAsync(PortAddressKey, objOptions?.DefaultPortAddress, aCancellationToken).ConfigureAwait(false);
        return (vIdle, vPort);
    }

    private async Task<string> SavedOrDefaultAsync(string aKey, string? aDefault, CancellationToken aCancellationToken)
    {
        var vSaved = (await objSettings.GetAsync(aKey, aCancellationToken).ConfigureAwait(false) ?? string.Empty).Trim();
        return vSaved.Length > 0 ? vSaved : (aDefault ?? string.Empty).Trim();
    }

    /// <summary>Keeps the idle minutes and the port address form.</summary>
    /// <param name="aRequest">The values typed.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A plain message; empty when kept.</returns>
    public async Task<string> SaveSettingsAsync(RunPodComputerSettingsRequest aRequest, CancellationToken aCancellationToken = default)
    {
        if (aRequest.IdleMinutes is < 1 or > 240)
        {
            return "Type the idle minutes as a number from 1 to 240.";
        }

        var vPort = (aRequest.PortAddress ?? string.Empty).Trim();
        if (vPort.Length > 0 && (!vPort.Contains("{pod}", StringComparison.Ordinal) || !vPort.Contains("{port}", StringComparison.Ordinal)
            || !ComfyServerStore.IsAddress(vPort.Replace("{pod}", "p", StringComparison.Ordinal).Replace("{port}", "1", StringComparison.Ordinal))))
        {
            return "Type the address of a port on a RunPod computer with {pod} and {port} in it, as the usage guide shows.";
        }

        await objSettings.SetAsync(IdleMinutesKey, aRequest.IdleMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture), aCancellationToken).ConfigureAwait(false);
        if (aRequest.PortAddress is not null)
        {
            await objSettings.SetAsync(PortAddressKey, vPort, aCancellationToken).ConfigureAwait(false);
        }

        if (aRequest.FallbackCards is not null)
        {
            await objSettings.SetAsync(FallbackCardsKey, string.Join(",", SplitCards(aRequest.FallbackCards)), aCancellationToken).ConfigureAwait(false);
        }

        if (aRequest.FallbackImage is not null)
        {
            await objSettings.SetAsync(FallbackImageKey, aRequest.FallbackImage.Trim(), aCancellationToken).ConfigureAwait(false);
        }

        return string.Empty;
    }

    private static IReadOnlyList<string> SplitCards(string? aText)
        => (aText ?? string.Empty).Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();

    // A fallback entry can supply "id|memory in GB" when RunPod denies catalogue access. Only the id goes to RunPod.
    private static RunPodGpu FallbackCard(string aEntry)
    {
        var vParts = aEntry.Split('|', 2, StringSplitOptions.TrimEntries);
        var vMemory = vParts.Length == 2 && int.TryParse(vParts[1], out var vGb) && vGb > 0 ? vGb : 0;
        return new RunPodGpu(vParts[0], vParts[0], vMemory, null, string.Empty);
    }

    private static int ContainerDiskGb(RunPodGpu aGpu, RunPodTemplate aTemplate)
    {
        // Keep the template's allowance on the disposable disk. Large cards need both video sets (~105 GB)
        // plus room for downloads, temporary files and output. No volume is attached.
        var vBase = Math.Max(aTemplate.Disk, 1) + aTemplate.PersistentGb;
        return aGpu.MemoryGb >= 80 ? Math.Max(200, vBase + 150) : vBase + 30;
    }

    private async Task<(IReadOnlyList<string> Cards, string Image)> ReadFallbackAsync(CancellationToken aCancellationToken)
        => (SplitCards(await SavedOrDefaultAsync(FallbackCardsKey, objOptions?.DefaultCards, aCancellationToken).ConfigureAwait(false)),
            await SavedOrDefaultAsync(FallbackImageKey, objOptions?.DefaultImage, aCancellationToken).ConfigureAwait(false));

    /// <summary>
    /// The cards offered: RunPod's own list with prices, or, when the key may not read it (catalog:read), the cards from settings
    /// with no price (RunPod gives the price once started).
    /// </summary>
    private async Task<(IReadOnlyList<RunPodGpu> Cards, bool FromSettings)> CardsAsync(CancellationToken aCancellationToken)
    {
        try
        {
            return (await objApi.ListGpusAsync(aCancellationToken).ConfigureAwait(false), false);
        }
        catch (RunPodApiException vException) when (vException.Status == 403)
        {
            var (vCards, _) = await ReadFallbackAsync(aCancellationToken).ConfigureAwait(false);
            return (vCards.Select(FallbackCard).DistinctBy(aCard => aCard.Id).ToList(), true);
        }
    }

    /// <summary>Everything the card on RunPod &amp; Ops shows: balance, spend rate, cards with prices, settings and the computer.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The overview.</returns>
    public async Task<RunPodComputerOverview> GetOverviewAsync(CancellationToken aCancellationToken = default)
    {
        var (vIdle, vPort) = await ReadSettingsAsync(aCancellationToken).ConfigureAwait(false);
        var vOverview = new RunPodComputerOverview { Configured = objApi.IsConfigured, IdleMinutes = vIdle, PortAddress = vPort };
        if (objLedger is not null)
        {
            var vSummary = await objLedger.GetSummaryAsync(aCancellationToken).ConfigureAwait(false);
            vOverview.MonthSpent = vSummary.SpentToDateUsd;
            vOverview.MonthCap = vSummary.MonthlyCapUsd;
        }

        vOverview.Computer = await ViewAsync(await CurrentRowAsync(aCancellationToken).ConfigureAwait(false), aCancellationToken).ConfigureAwait(false)
            ?? await LastEndedViewAsync(aCancellationToken).ConfigureAwait(false);
        if (!objApi.IsConfigured)
        {
            vOverview.Message = NotConfiguredMessage;
            return vOverview;
        }

        try
        {
            var (vBalance, vMode) = await objApi.GetBalanceAsync(aCancellationToken).ConfigureAwait(false);
            vOverview.Balance = vBalance;
            vOverview.BillingMode = vMode;
            vOverview.SpendRatePerHour = await objApi.GetSpendRateAsync(aCancellationToken).ConfigureAwait(false);
            var (vFallbackCards, vFallbackImage) = await ReadFallbackAsync(aCancellationToken).ConfigureAwait(false);
            vOverview.FallbackCards = string.Join(", ", vFallbackCards);
            vOverview.FallbackImage = vFallbackImage;
            var (vGpus, vFromSettings) = await CardsAsync(aCancellationToken).ConfigureAwait(false);
            vOverview.CardsFromSettings = vFromSettings;
            if (vFromSettings)
            {
                vOverview.Cards = vGpus.Select(aGpu => new RunPodCardView
                {
                    Id = aGpu.Id,
                    Name = aGpu.Name,
                    MemoryGb = aGpu.MemoryGb,
                    Label = aGpu.MemoryGb > 0 ? $"{aGpu.Name} · {aGpu.MemoryGb} GB" : aGpu.Name
                }).ToList();
                vOverview.Message = vPort.Length == 0 ? NoPortAddressMessage : string.Empty;
                return vOverview;
            }

            vOverview.Cards = vGpus
                .Where(aGpu => aGpu.SecurePrice is > 0m && !string.Equals(aGpu.Availability, "NONE", StringComparison.OrdinalIgnoreCase))
                .OrderBy(aGpu => aGpu.SecurePrice)
                .Select(aGpu => new RunPodCardView
                {
                    Id = aGpu.Id,
                    Name = aGpu.Name,
                    MemoryGb = aGpu.MemoryGb,
                    PricePerHour = aGpu.SecurePrice ?? 0m,
                    Availability = aGpu.Availability,
                    Label = $"{aGpu.Name} · {aGpu.MemoryGb} GB · {Money(aGpu.SecurePrice ?? 0m)} an hour" + (aGpu.Availability.Length > 0 ? " · " + aGpu.Availability.ToLowerInvariant() + " availability" : string.Empty)
                })
                .ToList();
            vOverview.Message = vPort.Length == 0 ? NoPortAddressMessage : string.Empty;
        }
        catch (RunPodApiException vException)
        {
            vOverview.Message = vException.Message;
        }

        return vOverview;
    }

    /// <summary>
    /// Starts a computer on a card (BRD-321): refused while one runs, when the port address is not set, when the balance is under an
    /// hour of the card, or when the month's cap would be passed in the idle minutes (BRD-323).
    /// </summary>
    /// <param name="aCardId">RunPod's id for the card.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<RunPodComputerActionResult> StartAsync(string aCardId, CancellationToken aCancellationToken = default)
    {
        await objGate.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            if (!objApi.IsConfigured)
            {
                return new RunPodComputerActionResult { Message = NotConfiguredMessage };
            }

            if (await CurrentRowAsync(aCancellationToken).ConfigureAwait(false) is { } vRunning)
            {
                return new RunPodComputerActionResult { Message = "A RunPod computer is already running. Stop it first.", Computer = await ViewAsync(vRunning, aCancellationToken).ConfigureAwait(false) };
            }

            var (vIdle, vPort) = await ReadSettingsAsync(aCancellationToken).ConfigureAwait(false);
            if (vPort.Length == 0)
            {
                return new RunPodComputerActionResult { Message = NoPortAddressMessage };
            }

            if (objProtector is null || objServers is null)
            {
                return new RunPodComputerActionResult { Message = "The RunPod computer's password cannot be kept safely on this computer, so nothing was started." };
            }

            var (vCards, vFromSettings) = await CardsAsync(aCancellationToken).ConfigureAwait(false);
            var vGpu = vCards.FirstOrDefault(aGpu => aGpu.Id == aCardId);
            if (vGpu is null || (!vFromSettings && (vGpu.SecurePrice is not > 0m || string.Equals(vGpu.Availability, "NONE", StringComparison.OrdinalIgnoreCase))))
            {
                return new RunPodComputerActionResult { Message = "RunPod does not offer that card now. Pick another." };
            }

            var vPrice = vGpu.SecurePrice ?? 0m;
            var (vBalance, _) = await objApi.GetBalanceAsync(aCancellationToken).ConfigureAwait(false);
            if ((vPrice > 0m && vBalance < vPrice) || vBalance <= 0m)
            {
                return new RunPodComputerActionResult { Message = $"The RunPod balance ({Money(vBalance)}) is under one hour of this card ({Money(vPrice)}). RunPod needs an hour of credit to start it." };
            }

            if (objLedger is not null && await CapRefusalAsync(vPrice, vIdle, aCancellationToken).ConfigureAwait(false) is { } vRefusal)
            {
                return new RunPodComputerActionResult { Message = vRefusal };
            }

            RunPodTemplate? vTemplate;
            try
            {
                vTemplate = (await objApi.FindTemplatesAsync(TemplateSearch, aCancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(aTemplate => aTemplate.Name.Contains("ComfyUI", StringComparison.OrdinalIgnoreCase) && aTemplate.Image.Contains(TemplateSearch, StringComparison.OrdinalIgnoreCase));
            }
            catch (RunPodApiException vException) when (vException.Status == 403)
            {
                // The key may not read RunPod's template list: the image from settings is used, with room for ComfyUI and models.
                var (_, vImage) = await ReadFallbackAsync(aCancellationToken).ConfigureAwait(false);
                vTemplate = vImage.Length > 0 ? new RunPodTemplate(string.Empty, "ComfyUI", vImage, 50, 0) : null;
            }

            if (vTemplate is null)
            {
                return new RunPodComputerActionResult { Message = "No ComfyUI template could be found in RunPod's list (and no ComfyUI image is kept in settings), so nothing was started." };
            }

            var vPassword = NewPassword();
            var vNow = UtcNow();
            var vCuda = Regex.Match(vTemplate.Image, @"cuda(\d+\.\d+)", RegexOptions.IgnoreCase);
            var vCreate = new RunPodCreate(
                $"{PodNamePrefix}-{vNow:MMdd-HHmm}",
                vTemplate.Image,
                vGpu.Id,
                ContainerDiskGb(vGpu, vTemplate),
                new[] { $"{ComfyPort}/http" },
                new Dictionary<string, string> { ["COMFYUI_PASSWORD"] = vPassword, ["FILEBROWSER_PASSWORD"] = NewPassword() },
                // The first start pulls the image and sets ComfyUI up; RunPod stops it by itself if nothing answers by then.
                vNow.AddMinutes(Math.Max(vIdle, 45)),
                vCuda.Success ? vCuda.Groups[1].Value : string.Empty);
            var vPod = await objApi.CreatePodAsync(vCreate, aCancellationToken).ConfigureAwait(false);
            // Kept first: whatever happens next, Stop can reach the computer.
            using (var vConnection = await objDb.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false))
            {
                await vConnection.ExecuteAsync(new CommandDefinition(
                    """INSERT INTO "RunPodComputer" ("PodId", "CardId", "CardName", "PricePerHour", "PasswordEnc", "StartedUtc", "LastUsedUtc") VALUES (@aPodId, @aCardId, @aCardName, @aPrice, @aPassword, @aNow, @aNow)""",
                    new { aPodId = vPod.Id, aCardId = vGpu.Id, aCardName = vGpu.Name, aPrice = (double)(vPod.CostPerHour > 0m ? vPod.CostPerHour : vPrice), aPassword = Seal(vPassword), aNow = vNow },
                    cancellationToken: aCancellationToken)).ConfigureAwait(false);
            }

            if (vPrice <= 0m && vPod.CostPerHour > 0m && objLedger is not null && await CapRefusalAsync(vPod.CostPerHour, vIdle, aCancellationToken).ConfigureAwait(false) is { } vLateRefusal)
            {
                // The price was known only once started (cards from settings): over the cap, it is removed at once.
                var vTracked = await CurrentRowAsync(aCancellationToken).ConfigureAwait(false);
                var vGone = vTracked is not null && await StopRowAsync(vTracked, "Removed at once: it would pass the month's cap.", aCancellationToken).ConfigureAwait(false);
                return vGone
                    ? new RunPodComputerActionResult { Message = vLateRefusal + " It was removed at once." }
                    : new RunPodComputerActionResult { Message = vLateRefusal + " But RunPod did not confirm its removal, so it may still be billing. Press Stop.", Computer = await ViewAsync(vTracked, aCancellationToken).ConfigureAwait(false) };
            }

            objLogger.LogInformation("RunPod computer {PodId} started on {Card} from template {Template}", vPod.Id, vGpu.Name, vTemplate.Name);
            return new RunPodComputerActionResult { Done = true, Message = $"Starting on {vGpu.Name} at {Money(vPod.CostPerHour > 0m ? vPod.CostPerHour : vPrice)} an hour. The first start takes some minutes; it joins the ComfyUI servers when its ComfyUI answers.", Computer = await ViewAsync(await CurrentRowAsync(aCancellationToken).ConfigureAwait(false), aCancellationToken).ConfigureAwait(false) };
        }
        catch (RunPodApiException vException)
        {
            // RunPod runs out of one card from time to time; its own words do not say what to do.
            return new RunPodComputerActionResult
            {
                Message = vException.Message.Contains("no longer any instances", StringComparison.OrdinalIgnoreCase)
                    ? "Not started: RunPod has none of that card free just now. Pick another card in the list and press Start."
                    : "Not started: " + vException.Message
            };
        }
        finally
        {
            objGate.Release();
        }
    }

    private async Task TestJoinedServerAsync(Guid aServerId, CancellationToken aCancellationToken)
    {
        if (ServerJoined is null)
        {
            return;
        }

        try
        {
            await ServerJoined(aServerId, aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            // The computer is running and listed; Test can be pressed again on Hardware & Setup.
            objLogger.LogWarning("The RunPod computer's server could not be tested: {Reason}", vException.GetType().Name);
        }
    }

    private async Task<string?> CapRefusalAsync(decimal aPrice, int aIdle, CancellationToken aCancellationToken)
    {
        var vGuard = await objLedger!.EvaluateAsync(aPrice * aIdle / 60m, aCancellationToken).ConfigureAwait(false);
        return vGuard.WouldExceed
            ? $"Not started: the month's spend is {Money(vGuard.SpentToDate)} of the {Money(vGuard.Cap)} cap, and {aIdle} minutes of this card ({Money(aPrice * aIdle / 60m)}) would pass it."
            : null;
    }

    /// <summary>
    /// One look at the computer (the watcher calls it, and so does the card): its state from RunPod; once its ComfyUI answers, it joins
    /// the server list; a job or queue on it counts as use; idle past the minutes, or the month's cap reached, stops it (BRD-322, BRD-323).
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The computer, or null when none runs.</returns>
    public async Task<RunPodComputerView?> RefreshAsync(CancellationToken aCancellationToken = default)
    {
        var vRow = await CurrentRowAsync(aCancellationToken).ConfigureAwait(false);
        if (vRow is null || !objApi.IsConfigured)
        {
            return null;
        }

        RunPodPod? vPod;
        try
        {
            vPod = await objApi.GetPodAsync(vRow.PodId, aCancellationToken).ConfigureAwait(false);
        }
        catch (RunPodApiException vException)
        {
            objLogger.LogWarning("RunPod computer {PodId} could not be read: {Message}", vRow.PodId, vException.Message);
            return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
        }

        if (vPod is null || vPod.Status is "EXITED" or "TERMINATED" or "ERROR")
        {
            var vWhy = vPod?.Status switch
            {
                "ERROR" => "RunPod reported an error on it.",
                "EXITED" => "RunPod stopped it.",
                _ => "RunPod no longer has it."
            };
            if (vPod?.Status is "EXITED" or "ERROR" && !await RemovePodAsync(vRow.PodId, aCancellationToken).ConfigureAwait(false))
            {
                return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
            }

            await EndAsync(vRow, vPod, vWhy, aCancellationToken).ConfigureAwait(false);
            return null;
        }

        var (vIdle, vPort) = await ReadSettingsAsync(aCancellationToken).ConfigureAwait(false);
        var vNow = UtcNow();
        if (vPod.Status == "RUNNING" && vPort.Length > 0)
        {
            var vAddress = vPort.Replace("{pod}", vRow.PodId, StringComparison.Ordinal).Replace("{port}", ComfyPort.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            var vPassword = Unseal(vRow.PasswordEnc);
            ComfyServerPasswords.Remember(vAddress, vPassword);
            var (vAnswers, vBusy) = await ProbeComfyAsync(vAddress, aCancellationToken).ConfigureAwait(false);
            if (vAnswers && vRow.ServerId is null && objServers is not null)
            {
                var vServerId = await objServers.SaveRunPodAsync("RunPod · " + vRow.CardName, vAddress, vPassword, vRow.PodId, aCancellationToken).ConfigureAwait(false);
                vRow.ServerId = vServerId.ToString();
                await ExecuteAsync("""UPDATE "RunPodComputer" SET "ServerId" = @aServerId, "LastUsedUtc" = @aNow WHERE "PodId" = @aPodId""", new { aServerId = vRow.ServerId, aNow = vNow, aPodId = vRow.PodId }, aCancellationToken).ConfigureAwait(false);
                vRow.LastUsedUtc = vNow;
                objLogger.LogInformation("RunPod computer {PodId} answers and joined the ComfyUI servers", vRow.PodId);
                await TestJoinedServerAsync(vServerId, aCancellationToken).ConfigureAwait(false);
            }

            if (vBusy)
            {
                await TouchAsync(vRow.PodId, aCancellationToken).ConfigureAwait(false);
                vRow.LastUsedUtc = vNow;
            }

            if (vAnswers || vRow.ServerId is not null)
            {
                // RunPod stops it by itself at the idle time if TrStudio is closed (BRD-323).
                var vStopAt = vRow.LastUsedUtc.AddMinutes(vIdle);
                if (vPod.StopAt is null || Math.Abs((vPod.StopAt.Value - vStopAt).TotalMinutes) >= 1)
                {
                    try
                    {
                        await objApi.SetStopAtAsync(vRow.PodId, vStopAt < vNow.AddMinutes(1) ? vNow.AddMinutes(1) : vStopAt, aCancellationToken).ConfigureAwait(false);
                    }
                    catch (RunPodApiException vException)
                    {
                        objLogger.LogWarning("RunPod computer {PodId}: the stop time could not be moved: {Message}", vRow.PodId, vException.Message);
                    }
                }

                if (vNow - vRow.LastUsedUtc >= TimeSpan.FromMinutes(vIdle))
                {
                    return await StopRowAsync(vRow, $"Stopped after {vIdle} idle minutes.", aCancellationToken).ConfigureAwait(false)
                        ? null : await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
                }
            }
        }

        if (objLedger is not null)
        {
            var vSummary = await objLedger.GetSummaryAsync(aCancellationToken).ConfigureAwait(false);
            var vCost = CostOf(vRow, vNow);
            if (vSummary.MonthlyCapUsd > 0m && vSummary.SpentToDateUsd + vCost >= vSummary.MonthlyCapUsd)
            {
                return await StopRowAsync(vRow, $"Stopped: the month's cap of {Money(vSummary.MonthlyCapUsd)} was reached.", aCancellationToken).ConfigureAwait(false)
                    ? null : await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
            }
        }

        var vView = await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
        if (vView is not null)
        {
            vView.State = vPod.Status == "RUNNING" ? (vRow.ServerId is null ? "Starting" : "Running") : "Starting";
            vView.StopsAtUtc = vPod.StopAt;
            if (vPod.CostPerHour > 0m)
            {
                vView.PricePerHour = vPod.CostPerHour;
            }
        }

        return vView;
    }

    /// <summary>
    /// The warning shown when TrStudio closes with a computer running (BRD-323), or null when none runs. Read from the local database
    /// only, so it is quick enough for the moment the window closes.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The sentence, or null.</returns>
    public async Task<string?> RunningWarningAsync(CancellationToken aCancellationToken = default)
    {
        var vRow = await CurrentRowAsync(aCancellationToken).ConfigureAwait(false);
        if (vRow is null)
        {
            return null;
        }

        var (vIdle, _) = await ReadSettingsAsync(aCancellationToken).ConfigureAwait(false);
        var vStopsAt = vRow.LastUsedUtc.AddMinutes(vIdle).ToLocalTime();
        return $"A RunPod computer is still running ({vRow.CardName}, {Money((decimal)vRow.PricePerHour)} an hour, {Money(CostOf(vRow, UtcNow()))} so far). " +
            $"RunPod stops it by itself at about {vStopsAt:HH:mm}. To stop it now, open TrStudio and press Stop on RunPod & Ops.";
    }

    /// <summary>Counts as use of the computer now (a job, an install), so the idle minutes start again.</summary>
    /// <param name="aPodId">RunPod's id for the computer.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public Task TouchAsync(string aPodId, CancellationToken aCancellationToken = default)
        => ExecuteAsync("""UPDATE "RunPodComputer" SET "LastUsedUtc" = @aNow WHERE "PodId" = @aPodId AND "EndedUtc" IS NULL""", new { aNow = UtcNow(), aPodId }, aCancellationToken);

    /// <summary>Stops the computer: RunPod removes it, so nothing of it is kept and nothing bills (BRD-321).</summary>
    /// <param name="aNote">Why, in plain words.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<RunPodComputerActionResult> StopAsync(string aNote = "Stopped from RunPod & Ops.", CancellationToken aCancellationToken = default)
    {
        await objGate.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            var vRow = await CurrentRowAsync(aCancellationToken).ConfigureAwait(false);
            if (vRow is null)
            {
                return new RunPodComputerActionResult { Done = true, Message = "TrStudio has no active computer to stop. Check account for other pods and volumes." };
            }

            var vDone = await StopRowAsync(vRow, aNote, aCancellationToken).ConfigureAwait(false);
            return new RunPodComputerActionResult
            {
                Done = vDone,
                Message = vDone ? aNote : "RunPod did not confirm removal. Press Stop again.",
                Computer = vDone ? await LastEndedViewAsync(aCancellationToken).ConfigureAwait(false) : await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false)
            };
        }
        finally
        {
            objGate.Release();
        }
    }

    /// <summary>
    /// After TrStudio was closed: every computer it started that is not marked ended is looked up; one RunPod stopped (or no longer has)
    /// is removed and its cost recorded, so nothing is left billing (BRD-323). A running one is watched again.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SettleAfterStartAsync(CancellationToken aCancellationToken = default)
    {
        if (!objApi.IsConfigured)
        {
            return;
        }

        try
        {
            await RefreshAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is RunPodApiException or HttpRequestException)
        {
            objLogger.LogWarning("RunPod computers could not be checked at start: {Message}", vException.Message);
        }
    }

    /// <summary>
    /// What RunPod says about the whole account (BRD-326): every pod and its state, what it spends an hour, and the balance. Read only.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The check.</returns>
    public async Task<RunPodAccountCheck> CheckAccountAsync(CancellationToken aCancellationToken = default)
    {
        var vCheck = new RunPodAccountCheck { CheckedUtc = UtcNow() };
        if (!objApi.IsConfigured)
        {
            vCheck.Message = NotConfiguredMessage;
            return vCheck;
        }

        try
        {
            var vPods = await objApi.ListPodsAsync(aCancellationToken).ConfigureAwait(false);
            vCheck.Pods = vPods.Select(aPod => $"{aPod.Id} {aPod.Name} {aPod.Status}").ToList();
            vCheck.SpendRatePerHour = await objApi.GetSpendRateAsync(aCancellationToken).ConfigureAwait(false);
            vCheck.Balance = (await objApi.GetBalanceAsync(aCancellationToken).ConfigureAwait(false)).Balance;
            vCheck.Volumes = await objApi.CountVolumesAsync(aCancellationToken).ConfigureAwait(false);
            vCheck.Read = true;
            vCheck.Message = vPods.Count == 0 && vCheck.SpendRatePerHour == 0m && vCheck.Volumes == 0
                ? "No pods or volumes remain and nothing is billing."
                : $"Pods: {vPods.Count}. Volumes: {vCheck.Volumes?.ToString() ?? "unreadable"}. " +
                    (vCheck.SpendRatePerHour is { } vRate ? $"Spend rate: {Money(vRate)} an hour." : "Spend rate unreadable with this key.");
        }
        catch (RunPodApiException vException)
        {
            vCheck.Message = vException.Message;
        }

        return vCheck;
    }

    /// <summary>
    /// The safety net after a test run (BRD-326): the computer TrStudio tracks is stopped, then every pod in the account whose name
    /// TrStudio gave (<see cref="PodNamePrefix"/>) is removed. Returns the pods removed.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The ids removed.</returns>
    public async Task<IReadOnlyList<string>> RemoveEveryTrStudioPodAsync(CancellationToken aCancellationToken = default)
    {
        var vRemoved = new List<string>();
        var vStop = await StopAsync("Stopped at the end of a test run.", aCancellationToken).ConfigureAwait(false);
        if (vStop.Computer is { } vStopped && vStop.Done)
        {
            vRemoved.Add(vStopped.PodId);
        }

        foreach (var vPod in await objApi.ListPodsAsync(aCancellationToken).ConfigureAwait(false))
        {
            if (vPod.Name.StartsWith(PodNamePrefix, StringComparison.Ordinal) && await objApi.TerminateAsync(vPod.Id, aCancellationToken).ConfigureAwait(false))
            {
                vRemoved.Add(vPod.Id);
                await ExecuteAsync("""UPDATE "RunPodComputer" SET "EndedUtc" = @aNow, "EndNote" = 'Removed at the end of a test run.', "PasswordEnc" = NULL WHERE "PodId" = @aPodId AND "EndedUtc" IS NULL""", new { aNow = UtcNow(), aPodId = vPod.Id }, aCancellationToken).ConfigureAwait(false);
            }
        }

        return vRemoved.Distinct().ToList();
    }

    /// <summary>The running computer that a server row is, for an install or a job (BRD-324), or null.</summary>
    /// <param name="aPodId">RunPod's id for the computer.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when TrStudio started it and it has not ended.</returns>
    public async Task<bool> IsRunningAsync(string aPodId, CancellationToken aCancellationToken = default)
        => (await CurrentRowAsync(aCancellationToken).ConfigureAwait(false))?.PodId == aPodId;

    /// <summary>Runs one command in the computer through RunPod (no helper runs there), as model installs do (BRD-324).</summary>
    /// <param name="aPodId">RunPod's id for the computer.</param>
    /// <param name="aCommand">The command.</param>
    /// <param name="aTimeoutSeconds">Seconds to wait.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <param name="aEnv">Values given to the command only (a secret goes here, never in the command), or null.</param>
    /// <returns>What it returned.</returns>
    public Task<RunPodExecResult> ExecAsync(string aPodId, IReadOnlyList<string> aCommand, int aTimeoutSeconds, CancellationToken aCancellationToken = default, IReadOnlyDictionary<string, string>? aEnv = null)
        => objApi.ExecAsync(aPodId, aCommand, aEnv, aTimeoutSeconds, aCancellationToken);

    private async Task<bool> StopRowAsync(Row aRow, string aNote, CancellationToken aCancellationToken)
    {
        RunPodPod? vPod = null;
        try
        {
            vPod = await objApi.GetPodAsync(aRow.PodId, aCancellationToken).ConfigureAwait(false);
        }
        catch (RunPodApiException)
        {
            // The removal below is what matters.
        }

        var vGone = await RemovePodAsync(aRow.PodId, aCancellationToken).ConfigureAwait(false);
        if (vGone)
        {
            await EndAsync(aRow, vPod, aNote, aCancellationToken).ConfigureAwait(false);
        }

        return vGone;
    }

    private async Task<bool> RemovePodAsync(string aPodId, CancellationToken aCancellationToken)
    {
        try
        {
            return await objApi.TerminateAsync(aPodId, aCancellationToken).ConfigureAwait(false);
        }
        catch (RunPodApiException vException)
        {
            objLogger.LogWarning("RunPod computer {PodId} could not be removed: {Message}", aPodId, vException.Message);
            return false;
        }
    }

    private async Task EndAsync(Row aRow, RunPodPod? aPod, string aNote, CancellationToken aCancellationToken)
    {
        var vNow = UtcNow();
        var vEnd = aPod?.StopAt is { } vStopAt && aPod.Status == "EXITED" && vStopAt < vNow ? vStopAt : vNow;
        var vCost = CostOf(aRow, vEnd);
        await ExecuteAsync(
            """UPDATE "RunPodComputer" SET "EndedUtc" = @aEnd, "EndNote" = @aNote, "CostUsd" = @aCost, "PasswordEnc" = NULL WHERE "PodId" = @aPodId""",
            new { aEnd = vEnd, aNote, aCost = (double)vCost, aPodId = aRow.PodId }, aCancellationToken).ConfigureAwait(false);
        if (aRow.SpendRecorded == 0 && objLedger is not null)
        {
            await objLedger.RecordAsync(SpendUserId, JobIdOf(aRow.PodId), "runpod-computer:" + aRow.CardId, SpendChannel.RunPod, vCost, aCancellationToken).ConfigureAwait(false);
            await ExecuteAsync("""UPDATE "RunPodComputer" SET "SpendRecorded" = 1 WHERE "PodId" = @aPodId""", new { aPodId = aRow.PodId }, aCancellationToken).ConfigureAwait(false);
        }

        if (objServers is not null)
        {
            await objServers.MarkRunPodStoppedAsync(aRow.PodId, aNote, aCancellationToken).ConfigureAwait(false);
        }

        objLogger.LogInformation("RunPod computer {PodId} ended ({Note}); cost {Cost}", aRow.PodId, aNote, vCost);
    }

    private async Task<(bool Answers, bool Busy)> ProbeComfyAsync(string aAddress, CancellationToken aCancellationToken)
    {
        try
        {
            using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vLimit.CancelAfter(TimeSpan.FromSeconds(20));
            var vHttp = objHttp.CreateClient(ComfyServerService.HttpClientName);
            using var vQueue = await vHttp.GetAsync(aAddress.TrimEnd('/') + "/queue", vLimit.Token).ConfigureAwait(false);
            if (!vQueue.IsSuccessStatusCode)
            {
                return (false, false);
            }

            var vNode = JsonNode.Parse(await vQueue.Content.ReadAsStringAsync(vLimit.Token).ConfigureAwait(false));
            var vBusy = (vNode?["queue_running"] as JsonArray)?.Count > 0 || (vNode?["queue_pending"] as JsonArray)?.Count > 0;
            return (true, vBusy);
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return (false, false);
        }
    }

    private async Task<Row?> CurrentRowAsync(CancellationToken aCancellationToken)
    {
        using var vConnection = await objDb.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.QueryFirstOrDefaultAsync<Row>(new CommandDefinition(
            """SELECT * FROM "RunPodComputer" WHERE "EndedUtc" IS NULL ORDER BY "StartedUtc" DESC LIMIT 1""", cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    private async Task<RunPodComputerView?> LastEndedViewAsync(CancellationToken aCancellationToken)
    {
        using var vConnection = await objDb.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRow = await vConnection.QueryFirstOrDefaultAsync<Row>(new CommandDefinition(
            """SELECT * FROM "RunPodComputer" WHERE "EndedUtc" IS NOT NULL ORDER BY "EndedUtc" DESC LIMIT 1""", cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
    }

    private Task<RunPodComputerView?> ViewAsync(Row? aRow, CancellationToken aCancellationToken)
    {
        _ = aCancellationToken;
        if (aRow is null)
        {
            return Task.FromResult<RunPodComputerView?>(null);
        }

        var vEnd = aRow.EndedUtc ?? UtcNow();
        return Task.FromResult<RunPodComputerView?>(new RunPodComputerView
        {
            PodId = aRow.PodId,
            CardName = aRow.CardName,
            State = aRow.EndedUtc is null ? (aRow.ServerId is null ? "Starting" : "Running") : "Stopped",
            ComfyAnswers = aRow.EndedUtc is null && aRow.ServerId is not null,
            PricePerHour = (decimal)aRow.PricePerHour,
            RanSeconds = (long)Math.Max(0, (vEnd - aRow.StartedUtc).TotalSeconds),
            CostSoFar = aRow.EndedUtc is null ? CostOf(aRow, vEnd) : (decimal)aRow.CostUsd,
            ServerId = Guid.TryParse(aRow.ServerId, out var vId) ? vId : null,
            Note = aRow.EndNote
        });
    }

    private static decimal CostOf(Row aRow, DateTime aEnd)
        => Math.Round((decimal)aRow.PricePerHour * (decimal)Math.Max(0, (aEnd - aRow.StartedUtc).TotalHours), 4);

    private async Task ExecuteAsync(string aSql, object aArgs, CancellationToken aCancellationToken)
    {
        using var vConnection = await objDb.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(aSql, aArgs, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    private static Guid JobIdOf(string aPodId) => new(MD5.HashData(Encoding.UTF8.GetBytes("runpod-computer:" + aPodId)));

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>Dollars as the screens show them.</summary>
    /// <param name="aAmount">The amount.</param>
    /// <returns>The text.</returns>
    public static string Money(decimal aAmount) => "$" + aAmount.ToString(aAmount < 1m && aAmount != 0m ? "0.000" : "0.00", System.Globalization.CultureInfo.InvariantCulture);

    private string Seal(string aSecret)
    {
        var vKey = objProtector!.GetOrCreateDataKey();
        var vNonce = RandomNumberGenerator.GetBytes(NonceSize);
        var vPlain = Encoding.UTF8.GetBytes(aSecret);
        var vCipher = new byte[vPlain.Length];
        var vTag = new byte[TagSize];
        using var vAes = new AesGcm(vKey, TagSize);
        vAes.Encrypt(vNonce, vPlain, vCipher, vTag);
        return Convert.ToBase64String([.. vNonce, .. vTag, .. vCipher]);
    }

    private string Unseal(string? aSealed)
    {
        if (string.IsNullOrEmpty(aSealed) || objProtector is null)
        {
            return string.Empty;
        }

        try
        {
            var vPayload = Convert.FromBase64String(aSealed);
            var vPlain = new byte[vPayload.Length - NonceSize - TagSize];
            using var vAes = new AesGcm(objProtector.GetOrCreateDataKey(), TagSize);
            vAes.Decrypt(vPayload.AsSpan(0, NonceSize), vPayload.AsSpan(NonceSize + TagSize), vPayload.AsSpan(NonceSize, TagSize), vPlain);
            return Encoding.UTF8.GetString(vPlain);
        }
        catch (Exception vException) when (vException is CryptographicException or FormatException)
        {
            return string.Empty;
        }
    }
}
