using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Providers;
using TrStudio.Models.Providers;
using TrStudio.Models.Services;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>
/// DI registrations for the RunPod serverless integration (REQ-FN-028/BRD-12): the shared
/// options, the REST client seam, the admin ops service and the <see cref="RunPodProvider"/>
/// registered alongside the other generation providers. Kept in its own module so the
/// image/workspace cluster modules stay untouched.
/// </summary>
public static class RunPodModule
{
    /// <summary>
    /// Registers <see cref="RunPodOptions"/> (as a shared singleton whose idle-stop toggle is
    /// mutable at runtime), the named RunPod HTTP client + <see cref="IRunPodClient"/>, the
    /// <see cref="IRunPodOps"/> ops service and the RunPod generation provider.
    /// </summary>
    /// <param name="aServices">The service collection to register into.</param>
    /// <param name="aConfiguration">The application configuration (section <c>RunPod</c>).</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRunPodModule(this IServiceCollection aServices, IConfiguration aConfiguration)
    {
        aServices.AddSingleton(RunPodOptions.FromConfiguration(aConfiguration));
        aServices.AddHttpClient(RunPodHttpClient.HttpClientName);
        aServices.TryAddSingleton<IRunPodClient, RunPodHttpClient>();
        aServices.TryAddSingleton<IRunPodOps, RunPodOps>();

        // Registered alongside the other providers; Supports() gates it to ProviderKind.RunPod so
        // the resolver still matches exactly one provider per model.
        aServices.AddSingleton<IGenerationProvider, RunPodProvider>();

        // BRD-321 to BRD-326: the RunPod computer running ComfyUI, and the password its ComfyUI asks for on every call to its address.
        aServices.AddHttpClient(RunPodPodApi.HttpClientName, aClient => aClient.Timeout = TimeSpan.FromSeconds(60));
        aServices.TryAddSingleton<IRunPodPodApi, RunPodPodApi>();
        aServices.TryAddSingleton(aProvider =>
        {
            var vComputers = ActivatorUtilities.CreateInstance<RunPodComputerService>(aProvider);
            // A computer that reaches Running is tested like any server. Resolved when needed, not at construction.
            vComputers.ServerJoined = (aServerId, aToken) => aProvider.GetRequiredService<ComfyServerService>().TestAsync(aServerId, aToken);
            return vComputers;
        });
        aServices.TryAddSingleton<AllFailedStop>();
        aServices.TryAddSingleton<MoneyLimitStop>();
        aServices.TryAddSingleton<DownloadSpeedFloor>();
        aServices.AddHostedService<RunPodComputerWatcher>();
        aServices.AddTransient<ComfyPasswordHandler>();
        aServices.ConfigureHttpClientDefaults(aBuilder => aBuilder.AddHttpMessageHandler<ComfyPasswordHandler>());
        return aServices;
    }
}
