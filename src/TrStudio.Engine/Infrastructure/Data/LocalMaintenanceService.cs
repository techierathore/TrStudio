using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Infrastructure.Setup;

namespace TrStudio.Engine.Infrastructure.Data;

/// <summary>
/// At start the app loads the kept ComfyUI address (ADR-029) and removes the log rows past their keep time
/// (ADR-030); then it does the removal once a day. A failure here is logged and never stops the app.
/// </summary>
public sealed class LocalMaintenanceService : IHostedService, IDisposable
{
    private readonly ComfyUiConnector objConnector;
    private readonly LogRetentionService objRetention;
    private readonly ILogger<LocalMaintenanceService> objLogger;
    private readonly TrStudio.Engine.Providers.LocalVoice.LocalVoiceClient? objVoice;
    private readonly TrStudio.Engine.Infrastructure.ComfyServers.ComfyServerService? objServers;
    private Timer? objTimer;

    /// <summary>Creates the service.</summary>
    /// <param name="aConnector">The ComfyUI connector.</param>
    /// <param name="aRetention">The log-retention service.</param>
    /// <param name="aLogger">Logger.</param>
    /// <param name="aVoice">The local voice client, whose kept address is loaded at start.</param>
    /// <param name="aServers">The ComfyUI server check, run once at start so each server's models are current.</param>
    public LocalMaintenanceService(ComfyUiConnector aConnector, LogRetentionService aRetention, ILogger<LocalMaintenanceService> aLogger, TrStudio.Engine.Providers.LocalVoice.LocalVoiceClient? aVoice = null, TrStudio.Engine.Infrastructure.ComfyServers.ComfyServerService? aServers = null)
    {
        objServers = aServers;
        objVoice = aVoice;
        objConnector = aConnector;
        objRetention = aRetention;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken aCancellationToken)
    {
        try
        {
            await objConnector.LoadSavedAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "The kept ComfyUI address could not be loaded");
        }

        try
        {
            if (objVoice is not null)
            {
                await objVoice.LoadSavedAsync(aCancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "The kept local voice address could not be loaded");
        }

        // Not awaited: a server that is switched off must not hold up the app's start.
        _ = Task.Run(TestServersAsync, CancellationToken.None);
        await PurgeAsync().ConfigureAwait(false);
        objTimer = new Timer(_ => _ = PurgeAsync(), null, TimeSpan.FromDays(1), TimeSpan.FromDays(1));
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken aCancellationToken)
    {
        objTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose() => objTimer?.Dispose();

    private async Task TestServersAsync()
    {
        try
        {
            if (objServers is not null)
            {
                await objServers.TestAllAsync().ConfigureAwait(false);
                await objConnector.LoadSavedAsync().ConfigureAwait(false);
            }
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "The saved ComfyUI servers could not be checked at start");
        }
    }

    private async Task PurgeAsync()
    {
        try
        {
            await objRetention.PurgeSavedAsync().ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "Removing old log rows failed");
        }
    }
}
