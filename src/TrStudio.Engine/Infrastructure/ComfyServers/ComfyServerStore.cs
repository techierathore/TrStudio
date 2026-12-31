using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Security;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Infrastructure.ComfyServers;

/// <summary>The saved list of ComfyUI servers (REQ-UI-192, BRD-314, ADR-054).</summary>
public interface IComfyServerStore : IComfyServerResolver
{
    /// <summary>Lists the servers, the default first.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The servers.</returns>
    Task<IReadOnlyList<ComfyServerView>> ListAsync(CancellationToken aCancellationToken = default);

    /// <summary>Adds a server, or changes the one the request names.</summary>
    /// <param name="aRequest">The typed values.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result with a plain message.</returns>
    Task<ComfyServerSaveResult> SaveAsync(ComfyServerSaveRequest aRequest, CancellationToken aCancellationToken = default);

    /// <summary>Removes a server. The default cannot be removed while others stay: make another the default first.</summary>
    /// <param name="aServerId">The server.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A plain message; empty when removed.</returns>
    Task<string> RemoveAsync(Guid aServerId, CancellationToken aCancellationToken = default);

    /// <summary>Makes a server the default for new jobs.</summary>
    /// <param name="aServerId">The server.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when the server exists.</returns>
    Task<bool> MakeDefaultAsync(Guid aServerId, CancellationToken aCancellationToken = default);

    /// <summary>Keeps what a Test read.</summary>
    /// <param name="aServerId">The server.</param>
    /// <param name="aResult">The result.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task KeepTestAsync(Guid aServerId, ComfyServerTestResult aResult, CancellationToken aCancellationToken = default);

    /// <summary>The server a run of Episodes was made on, or null (the default).</summary>
    /// <param name="aRunId">The run.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The server id.</returns>
    Task<Guid?> GetRunServerAsync(Guid aRunId, CancellationToken aCancellationToken = default);

    /// <summary>Keeps the server a run of Episodes is made on.</summary>
    /// <param name="aRunId">The run.</param>
    /// <param name="aServerId">The server, or null for the default.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task SetRunServerAsync(Guid aRunId, Guid? aServerId, CancellationToken aCancellationToken = default);

    /// <summary>Loads the default server's address into the shared options (at start), so calls made outside a scope use it.</summary>
    /// <param name="aOptions">The shared options.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task LoadDefaultIntoAsync(ComfyUiOptions aOptions, CancellationToken aCancellationToken = default);
}

