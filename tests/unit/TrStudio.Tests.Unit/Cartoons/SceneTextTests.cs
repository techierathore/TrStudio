using System.Text.Json;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>Scenes as text and back (REQ-FN-203), what a text model's own writing looks like (REQ-FN-172), and the words of a chat as a story (REQ-UI-220, REQ-UI-221).</summary>
public sealed class SceneTextTests
{
    [Fact(DisplayName = "REQ-FN-203 written scenes come back from their text exactly as they were")]
    public void ScenesComeBackAsTheyWere()
    {
        var vStory = CartoonStoryReader.Read("""
            {"title":"आख़िरी ट्राम","language":"Hindi","end_text":"घर चलें","look":{"मीरा":"34, short black bob: grey coat"},
             "scenes":[{"people":["मीरा","Dev"],"place":"A tram stop.","staging":"Mira left, both hands empty","props":"two cups","action":"Dev walks in.\nHe stops.","seconds":8.5,"onScreenText":"10:45 PM",
                        "lines":[["Dev","तुम हर बार देर से आती हो: क्यों?"],["मीरा","Because I ran!"]]},
                       {"people":[],"place":"The river","action":"Only the empty chair of Dev is seen.","lines":[]},
                       {"people":["Dev"],"action":"Dev reads.","lines":[["मीरा","I am not here any more."]]}]}
            """, null).Story!;

        var vText = CartoonSceneText.Write(vStory);

        Assert.StartsWith("Title: आख़िरी ट्राम\nLanguage: Hindi\n", vText, StringComparison.Ordinal);
        Assert.Contains("Dev: \"तुम हर बार देर से आती हो: क्यों?\"", vText, StringComparison.Ordinal);
        Assert.Contains("People: nobody", vText, StringComparison.Ordinal);
        var vBack = CartoonStoryReader.Read(vText, null).Story!;
        Assert.Equal(new[] { "मीरा", "Dev" }, vBack.Scenes[0].People);
        Assert.Equal("Dev walks in. He stops.", vBack.Scenes[0].Action);
        Assert.Equal(("10:45 PM", 8.5), (vBack.Scenes[0].OnScreenText, vBack.Scenes[0].Seconds));
        Assert.Empty(vBack.Scenes[1].People);
        Assert.Equal(new[] { "Dev" }, vBack.Scenes[2].People);
        Assert.Equal("34, short black bob: grey coat", vBack.Looks["मीरा"]);
        Assert.Equal("घर चलें", vBack.EndText);
    }

    [Theory(DisplayName = "REQ-FN-203 what the text form cannot say exactly is given as the story's JSON, so nothing is lost")]
    [InlineData("""{"scenes":[{"people":["Mira, the driver"],"action":"She waves.","lines":[]}]}""")]
    [InlineData("""{"scenes":[{"people":["Mira"],"action":"She waves.","lines":[["Mira","He said \"go\""]]}]}""")]
    [InlineData("""{"scenes":[{"people":["Camera"],"action":"It looks.","lines":[["Camera","I see you"]]}]}""")]
    public void NothingIsLost(string aJson)
    {
        var vStory = CartoonStoryReader.Read(aJson, null).Story!;
        var vText = CartoonSceneText.Write(vStory);
        Assert.StartsWith("{", vText, StringComparison.Ordinal);
        var vBack = CartoonStoryReader.Read(vText, null).Story!;
        Assert.Equal(JsonSerializer.Serialize(vStory), JsonSerializer.Serialize(vBack));
    }

    [Fact(DisplayName = "REQ-FN-172 scenes in a text model's own writing are read as meant: bold names, other labels, how a line is said, and its last remark")]
    public void ReadsAModelsOwnWriting()
    {
        var vStory = CartoonStoryReader.Read("""
            Sure! Here is a short film in two scenes:

            ### **Scene 1: The platform**
            **Characters:** Mira (34, short black hair), Dev
            **Setting:** An empty platform at night
            **Camera:** slow push in
            **Dialogue:**
            **Mira (whispering):** "You came back."
            - **Dev:** "I never left, f**k that, d***."
            **Duration:** 8 seconds

            ---

            **Scene 2**
            *Location*: A street
            Mira walks away.

            ---

            Would you like me to change the ending?
            """, null).Story!;

        Assert.Equal(2, vStory.Scenes.Count);
        Assert.Equal("Cartoon", vStory.Title);
        Assert.Equal(new[] { "Mira", "Dev" }, vStory.Scenes[0].People);
        Assert.Equal("34, short black hair", vStory.Looks["Mira"]);
        Assert.Equal(("An empty platform at night", 8d), (vStory.Scenes[0].Place, vStory.Scenes[0].Seconds));
        Assert.Equal("The platform. Camera: slow push in. Mira: whispering", vStory.Scenes[0].Action);
        Assert.Equal(new[] { new CartoonLine("Mira", "You came back."), new CartoonLine("Dev", "I never left, f**k that, d***.") }, vStory.Scenes[0].Lines);
        Assert.Equal("Mira walks away.", vStory.Scenes[1].Action);
        Assert.Empty(vStory.Scenes[1].Lines);
    }

