using Dapper;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>One person and recording a consent was given for in Voice studio.</summary>
public sealed class VoiceConsentEntry
{
    /// <summary>The character whose voice it is; null for someone who is not one.</summary>
    public Guid? CharacterId { get; set; }

    /// <summary>It is someone who is not a character.</summary>
    public bool NotACharacter { get; set; }

    /// <summary>Whose voice it is, for the screen.</summary>
    public string PersonName { get; set; } = string.Empty;

    /// <summary>The SHA-256 of the recording.</summary>
    public string RecordingHash { get; set; } = string.Empty;

    /// <summary>The voices that were made from the recording for this person.</summary>
    public IReadOnlyList<string> VoiceNames { get; set; } = [];

    /// <summary>The ids of the clones that were made with exactly this consent; a name never says which.</summary>
    public IReadOnlyList<Guid> CloneIds { get; set; } = [];

    /// <summary>When the consent was last given.</summary>
    public DateTime GivenUtc { get; set; }

    /// <summary>When it was last taken back; null when never.</summary>
    public DateTime? WithdrawnUtc { get; set; }

    /// <summary>Whether the voice may be used now, by the one rule: a withdrawal on the character's card or a changed age choice ends it too.</summary>
    public bool InForce { get; set; }

    /// <summary>How many records are kept for it; nothing is ever removed.</summary>
    public int Records { get; set; }
}

/// <summary>Lists the consents given in Voice studio, so each can be withdrawn there (BRD-382). It only reads.</summary>
/// <param name="aConnections">The app's own database.</param>
/// <param name="aConsent">Says whether a consent is in force.</param>
/// <param name="aCharacters">The user's characters, for their names.</param>
/// <param name="aClones">The user's clones, for theirs.</param>
public sealed class VoiceConsentLedger(IDbConnectionFactory aConnections, IVoiceConsentService aConsent, ICharacterRepository aCharacters, IVoiceCloneRepository aClones)
{
    /// <summary>The user's consents, the newest first.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>One entry for each person and recording.</returns>
    public async Task<IReadOnlyList<VoiceConsentEntry>> ListAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            SELECT "SubjectReference" AS Subject,
                   MAX(CASE WHEN "ConsentGranted" = TRUE THEN "CreatedUtc" END) AS GivenUtc,
                   MAX(CASE WHEN "ConsentGranted" = FALSE THEN "CreatedUtc" END) AS WithdrawnUtc,
                   COUNT(*) AS Records
            FROM "VoiceConsentEvidence"
            WHERE "UserId" = @aUserId AND "SubjectReference" LIKE '%#sound:%'
            GROUP BY "SubjectReference"
            HAVING MAX(CASE WHEN "ConsentGranted" = TRUE THEN 1 ELSE 0 END) = 1
            ORDER BY 2 DESC
            """;
        List<Row> vRows;
        using (var vConnection = await aConnections.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false))
        {
            vRows = (await vConnection.QueryAsync<Row>(new CommandDefinition(Sql, new { aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
        }

        var vPeople = (await aCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).ToDictionary(aPerson => aPerson.CharacterId);
        var vVoices = (await aClones.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).ToLookup(aClone => aClone.SubjectReference);
        var vEntries = new List<VoiceConsentEntry>();
        foreach (var vRow in vRows)
        {
            var (vPerson, vHash) = VoiceSampleGate.Parts(vRow.Subject);
            var vId = vPerson.StartsWith("character:", StringComparison.Ordinal) && Guid.TryParse(vPerson["character:".Length..], out var vParsed) ? vParsed : (Guid?)null;
            if (vId is null && vPerson != "someone")
            {
                continue;
            }

            vEntries.Add(new VoiceConsentEntry
            {
                CharacterId = vId, NotACharacter = vId is null, RecordingHash = vHash, GivenUtc = vRow.GivenUtc, WithdrawnUtc = vRow.WithdrawnUtc, Records = vRow.Records,
                PersonName = vId is null ? "Someone who is not a character" : vPeople.TryGetValue(vId.Value, out var vCharacter) ? vCharacter.Name.Trim() : "A character that was deleted",
                VoiceNames = vVoices[vRow.Subject].Select(aClone => aClone.VoiceName).Distinct(StringComparer.Ordinal).ToArray(),
                CloneIds = vVoices[vRow.Subject].Select(aClone => aClone.CloneId).ToArray(),
                InForce = await aConsent.CloneRefusalAsync(new VoiceCloneRequest { IsRealPerson = true, CharacterId = vId, NotACharacter = vId is null, RecordingHash = vHash }, aUserId, aCancellationToken).ConfigureAwait(false) is null,
            });
        }

        return vEntries;
    }

    private sealed class Row
    {
        public string Subject { get; set; } = string.Empty;

        public DateTime GivenUtc { get; set; }

        public DateTime? WithdrawnUtc { get; set; }

        public int Records { get; set; }
    }
}
