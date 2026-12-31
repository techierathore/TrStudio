using Dapper;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Infrastructure.Data;

/// <summary>
/// Dapper-backed <see cref="IConsentRepository"/> over the <c>"ConsentEvidence"</c> table (script
/// 0900, SAFE-03). Covers both face and voice modalities. Reads are owner-filtered by the AppManager
/// user id (BRD-81); the parameterised SQL quotes all PascalCase identifiers.
/// </summary>
public class ConsentRepository : IConsentRepository
{
    private readonly IDbConnectionFactory objConnectionFactory;

    /// <summary>
    /// Initialises the repository.
    /// </summary>
    /// <param name="aConnectionFactory">Factory producing open PostgreSQL connections.</param>
    public ConsentRepository(IDbConnectionFactory aConnectionFactory)
    {
        objConnectionFactory = aConnectionFactory;
    }

    /// <inheritdoc />
    public async Task InsertAsync(ConsentEvidence aEvidence, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            INSERT INTO "ConsentEvidence"
                ("EvidenceId", "UserId", "SubjectReference", "Modality", "EvidenceType", "EvidenceDetail", "ConsentGranted", "CreatedUtc")
            VALUES (@aEvidenceId, @aUserId, @aSubjectReference, @aModality, @aEvidenceType, @aEvidenceDetail, @aConsentGranted, @aCreatedUtc)
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(Sql, new
        {
            aEvidenceId = aEvidence.EvidenceId,
            aUserId = aEvidence.UserId,
            aSubjectReference = aEvidence.SubjectReference,
            aModality = aEvidence.Modality.ToString(),
            aEvidenceType = aEvidence.EvidenceType,
            aEvidenceDetail = aEvidence.EvidenceDetail,
            aConsentGranted = aEvidence.ConsentGranted,
            aCreatedUtc = aEvidence.CreatedUtc
        }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> HasGrantedConsentAsync(string aUserId, string aSubjectReference, ConsentModality aModality, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            SELECT COALESCE((
                SELECT "ConsentGranted" FROM "ConsentEvidence"
                WHERE "UserId" = @aUserId AND "SubjectReference" = @aSubjectReference
                  AND "Modality" = @aModality
                ORDER BY "CreatedUtc" DESC, rowid DESC LIMIT 1
            ), FALSE)
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.ExecuteScalarAsync<bool>(new CommandDefinition(
            Sql,
            new { aUserId, aSubjectReference, aModality = aModality.ToString() },
            cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<(bool Granted, DateTime CreatedUtc)?> LatestAsync(string aUserId, string aSubjectReference, ConsentModality aModality, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            SELECT "ConsentGranted" AS Granted, "CreatedUtc" AS CreatedUtc FROM "ConsentEvidence"
            WHERE "UserId" = @aUserId AND "SubjectReference" = @aSubjectReference AND "Modality" = @aModality
            ORDER BY "CreatedUtc" DESC, rowid DESC LIMIT 1
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRow = await vConnection.QueryFirstOrDefaultAsync<LatestRow>(new CommandDefinition(
            Sql, new { aUserId, aSubjectReference, aModality = aModality.ToString() }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return vRow is null ? null : (vRow.Granted, vRow.CreatedUtc);
    }

    /// <inheritdoc />
    public async Task<DateTime?> LatestWithdrawalAsync(string aUserId, string aSubjectReference, ConsentModality aModality, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            SELECT "ConsentGranted" AS Granted, "CreatedUtc" AS CreatedUtc FROM "ConsentEvidence"
            WHERE "UserId" = @aUserId AND "SubjectReference" = @aSubjectReference AND "Modality" = @aModality AND "ConsentGranted" = FALSE
            ORDER BY "CreatedUtc" DESC, rowid DESC LIMIT 1
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryFirstOrDefaultAsync<LatestRow>(new CommandDefinition(
            Sql, new { aUserId, aSubjectReference, aModality = aModality.ToString() }, cancellationToken: aCancellationToken)).ConfigureAwait(false))?.CreatedUtc;
    }

    /// <inheritdoc />
    public async Task<DateTime?> LatestWithdrawalForAnyRecordingAsync(string aUserId, string aCharacterSubject, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            SELECT "ConsentGranted" AS Granted, "CreatedUtc" AS CreatedUtc FROM "ConsentEvidence"
            WHERE "UserId" = @aUserId AND "SubjectReference" LIKE @aRecordings AND "Modality" = 'Voice' AND "ConsentGranted" = FALSE
            ORDER BY "CreatedUtc" DESC, rowid DESC LIMIT 1
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryFirstOrDefaultAsync<LatestRow>(new CommandDefinition(
            Sql, new { aUserId, aRecordings = aCharacterSubject + "#%" }, cancellationToken: aCancellationToken)).ConfigureAwait(false))?.CreatedUtc;
    }

    private sealed class LatestRow
    {
        public bool Granted { get; set; }

        public DateTime CreatedUtc { get; set; }
    }
}
