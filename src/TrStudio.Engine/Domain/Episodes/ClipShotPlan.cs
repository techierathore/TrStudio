namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// How a part is planned for film shots (BRD-293, BRD-303), pure and the same every time: each place opens with a slow wide shot of
/// everyone there with no speech, and a talk between people in that place is one shot with all of them in it, each saying their own
/// line. A place begins at the part's first shot and at every shot the script frames as wide, long or establishing. The talk of a place
/// is its run of shots with lines by people shown, put in one shot while the people differ and the shots add up to the program's longest
/// shot; the shots are numbered again from 1.
/// </summary>
public static class ClipShotPlan
{
    /// <summary>The most people one shot holds (the program takes a few pictures; more faces blur).</summary>
    public const int MaxPeople = 4;

    /// <summary>Plans a part for film shots.</summary>
    /// <param name="aPart">The part as the script gives it.</param>
    /// <returns>The part with its place openers marked and its talks joined into one shot each.</returns>
    public static EpisodePartInfo Plan(EpisodePartInfo aPart)
    {
        var vShots = aPart.Shots.Where(aShot => aShot.Seconds > 0).ToList();
        var vPlaced = new List<EpisodeShotInfo>();
        var vPlaceFrom = 0;
        for (var vIndex = 0; vIndex <= vShots.Count; vIndex++)
        {
            if (vIndex < vShots.Count && (vIndex == 0 || !IsOpening(vShots[vIndex])))
            {
                continue;
            }

            if (vIndex > vPlaceFrom)
            {
                vPlaced.AddRange(PlanPlace(vShots.Skip(vPlaceFrom).Take(vIndex - vPlaceFrom).ToList()));
            }

            vPlaceFrom = vIndex;
        }

        var vNumber = 0;
        var vNumbered = vPlaced.Select(aShot => Copy(aShot, ++vNumber)).ToList();
        return new EpisodePartInfo { PartNumber = aPart.PartNumber, Hook = aPart.Hook, ClosingLine = aPart.ClosingLine, Shots = vNumbered };
    }

    private static bool IsOpening(EpisodeShotInfo aShot)
    {
        var vSeen = aShot.Seen.TrimStart().ToLowerInvariant();
        return vSeen.StartsWith("wide", StringComparison.Ordinal) || vSeen.StartsWith("establishing", StringComparison.Ordinal)
            || vSeen.StartsWith("long shot", StringComparison.Ordinal) || vSeen.StartsWith("extreme wide", StringComparison.Ordinal);
    }

    private static IEnumerable<EpisodeShotInfo> PlanPlace(IReadOnlyList<EpisodeShotInfo> aPlace)
    {
        var vEveryone = aPlace.SelectMany(aShot => aShot.Characters).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxPeople).ToList();
        var vFirst = aPlace[0];
        var vRest = aPlace.AsEnumerable();
        if (vFirst.Spoken.Trim().Length == 0)
        {
            // The opener: everyone there, moving slowly, no speech.
            yield return Copy(vFirst, vFirst.ShotNumber, vEveryone, opens: true);
            vRest = aPlace.Skip(1);
        }

        var vGroup = new List<EpisodeShotInfo>();
        foreach (var vShot in vRest)
        {
            if (vGroup.Count > 0 && CanJoin(vGroup, vShot))
            {
                vGroup.Add(vShot);
                continue;
            }

            foreach (var vOut in Flush(vGroup))
            {
                yield return vOut;
            }

            vGroup.Clear();
            if (IsTalk(vShot))
            {
                vGroup.Add(vShot);
            }
            else
            {
                yield return vShot;
            }
        }

        foreach (var vOut in Flush(vGroup))
        {
            yield return vOut;
        }
    }

    private static bool IsTalk(EpisodeShotInfo aShot)
        => ShotDirection.Speakers(aShot).Count > 0 && ShotDirection.Speakers(aShot).All(aSpeaker => aSpeaker.OnScreen);

    private static bool CanJoin(IReadOnlyList<EpisodeShotInfo> aGroup, EpisodeShotInfo aShot)
        => IsTalk(aShot)
            && aGroup.Sum(aSpoken => aSpoken.Seconds) + aShot.Seconds <= ShotLimit
            && aGroup.Concat(new[] { aShot }).SelectMany(aSpoken => aSpoken.Characters).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= MaxPeople;

    private const int ShotLimit = 15;

    /// <summary>A talk is joined only when two or more different people speak in it; else its shots stay as the script has them.</summary>
    private static IEnumerable<EpisodeShotInfo> Flush(IReadOnlyList<EpisodeShotInfo> aGroup)
    {
        if (aGroup.Count == 0)
        {
            yield break;
        }

        var vSpeakers = aGroup.SelectMany(aShot => ShotDirection.Speakers(aShot)).Select(aSpeaker => aSpeaker.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (aGroup.Count == 1 || vSpeakers < 2)
        {
            foreach (var vShot in aGroup)
            {
                yield return vShot;
            }

            yield break;
        }

        var vLines = aGroup.SelectMany(aShot => aShot.Lines).ToList();
        var vAll = aGroup.SelectMany(aShot => aShot.Characters).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        yield return new EpisodeShotInfo
        {
            ShotNumber = aGroup[0].ShotNumber,
            Seen = aGroup[0].Seen,
            Characters = vAll,
            Spoken = string.Join(" ", vLines.Select(aLine => aLine.Words)),
            SpokenBy = vLines[0].By,
            SpokenLines = vLines,
            OnScreenText = aGroup.Select(aShot => aShot.OnScreenText).FirstOrDefault(aText => !string.IsNullOrWhiteSpace(aText)),
            Seconds = Math.Min(ShotLimit, aGroup.Sum(aShot => aShot.Seconds))
        };
    }

    private static EpisodeShotInfo Copy(EpisodeShotInfo aShot, int aNumber, IReadOnlyList<string>? aCharacters = null, bool opens = false) => new()
    {
        ShotNumber = aNumber,
        Seen = aShot.Seen,
        Characters = aCharacters ?? aShot.Characters,
        Spoken = aShot.Spoken,
        SpokenBy = aShot.SpokenBy,
        SpokenLines = aShot.SpokenLines,
        OpensPlace = opens || aShot.OpensPlace,
        OnScreenText = aShot.OnScreenText,
        Seconds = aShot.Seconds
    };
}
