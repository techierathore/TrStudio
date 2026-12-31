using System.Text;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// A shot as the planner directs it (owner brief of 4 Dec 2026, BRD-293, BRD-294, BRD-296).
/// </summary>
/// <param name="Description">The shot's description: the framing, the one action and the things its line speaks of.</param>
/// <param name="Camera">The camera words for the prompt (close-up or medium close-up of the one who speaks).</param>
/// <param name="LipSync">True when a character on screen speaks the line (the face is large and the lips follow the voice).</param>
/// <param name="Speaker">The character who speaks on screen, or null.</param>
/// <param name="Listener">The character spoken to who is also in the shot, or null.</param>
/// <param name="Props">The things the line speaks of that the description now shows.</param>
/// <param name="Wide">True for the slow wide shot that opens a place in a film shot: everyone there, nobody speaks.</param>
public sealed record DirectedShot(string Description, string Camera, bool LipSync, string? Speaker, string? Listener, IReadOnlyList<string> Props, bool Wide = false);

/// <summary>One person who speaks in a shot (BRD-303): all their lines, and the voice key the Local voice speaks them in.</summary>
/// <param name="Name">The name as the shot lists it, or "voice-over".</param>
/// <param name="Words">Their lines in order, as one text (the words of their one voice clip).</param>
/// <param name="OnScreen">True when the speaker is one of the people shown (they get a picture and their lips follow their clip).</param>
/// <param name="VoiceKey">The key the Local voice speaks this person's lines in (their own voice).</param>
public sealed record ShotSpeaker(string Name, string Words, bool OnScreen, string VoiceKey);

