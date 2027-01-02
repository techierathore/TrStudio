namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// The tables of Chat. They stand in the module's own file beside the library; the same script is the proposal for the shared database, where
/// it runs unchanged (it only creates what is not there).
/// </summary>
public static class ChatSchema
{
    /// <summary>The module's own file inside the data folder.</summary>
    public const string FileName = "TrStudio.chat.db";

    /// <summary>The script.</summary>
    public const string Sql = """
        CREATE TABLE IF NOT EXISTS "StudioChatSession" (
            "StudioChatSessionId" TEXT NOT NULL,
            "UserId"      TEXT    NOT NULL,
            "ProjectId"   TEXT    NULL,
            "Title"       TEXT    NOT NULL,
            "Provider"    TEXT    NOT NULL,
            "ModelId"     TEXT    NOT NULL,
            "Revision"    TEXT    NULL,
            "Format"      TEXT    NULL,
            "Instructions" TEXT   NULL,
            "PersonaIds"  TEXT    NOT NULL DEFAULT '[]',
            "NextSpeaker" INTEGER NOT NULL DEFAULT 0,
            "Origin"      TEXT    NULL,
            "CompareId"   TEXT    NULL,
            "CreatedUtc"  TEXT    NOT NULL,
            "UpdatedUtc"  TEXT    NOT NULL,
            CONSTRAINT "PkStudioChatSession" PRIMARY KEY ("StudioChatSessionId")
        );
        CREATE INDEX IF NOT EXISTS "IXStudioChatSessionUserId" ON "StudioChatSession" ("UserId", "ProjectId", "UpdatedUtc" DESC);

        CREATE TABLE IF NOT EXISTS "StudioChatMessage" (
            "StudioChatMessageId" TEXT NOT NULL,
            "StudioChatSessionId" TEXT NOT NULL,
            "UserId"      TEXT    NOT NULL,
            "Number"      INTEGER NOT NULL,
            "Role"        TEXT    NOT NULL,
            "Text"        TEXT    NOT NULL,
            "PictureIds"  TEXT    NOT NULL DEFAULT '[]',
            "Provider"    TEXT    NULL,
            "ModelId"     TEXT    NULL,
            "Revision"    TEXT    NULL,
            "Format"      TEXT    NULL,
            "IsWhole"     INTEGER NOT NULL DEFAULT 1,
            "IsImported"  INTEGER NOT NULL DEFAULT 0,
            "AnswersId"   TEXT    NULL,
            "SpeakerId"   TEXT    NULL,
            "SpeakerName" TEXT    NULL,
            "CreatedUtc"  TEXT    NOT NULL,
            CONSTRAINT "PkStudioChatMessage" PRIMARY KEY ("StudioChatMessageId"),
            CONSTRAINT "FkStudioChatMessageStudioChatSession" FOREIGN KEY ("StudioChatSessionId") REFERENCES "StudioChatSession" ("StudioChatSessionId") ON DELETE CASCADE,
            CONSTRAINT "UcStudioChatMessageNumber" UNIQUE ("StudioChatSessionId", "Number")
        );

        CREATE TABLE IF NOT EXISTS "StudioChatCompaction" (
            "StudioChatSessionId" TEXT NOT NULL,
            "UserId"      TEXT    NOT NULL,
            "UpToNumber"  INTEGER NOT NULL,
            "UpToMessageId" TEXT  NOT NULL,
            "Messages"    INTEGER NOT NULL,
            "Text"        TEXT    NOT NULL,
            "CreatedUtc"  TEXT    NOT NULL,
            CONSTRAINT "PkStudioChatCompaction" PRIMARY KEY ("StudioChatSessionId"),
            CONSTRAINT "FkStudioChatCompactionStudioChatSession" FOREIGN KEY ("StudioChatSessionId") REFERENCES "StudioChatSession" ("StudioChatSessionId") ON DELETE CASCADE
        );

        CREATE TABLE IF NOT EXISTS "StudioChatPersona" (
            "StudioChatPersonaId" TEXT NOT NULL,
            "UserId"      TEXT    NOT NULL,
            "Name"        TEXT    NOT NULL,
            "Description" TEXT    NOT NULL,
            "Instructions" TEXT   NOT NULL,
            "IsCard"      INTEGER NOT NULL DEFAULT 0,
            "CreatedUtc"  TEXT    NOT NULL,
            CONSTRAINT "PkStudioChatPersona" PRIMARY KEY ("StudioChatPersonaId")
        );
        CREATE INDEX IF NOT EXISTS "IXStudioChatPersonaUserId" ON "StudioChatPersona" ("UserId");

        CREATE TABLE IF NOT EXISTS "StudioChatMemory" (
            "StudioChatMemoryId" TEXT NOT NULL,
            "UserId"      TEXT    NOT NULL,
            "ProjectId"   TEXT    NULL,
            "PersonaId"   TEXT    NULL,
            "Text"        TEXT    NOT NULL,
            "CreatedUtc"  TEXT    NOT NULL,
            CONSTRAINT "PkStudioChatMemory" PRIMARY KEY ("StudioChatMemoryId")
        );
        CREATE INDEX IF NOT EXISTS "IXStudioChatMemoryUserId" ON "StudioChatMemory" ("UserId", "ProjectId");

        CREATE TABLE IF NOT EXISTS "StudioChatToolSetting" (
            "UserId"      TEXT    NOT NULL,
            "ReadOnly"    INTEGER NOT NULL DEFAULT 1,
            "DesktopActions" INTEGER NOT NULL DEFAULT 0,
            "TurnedOn"    TEXT    NOT NULL DEFAULT '[]',
            CONSTRAINT "PkStudioChatToolSetting" PRIMARY KEY ("UserId")
        );
        """;
}
