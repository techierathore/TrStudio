using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrStudio.Engine.SelfCheck;

/// <summary>The addresses a self-check reads, from the launch arguments.</summary>
public sealed record SelfCheckOptions(string VoiceUrl, string SpeechUrl, string ComfyUrl);

/// <summary>
/// REQ-NFR-028 (BRD-300): the <c>--self-check</c> launch option. Reads only: makes GET calls;
/// writes no file, opens no data folder, touches no sign-in. One JSON object per line goes to the output writer.
/// </summary>
public static class LaunchSelfCheck
{
    /// <summary>Whether the launch arguments ask for the self-check.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <returns>True when <c>--self-check</c> is present.</returns>
    public static bool IsRequested(IReadOnlyList<string> aArguments) => aArguments.Contains("--self-check", StringComparer.Ordinal);

    /// <summary>
    /// Reads the options from the arguments. The voice, speech check and ComfyUI addresses are the SAVED ones (REQ-FN-165, BRD-315, BRD-320):
    /// an argument wins; else the address the app saved (read from the database named by <c>--data</c>, never written); else empty and
    /// the check says no address is saved. No address is written in the code.
    /// </summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aSaved">Reads a saved setting by key, or null to read none.</param>
    /// <returns>The options.</returns>
    public static SelfCheckOptions Parse(IReadOnlyList<string> aArguments, Func<string, string?>? aSaved = null)
    {
        string Value(string aName, string aDefault)
        {
            for (var vIndex = 0; vIndex < aArguments.Count - 1; vIndex++)
            {
                if (aArguments[vIndex] == aName)
                {
                    return aArguments[vIndex + 1];
                }
            }

            return aDefault;
        }

        return new SelfCheckOptions(
            Value("--voice", WithPath(Saved(aSaved, "LocalVoice:BaseUrl"), "/health")),
            Value("--speech", WithPath(Saved(aSaved, "LocalVoice:SpeechCheckUrl"), "/health")),
            Value("--comfy", WithPath(Saved(aSaved, "ComfyUI:Default"), "/system_stats")));
    }

    private static string Saved(Func<string, string?>? aSaved, string aKey) => (aSaved?.Invoke(aKey) ?? string.Empty).Trim().TrimEnd('/');

    private static string WithPath(string aAddress, string aPath) => aAddress.Length == 0 ? string.Empty : aAddress + aPath;

    /// <summary>
    /// Reads the saved addresses from the app's database without changing it (read-only): the Local voice, the speech check, and the
    /// default ComfyUI server's address (or the address kept before the list). Missing file or table gives nothing.
    /// </summary>
    /// <param name="aDatabasePath">The database file named by <c>--data</c>, or empty.</param>
    /// <returns>A reader of saved settings by key.</returns>
    public static Func<string, string?> ReadSaved(string aDatabasePath)
    {
        var vValues = new Dictionary<string, string>(StringComparer.Ordinal);
        if (aDatabasePath.Length > 0 && File.Exists(aDatabasePath))
        {
            try
            {
                using var vConnection = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = aDatabasePath, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly }.ToString());
                vConnection.Open();
                using (var vCommand = vConnection.CreateCommand())
                {
                    vCommand.CommandText = "SELECT \"SettingKey\", \"SettingValue\" FROM \"AppSetting\" WHERE \"SettingKey\" IN ('LocalVoice:BaseUrl', 'LocalVoice:SpeechCheckUrl', 'ComfyUI:BaseUrl')";
                    using var vReader = vCommand.ExecuteReader();
                    while (vReader.Read())
                    {
                        vValues[vReader.GetString(0)] = vReader.GetString(1);
                    }
                }

                try
                {
                    using var vServer = vConnection.CreateCommand();
                    vServer.CommandText = "SELECT \"Address\" FROM \"ComfyServer\" ORDER BY \"IsDefault\" DESC, \"CreatedUtc\" LIMIT 1";
                    if (vServer.ExecuteScalar() is string vAddress && vAddress.Length > 0)
                    {
                        vValues["ComfyUI:Default"] = vAddress;
                    }
                }
                catch (Microsoft.Data.Sqlite.SqliteException)
                {
                    // No list yet: the address kept before it stands in.
                }

                if (!vValues.ContainsKey("ComfyUI:Default") && vValues.TryGetValue("ComfyUI:BaseUrl", out var vLegacy))
                {
                    vValues["ComfyUI:Default"] = vLegacy;
                }
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                // An unreadable database means no saved address; the check says so.
            }
        }

        return aKey => vValues.TryGetValue(aKey, out var vValue) ? vValue : null;
    }

    /// <summary>Builds one result line.</summary>
    /// <param name="aCheck">The check name.</param>
    /// <param name="aPass">Whether it passed.</param>
    /// <param name="aDetail">Extra fields.</param>
    /// <returns>The single-line JSON text.</returns>
    public static string Line(string aCheck, bool aPass, IReadOnlyDictionary<string, object?> aDetail)
    {
        var vObject = new JsonObject { ["check"] = aCheck, ["pass"] = aPass };
        foreach (var vPair in aDetail)
        {
            vObject[vPair.Key] = vPair.Value is null ? null : JsonSerializer.SerializeToNode(vPair.Value);
        }

        return vObject.ToJsonString();
    }

    /// <summary>Runs every check, writing a line each.</summary>
    /// <param name="aOptions">The options.</param>
    /// <param name="aOut">Where the lines go.</param>
    /// <returns>0 when all pass, else 1.</returns>
    public static async Task<int> RunAsync(SelfCheckOptions aOptions, TextWriter aOut)
    {
        var vAll = true;
        using var vHttp = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(5) }) { Timeout = TimeSpan.FromSeconds(8) };
        vAll &= await GetAsync(vHttp, "voice", aOptions.VoiceUrl, aOut, false).ConfigureAwait(false);
        vAll &= await GetAsync(vHttp, "speech", aOptions.SpeechUrl, aOut, false).ConfigureAwait(false);
        vAll &= await GetAsync(vHttp, "comfy", aOptions.ComfyUrl, aOut, true).ConfigureAwait(false);
        return vAll ? 0 : 1;
    }

    private static async Task<bool> GetAsync(HttpClient aHttp, string aName, string aUrl, TextWriter aOut, bool aVersion)
    {
        var vDetail = new Dictionary<string, object?> { ["url"] = aUrl };
        var vPass = false;
        if (aUrl.Length == 0)
        {
            vDetail["error"] = "no address is saved: add it on Hardware & Setup, or pass it as an argument";
            await aOut.WriteLineAsync(Line(aName, false, vDetail)).ConfigureAwait(false);
            return false;
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            using var vResponse = await aHttp.GetAsync(aUrl, cts.Token).ConfigureAwait(false);
            var vBody = await vResponse.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            vPass = vResponse.IsSuccessStatusCode;
            vDetail["status"] = (int)vResponse.StatusCode;
            if (aVersion)
            {
                try
                {
                    vDetail["version"] = JsonNode.Parse(vBody)?["system"]?["comfyui_version"]?.GetValue<string>();
                }
                catch (Exception vParse) when (vParse is JsonException or InvalidOperationException)
                {
                    vDetail["version"] = null;
                }
            }
            else
            {
                vDetail["body"] = vBody.Length > 200 ? vBody[..200] : vBody;
            }
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException)
        {
            vDetail["error"] = vException.Message;
        }

        await aOut.WriteLineAsync(Line(aName, vPass, vDetail)).ConfigureAwait(false);
        return vPass;
    }
}
