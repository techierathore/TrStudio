using System.Net.Http.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudioUI.Pages.Chat;

namespace TrStudioUI.Navigation;

/// <summary>Where a picture or a clip is made: on the user's own machines, or at a provider with a name.</summary>
/// <param name="Name">The provider, or the user's other computer; null for this Mac.</param>
/// <param name="IsOwn">Whether it is a machine of the user.</param>
/// <param name="Kind">Which provider it is, whatever it is called; null for a machine of the user.</param>
public sealed record StudioPlace(string? Name, bool IsOwn, ProviderKind? Kind = null)
{
    /// <summary>What a button adds to its words, such as " with Venice" (REQ-UI-221); nothing for this Mac.</summary>
    public string With => Name is null ? string.Empty : $" with {Name}";

    /// <summary>The place a model runs at.</summary>
    /// <param name="aModel">The chosen model, or null.</param>
    /// <param name="aServer">The ComfyUI computer that is picked, or null.</param>
    public static StudioPlace Of(CatalogModelResponse? aModel, ComfyServerPick? aServer = null) => aModel?.ProviderKind switch
    {
        null or ProviderKind.OnnxLocal or ProviderKind.TechieRag or ProviderKind.StubEcho => new(null, true),
        ProviderKind.ComfyUi => Of(aServer),
        ProviderKind.Venice or ProviderKind.RunPod or ProviderKind.HeyGen => new(TierModels.ServiceName(aModel.ProviderKind), false, aModel.ProviderKind),
        _ => new(aModel.DisplayName.Length > 0 ? aModel.DisplayName : aModel.Id, false, aModel.ProviderKind),
    };

    /// <summary>The place of a ComfyUI computer.</summary>
    /// <param name="aServer">The computer, or null for the one on this Mac.</param>
    public static StudioPlace Of(ComfyServerPick? aServer) => aServer switch
    {
        { IsRunPod: true } => new(TierModels.ServiceName(ProviderKind.RunPod), false, ProviderKind.RunPod),
        { IsOnline: true } => new(aServer.Name, false, ProviderKind.ComfyUi),
        { IsElsewhere: true } => new(aServer.Name, true),
        _ => new(null, true),
    };
}

/// <summary>
/// The chat a studio's description came from (REQ-UI-221). Its words and pictures may go to the user's own machines, or to the one provider on the internet
/// that is chosen in that chat. What is typed in the studio itself is free. The server checks the same again.
/// </summary>
/// <param name="Id">The chat.</param>
/// <param name="Provider">The provider on the internet that is chosen in it; null when there is none. Only Venice itself is called "Venice" here.</param>
public sealed record StudioChat(Guid Id, string? Provider)
{
    /// <summary>The line beside the description.</summary>
    public string Line => Provider is null
        ? "This description came from a chat that uses no provider on the internet, so it stays on your own computers."
        : $"This description came from a chat. It may go to a model on your own computers, or to {Provider}, which is chosen in that chat.";

    /// <summary>Where the provider can be changed.</summary>
    public string Address => $"/chat?chat={Id}";

    /// <summary>Whether the words may go there.</summary>
    /// <param name="aPlace">Where the work would be made.</param>
    public bool May(StudioPlace aPlace) => aPlace.IsOwn || (aPlace.Kind == ProviderKind.Venice && Provider == TierModels.ServiceName(ProviderKind.Venice));

    /// <summary>The chat named in the page's address, or null.</summary>
    /// <param name="aAddress">The page's address.</param>
    public static Guid? InAddress(string aAddress) =>
        Uri.TryCreate(aAddress, UriKind.Absolute, out var vAddress)
        && vAddress.Query.TrimStart('?').Split('&').FirstOrDefault(aPart => aPart.StartsWith("chat=", StringComparison.Ordinal)) is { } vPart
        && Guid.TryParse(vPart["chat=".Length..], out var vChat) ? vChat : null;

    /// <summary>Looks at the chat. One that cannot be read, or is gone, names no provider: its words stay on the user's own computers.</summary>
    /// <param name="aClient">The client of the app's own service.</param>
    /// <param name="aChat">The chat, or null.</param>
    /// <param name="aStop">Cancels the look.</param>
    public static async Task<StudioChat?> ReadAsync(HttpClient aClient, Guid? aChat, CancellationToken aStop = default)
    {
        if (aChat is not { } vChat)
        {
            return null;
        }

        try
        {
            return new(vChat, (await aClient.GetFromJsonAsync<ChatDetailsDto>($"{ApiRoutes.StudioChat}/sessions/{vChat}/details", aStop).ConfigureAwait(false))?.OnlineProvider);
        }
        catch (Exception vException) when (vException is HttpRequestException or System.Text.Json.JsonException or NotSupportedException)
        {
            return new(vChat, null);
        }
    }
}
