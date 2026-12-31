using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>One row of the voice-per-language table on Hardware and Setup (REQ-UI-189).</summary>
/// <param name="Language">The language's name.</param>
/// <param name="Address">The address of the speech model that speaks this language's lines, or empty for the Local voice.</param>
/// <param name="CheckedAs">The language the speech check hears it as ("Hindi" for Bhojpuri), or the language itself.</param>
/// <param name="NearestUsed">True when the check uses a nearer language than the language itself.</param>
public sealed record LanguageVoiceRow(string Language, string Address, string CheckedAs, bool NearestUsed);

/// <summary>
/// Which speech model speaks each language's lines (REQ-UI-189, BRD-309): the Local voice by default, or another speech model
/// (such as a Bhojpuri one) at the address saved for the language. The address is an app setting; nothing is written in the code.
/// </summary>
public class LanguageVoiceSettings
{
    /// <summary>The languages the table names; the script's own language and the ones its lines are carried in are added to it.</summary>
    public static readonly IReadOnlyList<string> KnownLanguages = new[] { "Hindi", "Bhojpuri" };

    private readonly IAppSettingStore objSettings;
    private readonly IHttpClientFactory objHttpClientFactory;
    private readonly LocalVoiceClient objDefault;

    /// <summary>Creates the settings.</summary>
    /// <param name="aSettings">The app's key/value settings.</param>
    /// <param name="aHttpClientFactory">Factory of HTTP clients.</param>
    /// <param name="aDefault">The Local voice, used for a language with no address of its own.</param>
    public LanguageVoiceSettings(IAppSettingStore aSettings, IHttpClientFactory aHttpClientFactory, LocalVoiceClient aDefault)
    {
        objSettings = aSettings;
        objHttpClientFactory = aHttpClientFactory;
        objDefault = aDefault;
    }

    /// <summary>The settings key that keeps a language's speech model address.</summary>
    /// <param name="aLanguage">The language's name.</param>
    /// <returns>The key.</returns>
    public static string Key(string aLanguage) => "LocalVoice:Language:" + aLanguage.Trim().ToLowerInvariant();

    /// <summary>The address saved for a language, or null when its lines are spoken by the Local voice.</summary>
    /// <param name="aLanguage">The language's name.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The address or null.</returns>
    public async Task<string?> AddressAsync(string? aLanguage, CancellationToken aCancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(aLanguage))
        {
            return null;
        }

        var vSaved = await objSettings.GetAsync(Key(aLanguage), aCancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(vSaved) ? null : vSaved.Trim().TrimEnd('/');
    }

    /// <summary>Saves where a language's lines come from; an empty address means the Local voice.</summary>
    /// <param name="aLanguage">The language's name.</param>
    /// <param name="aAddress">The speech model's address, or empty.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>A task.</returns>
    /// <exception cref="LocalVoiceException">The address is not an http or https address.</exception>
    public async Task SaveAsync(string aLanguage, string? aAddress, CancellationToken aCancellationToken = default)
    {
        var vAddress = (aAddress ?? string.Empty).Trim().TrimEnd('/');
        if (vAddress.Length > 0 && (!Uri.TryCreate(vAddress, UriKind.Absolute, out var vUri) || (vUri.Scheme != Uri.UriSchemeHttp && vUri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new LocalVoiceException("The address must look like http://host:port.");
        }

        await objSettings.SetAsync(Key(aLanguage), vAddress, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>The voice that speaks a language's lines: the speech model saved for it, else the Local voice.</summary>
    /// <param name="aLanguage">The language's name.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The client to speak with.</returns>
    public virtual async Task<LocalVoiceClient> ClientForAsync(string? aLanguage, CancellationToken aCancellationToken = default)
    {
        if (await AddressAsync(aLanguage, aCancellationToken).ConfigureAwait(false) is not { } vAddress)
        {
            return objDefault;
        }

        return new LocalVoiceClient(objHttpClientFactory, new LocalVoiceOptions { BaseUrl = vAddress, SpeakTimeoutMinutes = 10 }, null, objDefault.Speech);
    }

    /// <summary>The table for the screen: each language, where its voice comes from and what the check hears it as.</summary>
    /// <param name="aAlso">Other languages to list (the ones a script carries lines in).</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The rows.</returns>
    public async Task<IReadOnlyList<LanguageVoiceRow>> ListAsync(IEnumerable<string>? aAlso = null, CancellationToken aCancellationToken = default)
    {
        var vRows = new List<LanguageVoiceRow>();
        foreach (var vLanguage in KnownLanguages.Concat(aAlso ?? Array.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var vNearest = EpisodeLanguages.NearestChecked(vLanguage);
            vRows.Add(new LanguageVoiceRow(vLanguage, await AddressAsync(vLanguage, aCancellationToken).ConfigureAwait(false) ?? string.Empty, vNearest ?? vLanguage, vNearest is not null));
        }

        return vRows;
    }
}
