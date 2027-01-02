using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Infrastructure.Setup;

namespace TrStudio.Engine.Infrastructure.Data;

/// <summary>
/// At start the app loads the kept ComfyUI address (ADR-029) and removes the log rows past their keep time
/// (ADR-030); then it does the removal once a day. A failure here is logged and never stops the app.
/// What it began ends with it: after the stop it reads and writes nothing (REQ-NFR-026).
/// </summary>
public sealed class LocalMaintenanceService : IHostedService, IDisposable
{
    private readonly ComfyUiConnector objConnector;
    private readonly LogRetentionService objRetention;
    private readonly ILogger<LocalMaintenanceService> objLogger;
    private readonly TrStudio.Engine.Providers.LocalVoice.LocalVoiceClient? objVoice;
    private readonly TrStudio.Engine.Infrastructure.ComfyServers.ComfyServerService? objServers;
    private readonly CancellationTokenSource objStopping = new();
    private Timer? objTimer;
    private Task objServerCheck = Task.CompletedTask;
    private Task objPurge = Task.CompletedTask;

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
        objServerCheck = Task.Run(TestServersAsync, CancellationToken.None);
        await PurgeAsync().ConfigureAwait(false);
        objTimer = new Timer(_ => objPurge = PurgeAsync(), null, TimeSpan.FromDays(1), TimeSpan.FromDays(1));
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken aCancellationToken)
    {
        await objStopping.CancelAsync().ConfigureAwait(false);
        if (objTimer is not null)
        {
            // This comes back when no removal is being started any more, so the last one is known.
            await objTimer.DisposeAsync().ConfigureAwait(false);
        }

        try
        {
            // Both end at once when they are stopped. Whatever does not must not hold up the close; the library is shut for it anyway.
            await Task.WhenAll(objServerCheck, objPurge).WaitAsync(TimeSpan.FromSeconds(10), aCancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            objLogger.LogWarning("The check of the saved ComfyUI servers did not end in time");
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        objTimer?.Dispose();
        objStopping.Dispose();
    }

    private async Task TestServersAsync()
    {
        try
        {
            if (objServers is not null)
            {
                await objServers.TestAllAsync(objStopping.Token).ConfigureAwait(false);
                objStopping.Token.ThrowIfCancellationRequested();
                await objConnector.LoadSavedAsync(objStopping.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (objStopping.IsCancellationRequested)
        {
            // Closing.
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
            await objRetention.PurgeSavedAsync(objStopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (objStopping.IsCancellationRequested)
        {
            // Closing.
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "Removing old log rows failed");
        }
    }
}