/// <summary>
/// Dapper <see cref="IComfyServerStore"/> over the "ComfyServer" table (script 1890). The helper's key is sealed with AES-GCM under the
/// unlock key the operating system keeps for the user (<see cref="IKeyProtector"/>), as provider keys are; it never leaves this class
/// except to be put in a call's header, and the list never carries it.
/// </summary>
public sealed class ComfyServerStore : IComfyServerStore
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);

    private readonly IDbConnectionFactory objConnectionFactory;
    private readonly IKeyProtector? objProtector;
    private readonly IAppSettingStore? objSettings;

    /// <summary>Initialises the store.</summary>
    /// <param name="aConnectionFactory">Factory of open connections.</param>
    /// <param name="aProtector">The operating system's protection for the unlock key; without it no key can be kept.</param>
    /// <param name="aSettings">The app's settings, read once for the address kept before the list existed.</param>
    public ComfyServerStore(IDbConnectionFactory aConnectionFactory, IKeyProtector? aProtector = null, IAppSettingStore? aSettings = null)
    {
        objConnectionFactory = aConnectionFactory;
        objProtector = aProtector;
        objSettings = aSettings;
    }

    private sealed class Row
    {
        public Guid ComfyServerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string HelperAddress { get; set; } = string.Empty;
        public string? HelperKeyEnc { get; set; }
        public long IsDefault { get; set; }
        public DateTime? LastTestedUtc { get; set; }
        public string? LastTestJson { get; set; }
        public string? PasswordEnc { get; set; }
        public string RunPodPodId { get; set; } = string.Empty;
        public string StoppedNote { get; set; } = string.Empty;
    }

    private const string Select = """SELECT "ComfyServerId", "Name", "Address", "HelperAddress", "HelperKeyEnc", "IsDefault", "LastTestedUtc", "LastTestJson", "PasswordEnc", "RunPodPodId", "StoppedNote" FROM "ComfyServer" """;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComfyServerView>> ListAsync(CancellationToken aCancellationToken = default)
    {
        var vRows = await ReadAllAsync(aCancellationToken).ConfigureAwait(false);
        return vRows.Select(ToView).ToList();
    }

    /// <inheritdoc />
    public async Task<ComfyServerContext?> ResolveAsync(Guid? aServerId, CancellationToken aCancellationToken = default)
    {
        var vRows = await ReadAllAsync(aCancellationToken).ConfigureAwait(false);
        var vRow = aServerId is { } vId && vRows.FirstOrDefault(aRow => aRow.ComfyServerId == vId) is { } vFound
            ? vFound
            : vRows.FirstOrDefault(aRow => aRow.IsDefault != 0) ?? vRows.FirstOrDefault();
        if (vRow is null)
        {
            return null;
        }

        var vKey = TryUnseal(vRow.HelperKeyEnc);
        var vPassword = TryUnseal(vRow.PasswordEnc);
        ComfyServerPasswords.Remember(vRow.Address, vPassword);
        return new ComfyServerContext(vRow.ComfyServerId, vRow.Name, vRow.Address, vRow.HelperAddress, vKey, vPassword, vRow.RunPodPodId);
    }

    /// <inheritdoc />
    public async Task<ComfyServerSaveResult> SaveAsync(ComfyServerSaveRequest aRequest, CancellationToken aCancellationToken = default)
    {
        var vName = (aRequest.Name ?? string.Empty).Trim();
        if (vName.Length == 0)
        {
            return new ComfyServerSaveResult { Message = "Give the server a name, for example the name of the machine." };
        }

        var vAddress = Clean(aRequest.Address);
        if (!IsAddress(vAddress))
        {
            return new ComfyServerSaveResult { Message = "That is not a ComfyUI address. Type the address the server answers on, starting with http://." };
        }

        var vHelper = Clean(aRequest.HelperAddress);
        if (vHelper.Length > 0 && !IsAddress(vHelper))
        {
            return new ComfyServerSaveResult { Message = "That is not a helper address. Type the address the helper answers on, starting with http://, or leave it empty." };
        }

        var vRows = await ReadAllAsync(aCancellationToken).ConfigureAwait(false);
        var vOthers = vRows.Where(aRow => aRow.ComfyServerId != aRequest.ServerId).ToList();
        if (vOthers.Any(aRow => string.Equals(aRow.Name, vName, StringComparison.OrdinalIgnoreCase)))
        {
            return new ComfyServerSaveResult { Message = $"A server named {vName} is already in the list. Pick another name." };
        }

        string? vSealed = null;
        var vEditing = aRequest.ServerId is { } vEditId ? vRows.FirstOrDefault(aRow => aRow.ComfyServerId == vEditId) : null;
        if (!string.IsNullOrEmpty(aRequest.HelperKey))
        {
            if (objProtector is null)
            {
                return new ComfyServerSaveResult { Message = "The helper key cannot be kept safely on this computer, so it was not saved." };
            }

            vSealed = Seal(aRequest.HelperKey.Trim());
        }
        else if (vHelper.Length > 0)
        {
            vSealed = vEditing?.HelperKeyEnc;
        }

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        Guid vServerId;
        if (vEditing is not null)
        {
            vServerId = vEditing.ComfyServerId;
            const string Update = """UPDATE "ComfyServer" SET "Name" = @aName, "Address" = @aAddress, "HelperAddress" = @aHelper, "HelperKeyEnc" = @aKey, "LastTestedUtc" = NULL, "LastTestJson" = NULL WHERE "ComfyServerId" = @aId""";
            await vConnection.ExecuteAsync(new CommandDefinition(Update, new { aId = vServerId, aName = vName, aAddress = vAddress, aHelper = vHelper, aKey = vHelper.Length == 0 ? null : vSealed }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        }
        else
        {
            vServerId = Guid.NewGuid();
            const string Insert = """INSERT INTO "ComfyServer" ("ComfyServerId", "Name", "Address", "HelperAddress", "HelperKeyEnc", "IsDefault") VALUES (@aId, @aName, @aAddress, @aHelper, @aKey, @aDefault)""";
            await vConnection.ExecuteAsync(new CommandDefinition(Insert, new { aId = vServerId, aName = vName, aAddress = vAddress, aHelper = vHelper, aKey = vHelper.Length == 0 ? null : vSealed, aDefault = vRows.Count == 0 ? 1 : 0 }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        }

        var vSaved = (await ListAsync(aCancellationToken).ConfigureAwait(false)).First(aView => aView.ServerId == vServerId);
        return new ComfyServerSaveResult { Saved = true, Server = vSaved };
    }

    /// <inheritdoc />
    public async Task<string> RemoveAsync(Guid aServerId, CancellationToken aCancellationToken = default)
    {
        var vRows = await ReadAllAsync(aCancellationToken).ConfigureAwait(false);
        var vRow = vRows.FirstOrDefault(aRow => aRow.ComfyServerId == aServerId);
        if (vRow is null)
        {
            return "That server is not in the list.";
        }

        if (vRow.IsDefault != 0 && vRows.Count > 1)
        {
            return $"{vRow.Name} is the default. Make another server the default first, then remove it.";
        }

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition("""DELETE FROM "ComfyServer" WHERE "ComfyServerId" = @aServerId""", new { aServerId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return string.Empty;
    }

    /// <inheritdoc />
    public async Task<bool> MakeDefaultAsync(Guid aServerId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vExists = await vConnection.ExecuteScalarAsync<long>(new CommandDefinition("""SELECT COUNT(*) FROM "ComfyServer" WHERE "ComfyServerId" = @aServerId""", new { aServerId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        if (vExists == 0)
        {
            return false;
        }

        await vConnection.ExecuteAsync(new CommandDefinition("""UPDATE "ComfyServer" SET "IsDefault" = CASE WHEN "ComfyServerId" = @aServerId THEN 1 ELSE 0 END""", new { aServerId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task KeepTestAsync(Guid aServerId, ComfyServerTestResult aResult, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            """UPDATE "ComfyServer" SET "LastTestedUtc" = @aWhen, "LastTestJson" = @aJson WHERE "ComfyServerId" = @aServerId""",
            new { aServerId, aWhen = aResult.TestedUtc ?? DateTime.UtcNow, aJson = JsonSerializer.Serialize(aResult, cJson) }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Guid?> GetRunServerAsync(Guid aRunId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.ExecuteScalarAsync<Guid?>(new CommandDefinition("""SELECT "ComfyServerId" FROM "EpisodeRun" WHERE "EpisodeRunId" = @aRunId""", new { aRunId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SetRunServerAsync(Guid aRunId, Guid? aServerId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition("""UPDATE "EpisodeRun" SET "ComfyServerId" = @aServerId WHERE "EpisodeRunId" = @aRunId""", new { aRunId, aServerId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task LoadDefaultIntoAsync(ComfyUiOptions aOptions, CancellationToken aCancellationToken = default)
    {
        var vDefault = await ResolveAsync(null, aCancellationToken).ConfigureAwait(false);
        if (vDefault is not null)
        {
            aOptions.BaseUrl = vDefault.Address;
        }
        else if (objSettings is not null && await objSettings.GetAsync(AppSettingStore.ComfyUiBaseUrlKey, aCancellationToken).ConfigureAwait(false) is { } vSaved && !string.IsNullOrWhiteSpace(vSaved))
        {
            aOptions.BaseUrl = vSaved.Trim();
        }
    }

    private async Task<List<Row>> ReadAllAsync(CancellationToken aCancellationToken)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRows = await vConnection.QueryAsync<Row>(new CommandDefinition(Select + """ORDER BY "IsDefault" DESC, "CreatedUtc", "Name" """, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        var vList = vRows.ToList();
        foreach (var vRow in vList.Where(aRow => !string.IsNullOrEmpty(aRow.PasswordEnc)))
        {
            // A server that asks for a password (a RunPod computer, BRD-326) gets it on every call TrStudio makes to its address.
            ComfyServerPasswords.Remember(vRow.Address, TryUnseal(vRow.PasswordEnc));
        }

        return vList;
    }

    /// <summary>
    /// Adds the RunPod computer as a ComfyUI server, or points the row it had before at the new computer (BRD-322): its address, the
    /// password its ComfyUI asks for (sealed) and its pod id. It never becomes the default by itself.
    /// </summary>
    /// <param name="aName">The name, e.g. "RunPod · " and the card's name.</param>
    /// <param name="aAddress">The computer's ComfyUI address.</param>
    /// <param name="aPassword">The password its ComfyUI asks for.</param>
    /// <param name="aPodId">RunPod's id for the computer.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The server's id.</returns>
    public async Task<Guid> SaveRunPodAsync(string aName, string aAddress, string aPassword, string aPodId, CancellationToken aCancellationToken = default)
    {
        if (objProtector is null)
        {
            throw new InvalidOperationException("The RunPod computer's password cannot be kept safely on this computer.");
        }

        var vRows = await ReadAllAsync(aCancellationToken).ConfigureAwait(false);
        var vExisting = vRows.FirstOrDefault(aRow => aRow.RunPodPodId.Length > 0);
        var vName = aName;
        if (vRows.Any(aRow => aRow.ComfyServerId != vExisting?.ComfyServerId && string.Equals(aRow.Name, vName, StringComparison.OrdinalIgnoreCase)))
        {
            vName = aName + " (RunPod)";
        }

        var vSealed = Seal(aPassword);
        var vAddress = Clean(aAddress);
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        Guid vServerId;
        if (vExisting is not null)
        {
            vServerId = vExisting.ComfyServerId;
            await vConnection.ExecuteAsync(new CommandDefinition(
                """UPDATE "ComfyServer" SET "Name" = @aName, "Address" = @aAddress, "HelperAddress" = '', "HelperKeyEnc" = NULL, "PasswordEnc" = @aSealed, "RunPodPodId" = @aPodId, "StoppedNote" = '', "LastTestedUtc" = NULL, "LastTestJson" = NULL WHERE "ComfyServerId" = @aId""",
                new { aId = vServerId, aName = vName, aAddress = vAddress, aSealed = vSealed, aPodId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
            if (vExisting.RunPodPodId != aPodId)
            {
                // Jarvis, 24 Dec 2026 (REQ-UI-209): a new computer showed "All files are in: 11 of 11" from the 23 Dec computer's rows.
                // The file rows belong to the computer that runs now: a new one starts with none.
                await vConnection.ExecuteAsync(new CommandDefinition("""DELETE FROM "ModelInstall" WHERE "ServerId" = @aId""",
                    new { aId = vServerId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
            }
        }
        else
        {
            vServerId = Guid.NewGuid();
            await vConnection.ExecuteAsync(new CommandDefinition(
                """INSERT INTO "ComfyServer" ("ComfyServerId", "Name", "Address", "HelperAddress", "PasswordEnc", "RunPodPodId", "IsDefault") VALUES (@aId, @aName, @aAddress, '', @aSealed, @aPodId, @aDefault)""",
                new { aId = vServerId, aName = vName, aAddress = vAddress, aSealed = vSealed, aPodId, aDefault = vRows.Count == 0 ? 1 : 0 }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        }

        ComfyServerPasswords.Remember(vAddress, aPassword);
        return vServerId;
    }

    /// <summary>Marks the RunPod computer's server as stopped (BRD-322): it stays in the list as Stopped, its password is forgotten.</summary>
    /// <param name="aPodId">RunPod's id for the computer.</param>
    /// <param name="aNote">Why it stopped, in plain words.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task MarkRunPodStoppedAsync(string aPodId, string aNote, CancellationToken aCancellationToken = default)
    {
        var vRows = await ReadAllAsync(aCancellationToken).ConfigureAwait(false);
        foreach (var vRow in vRows.Where(aRow => aRow.RunPodPodId == aPodId))
        {
            ComfyServerPasswords.Remember(vRow.Address, null);
        }

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            """UPDATE "ComfyServer" SET "StoppedNote" = @aNote, "PasswordEnc" = NULL WHERE "RunPodPodId" = @aPodId""",
            new { aPodId, aNote = string.IsNullOrWhiteSpace(aNote) ? "Stopped" : aNote }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    private string TryUnseal(string? aSealed)
    {
        try
        {
            return Unseal(aSealed);
        }
        catch (Exception vException) when (vException is CryptographicException or FormatException)
        {
            return string.Empty;
        }
    }

    private static ComfyServerView ToView(Row aRow)
    {
        ComfyServerTestResult? vTest = null;
        if (!string.IsNullOrWhiteSpace(aRow.LastTestJson))
        {
            try
            {
                vTest = JsonSerializer.Deserialize<ComfyServerTestResult>(aRow.LastTestJson, cJson);
            }
            catch (JsonException)
            {
                // A test kept by an older build that cannot be read is shown as never tested.
            }
        }

        return new ComfyServerView
        {
            ServerId = aRow.ComfyServerId,
            Name = aRow.Name,
            Address = aRow.Address,
            HelperAddress = aRow.HelperAddress,
            HasHelperKey = !string.IsNullOrEmpty(aRow.HelperKeyEnc),
            IsDefault = aRow.IsDefault != 0,
            LastTestedUtc = aRow.LastTestedUtc,
            LastTest = vTest,
            RunPodPodId = aRow.RunPodPodId,
            IsStopped = aRow.RunPodPodId.Length > 0 && aRow.StoppedNote.Length > 0,
            StoppedNote = aRow.StoppedNote
        };
    }

    /// <summary>The address as kept: trimmed, no trailing slash.</summary>
    /// <param name="aAddress">What was typed.</param>
    /// <returns>The cleaned address.</returns>
    public static string Clean(string? aAddress) => (aAddress ?? string.Empty).Trim().TrimEnd('/');

    /// <summary>Whether the text is an http or https address.</summary>
    /// <param name="aAddress">The address.</param>
    /// <returns>True when it is.</returns>
    public static bool IsAddress(string aAddress)
        => Uri.TryCreate(aAddress, UriKind.Absolute, out var vUri) && (vUri.Scheme == Uri.UriSchemeHttp || vUri.Scheme == Uri.UriSchemeHttps) && vUri.Host.Length > 0;

    private string Seal(string aSecret)
    {
        var vKey = objProtector!.GetOrCreateDataKey();
        var vNonce = RandomNumberGenerator.GetBytes(NonceSize);
        var vPlain = Encoding.UTF8.GetBytes(aSecret);
        var vCipher = new byte[vPlain.Length];
        var vTag = new byte[TagSize];
        using var vAes = new AesGcm(vKey, TagSize);
        vAes.Encrypt(vNonce, vPlain, vCipher, vTag);
        var vPayload = new byte[NonceSize + TagSize + vCipher.Length];
        Buffer.BlockCopy(vNonce, 0, vPayload, 0, NonceSize);
        Buffer.BlockCopy(vTag, 0, vPayload, NonceSize, TagSize);
        Buffer.BlockCopy(vCipher, 0, vPayload, NonceSize + TagSize, vCipher.Length);
        return Convert.ToBase64String(vPayload);
    }

    private string Unseal(string? aSealed)
    {
        if (string.IsNullOrEmpty(aSealed) || objProtector is null)
        {
            return string.Empty;
        }

        var vPayload = Convert.FromBase64String(aSealed);
        var vPlain = new byte[vPayload.Length - NonceSize - TagSize];
        using var vAes = new AesGcm(objProtector.GetOrCreateDataKey(), TagSize);
        vAes.Decrypt(vPayload.AsSpan(0, NonceSize), vPayload.AsSpan(NonceSize + TagSize), vPayload.AsSpan(NonceSize, TagSize), vPlain);
        return Encoding.UTF8.GetString(vPlain);
    }
}
