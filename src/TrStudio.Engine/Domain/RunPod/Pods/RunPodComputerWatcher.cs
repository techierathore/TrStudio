using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TrStudio.Engine.Domain.RunPod.Pods;

/// <summary>
/// Looks at the RunPod computer while TrStudio runs (BRD-322, BRD-323): at start it settles a computer left from the last time, then every
/// <see cref="Interval"/> it refreshes the running one, so it joins the server list when its ComfyUI answers and is stopped when idle,
/// when the month's cap is reached, or when it has cost the money limit in the settings file. With no computer running it only reads the local database.
/// </summary>
public sealed class RunPodComputerWatcher : BackgroundService
{
    private readonly RunPodComputerService objService;
    private readonly ILogger<RunPodComputerWatcher> objLogger;
    private readonly MoneyLimitStop? objMoneyLimit;

    /// <summary>Creates the watcher.</summary>
    /// <param name="aService">The computer service.</param>
    /// <param name="aLogger">Logger.</param>
    /// <param name="aMoneyLimit">Stops the computer at the money limit in the settings file.</param>
    public RunPodComputerWatcher(RunPodComputerService aService, ILogger<RunPodComputerWatcher> aLogger, MoneyLimitStop? aMoneyLimit = null)
    {
        objService = aService;
        objLogger = aLogger;
        objMoneyLimit = aMoneyLimit;
    }

    /// <summary>How often the running computer is looked at.</summary>
    public static TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(20);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken aStoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), aStoppingToken).ConfigureAwait(false);
            await objService.SettleAfterStartAsync(aStoppingToken).ConfigureAwait(false);
            while (!aStoppingToken.IsCancellationRequested)
            {
                try
                {
                    var vComputer = await objService.RefreshAsync(aStoppingToken).ConfigureAwait(false);
                    if (objMoneyLimit is not null && await objMoneyLimit.CheckAsync(vComputer, aStoppingToken).ConfigureAwait(false))
                    {
                        objLogger.LogWarning("The rented computer reached the money limit of {Limit} dollars and was stopped", objMoneyLimit.Limit);
                    }
                }
                catch (Exception vException) when (vException is not OperationCanceledException)
                {
                    objLogger.LogWarning("The RunPod computer could not be looked at: {Message}", vException.Message);
                }

                await Task.Delay(Interval, aStoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // TrStudio is closing.
        }
    }
}
