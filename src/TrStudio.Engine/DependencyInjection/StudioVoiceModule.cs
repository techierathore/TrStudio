using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Services;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>DI registrations of the app's own voice (BRD-380): its helpers, the service the screens use, and their end with the app.</summary>
public static class StudioVoiceModule
{
    /// <summary>
    /// Registers <see cref="IStudioVoiceService"/> and what it needs. It goes after the voice and Local voice modules. The model library and the
    /// queue for heavy models are taken when they are registered; without them the voice says that it is not available and loads nothing.
    /// </summary>
    /// <param name="aServices">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddStudioVoiceModule(this IServiceCollection aServices)
    {
        aServices.TryAddSingleton<LocalVoiceRuntime>();
        aServices.TryAddSingleton<IVoiceModelSource>(aProvider => new LibraryVoiceModelSource(aProvider.GetService<IStudioModelLibrary>(), aProvider.GetService<IAppSettingStore>()));
        aServices.TryAddSingleton(aProvider => new LocalVoiceEngine(
            aProvider.GetRequiredService<LocalVoiceRuntime>(), aProvider.GetRequiredService<IVoiceModelSource>(), aProvider.GetService<IHeavyModelQueue>,
            aProvider.GetRequiredService<LocalVoiceOptions>(), aProvider.GetRequiredService<ILogger<LocalVoiceEngine>>()));
        aServices.TryAddSingleton<VoiceSampleStore>();
        aServices.TryAddSingleton<VoiceSampleGate>();
        aServices.TryAddSingleton<IStudioVoiceService, StudioVoiceService>();
        aServices.TryAddSingleton(aProvider => new StudioVoiceStreams(aProvider.GetRequiredService<IStudioVoiceService>(), aProvider.GetService<TimeProvider>()));
        aServices.TryAddSingleton<CharacterVoiceBinder>();
        aServices.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, StudioVoiceLifetime>());
        return aServices;
    }

    /// <summary>
    /// Ends the voice with the app. It starts no voice: the first use does. Before the first screen is answered it ties the voice consents from before
    /// to their recordings, so no request can find one that is still open.
    /// </summary>
    private sealed class StudioVoiceLifetime(LocalVoiceEngine aEngine, CharacterVoiceBinder aBinder, ILogger<StudioVoiceLifetime> aLogger) : IHostedService, IDisposable
    {
        private readonly CancellationTokenSource objClosing = new();
        private Task objBinding = Task.CompletedTask;

        public Task StartAsync(CancellationToken aCancellationToken)
        {
            objBinding = Task.Run(() => aBinder.BindAllAsync(objClosing.Token), CancellationToken.None);
            return objBinding;
        }

        public void Dispose() => objClosing.Dispose();

        public async Task StopAsync(CancellationToken aCancellationToken)
        {
            await objClosing.CancelAsync().ConfigureAwait(false);
            await objBinding.ConfigureAwait(false);
            try
            {
                await aEngine.StopAsync(aCancellationToken).ConfigureAwait(false);
            }
            catch (Exception vException) when (vException is OperationCanceledException or TimeoutException)
            {
                aLogger.LogWarning("The Local voice did not end in time and is ended at once");
                LocalVoiceRuntime.StopEverythingNow();
            }
        }
    }
}
