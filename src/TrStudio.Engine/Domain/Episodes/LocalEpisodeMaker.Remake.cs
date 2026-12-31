using System.Text.Json;

namespace TrStudio.Engine.Domain.Episodes;

public sealed partial class LocalEpisodeMaker
{
    /// <summary>Whether a take is one the press is about (every take, or only the shot picked to be made again, BRD-298).</summary>
    private static bool IsWanted(EpisodeTake aTake, int? aOnlyShot)
        => aOnlyShot is not { } vShot || (JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson) ?? new List<int>()).Contains(vShot);
}
