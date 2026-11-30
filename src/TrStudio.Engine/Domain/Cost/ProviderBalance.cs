using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Cost;

/// <summary>
/// Reads a provider's balance (owner brief of 30 Nov 2026, BRD-272 to BRD-275, ADR-036). Venice gives one; every
/// other provider answers "not given by the provider", never a zero.
/// </summary>
public interface IProviderBalanceReader
{
    /// <summary>The provider's balance. <paramref name="aFresh"/> skips the short screen cache (before and after a call).</summary>
    /// <param name="aKind">The provider.</param>
    /// <param name="aFresh">True to ask the provider now.</param>
    /// <param name="aCancellationToken">Token to cancel the call.</param>
    /// <returns>The balance, or one that says it is not given.</returns>
    Task<ProviderBalanceResponse> ReadAsync(ProviderKind aKind, bool aFresh = false, CancellationToken aCancellationToken = default);

    /// <summary>The balance of the provider a model runs on (a Venice chat row counts as Venice).</summary>
    /// <param name="aModel">The model.</param>
    /// <param name="aFresh">True to ask the provider now.</param>
    /// <param name="aCancellationToken">Token to cancel the call.</param>
    /// <returns>The balance.</returns>
    Task<ProviderBalanceResponse> ReadForModelAsync(RegistryModel aModel, bool aFresh = false, CancellationToken aCancellationToken = default);
}

/// <summary>The reader in the app: Venice through <c>GET /api_keys/rate_limits</c>; the rest not given.</summary>
public sealed class ProviderBalanceReader : IProviderBalanceReader
{
    /// <summary>How long a balance shown on a screen is reused.</summary>
    public static readonly TimeSpan ScreenCache = TimeSpan.FromSeconds(20);

    private readonly IVeniceConnectionReader objVenice;
    private readonly VeniceClient objClient;
    private readonly ILogger<ProviderBalanceReader> objLogger;
    private readonly ConcurrentDictionary<ProviderKind, ProviderBalanceResponse> objCache = new();

    /// <summary>Initialises the reader.</summary>
    public ProviderBalanceReader(IVeniceConnectionReader aVenice, VeniceClient aClient, ILogger<ProviderBalanceReader> aLogger)
    {
        objVenice = aVenice;
        objClient = aClient;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public Task<ProviderBalanceResponse> ReadForModelAsync(RegistryModel aModel, bool aFresh = false, CancellationToken aCancellationToken = default)
        => ReadAsync(KindOf(aModel), aFresh, aCancellationToken);

    /// <summary>The provider whose balance a model spends: a Venice chat row (<c>venice-chat-…</c>, made by Connect) is Venice.</summary>
    /// <param name="aModel">The model.</param>
    /// <returns>The provider.</returns>
    public static ProviderKind KindOf(RegistryModel aModel)
        => aModel.ProviderKind == ProviderKind.TextLlm && aModel.Id.StartsWith("venice", StringComparison.OrdinalIgnoreCase)
            ? ProviderKind.Venice
            : aModel.ProviderKind;

    /// <inheritdoc />
    public async Task<ProviderBalanceResponse> ReadAsync(ProviderKind aKind, bool aFresh = false, CancellationToken aCancellationToken = default)
    {
        if (aKind != ProviderKind.Venice)
        {
            return ProviderBalanceResponse.NotGiven(aKind.ToString());
        }

        if (!aFresh && objCache.TryGetValue(aKind, out var vCached) && DateTime.UtcNow - vCached.ReadUtc < ScreenCache)
        {
            return vCached;
        }

        VeniceConnection vConnection;
        try
        {
            vConnection = await objVenice.ReadAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException vException)
        {
            return new ProviderBalanceResponse { Provider = "Venice", Given = true, Problem = vException.Message, ReadUtc = DateTime.UtcNow };
        }

        try
        {
            var vBalances = await objClient.ReadBalancesAsync(vConnection, aCancellationToken).ConfigureAwait(false);
            var vResult = FromVenice(vBalances);
            objCache[aKind] = vResult;
            return vResult;
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            objLogger.LogWarning("The Venice balance could not be read: {Reason}", vException.Message);
            return new ProviderBalanceResponse { Provider = "Venice", Given = true, Problem = "Venice did not answer the balance question just now.", ReadUtc = DateTime.UtcNow };
        }
    }

    /// <summary>
    /// Venice's balances added up: USD, DIEM and bundled credits are each one dollar a unit (Venice's documents)
    /// and are spent in the order DIEM, earned credits, bundled credits, USD.
    /// </summary>
    /// <param name="aBalances">Venice's balances by name.</param>
    /// <returns>The balance in dollars with its parts.</returns>
    public static ProviderBalanceResponse FromVenice(IReadOnlyDictionary<string, decimal> aBalances)
    {
        static decimal Part(IReadOnlyDictionary<string, decimal> aAll, string aName) => aAll.TryGetValue(aName, out var vValue) ? vValue : 0m;
        var vUsd = Part(aBalances, "USD");
        var vDiem = Part(aBalances, "DIEM");
        var vBundled = Part(aBalances, "BUNDLED_CREDITS");
        var vParts = string.Format(CultureInfo.InvariantCulture, "USD {0:0.00} · bundled credits {1:0.00} · DIEM {2:0.00}", vUsd, vBundled, vDiem);
        return new ProviderBalanceResponse
        {
            Provider = "Venice",
            Given = true,
            AmountUsd = decimal.Round(vUsd + vDiem + vBundled, 4),
            Parts = vParts,
            ReadUtc = DateTime.UtcNow
        };
    }
}
