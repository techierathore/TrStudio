using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// Which bytes a character's voice consent is for (BRD-382). A consent given now is saved together with them, or not at all, so one without a note
/// is always one from before 1 January 2027. Its recording is tied to it once, and only when these very bytes were checked from outside the library
/// (<see cref="KnownVoices"/>); from then on other bytes have no consent. Nothing else says which bytes were agreed to, a file's date least of all: any
/// program can set it. Such a consent is left as it is, without effect, and the card asks for it once more, beside the recording.
/// </summary>
internal static class CharacterVoiceBinding
{
    // One writer at a time in the app, so two first looks cannot tie two different recordings.
    private static readonly SemaphoreSlim Writer = new(1, 1);

    /// <summary>The SHA-256 of the recording as it is on the disk now.</summary>
    /// <param name="aVoice">The recording.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Lower-case hex; null when the file is missing or cannot be read.</returns>
    public static async Task<string?> HashAsync(GeneratedAsset aVoice, CancellationToken aCancellationToken)
    {
        try
        {
            await using var vRecording = File.OpenRead(aVoice.StoragePath);
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(vRecording, aCancellationToken).ConfigureAwait(false));
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Whether the recording is the one its consent in force is for; one from before is tied to it here, when its bytes were checked from outside.</summary>
    /// <param name="aAssets">The kept recordings.</param>
    /// <param name="aVoice">The recording.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aKnown">The recordings that were checked from outside.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>True for the bytes the consent is for; false for other bytes and for a file that is missing or cannot be read; null when the consent is from
    /// before and nothing says which recording it was given for. Nothing is noted then, so a checked recording can still be tied when it is back.</returns>
    public static async Task<bool?> IsForAsync(IAssetRepository aAssets, GeneratedAsset aVoice, string aUserId, KnownVoices aKnown, CancellationToken aCancellationToken)
    {
        var vHash = await HashAsync(aVoice, aCancellationToken).ConfigureAwait(false);
        var vNoted = CharacterVoiceOrigin.ConsentHash(aVoice.ProvenanceJson);
        if (vNoted is null)
        {
            if (vHash is null || !aKnown.Has(aVoice.AssetId, vHash))
            {
                return null;
            }

            vNoted = await NoteAsync(aAssets, aVoice.AssetId, aUserId, vHash, aCancellationToken).ConfigureAwait(false);
        }

        return vHash is not null && vHash == vNoted;
    }

    /// <summary>Saves a new consent and the bytes it is for in one step: either both are kept or neither is.</summary>
    /// <param name="aConnections">The app's own database.</param>
    /// <param name="aEvidence">The consent that was given.</param>
    /// <param name="aRecordingId">The recording.</param>
    /// <param name="aHash">The SHA-256 of its bytes.</param>
    /// <param name="aCancellationToken">Token to cancel; nothing is kept then.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The recording is not the user's any more, so nothing was kept.</exception>
    public static async Task GrantAsync(IDbConnectionFactory aConnections, ConsentEvidence aEvidence, Guid aRecordingId, string aHash, CancellationToken aCancellationToken)
    {
        if (!aEvidence.ConsentGranted || aHash.Length != 64 || !aHash.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("A voice consent is saved with the SHA-256 of its recording.", nameof(aHash));
        }

        await Writer.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            using var vConnection = await aConnections.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
            using var vTransaction = vConnection.BeginTransaction();
            var vOwned = new { aRecordingId, aUserId = aEvidence.UserId };
            var vNotes = Notes(await vConnection.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                """SELECT "ProvenanceJson" FROM "GeneratedAsset" WHERE "GeneratedAssetId" = @aRecordingId AND "UserId" = @aUserId""", vOwned, vTransaction, cancellationToken: aCancellationToken)).ConfigureAwait(false));
            vNotes[CharacterVoiceOrigin.ConsentHashField] = aHash;
            var vChanged = await vConnection.ExecuteAsync(new CommandDefinition(
                """UPDATE "GeneratedAsset" SET "ProvenanceJson" = @aNotes WHERE "GeneratedAssetId" = @aRecordingId AND "UserId" = @aUserId""",
                new { aNotes = vNotes.ToJsonString(), aRecordingId, aUserId = aEvidence.UserId }, vTransaction, cancellationToken: aCancellationToken)).ConfigureAwait(false);
            if (vChanged != 1)
            {
                throw new InvalidOperationException("The voice sample is not there any more, so no consent was recorded.");
            }

