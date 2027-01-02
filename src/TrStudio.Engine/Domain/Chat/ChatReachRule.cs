using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>Says whether a job may go out with the words or pictures it brings from a chat (REQ-UI-221).</summary>
public interface IChatReachRule
{
    /// <summary>Why a job may not go out with what it brings from a chat.</summary>
    /// <param name="aModel">The job's model.</param>
    /// <param name="aParamsJson">The job's parameters.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aStop">Cancels the call.</param>
    /// <param name="aVeniceAt">The very address the sender is about to use for Venice; the saved one when null. ComfyUI's is the one of the call's <see cref="ComfyServerScope"/>.</param>
    /// <returns>One plain sentence, or null when it may go.</returns>
    Task<string?> RefusalAsync(RegistryModel aModel, string? aParamsJson, string aUserId, CancellationToken aStop = default, string? aVeniceAt = null);
}

/// <summary>
/// Where the words and pictures of a chat may go when a picture or a clip is made from them (REQ-UI-221): to a model on the user's own machines, or
/// to the provider that is chosen in that chat now, and to no other one on the internet. It is asked for every job that names a chat, so also when a
/// job is repeated, right before it is sent, and by the sender itself for the address it has read and is about to use. Work that names no chat is free. Who a provider is goes by its address, never by a name:
/// Venice is who answers at the address Venice's pictures and clips are ordered at.
/// </summary>
internal sealed class ChatReachRule(ChatStore aChats, IRegistryRepository aRegistry, IComfyServerResolver? aServers = null, ProviderAddresses? aAddresses = null, IVeniceConnectionReader? aVenice = null, ComfyUiOptions? aComfy = null) : IChatReachRule
{
    private const string cVenice = "Venice";

    /// <summary>The provider on the internet that is chosen in a chat.</summary>
    /// <param name="aChat">The chat.</param>
    /// <param name="aUserId">Its owner.</param>
    /// <param name="aStop">Cancels the call.</param>
    /// <param name="aVeniceAt">Venice's address, when the caller has read it already.</param>
    /// <returns>Its name; null when the chat is answered on this Mac, by nobody, or is not there any more.</returns>
    public async Task<string?> ProviderAsync(Guid aChat, string aUserId, CancellationToken aStop = default, string? aVeniceAt = null)
    {
        var vChosen = (await aChats.GetSessionAsync(aChat, aUserId, aStop).ConfigureAwait(false))?.Session.Model;
        if (vChosen is not { Provider: StudioChatProvider.Connected } || await aRegistry.GetAsync(vChosen.ModelId, aStop).ConfigureAwait(false) is not { } vRow)
        {
            return null;
        }

        if (await IsVeniceAsync(vRow.Endpoint, aVeniceAt, aStop).ConfigureAwait(false))
        {
            return cVenice;
        }

        // A model somebody named like Venice is said with its address, so the two are never taken for one another.
        var vName = Name(vRow, vRow.ProviderKind).Trim();
        return !vName.Equals(cVenice, StringComparison.OrdinalIgnoreCase) ? vName : $"{vName} at {(Uri.TryCreate(vRow.Endpoint, UriKind.Absolute, out var vAddress) ? vAddress.Host : "another address")}";
    }

    private async Task<bool> IsVeniceAsync(string? aEndpoint, string? aVeniceAt, CancellationToken aStop)
    {
        var vVenice = aVeniceAt ?? (aVenice is null ? null : await aVenice.ReadBaseUrlAsync(aStop).ConfigureAwait(false)) ?? aAddresses?.For("venice");
        return Uri.TryCreate(aEndpoint, UriKind.Absolute, out var vAsked) && Uri.TryCreate(vVenice, UriKind.Absolute, out var vThere)
            && Uri.Compare(vAsked, vThere, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <inheritdoc/>
    public async Task<string?> RefusalAsync(RegistryModel aModel, string? aParamsJson, string aUserId, CancellationToken aStop = default, string? aVeniceAt = null)
    {
        if (ChatMaterial.Read(aParamsJson) is not { } vChat)
        {
            return null;
        }

        var (vIsOwn, vKind) = await PhotoCharacterGuard.WhereAsync(aModel, aParamsJson, aServers, aStop, aComfy).ConfigureAwait(false);
        if (vIsOwn)
        {
            return null;
        }

        if (vKind == ProviderKind.ComfyUi)
        {
            return "This came from a chat, and the ComfyUI computer that is chosen is on the internet, not one of your own. Nothing was sent. Choose a model on this Mac, or a computer on your home network.";
        }

        var (vChosen, vAsked) = (await ProviderAsync(vChat, aUserId, aStop, aVeniceAt).ConfigureAwait(false), Name(aModel, vKind));
        return vKind == ProviderKind.Venice && vChosen == cVenice ? null
            : $"This came from a chat, and {vAsked} is not the provider chosen in that chat{(vChosen is null ? string.Empty : $" ({vChosen} is)")}. Nothing was sent. Choose a model on this Mac, or choose {vAsked} in the chat first.";
    }

    private static string Name(RegistryModel aRow, ProviderKind aKind) => aKind switch
    {
        ProviderKind.Venice => cVenice,
        ProviderKind.RunPod => "RunPod",
        ProviderKind.HeyGen => "HeyGen",
        _ => aRow.DisplayName.Length > 0 ? aRow.DisplayName : aRow.Id,
    };
}
