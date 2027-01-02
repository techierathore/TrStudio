using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>A saved chat with what the shared contract does not carry.</summary>
internal sealed record StoredChat(StudioChatSession Session, IReadOnlyList<Guid> PersonaIds, int NextSpeaker, string? Origin, Guid? CompareId, DateTime CreatedUtc);

/// <summary>A saved message with what the shared contract does not carry.</summary>
internal sealed record StoredMessage(StudioChatMessage Message, long Number, bool IsImported, Guid? AnswersId, Guid? SpeakerId, string? SpeakerName);

/// <summary>A saved short text and the last message number it stands for.</summary>
internal sealed record StoredCompaction(ChatCompaction Compaction, long UpToNumber);

/// <summary>A message another chat holds.</summary>
internal sealed class ChatHit
{
    public string Title { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Chat's own file (<see cref="ChatSchema"/>). Every statement carries the owner. What is deleted is overwritten on the disk too
/// (secure_delete, and the write-ahead log is emptied after a deletion), so a forgotten line is really gone.
/// </summary>
internal sealed class ChatStore : IDisposable
{
    private const string SessionColumns = """
        "StudioChatSessionId" AS "SessionId", "UserId", "ProjectId", "Title", "Provider", "ModelId", "Revision", "Format", "Instructions", "PersonaIds", "NextSpeaker", "Origin", "CompareId", "CreatedUtc", "UpdatedUtc"
        """;

    private const string MessageColumns = """
        "StudioChatMessageId" AS "MessageId", "Number", "Role", "Text", "PictureIds", "Provider", "ModelId", "Revision", "Format", "IsWhole", "IsImported", "AnswersId", "SpeakerId", "SpeakerName", "CreatedUtc"
        """;

    private readonly LibraryDoor objDoor;
    private readonly SemaphoreSlim objPrepare = new(1, 1);
    private bool blnReady;

    public ChatStore(IConfiguration aSettings)
        : this(Path.Combine(aSettings[LocalStoreOptions.DataFolderKey] ?? throw new InvalidOperationException("The data folder was not set by the app (LocalStore:DataFolder)."), ChatSchema.FileName))
    {
    }

    public ChatStore(string aFile)
    {
        SqliteDapperSetup.EnsureRegistered();
        Folder = Path.GetDirectoryName(aFile)!;
        objDoor = new LibraryDoor(new SqliteConnectionStringBuilder { DataSource = aFile, Mode = SqliteOpenMode.ReadWriteCreate, ForeignKeys = true, DefaultTimeout = 30 }.ToString());
    }

    /// <summary>After this the chats are not opened any more.</summary>
    public void Dispose() => objDoor.Dispose();

    /// <summary>The folder the file stands in.</summary>
    public string Folder { get; }

    /// <summary>Adds chats with their messages, all or none.</summary>
    public async Task AddSessionsAsync(IReadOnlyList<(StoredChat Chat, IReadOnlyList<StoredMessage> Messages)> aChats, string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        await using var vAll = (SqliteTransaction)await vOpen.BeginTransactionAsync(aStop).ConfigureAwait(false);
        foreach (var (vChat, vMessages) in aChats)
        {
            await vOpen.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "StudioChatSession" ("StudioChatSessionId", "UserId", "ProjectId", "Title", "Provider", "ModelId", "Revision", "Format", "Instructions", "PersonaIds", "NextSpeaker", "Origin", "CompareId", "CreatedUtc", "UpdatedUtc")
                VALUES (@SessionId, @aUserId, @ProjectId, @Title, @Provider, @ModelId, @Revision, @Format, @Instructions, @PersonaIds, @NextSpeaker, @Origin, @CompareId, @CreatedUtc, @UpdatedUtc)
                """, new
            {
                vChat.Session.SessionId, aUserId, vChat.Session.ProjectId, vChat.Session.Title, Provider = vChat.Session.Model.Provider.ToString(), vChat.Session.Model.ModelId, vChat.Session.Model.Revision,
                vChat.Session.Model.Format, vChat.Session.Instructions, PersonaIds = JsonSerializer.Serialize(vChat.PersonaIds), vChat.NextSpeaker, vChat.Origin, vChat.CompareId, vChat.CreatedUtc, vChat.Session.UpdatedUtc,
            }, vAll, cancellationToken: aStop)).ConfigureAwait(false);
            foreach (var vMessage in vMessages)
            {
                await InsertAsync(vOpen, vAll, vChat.Session.SessionId, vMessage, aUserId, aStop).ConfigureAwait(false);
            }
        }

        await vAll.CommitAsync(aStop).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StoredChat>> GetSessionsAsync(Guid? aProjectId, string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        var vRows = await vOpen.QueryAsync<SessionRow>(new CommandDefinition(
            $"SELECT {SessionColumns} FROM \"StudioChatSession\" WHERE \"UserId\" = @aUserId AND \"ProjectId\" IS @aProjectId ORDER BY \"UpdatedUtc\" DESC, \"StudioChatSessionId\"",
            new { aUserId, aProjectId }, cancellationToken: aStop)).ConfigureAwait(false);
        return vRows.Select(aRow => aRow.ToChat()).ToArray();
    }

    public async Task<StoredChat?> GetSessionAsync(Guid aSessionId, string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        var vRow = await vOpen.QuerySingleOrDefaultAsync<SessionRow>(new CommandDefinition(
            $"SELECT {SessionColumns} FROM \"StudioChatSession\" WHERE \"StudioChatSessionId\" = @aSessionId AND \"UserId\" = @aUserId", new { aSessionId, aUserId }, cancellationToken: aStop)).ConfigureAwait(false);
        return vRow?.ToChat();
    }

    public Task SetModelAsync(Guid aSessionId, StudioChatModelChoice aModel, string aUserId, CancellationToken aStop) => ChangeAsync("""
        UPDATE "StudioChatSession" SET "Provider" = @Provider, "ModelId" = @ModelId, "Revision" = @Revision, "Format" = @Format, "UpdatedUtc" = @vNow WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId
        """, new { aSessionId, aUserId, Provider = aModel.Provider.ToString(), aModel.ModelId, aModel.Revision, aModel.Format, vNow = DateTime.UtcNow }, aStop);

    public Task SetTitleAsync(Guid aSessionId, string aTitle, string aUserId, CancellationToken aStop) => ChangeAsync("""
        UPDATE "StudioChatSession" SET "Title" = @aTitle, "UpdatedUtc" = @vNow WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId
        """, new { aSessionId, aUserId, aTitle, vNow = DateTime.UtcNow }, aStop);

    /// <summary>The title from the first message. A title the user wrote meanwhile stays.</summary>
    public Task SetFirstTitleAsync(Guid aSessionId, string aTitle, string aUserId, CancellationToken aStop) => ChangeAsync("""
        UPDATE "StudioChatSession" SET "Title" = @aTitle WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId AND "Title" = ''
        """, new { aSessionId, aUserId, aTitle }, aStop);

    /// <summary>Whose turn it is after an answer. When other personas were chosen while it was written, theirs stays.</summary>
    public Task SetNextSpeakerAsync(Guid aSessionId, IReadOnlyList<Guid> aPersonaIds, int aNext, string aUserId, CancellationToken aStop) => ChangeAsync("""
        UPDATE "StudioChatSession" SET "NextSpeaker" = @aNext WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId AND "PersonaIds" = @vIds
        """, new { aSessionId, aUserId, vIds = JsonSerializer.Serialize(aPersonaIds), aNext }, aStop);

    public Task SetSpeakersAsync(Guid aSessionId, IReadOnlyList<Guid> aPersonaIds, int aNext, string aUserId, CancellationToken aStop) => ChangeAsync("""
        UPDATE "StudioChatSession" SET "PersonaIds" = @vIds, "NextSpeaker" = @aNext WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId
        """, new { aSessionId, aUserId, vIds = JsonSerializer.Serialize(aPersonaIds), aNext }, aStop);

    public async Task DeleteSessionAsync(Guid aSessionId, string aUserId, CancellationToken aStop)
    {
        await ChangeAsync("""
            DELETE FROM "StudioChatSession" WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId
            """, new { aSessionId, aUserId }, aStop).ConfigureAwait(false);
        await EmptyLogAsync(aStop).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StoredMessage>> GetMessagesAsync(Guid aSessionId, string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        var vRows = await vOpen.QueryAsync<MessageRow>(new CommandDefinition(
            $"SELECT {MessageColumns} FROM \"StudioChatMessage\" WHERE \"StudioChatSessionId\" = @aSessionId AND \"UserId\" = @aUserId ORDER BY \"Number\"", new { aSessionId, aUserId }, cancellationToken: aStop)).ConfigureAwait(false);
        return vRows.Select(aRow => aRow.ToMessage()).ToArray();
    }

    /// <summary>Adds a message at the end of a chat and marks the chat as changed.</summary>
    public async Task AddMessageAsync(Guid aSessionId, StoredMessage aMessage, string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        await using var vAll = (SqliteTransaction)await vOpen.BeginTransactionAsync(aStop).ConfigureAwait(false);
        await InsertAsync(vOpen, vAll, aSessionId, aMessage, aUserId, aStop).ConfigureAwait(false);
        await vOpen.ExecuteAsync(new CommandDefinition("""
            UPDATE "StudioChatSession" SET "UpdatedUtc" = @vNow WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId
            """, new { aSessionId, aUserId, vNow = DateTime.UtcNow }, vAll, cancellationToken: aStop)).ConfigureAwait(false);
        await vAll.CommitAsync(aStop).ConfigureAwait(false);
    }

    /// <summary>Messages with these words in the user's other chats of the same place.</summary>
    public async Task<IReadOnlyList<ChatHit>> SearchAsync(string aWords, ChatPlace aPlace, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        return (await vOpen.QueryAsync<ChatHit>(new CommandDefinition("""
            SELECT s."Title", m."Role", m."Text", m."CreatedUtc" FROM "StudioChatMessage" m JOIN "StudioChatSession" s ON s."StudioChatSessionId" = m."StudioChatSessionId"
            WHERE s."UserId" = @UserId AND s."ProjectId" IS @ProjectId AND s."StudioChatSessionId" <> @SessionId AND m."Role" IN ('user', 'assistant') AND INSTR(LOWER(m."Text"), LOWER(@aWords)) > 0
            ORDER BY m."CreatedUtc" DESC LIMIT 10
            """, new { aPlace.UserId, aPlace.ProjectId, aPlace.SessionId, aWords }, cancellationToken: aStop)).ConfigureAwait(false)).ToArray();
    }

    public async Task<StoredCompaction?> GetCompactionAsync(Guid aSessionId, string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        var vRow = await vOpen.QuerySingleOrDefaultAsync<CompactionRow>(new CommandDefinition("""
            SELECT "UpToNumber", "UpToMessageId", "Messages", "Text", "CreatedUtc" FROM "StudioChatCompaction" WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId
            """, new { aSessionId, aUserId }, cancellationToken: aStop)).ConfigureAwait(false);
        return vRow is null ? null : new StoredCompaction(new ChatCompaction(vRow.UpToMessageId, (int)vRow.Messages, vRow.Text, vRow.CreatedUtc), vRow.UpToNumber);
    }

    public Task SetCompactionAsync(Guid aSessionId, StoredCompaction aText, string aUserId, CancellationToken aStop) => ChangeAsync("""
        INSERT OR REPLACE INTO "StudioChatCompaction" ("StudioChatSessionId", "UserId", "UpToNumber", "UpToMessageId", "Messages", "Text", "CreatedUtc") VALUES (@aSessionId, @aUserId, @UpToNumber, @UpToMessageId, @Messages, @Text, @CreatedUtc)
        """, new { aSessionId, aUserId, aText.UpToNumber, aText.Compaction.UpToMessageId, aText.Compaction.Messages, aText.Compaction.Text, aText.Compaction.CreatedUtc }, aStop);

    public async Task DeleteCompactionAsync(Guid aSessionId, string aUserId, CancellationToken aStop)
    {
        await ChangeAsync("""DELETE FROM "StudioChatCompaction" WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId""", new { aSessionId, aUserId }, aStop).ConfigureAwait(false);
        await EmptyLogAsync(aStop).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ChatPersona>> GetPersonasAsync(string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        return (await vOpen.QueryAsync<PersonaRow>(new CommandDefinition("""
            SELECT "StudioChatPersonaId" AS "PersonaId", "Name", "Description", "Instructions", "IsCard" FROM "StudioChatPersona" WHERE "UserId" = @aUserId ORDER BY "Name" COLLATE NOCASE, "StudioChatPersonaId"
            """, new { aUserId }, cancellationToken: aStop)).ConfigureAwait(false))
            .Select(aRow => new ChatPersona { PersonaId = aRow.PersonaId, Name = aRow.Name, Description = aRow.Description, Instructions = aRow.Instructions, IsCard = aRow.IsCard != 0 }).ToArray();
    }

    /// <summary>Writes a persona; another user's id changes nothing and answers false.</summary>
    public async Task<bool> SavePersonaAsync(ChatPersona aPersona, string aUserId, CancellationToken aStop) => await ChangeAsync("""
        INSERT INTO "StudioChatPersona" ("StudioChatPersonaId", "UserId", "Name", "Description", "Instructions", "IsCard", "CreatedUtc") VALUES (@PersonaId, @aUserId, @Name, @Description, @Instructions, @IsCard, @vNow)
        ON CONFLICT ("StudioChatPersonaId") DO UPDATE SET "Name" = excluded."Name", "Description" = excluded."Description", "Instructions" = excluded."Instructions" WHERE "UserId" = excluded."UserId"
        """, new { aPersona.PersonaId, aUserId, aPersona.Name, aPersona.Description, aPersona.Instructions, aPersona.IsCard, vNow = DateTime.UtcNow }, aStop).ConfigureAwait(false) > 0;

    public async Task<bool> DeletePersonaAsync(Guid aPersonaId, string aUserId, CancellationToken aStop)
    {
        await ChangeAsync("""DELETE FROM "StudioChatMemory" WHERE "PersonaId" = @aPersonaId AND "UserId" = @aUserId""", new { aPersonaId, aUserId }, aStop).ConfigureAwait(false);
        var vGone = await ChangeAsync("""DELETE FROM "StudioChatPersona" WHERE "StudioChatPersonaId" = @aPersonaId AND "UserId" = @aUserId""", new { aPersonaId, aUserId }, aStop).ConfigureAwait(false) > 0;
        await EmptyLogAsync(aStop).ConfigureAwait(false);
        return vGone;
    }

    public async Task<IReadOnlyList<ChatMemory>> GetMemoriesAsync(Guid? aProjectId, string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        return (await vOpen.QueryAsync<ChatMemory>(new CommandDefinition("""
            SELECT "StudioChatMemoryId" AS "MemoryId", "ProjectId", "PersonaId", "Text", "CreatedUtc" FROM "StudioChatMemory" WHERE "UserId" = @aUserId AND "ProjectId" IS @aProjectId ORDER BY "CreatedUtc", "StudioChatMemoryId"
            """, new { aUserId, aProjectId }, cancellationToken: aStop)).ConfigureAwait(false)).ToArray();
    }

    public Task AddMemoryAsync(ChatMemory aMemory, string aUserId, CancellationToken aStop) => ChangeAsync("""
        INSERT INTO "StudioChatMemory" ("StudioChatMemoryId", "UserId", "ProjectId", "PersonaId", "Text", "CreatedUtc") VALUES (@MemoryId, @aUserId, @ProjectId, @PersonaId, @Text, @CreatedUtc)
        """, new { aMemory.MemoryId, aUserId, aMemory.ProjectId, aMemory.PersonaId, aMemory.Text, aMemory.CreatedUtc }, aStop);

    public async Task<bool> ForgetAsync(Guid aMemoryId, string aUserId, CancellationToken aStop)
    {
        var vGone = await ChangeAsync("""DELETE FROM "StudioChatMemory" WHERE "StudioChatMemoryId" = @aMemoryId AND "UserId" = @aUserId""", new { aMemoryId, aUserId }, aStop).ConfigureAwait(false) > 0;
        await EmptyLogAsync(aStop).ConfigureAwait(false);
        return vGone;
    }

    public async Task<ChatToolSettings> GetToolsAsync(string aUserId, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        var vRow = await vOpen.QuerySingleOrDefaultAsync<ToolRow>(new CommandDefinition("""
            SELECT "ReadOnly", "DesktopActions", "TurnedOn" FROM "StudioChatToolSetting" WHERE "UserId" = @aUserId
            """, new { aUserId }, cancellationToken: aStop)).ConfigureAwait(false);
        return vRow is null ? new ChatToolSettings() : new ChatToolSettings { ReadOnly = vRow.ReadOnly != 0, DesktopActions = vRow.DesktopActions != 0, TurnedOn = JsonSerializer.Deserialize<string[]>(vRow.TurnedOn) ?? [] };
    }

    public Task SetToolsAsync(ChatToolSettings aSettings, string aUserId, CancellationToken aStop) => ChangeAsync("""
        INSERT OR REPLACE INTO "StudioChatToolSetting" ("UserId", "ReadOnly", "DesktopActions", "TurnedOn") VALUES (@aUserId, @ReadOnly, @DesktopActions, @vOn)
        """, new { aUserId, aSettings.ReadOnly, aSettings.DesktopActions, vOn = JsonSerializer.Serialize(aSettings.TurnedOn) }, aStop);

    private static async Task InsertAsync(SqliteConnection aOpen, SqliteTransaction aAll, Guid aSessionId, StoredMessage aRow, string aUserId, CancellationToken aStop)
    {
        var vModel = aRow.Message.Model;
        var vAdded = await aOpen.ExecuteAsync(new CommandDefinition("""
            INSERT INTO "StudioChatMessage" ("StudioChatMessageId", "StudioChatSessionId", "UserId", "Number", "Role", "Text", "PictureIds", "Provider", "ModelId", "Revision", "Format", "IsWhole", "IsImported", "AnswersId", "SpeakerId", "SpeakerName", "CreatedUtc")
            SELECT @MessageId, @aSessionId, @aUserId, COALESCE((SELECT MAX("Number") FROM "StudioChatMessage" WHERE "StudioChatSessionId" = @aSessionId), 0) + 1, @Role, @Text, @PictureIds, @Provider, @ModelId, @Revision, @Format, @IsWhole, @IsImported, @AnswersId, @SpeakerId, @SpeakerName, @CreatedUtc
            WHERE EXISTS (SELECT 1 FROM "StudioChatSession" WHERE "StudioChatSessionId" = @aSessionId AND "UserId" = @aUserId)
            """, new
        {
            aRow.Message.MessageId, aSessionId, aUserId, aRow.Message.Role, aRow.Message.Text, PictureIds = JsonSerializer.Serialize(aRow.Message.PictureAssetIds), Provider = vModel?.Provider.ToString(),
            vModel?.ModelId, vModel?.Revision, vModel?.Format, aRow.Message.IsWhole, aRow.IsImported, aRow.AnswersId, aRow.SpeakerId, aRow.SpeakerName, aRow.Message.CreatedUtc,
        }, aAll, cancellationToken: aStop)).ConfigureAwait(false);
        if (vAdded == 0)
        {
            throw ChatFailure.NoChat();
        }
    }

    private async Task<int> ChangeAsync(string aSql, object aValues, CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        return await vOpen.ExecuteAsync(new CommandDefinition(aSql, aValues, cancellationToken: aStop)).ConfigureAwait(false);
    }

    private async Task EmptyLogAsync(CancellationToken aStop)
    {
        await using var vOpen = await OpenAsync(aStop).ConfigureAwait(false);
        await vOpen.ExecuteAsync(new CommandDefinition("PRAGMA wal_checkpoint(TRUNCATE);", cancellationToken: aStop)).ConfigureAwait(false);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken aStop)
    {
        aStop.ThrowIfCancellationRequested();
        var vOpen = objDoor.Open();
        try
        {
            await vOpen.ExecuteAsync("PRAGMA secure_delete = ON;").ConfigureAwait(false);
            if (!Volatile.Read(ref blnReady))
            {
                await PrepareAsync(vOpen, aStop).ConfigureAwait(false);
            }

            return vOpen;
        }
        catch
        {
            await vOpen.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task PrepareAsync(SqliteConnection aOpen, CancellationToken aStop)
    {
        await objPrepare.WaitAsync(aStop).ConfigureAwait(false);
        try
        {
            if (!blnReady)
            {
                await aOpen.ExecuteAsync(new CommandDefinition(ChatSchema.Sql, cancellationToken: aStop)).ConfigureAwait(false);
                Volatile.Write(ref blnReady, true);
            }
        }
        finally
        {
            objPrepare.Release();
        }
    }

    private static StudioChatModelChoice Choice(string? aProvider, string? aModelId, string? aRevision, string? aFormat) =>
        new() { Provider = Enum.TryParse<StudioChatProvider>(aProvider, out var vProvider) ? vProvider : StudioChatProvider.None, ModelId = aModelId ?? string.Empty, Revision = aRevision, Format = aFormat };

    private sealed class SessionRow
    {
        public Guid SessionId { get; set; }
        public Guid? ProjectId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Provider { get; set; }
        public string? ModelId { get; set; }
        public string? Revision { get; set; }
        public string? Format { get; set; }
        public string? Instructions { get; set; }
        public string PersonaIds { get; set; } = "[]";
        public long NextSpeaker { get; set; }
        public string? Origin { get; set; }
        public Guid? CompareId { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }

        public StoredChat ToChat() => new(
            new StudioChatSession { SessionId = SessionId, ProjectId = ProjectId, Title = Title, Model = Choice(Provider, ModelId, Revision, Format), Instructions = Instructions, UpdatedUtc = UpdatedUtc },
            JsonSerializer.Deserialize<Guid[]>(PersonaIds) ?? [], (int)NextSpeaker, Origin, CompareId, CreatedUtc);
    }

    private sealed class MessageRow
    {
        public Guid MessageId { get; set; }
        public long Number { get; set; }
        public string Role { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string PictureIds { get; set; } = "[]";
        public string? Provider { get; set; }
        public string? ModelId { get; set; }
        public string? Revision { get; set; }
        public string? Format { get; set; }
        public long IsWhole { get; set; }
        public long IsImported { get; set; }
        public Guid? AnswersId { get; set; }
        public Guid? SpeakerId { get; set; }
        public string? SpeakerName { get; set; }
        public DateTime CreatedUtc { get; set; }

        public StoredMessage ToMessage() => new(
            new StudioChatMessage
            {
                MessageId = MessageId, Role = Role, Text = Text, PictureAssetIds = JsonSerializer.Deserialize<Guid[]>(PictureIds) ?? [], IsWhole = IsWhole != 0, CreatedUtc = CreatedUtc,
                Model = Provider is null ? null : Choice(Provider, ModelId, Revision, Format),
            }, Number, IsImported != 0, AnswersId, SpeakerId, SpeakerName);
    }

    private sealed class CompactionRow
    {
        public long UpToNumber { get; set; }
        public Guid UpToMessageId { get; set; }
        public long Messages { get; set; }
        public string Text { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
    }

    private sealed class PersonaRow
    {
        public Guid PersonaId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Instructions { get; set; } = string.Empty;
        public long IsCard { get; set; }
    }

    private sealed class ToolRow
    {
        public long ReadOnly { get; set; }
        public long DesktopActions { get; set; }
        public string TurnedOn { get; set; } = "[]";
    }
}