            await vConnection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO "ConsentEvidence" ("EvidenceId", "UserId", "SubjectReference", "Modality", "EvidenceType", "EvidenceDetail", "ConsentGranted", "CreatedUtc")
                VALUES (@aEvidenceId, @aUserId, @aSubjectReference, @aModality, @aEvidenceType, @aEvidenceDetail, TRUE, @aCreatedUtc)
                """,
                new
                {
                    aEvidenceId = aEvidence.EvidenceId, aUserId = aEvidence.UserId, aSubjectReference = aEvidence.SubjectReference, aModality = aEvidence.Modality.ToString(),
                    aEvidenceType = aEvidence.EvidenceType, aEvidenceDetail = aEvidence.EvidenceDetail, aCreatedUtc = aEvidence.CreatedUtc,
                }, vTransaction, cancellationToken: aCancellationToken)).ConfigureAwait(false);
            vTransaction.Commit();
        }
        finally
        {
            Writer.Release();
        }
    }

    /// <summary>Ties a consent from before to the bytes its recording has now. The first note stays for good.</summary>
    /// <param name="aAssets">The kept recordings.</param>
    /// <param name="aRecordingId">The recording.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aHash">The SHA-256 of the bytes.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>What is noted now; null when the recording is not the user's.</returns>
    private static async Task<string?> NoteAsync(IAssetRepository aAssets, Guid aRecordingId, string aUserId, string aHash, CancellationToken aCancellationToken)
    {
        await Writer.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            // Read again inside the turn: the caller's record may be from before somebody else's note.
            if (await aAssets.GetAsync(aRecordingId, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vVoice)
            {
                return null;
            }

            if (CharacterVoiceOrigin.ConsentHash(vVoice.ProvenanceJson) is { } vNoted)
            {
                return vNoted;
            }

            var vNotes = Notes(vVoice.ProvenanceJson);
            vNotes[CharacterVoiceOrigin.ConsentHashField] = aHash;
            await aAssets.UpdateProvenanceAsync(aRecordingId, aUserId, vNotes.ToJsonString(), aCancellationToken).ConfigureAwait(false);
            return aHash;
        }
        finally
        {
            Writer.Release();
        }
    }

    /// <summary>What is noted with a recording; text that is no JSON object is kept under its own field.</summary>
    private static JsonObject Notes(string? aProvenanceJson)
    {
        try
        {
            return string.IsNullOrWhiteSpace(aProvenanceJson) ? [] : JsonNode.Parse(aProvenanceJson) as JsonObject ?? new JsonObject { ["Before"] = aProvenanceJson };
        }
        catch (JsonException)
        {
            return new JsonObject { ["Before"] = aProvenanceJson };
        }
    }
}

/// <summary>
/// Ties every voice consent from before whose recording was checked from outside when the app starts, so there is no time in which another recording
/// could be put in its place. The owner does nothing for it, nothing is granted, and every other consent is left as it is.
/// </summary>
/// <param name="aConnections">The app's own database.</param>
/// <param name="aCharacters">The characters.</param>
/// <param name="aAssets">The kept recordings.</param>
/// <param name="aRule">The one voice rule; its judgement makes the tie.</param>
/// <param name="aLogger">The log.</param>
internal sealed class CharacterVoiceBinder(IDbConnectionFactory aConnections, ICharacterRepository aCharacters, IAssetRepository aAssets, CharacterVoiceRule aRule, ILogger<CharacterVoiceBinder> aLogger)
{
    /// <summary>Goes through the consents once. A recording that is missing or cannot be read stops none of the others.</summary>
    /// <param name="aCancellationToken">The app closes.</param>
    /// <returns>A task that never fails.</returns>
    public async Task BindAllAsync(CancellationToken aCancellationToken)
    {
        const string Sql = """
            SELECT DISTINCT "UserId" AS UserId, "SubjectReference" AS Subject FROM "ConsentEvidence"
            WHERE "Modality" = 'Voice' AND "ConsentGranted" = TRUE AND "SubjectReference" LIKE 'character:%#voice:%'
            """;
        var (vTied, vLeft) = (0, 0);
        try
        {
            List<Row> vRows;
            using (var vConnection = await aConnections.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false))
            {
                vRows = (await vConnection.QueryAsync<Row>(new CommandDefinition(Sql, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
            }

            foreach (var vRow in vRows)
            {
                if (await BindAsync(vRow, aCancellationToken).ConfigureAwait(false))
                {
                    vTied++;
                }
                else
                {
                    vLeft++;
                }
            }
        }
        catch (OperationCanceledException) when (aCancellationToken.IsCancellationRequested)
        {
            // The app closes; what is left is tied at the next start or at its first use.
        }
        catch (Exception vException)
        {
            aLogger.LogWarning(vException, "The voice consents from before could not all be tied to their recordings; the rest is tied when it is first used");
        }

        if (vTied + vLeft > 0)
        {
            aLogger.LogInformation("{Count} voice consents from before were tied to their recordings; {Left} were left as they are", vTied, vLeft);
        }
    }

    /// <summary>Whether the consent was tied; not when it was before, when it is not in force, or when nothing says which recording it was for.</summary>
    private async Task<bool> BindAsync(Row aRow, CancellationToken aCancellationToken)
    {
        var vParts = aRow.Subject["character:".Length..].Split(CharacterVoiceRule.RecordingMark);
        if (vParts.Length != 2 || !Guid.TryParse(vParts[0], out var vCharacterId) || !Guid.TryParse(vParts[1], out var vRecordingId))
        {
            return false;
        }

        try
        {
            if (await aAssets.GetAsync(vRecordingId, aRow.UserId, aCancellationToken).ConfigureAwait(false) is not { } vVoice
                || CharacterVoiceOrigin.ConsentHash(vVoice.ProvenanceJson) is not null
                || await aCharacters.GetAsync(vCharacterId, aRow.UserId, aCancellationToken).ConfigureAwait(false) is not { } vPerson)
            {
                return false;
            }

            return (await aRule.JudgeAsync(aRow.UserId, vPerson, vVoice, aCancellationToken).ConfigureAwait(false)).GivenUtc is not null;
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            aLogger.LogWarning(vException, "One voice consent from before could not be tied to its recording {Recording}", vRecordingId);
            return false;
        }
    }

    private sealed class Row
    {
        public string UserId { get; set; } = string.Empty;

        public string Subject { get; set; } = string.Empty;
    }
}
