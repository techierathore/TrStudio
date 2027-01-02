using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Providers.LocalVoice;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>DI registrations for the local voice server client (spoken lines made on this Mac, <c>tools/local-voice</c>).</summary>
public static class LocalVoiceModule
{
    /// <summary>Registers the options (section <c>LocalVoice</c>), the named HTTP client and <see cref="LocalVoiceClient"/>.</summary>
    /// <param name="aServices">The service collection.</param>
    /// <param name="aConfiguration">The application configuration.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddLocalVoiceModule(this IServiceCollection aServices, IConfiguration aConfiguration)
    {
        aServices.AddSingleton(LocalVoiceOptions.FromConfiguration(aConfiguration));
        aServices.AddHttpClient(LocalVoiceClient.HttpClientName, aClient => aClient.Timeout = Timeout.InfiniteTimeSpan);
        aServices.AddHttpClient(SpeechCheckClient.HttpClientName, aClient => aClient.Timeout = Timeout.InfiniteTimeSpan);
        aServices.TryAddSingleton<SpeechCheckClient>(aProvider => new SpeechCheckClient(
            aProvider.GetRequiredService<IHttpClientFactory>(),
            aProvider.GetRequiredService<LocalVoiceOptions>(),
            aProvider.GetService<IAppSettingStore>(),
            aOwn: aProvider.GetService<LocalVoiceEngine>()));
        aServices.TryAddSingleton<LocalVoiceClient>(aProvider => new LocalVoiceClient(
            aProvider.GetRequiredService<IHttpClientFactory>(),
            aProvider.GetRequiredService<LocalVoiceOptions>(),
            aProvider.GetService<IAppSettingStore>(),
            aProvider.GetRequiredService<SpeechCheckClient>(),
            aOwn: aProvider.GetService<LocalVoiceEngine>()));
        aServices.TryAddSingleton<LanguageVoiceSettings>();
        return aServices;
    }
}