/// <summary>
/// The planner's rules for one shot, pure and the same every time (BRD-293, BRD-294, BRD-295, BRD-296):
/// a shot with a spoken line is a close-up or a medium close-up of its speaker, face large in the frame, and never a wide shot;
/// when the speaker talks to another person in the shot, the speaker alone is framed, looking a little off camera towards the other;
/// a voice-over or a speaker off screen is heard over a person turned away from the camera;
/// the description names what the line speaks of (milk in the vessel, crushed ginger, the flame on the burner)
/// and keeps one hard action.
/// </summary>
public static class ShotDirection
{
    /// <summary>Doing words that change something in the scene; a shot keeps only one of them.</summary>
    private static readonly Regex cHardAction = new(
        @"\b(lifts|lights|pours|carries|puts|washes|sets|opens|closes|hands|takes|places|wipes|stirs|chops|crushes|serves|throws|pulls|pushes|picks|drops|lays|climbs|steps|walks|runs|sits|stands up|boils|fills|wraps|signs|tears|knocks|slams)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Words that say the shot is wide.</summary>
    private static readonly Regex cWideWords = new(@"^\s*(extreme\s+)?(wide|long|establishing|full)\s*(shot|angle)?\s*[:,\-]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex cCloseWords = new(@"^\s*(extreme\s+)?(medium\s+)?close[\s-]?up(\s+shot)?\s*[:,\-]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A thing a line may speak of, the words that point to it (English and Hindi) and how it is shown.</summary>
    private sealed record Prop(string[] Triggers, string Shown, string Sign);

    private static readonly Prop[] cProps =
    {
        new(new[] { "milk", "दूध", "दुध" }, "milk boiling in the steel vessel", "milk"),
        new(new[] { "ginger", "अदरक", "अदरख" }, "crushed ginger in a small stone mortar", "ginger"),
        new(new[] { "flame", "burner", "stove", "gas", "चूल्हा", "चूल्हे", "स्टोव", "गैस", "आग", "लौ" }, "the flame on the burner under the pot", "flame"),
        new(new[] { "sugar", "चीनी", "शक्कर" }, "sugar in a steel spoon above the pot", "sugar"),
        new(new[] { "tea leaves", "चायपत्ती", "चाय पत्ती" }, "tea leaves dropping into the pot", "tea leaves"),
        new(new[] { "water", "पानी" }, "water in a steel vessel", "water"),
        new(new[] { "cup", "कप" }, "the cup in the hand", "cup"),
        new(new[] { "chai", "tea", "चाय" }, "steaming tea in small glasses", "tea")
    };

    /// <summary>
    /// The order the characters' pictures go to a film shot: the speaker first (when on screen), then the others as the shot names them.
    /// "Picture 1 is the speaker" (BRD-295).
    /// </summary>
    /// <param name="aShot">The shot.</param>
    /// <returns>The names, in picture order, without repeats.</returns>
    public static IReadOnlyList<string> PictureOrder(EpisodeShotInfo aShot)
    {
        var vOrder = new List<string>();
        foreach (var vSpeaker in Speakers(aShot).Where(aSpeaker => aSpeaker.OnScreen))
        {
            vOrder.Add(vSpeaker.Name);
        }

        foreach (var vName in aShot.Characters)
        {
            if (!vOrder.Contains(vName, StringComparer.OrdinalIgnoreCase))
            {
                vOrder.Add(vName);
            }
        }

        return vOrder;
    }

    /// <summary>The character who says the line on screen: the speaker when named among the characters shown; null for a voice-over, no line, or a speaker not shown.</summary>
    /// <param name="aShot">The shot.</param>
    /// <returns>The name as the shot lists it, or null.</returns>
    public static string? Speaker(EpisodeShotInfo aShot) => Speakers(aShot).FirstOrDefault(aSpeaker => aSpeaker.OnScreen)?.Name;

    /// <summary>
    /// Who speaks in the shot, in the order they first speak, each with all their lines as one text (BRD-303). A speaker shown in the
    /// shot gets a picture and a voice clip of their own lines; a voice-over or a speaker not shown is heard over the shot.
    /// </summary>
    /// <param name="aShot">The shot.</param>
    /// <returns>The speakers, none for a silent shot.</returns>
    public static IReadOnlyList<ShotSpeaker> Speakers(EpisodeShotInfo aShot)
    {
        var vSpeakers = new List<ShotSpeaker>();
        foreach (var vLine in aShot.Lines.Where(aLine => aLine.Words.Trim().Length > 0))
        {
            var vBy = vLine.By.Trim();
            var vShown = aShot.Characters.FirstOrDefault(aName => string.Equals(aName.Trim(), vBy, StringComparison.OrdinalIgnoreCase));
            var vName = vShown ?? vBy;
            var vAt = vSpeakers.FindIndex(aSpeaker => string.Equals(aSpeaker.Name, vName, StringComparison.OrdinalIgnoreCase));
            if (vAt >= 0)
            {
                vSpeakers[vAt] = vSpeakers[vAt] with { Words = vSpeakers[vAt].Words + " " + vLine.Words.Trim() };
                continue;
            }

            var vVoice = vBy.Equals("voice-over", StringComparison.OrdinalIgnoreCase) || vBy.Length == 0
                ? (aShot.Characters.Count > 0 ? aShot.Characters[0].Trim().ToLowerInvariant() : LocalEpisodePlan.NarratorVoice)
                : vBy.ToLowerInvariant();
            vSpeakers.Add(new ShotSpeaker(vName.Length == 0 ? "voice-over" : vName, vLine.Words.Trim(), vShown is not null, vVoice));
        }

        return vSpeakers;
    }

    /// <summary>Directs a shot.</summary>
    /// <param name="aShot">The shot as the script gives it.</param>
    /// <returns>The directed shot.</returns>
    public static DirectedShot Direct(EpisodeShotInfo aShot)
    {
        var vSeen = aShot.Seen.Trim();
        var vHasLine = aShot.Spoken.Trim().Length > 0;
        var vShown = Speakers(aShot).Where(aSpeaker => aSpeaker.OnScreen).Select(aSpeaker => aSpeaker.Name).ToList();
        var vSpeaker = vShown.FirstOrDefault();
        var vListener = vSpeaker is null ? null : vShown.Count > 1 ? vShown[1] : aShot.Characters.FirstOrDefault(aName => !string.Equals(aName, vSpeaker, StringComparison.OrdinalIgnoreCase));
        var vAskedClose = Regex.IsMatch(vSeen, @"^\s*close[\s-]?up", RegexOptions.IgnoreCase);

        // One hard action: the last one the shot names (the thing happening when the line is said).
        var (vSubject, vAction, vChained) = OneAction(Unframe(vSeen));
        var vBody = (vSubject + vAction).Trim().TrimEnd('.');

        // The things the line speaks of, and (when several actions were cut to one) the thing the kept action handles.
        var vProps = PropsOf(aShot.Spoken + (vChained ? " " + vAction : string.Empty), vBody);
        var vText = new StringBuilder();
        string vCamera;
        if (aShot.OpensPlace && !vHasLine)
        {
            // BRD-293 in a film shot: each place opens with a wide shot of everyone there, moving slowly, with no speech.
            vCamera = "slow wide shot of everyone in the place, all faces visible, the camera moving slowly, nobody speaks";
            vText.Append(Capital(vCamera)).Append(". ");
            vText.Append(vBody).Append('.');
            return new DirectedShot(vText.ToString(), vCamera, false, null, null, Array.Empty<string>(), true);
        }

        if (vShown.Count > 1)
        {
            vCamera = "medium close-up of one speaker at a time, cut one after the other, the face large in the frame, looking a little off camera towards the one they speak to";
            vText.Append(Capital(vCamera)).Append(". ");
        }
        else if (vSpeaker is not null && vListener is not null)
        {
            vCamera = $"medium close-up of {vSpeaker}, face large in the frame, looking a little off camera towards {vListener}";
            vText.Append(Capital(vCamera)).Append(". ");
        }
        else if (vSpeaker is not null)
        {
            vCamera = vAskedClose ? "close-up" : "medium close-up";
            vCamera += $" of {vSpeaker}, face large in the frame, speaking straight to the camera";
            vText.Append(Capital(vCamera)).Append(". ");
        }
        else if (vHasLine)
        {
            vCamera = "medium close-up of the person shown, turned away from the camera, the face never lip-synced; the line is heard over the shot";
            vText.Append(Capital(vCamera)).Append(". ");
        }
        else
        {
            vCamera = "medium close-up, eye level";
        }

        vText.Append(vBody).Append('.');
        if (vProps.Count > 0)
        {
            vText.Append(" In frame: ").Append(string.Join(", ", vProps)).Append('.');
        }

        return new DirectedShot(vText.ToString(), vCamera, vSpeaker is not null, vSpeaker, vListener, vProps);
    }

    /// <summary>
    /// A person looking a little off camera towards the other, for the prompt's action line when one speaks to another and only the speaker is framed.
    /// </summary>
    /// <param name="aSpeaker">Who speaks.</param>
    /// <param name="aListener">Who is spoken to.</param>
    /// <returns>The words.</returns>
    public static string LookingTowards(string aSpeaker, string aListener)
        => $"{aSpeaker} is close, looking a little off camera towards {aListener}";

    /// <summary>Takes a leading shot size ("Wide shot:", "Close-up:") off a description; the planner writes its own framing.</summary>
    private static string Unframe(string aSeen)
    {
        var vText = cCloseWords.Replace(aSeen, string.Empty, 1);
        vText = cWideWords.Replace(vText, string.Empty, 1);
        return vText.Length > 0 ? char.ToUpperInvariant(vText[0]) + vText[1..] : vText;
    }

    /// <summary>
    /// Keeps one hard action. The description is split where a doing word starts; when two or more start, the first is dropped and the
    /// last kept, with its subject (the words before the first doing word). Soft actions (smiles, stares, watches) stay.
    /// </summary>
    private static (string Subject, string Action, bool Chained) OneAction(string aSeen)
    {
        var vMatches = cHardAction.Matches(aSeen);
        if (vMatches.Count < 2)
        {
            return (string.Empty, aSeen, false);
        }

        // Only doing words joined by "and" or a comma are separate actions in a row.
        var vSubject = aSeen[..vMatches[0].Index];
        var vLast = vMatches[^1];
        var vBetween = aSeen[vMatches[^2].Index..vLast.Index];
        if (!Regex.IsMatch(vBetween, @"(,\s*and\s+|\s+and\s+|,\s*then\s+|\s+then\s+)$", RegexOptions.IgnoreCase))
        {
            return (string.Empty, aSeen, false);
        }

        return (vSubject, aSeen[vLast.Index..], true);
    }

    private static IReadOnlyList<string> PropsOf(string aSpokenAndSeen, string aBody)
    {
        var vProps = new List<string>();
        foreach (var vProp in cProps)
        {
            var vMentioned = vProp.Triggers.Any(aTrigger => aSpokenAndSeen.Contains(aTrigger, StringComparison.OrdinalIgnoreCase));
            if (vProp.Sign == "tea" && vProps.Count > 0)
            {
                continue;
            }

            if (vMentioned && !aBody.Contains(vProp.Shown, StringComparison.OrdinalIgnoreCase))
            {
                vProps.Add(vProp.Shown);
            }
        }

        return vProps.Take(3).ToList();
    }

    private static string Capital(string aText) => aText.Length > 0 ? char.ToUpperInvariant(aText[0]) + aText[1..] : aText;
}