    [Fact(DisplayName = "REQ-FN-172 scenes with Hindi headings and labels are read")]
    public void ReadsHindiLabels()
    {
        var vStory = CartoonStoryReader.Read("शीर्षक: आख़िरी ट्राम\n\nदृश्य 1\nपात्र: मीरा, देव\nस्थान: रात का ट्राम स्टॉप\nक्रिया: देव दो कप चाय लाता है।\nदेव: \"यह तुम्हारे लिए है।\"\nसंवाद:\nमीरा: \"धन्यवाद।\"", null).Story!;
        var vScene = Assert.Single(vStory.Scenes);
        Assert.Equal(("आख़िरी ट्राम", "Hindi", "रात का ट्राम स्टॉप"), (vStory.Title, vStory.Language, vScene.Place));
        Assert.Equal(new[] { "मीरा", "देव" }, vScene.People);
        Assert.Equal(new[] { new CartoonLine("देव", "यह तुम्हारे लिए है।"), new CartoonLine("मीरा", "धन्यवाद।") }, vScene.Lines);
    }

    [Fact(DisplayName = "REQ-UI-220 one message is the story as it is; several stand below the names of who wrote them, and count as a story without scenes")]
    public void AChatBecomesAStory()
    {
        const string cScenes = "Scene 1\nPeople: Mira\nMira: \"Hello\"";
        Assert.Equal(cScenes, ChatStory.Build([("Answer", cScenes)]));
        Assert.NotNull(CartoonStoryReader.Read(cScenes, null).Story);

        var vSeveral = ChatStory.Build([("You", "  Make it sadder. "), ("Asha [1]", cScenes)]);
        Assert.Equal($"[Chat · You]\n  Make it sadder. \n\n[Chat · Asha [1]\n{cScenes}", vSeveral);
        Assert.True(ChatStory.IsSeveral(vSeveral));
        Assert.True(CartoonStoryReader.Read(vSeveral, null).IsPlainText);
        Assert.False(ChatStory.IsSeveral("We spoke in [Chat · You] about it."));
    }

    [Theory(DisplayName = "REQ-UI-220 the places of messages are written short and read back; a broken list takes none")]
    [InlineData("1-5,8", 1, 2, 3, 4, 5, 8)]
    [InlineData("3", 3)]
    [InlineData("2,4,6", 2, 4, 6)]
    public void PlacesAreReadBack(string aText, params int[] aPlaces)
    {
        Assert.Equal(aText, ChatStory.WriteNumbers(aPlaces.Reverse()));
        Assert.Equal(aPlaces, ChatStory.ReadNumbers(aText));
    }

    [Theory(DisplayName = "REQ-UI-220 a broken list of places takes none")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("5-2")]
    [InlineData("1,x")]
    [InlineData("1-2-3")]
    [InlineData("-3")]
    [InlineData("1-99999999")]
    public void ABrokenListTakesNone(string? aText) => Assert.Empty(ChatStory.ReadNumbers(aText));

    [Theory(DisplayName = "REQ-UI-221 what an answer shows: its own prompt, else the first scene's place and action, else its first sentences")]
    [InlineData("Try this:\n```\nA red kite\nover a roof\n```\nIt is bright.", "A red kite over a roof")]
    [InlineData("**Scene 1**\n**Place:** A tram stop at night.\n**Action:** Mira waits.\n\nScene 2\nPlace: A river", "A tram stop at night. Mira waits.")]
    [InlineData("Here is the story:\n\n# The kite\nMira runs.  She laughs.", "The kite Mira runs. She laughs.")]
    [InlineData("मीरा छत पर दौड़ती है।", "मीरा छत पर दौड़ती है।")]
    public void WhatAnAnswerShows(string aAnswer, string aShown) => Assert.Equal(aShown, ChatStory.Visual(aAnswer));

    [Fact(DisplayName = "REQ-UI-221 a long answer is cut at the end of a sentence and fits the studio's box")]
    public void ALongAnswerIsCutAtASentence()
    {
        var vShown = ChatStory.Visual(string.Concat(Enumerable.Repeat("मीरा धीरे धीरे नदी के किनारे चलती है। ", 60)));
        Assert.InRange(vShown.Length, 300, 600);
        Assert.EndsWith("चलती है।", vShown, StringComparison.Ordinal);
        Assert.True(ChatStory.Visual(new string('x', 2000)).Length <= 600);
    }
}
