using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Services;

namespace TrStudio.Engine.DependencyInjection;

/// <summary>Registers Chat (BRD-381). The model library, the queue and the text engine are used when they are there; without them only LM Studio and connected providers answer.</summary>
public static class ChatModule
{
    /// <summary>Registers Chat.</summary>
    /// <param name="aServices">The app's services.</param>
    /// <returns>The same services for chaining.</returns>
    public static IServiceCollection AddStudioChatModule(this IServiceCollection aServices)
    {
        aServices.TryAddSingleton<ChatStore>();
        aServices.TryAddSingleton<ChatTools>();
        aServices.TryAddSingleton<TrStudio.Engine.Domain.Registry.ProviderAddresses>();
        aServices.TryAddSingleton<ChatReachRule>();
        aServices.TryAddSingleton<IChatReachRule>(aProvider => aProvider.GetRequiredService<ChatReachRule>());
        aServices.TryAddEnumerable(ServiceDescriptor.Singleton<ILocalModelClaim, ChatTextClaim>());
#if TECHIERAG_LOCAL
        aServices.TryAddSingleton<ILocalTextEngine, TechieRagLocalText>();
#endif
        aServices.TryAddEnumerable(ServiceDescriptor.Singleton<IChatAnswerer, LmStudioAnswerer>());
        aServices.TryAddEnumerable(ServiceDescriptor.Singleton<IChatAnswerer, LocalModelAnswerer>());
        aServices.TryAddEnumerable(ServiceDescriptor.Singleton<IChatAnswerer, ConnectedAnswerer>());
        aServices.TryAddSingleton<IChatStudio, ChatService>();
        aServices.TryAddSingleton<IStudioChatService>(aProvider => aProvider.GetRequiredService<IChatStudio>());
        aServices.TryAddSingleton<ChatStreams>();
        return aServices;
    }
}
