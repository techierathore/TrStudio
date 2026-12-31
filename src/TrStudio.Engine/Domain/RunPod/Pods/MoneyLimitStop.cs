using System.Globalization;
using Microsoft.Extensions.Configuration;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.RunPod.Pods;

/// <summary>
/// Jarvis, 23 Dec 2026: a run passed its money stop by $0.05 because a watcher had to press Stop. The app now presses Stop itself: when the
/// running rented computer has cost the limit in the settings file (<see cref="LimitKey"/>, $3.00 when not set, "0" turns it off), it is
/// stopped with the fixed line <see cref="RentedLines.MoneyLimit"/>. The watcher asks every time it looks at the computer.
/// </summary>
public sealed class MoneyLimitStop
{
    /// <summary>The settings line that sets the limit in US dollars.</summary>
    public const string LimitKey = "RunPod:MoneyLimitDollars";

    /// <summary>The limit when the settings file does not set one.</summary>
    public const decimal DefaultLimit = 3.00m;

    private readonly RunPodComputerService objComputers;
    private string objStoppedPod = string.Empty;

    /// <summary>Creates the stop.</summary>
    /// <param name="aComputers">The rented computer.</param>
    /// <param name="aConfiguration">The app's settings, or null.</param>
    public MoneyLimitStop(RunPodComputerService aComputers, IConfiguration? aConfiguration = null)
    {
        objComputers = aComputers;
        var vText = aConfiguration?[LimitKey];
        Limit = string.IsNullOrWhiteSpace(vText) ? DefaultLimit
            : decimal.TryParse(vText, NumberStyles.Number, CultureInfo.InvariantCulture, out var vSet) && vSet > 0m ? vSet : 0m;
    }

    /// <summary>The limit in US dollars; 0 when it is off. Read from the settings file; only the test host changes it while running.</summary>
    public decimal Limit { get; set; }

    /// <summary>True when a cost has reached the limit.</summary>
    /// <param name="aCost">The running computer's cost so far.</param>
    /// <returns>True at or past the limit.</returns>
    public bool Reached(decimal aCost) => Limit > 0m && aCost >= Limit;

    /// <summary>Stops the running computer when it has cost the limit; once for each computer.</summary>
    /// <param name="aComputer">The computer as last looked at, or null.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when it pressed Stop.</returns>
    public async Task<bool> CheckAsync(RunPodComputerView? aComputer, CancellationToken aCancellationToken = default)
    {
        if (aComputer is null || aComputer.State == "Stopped" || !Reached(aComputer.CostSoFar) || aComputer.PodId == objStoppedPod)
        {
            return false;
        }

        objStoppedPod = aComputer.PodId;
        await objComputers.StopAsync(RentedLines.MoneyLimit(Limit), aCancellationToken).ConfigureAwait(false);
        return true;
    }
}
