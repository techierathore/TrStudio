using Dapper;
using TrStudio.Engine.Domain.Cartoons;

namespace TrStudio.Engine.Infrastructure.Data;

/// <summary>Dapper-backed <see cref="ICartoonRepository"/> over <c>"CartoonReel"</c> (script 1910). Every read carries the owner's id (BRD-81).</summary>
public sealed class CartoonRepository : ICartoonRepository
{
    private const string Columns =
        "\"CartoonReelId\", \"UserId\", \"StoryKey\", \"Title\", \"SourceText\", \"FileName\", \"StoryJson\", \"ScenesJson\", \"State\", \"Message\", " +
        "\"TunePath\", \"ResultAssetId\", \"OutputPath\", \"DurationSeconds\", \"CreatedUtc\", \"UpdatedUtc\"";

    private readonly IDbConnectionFactory objConnectionFactory;

    /// <summary>Initialises the repository.</summary>
    /// <param name="aConnectionFactory">Factory producing open connections.</param>
    public CartoonRepository(IDbConnectionFactory aConnectionFactory) => objConnectionFactory = aConnectionFactory;

    /// <inheritdoc />
    public async Task InsertAsync(CartoonReel aReel, CancellationToken aCancellationToken = default)
    {
        var vSql = $"INSERT INTO \"CartoonReel\" ({Columns}) VALUES (@CartoonReelId, @UserId, @StoryKey, @Title, @SourceText, @FileName, @StoryJson, @ScenesJson, " +
            "@State, @Message, @TunePath, @ResultAssetId, @OutputPath, @DurationSeconds, @CreatedUtc, @UpdatedUtc)";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, aReel, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateAsync(CartoonReel aReel, CancellationToken aCancellationToken = default)
    {
        const string vSql =
            "UPDATE \"CartoonReel\" SET \"Title\" = @Title, \"StoryJson\" = @StoryJson, \"ScenesJson\" = @ScenesJson, \"State\" = @State, \"Message\" = @Message, " +
            "\"TunePath\" = @TunePath, \"ResultAssetId\" = @ResultAssetId, \"OutputPath\" = @OutputPath, \"DurationSeconds\" = @DurationSeconds, \"UpdatedUtc\" = @UpdatedUtc " +
            "WHERE \"CartoonReelId\" = @CartoonReelId AND \"UserId\" = @UserId";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, aReel, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<CartoonReel?> GetAsync(Guid aReelId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vSql = $"SELECT {Columns} FROM \"CartoonReel\" WHERE \"CartoonReelId\" = @aReelId AND \"UserId\" = @aUserId";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.QuerySingleOrDefaultAsync<CartoonReel>(new CommandDefinition(vSql, new { aReelId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CartoonReel>> ListAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        var vSql = $"SELECT {Columns} FROM \"CartoonReel\" WHERE \"UserId\" = @aUserId ORDER BY \"CreatedUtc\" DESC";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryAsync<CartoonReel>(new CommandDefinition(vSql, new { aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
    }

    /// <inheritdoc />
    public async Task StopUnfinishedAsync(string aMessage, CancellationToken aCancellationToken = default)
    {
        const string vSql = "UPDATE \"CartoonReel\" SET \"State\" = 'stopped', \"Message\" = @aMessage WHERE \"State\" = 'making'";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, new { aMessage }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }
}
