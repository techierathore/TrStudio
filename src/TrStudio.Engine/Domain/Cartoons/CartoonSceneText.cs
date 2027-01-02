using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// Writes a story with scenes as the text Films shows and the user changes (REQ-FN-203), in the form <see cref="CartoonStoryReader"/> reads. The text is
/// read back and compared; when it would say anything else than the story does, the story is given as its JSON instead, which Films reads too.
/// </summary>
internal static partial class CartoonSceneText
{
    private static readonly JsonSerializerOptions cReadable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The story as text.</summary>
    /// <param name="aStory">The story.</param>
    /// <returns>Scenes in words, or the story's JSON.</returns>
    public static string Write(CartoonStory aStory)
    {
        var vText = Words(aStory);
        return CartoonStoryReader.Read(vText, null).Story is { } vRead && Same(aStory, vRead) ? vText : Json(aStory);
    }

    private static string Words(CartoonStory aStory)
    {
        var vText = new StringBuilder();
        Line(vText, "Title", aStory.HasNoTitle ? string.Empty : aStory.Title);
        Line(vText, "Language", aStory.Language);
        foreach (var (vName, vLook) in aStory.Looks)
        {
            Line(vText, vName, vLook);
        }

        foreach (var vScene in aStory.Scenes)
        {
            vText.Append(CultureInfo.InvariantCulture, $"\nScene {vScene.Number}\n");
            Line(vText, "People", vScene.People.Count == 0 ? CartoonStoryReader.Nobody : string.Join(", ", vScene.People));
            Line(vText, "Place", vScene.Place);
            Line(vText, "Hands", vScene.Hands);
            Line(vText, "Props", vScene.Props);
            Line(vText, "Action", vScene.Action);
            Line(vText, "On screen", vScene.OnScreenText);
            Line(vText, "Seconds", vScene.Seconds > 0 ? vScene.Seconds.ToString("0.###", CultureInfo.InvariantCulture) : string.Empty);
            foreach (var vSpoken in vScene.Lines)
            {
                Line(vText, vSpoken.By, $"\"{vSpoken.Words}\"");
            }
        }

        Line(vText, "End", aStory.EndText);
        return vText.ToString().Trim();
    }

    private static void Line(StringBuilder aText, string aLabel, string aWords)
    {
        if (Flat(aWords) is { Length: > 0 } vWords)
        {
            aText.Append(aLabel).Append(": ").Append(vWords).Append('\n');
        }
    }

    private static bool Same(CartoonStory aOne, CartoonStory aOther) =>
        (aOne.HasNoTitle ? aOther.HasNoTitle : Flat(aOne.Title) == Flat(aOther.Title)) && Flat(aOne.Language) == Flat(aOther.Language) && Flat(aOne.EndText) == Flat(aOther.EndText)
        && aOne.Looks.Count == aOther.Looks.Count && aOne.Looks.All(aLook => aOther.Looks.TryGetValue(aLook.Key, out var vLook) && Flat(vLook) == Flat(aLook.Value))
        && aOne.Scenes.Count == aOther.Scenes.Count && aOne.Scenes.Zip(aOther.Scenes).All(aPair => Same(aPair.First, aPair.Second));

    private static bool Same(CartoonScene aOne, CartoonScene aOther) =>
        aOne.People.SequenceEqual(aOther.People) && aOne.Lines.Select(aLine => (aLine.By, Flat(aLine.Words))).SequenceEqual(aOther.Lines.Select(aLine => (aLine.By, Flat(aLine.Words))))
        && Flat(aOne.Place) == Flat(aOther.Place) && Flat(aOne.Hands) == Flat(aOther.Hands) && Flat(aOne.Props) == Flat(aOther.Props) && Flat(aOne.Action) == Flat(aOther.Action)
        && Flat(aOne.OnScreenText) == Flat(aOther.OnScreenText) && Math.Abs(aOne.Seconds - aOther.Seconds) < 0.001;

    private static string Flat(string aWords) => Blanks().Replace(aWords, " ").Trim();

    private static string Json(CartoonStory aStory) => JsonSerializer.Serialize(new
    {
        title = aStory.HasNoTitle ? string.Empty : aStory.Title,
        language = aStory.Language,
        look = aStory.Looks,
        scenes = aStory.Scenes.Select(aScene => new
        {
            people = aScene.People, place = aScene.Place, staging = aScene.Hands, props = aScene.Props, action = aScene.Action, onScreenText = aScene.OnScreenText,
            seconds = aScene.Seconds, lines = aScene.Lines.Select(aLine => new[] { aLine.By, aLine.Words }),
        }),
        end_text = aStory.EndText,
    }, cReadable);

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Blanks();
}
