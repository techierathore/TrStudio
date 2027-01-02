using TrStudio.Engine.Domain.Cartoons;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>Reading a story (REQ-FN-172) and the word rules (REQ-FN-174, REQ-FN-176).</summary>
public sealed class CartoonStoryTests
{
    [Fact(DisplayName = "REQ-FN-172 ReadsAStoryFileAsWritten")]
    public void ReadsAStoryFileAsWritten()
    {
        var vStory = CartoonStoryReader.Read(CartoonKit.TwoScenes(), "kite.json").Story!;
        Assert.Equal("The Lost Kite", vStory.Title);
        Assert.Equal(new[] { "Gopi", "Tara" }, vStory.Scenes[1].People);
        Assert.Equal("A sunny rooftop.", vStory.Scenes[0].Place);
        Assert.Equal("Gopi stands at the wall, both hands empty.", vStory.Scenes[0].Hands);
        Assert.Equal("a string on the floor", vStory.Scenes[0].Props);
        Assert.Equal("Gopi looks for his kite and says in Hindi: मेरी पतंग कहाँ गई", vStory.Scenes[0].Action);
        Assert.Equal(new CartoonLine("Gopi", "धन्यवाद तारा दीदी"), vStory.Scenes[1].Lines[1]);
        Assert.Equal("धन्यवाद तारा दीदी", vStory.ClosingWords);
        Assert.Equal("a green frock", vStory.Looks["Tara"]);
    }

    [Fact(DisplayName = "REQ-FN-172 ReadsALekhakFileShotForShot")]
    public void ReadsALekhakFileShotForShot()
    {
        var vStory = CartoonStoryReader.Read(Episodes.LekhakSamples.Json(), "episode.json").Story!;
        Assert.Equal(4, vStory.Scenes.Count);
        Assert.Equal(new[] { 1, 2, 3, 4 }, vStory.Scenes.Select(aScene => aScene.Number));
        Assert.Contains(vStory.Scenes, aScene => aScene.Lines.Count > 0);
        Assert.All(vStory.Scenes, aScene => Assert.DoesNotContain(Episodes.LekhakSamples.MeeraLook, aScene.Action, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-FN-172 ReadsTypedScenes")]
    public void ReadsTypedScenes()
    {
        const string cText = "Title: The Lost Kite\n\nScene 1\nPlace: a rooftop\nHands: both hands empty\nGopi looks around.\nGopi: \"Where is my kite?\"\n\nScene 2: Tara walks in.\nPeople: Gopi, Tara\nTara: Here it is!";
        var vStory = CartoonStoryReader.Read(cText, null).Story!;
        Assert.Equal("The Lost Kite", vStory.Title);
        Assert.Equal("English", vStory.Language);
        Assert.Equal(new[] { "Gopi" }, vStory.Scenes[0].People);
        Assert.Equal("both hands empty", vStory.Scenes[0].Hands);
        Assert.Equal(new CartoonLine("Gopi", "Where is my kite?"), Assert.Single(vStory.Scenes[0].Lines));
        Assert.Equal(new[] { "Gopi", "Tara" }, vStory.Scenes[1].People);
        Assert.Equal("Tara walks in.", vStory.Scenes[1].Action);
    }

    [Fact(DisplayName = "REQ-FN-172 TellsPlainTextAndBadFilesApart")]
    public void TellsPlainTextAndBadFilesApart()
    {
        Assert.True(CartoonStoryReader.Read("Gopi lost his kite. Tara found it.", null).IsPlainText);
        Assert.NotNull(CartoonStoryReader.Read("  ", null).Problem);
        Assert.Contains("broken.json", CartoonStoryReader.Read("{\"scenes\": [", "broken.json").Problem, StringComparison.Ordinal);
        Assert.NotNull(CartoonStoryReader.Read("{\"scenes\": []}", "none.json").Problem);
    }

    [Theory(DisplayName = "REQ-FN-172 without a Language line the whole story tells the language, so a silent Hindi scene stays Hindi")]
    [InlineData("Scene 1\nPlace: a tram stop\nAction: मीरा ट्राम की राह देखती है।", "Hindi")]
    [InlineData("Scene 1\nPlace: a tram stop\nAction: Mira waits.\nOn screen: आख़िरी ट्राम", "Hindi")]
    [InlineData("Title: आख़िरी ट्राम\n\nScene 1\nPlace: a tram stop\nAction: Mira waits.", "Hindi")]
    [InlineData("Scene 1\nPlace: a tram stop\nAction: Mira waits.\nMira: \"तुम देर से आए।\"", "Hindi")]
    [InlineData("Scene 1\nPlace: a tram stop\nAction: Mira waits.", "English")]
    [InlineData("Language: English\n\nScene 1\nPlace: a tram stop\nAction: मीरा ट्राम की राह देखती है।", "English")]
    public void TheWholeStoryTellsTheLanguage(string aText, string aLanguage) => Assert.Equal(aLanguage, CartoonStoryReader.Read(aText, null).Story!.Language);

    [Theory(DisplayName = "REQ-FN-172 typed words that begin with a bracket are a plain story; a chosen file that begins so is still read strictly")]
    [InlineData("[Night] Mira waits for a tram that never comes.")]
    [InlineData("{soft music} Dev brings her tea.")]
    [InlineData("[रात] मीरा ट्राम की राह देखती है।")]
    public void TypedBracketsAreAStory(string aText)
    {
        var vTyped = CartoonStoryReader.Read(aText, null);
        Assert.True(vTyped.IsPlainText);
        Assert.Null(vTyped.Problem);
        Assert.Contains("mine.json", CartoonStoryReader.Read(aText, "mine.json").Problem, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-172 a story without a title is called by its look: a realistic film is never called Cartoon")]
    public void AFilmWithoutATitle()
    {
        const string cText = "Scene 1\nPlace: a tram stop\nAction: Mira waits.";
        Assert.Equal("Film", CartoonStoryReader.Read(cText, null).Story!.Named(false).Title);
        Assert.Equal("Cartoon", CartoonStoryReader.Read(cText, null).Story!.Named(true).Title);
        Assert.Equal("My Cartoon", CartoonStoryReader.Read("Title: My Cartoon\n\n" + cText, null).Story!.Named(false).Title);
    }

    [Theory(DisplayName = "REQ-FN-176 JudgesWhatWasHeard")]
    [InlineData("come here Gopi", "come here Gopi", CartoonVerdictKind.Right)]
    [InlineData("come here Gopi", "come here Gopi come here Gopi", CartoonVerdictKind.RightWhenCut)]
    [InlineData("yes", "yes yes", CartoonVerdictKind.RightWhenCut)]
    [InlineData("हाँ", "हां हां", CartoonVerdictKind.RightWhenCut)]
    [InlineData("bye bye Tara", "bye bye Tara", CartoonVerdictKind.Right)]
    [InlineData("my red kite is on the roof", "my red kite my red kite is on the roof", CartoonVerdictKind.SaidTwice)]
    [InlineData("my red kite is on the roof", "my red kite is on the", CartoonVerdictKind.WrongWords)]
    [InlineData("this is a red kite", "this is a blue kite", CartoonVerdictKind.WrongWords)]
    [InlineData("where is my kite", "where is my kite please tell me now", CartoonVerdictKind.ExtraWords)]
    [InlineData("धन्यवाद तारा दीदी", "धन्यवाद तारा दीदी धन्यवाद तारा दीदी", CartoonVerdictKind.RightWhenCut)]
    [InlineData("पेड़ पर पतंग है", "पेड पर पतंग है", CartoonVerdictKind.Right)]
    [InlineData("the long road goes down the green hill to the old mill by the river", "the long road goes down the green hill to the mill by the river", CartoonVerdictKind.WrongWords)]
    [InlineData("सब ठीक हो गया", "सब ठीक होगया", CartoonVerdictKind.Right)]
    [InlineData("come here Gopi", "come here Gopi my friend come here Gopi", CartoonVerdictKind.ExtraWords)]
    public void JudgesWhatWasHeard(string aText, string aHeard, CartoonVerdictKind aKind)
    {
        var vWords = Timed(aHeard);
        Assert.Equal(aKind, CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Kind);
    }

    [Theory(DisplayName = "REQ-FN-176 a word that changes the meaning (not, no, never, नहीं, न, मत, a number) is never forgiven, extra or missing")]
    [InlineData("We must open the door before noon today", "We must not open the door before noon today")]
    [InlineData("We must not open the door before noon today", "We must open the door before noon today")]
    [InlineData("You can play in the garden after lunch with Tara", "You can never play in the garden after lunch with Tara")]
    [InlineData("मैं आज शाम को बगीचे में खेलने जाऊँगा दोस्तों के साथ", "मैं आज शाम को बगीचे में नहीं खेलने जाऊँगा दोस्तों के साथ")]
    [InlineData("तुम अभी बाहर जाओ और अपने दोस्तों के साथ खेलो", "तुम अभी बाहर मत जाओ और अपने दोस्तों के साथ खेलो")]
    [InlineData("tum abhi bahar jao aur apne doston ke saath khelo", "tum abhi bahar mat jao aur apne doston ke saath khelo")]
    [InlineData("we have three red kites on the roof of the house", "we have tree red kites on the roof of the house four")]
    [InlineData("we have three red kites on the roof", "we have two red kites on the roof")]
    [InlineData("मेरे पास तीन लाल पतंगें हैं छत पर रखी", "मेरे पास तीस लाल पतंगें हैं छत पर रखी")]
    [InlineData("is it yes", "is it no")]
    [InlineData("I said no to him", "I said not to him")]
    public void AMeaningWordIsNeverForgiven(string aText, string aHeard)
    {
        var vWords = Timed(aHeard);
        Assert.False(CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Ok, aHeard);
    }

    [Fact(DisplayName = "REQ-FN-176 one harmless extra word in a long line is still forgiven")]
    public void AHarmlessExtraWordIsStillForgiven()
    {
        var vWords = Timed("We must open the big door before noon today");
        Assert.True(CartoonWords.Judge("We must open the door before noon today", new CartoonHeard(vWords, vWords)).Ok);
    }

    [Fact(DisplayName = "REQ-FN-176 CutsTheRepeatAfterTheFirstSaying")]
    public void CutsTheRepeatAfterTheFirstSaying()
    {
        // The whole hearing dropped the repeat; the hearing pause by pause kept it.
        var vVerdict = CartoonWords.Judge("come here Gopi", new CartoonHeard(Timed("come here Gopi"), Timed("come here Gopi come here Gopi")));
        Assert.Equal(CartoonVerdictKind.RightWhenCut, vVerdict.Kind);
        Assert.InRange(vVerdict.CutAt!.Value, 1.1, 1.2);
    }

    [Fact(DisplayName = "REQ-FN-176 TakesTheListenersSpellingFromTheVoice")]
    public void TakesTheListenersSpellingFromTheVoice()
    {
        var vHeard = Timed("namaste Goapy Dheeru");
        Assert.False(CartoonWords.Judge("namaste Gopi Thiru", new CartoonHeard(vHeard, vHeard)).Ok);
        Assert.True(CartoonWords.Judge("namaste Gopi Thiru", new CartoonHeard(vHeard, vHeard), "namaste Goapy Dheeru").Ok);
    }

    /// <summary>Astra check of 31 Dec 2026, point 2: two words were joined against one by likeness alone, so "not redistribute" matched "redistribute".</summary>
    [Theory(DisplayName = "REQ-FN-176 a run of joined words that holds a protected word matches only a run that holds the same protected word")]
    [InlineData("please do not redistribute", "please do redistribute")]
    [InlineData("आप न बताइएगा", "आप बताइएगा")]
    [InlineData("aap na bataiyega", "aap bataiyega")]
    [InlineData("मेरे पास १२ लड्डू हैं", "मेरे पास ११ लड्डू हैं")]
    [InlineData("मेरे पास १२ लड्डू हैं", "मेरे पास लड्डू हैं")]
    public void AJoinedRunKeepsItsProtectedWord(string aText, string aHeard)
    {
        var vWords = Timed(aHeard);
        Assert.False(CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Ok, aHeard);
    }

    [Theory(DisplayName = "REQ-FN-176 a number in Devanagari digits is read, and is the same number in any writing")]
    [InlineData("मेरे पास १२ लड्डू हैं", "मेरे पास बारह लड्डू हैं")]
    [InlineData("मेरे पास १२ लड्डू हैं", "मेरे पास 12 लड्डू हैं")]
    [InlineData("please do not redistribute", "please do not redistribute")]
    public void ADevanagariNumberIsRead(string aText, string aHeard)
    {
        var vWords = Timed(aHeard);
        Assert.True(CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Ok, aHeard);
    }

    [Fact(DisplayName = "REQ-FN-176 an approved other spelling without the line's protected word does not make a wrong line right")]
    public void AnApprovedSpellingKeepsTheProtectedWords()
    {
        var vHeard = Timed("please do redistribute");
        Assert.False(CartoonWords.Judge("please do not redistribute", new CartoonHeard(vHeard, vHeard), "please do redistribute").Ok);
    }

    [Theory(DisplayName = "REQ-FN-176 a spelling mark is forgiven only for the known equal spellings, also on the likeness route")]
    [InlineData("एक… दो… तीन… आ रहा हूँ!", "एक, दो, तीन आ रहा हूं", true)]
    [InlineData("ज़रा रुको", "जरा रुको", true)]
    [InlineData("माँ कहाँ है", "मां कहां है", true)]
    [InlineData("वह हँस रहा है", "वह हंस रहा है", false)]
    [InlineData("राज़ बताओ", "राज बताओ", false)]
    public void MarksAreForgivenOnlyForKnownWords(string aText, string aHeard, bool aOk)
    {
        var vWords = Timed(aHeard);
        Assert.Equal(aOk, CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Ok);
    }

    /// <summary>Check of 31 Dec 2026, point 3: names were compared by count, so the people swapped places unnoticed.</summary>
    [Theory(DisplayName = "REQ-FN-176 the people named keep their order; a shifted word boundary alone does not fail the line")]
    [InlineData("Gopi called Gopu", "Gopu called Gopi", false)]
    [InlineData("गोपी ने गोपू को बुलाया", "गोपू ने गोपी को बुलाया", false)]
    [InlineData("Gopi called Gopu", "Gopi calledGopu", true)]
    [InlineData("Gopi called Gopu", "Gopi called Gopu", true)]
    public void ThePeopleKeepTheirOrder(string aText, string aHeard, bool aOk)
    {
        var vWords = Timed(aHeard);
        Assert.Equal(aOk, CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords), null, ["Gopi", "Gopu", "गोपी", "गोपू"]).Ok);
        if (!aOk)
        {
            Assert.False(CartoonWords.OnlyNamesDiffer(aText, aHeard, ["Gopi", "Gopu", "गोपी", "गोपू"]));
        }
    }

    /// <summary>Point 4: two words heard as one were joined by likeness alone, so राज़ बताओ passed as राजबताओ.</summary>
    [Theory(DisplayName = "REQ-FN-176 the spelling-mark rule holds for joined words too")]
    [InlineData("राज़ बताओ", "राजबताओ", false)]
    [InlineData("वह हँस पड़ा", "वह हंसपड़ा", false)]
    [InlineData("मैं यहाँ हूँ", "मैं यहांहूं", true)]
    public void MarksHoldForJoinedWords(string aText, string aHeard, bool aOk)
    {
        var vWords = Timed(aHeard);
        Assert.Equal(aOk, CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Ok);
    }

    /// <summary>Point 5: nineteen and ninety were not protected and alike enough to pass for each other.</summary>
    [Theory(DisplayName = "REQ-FN-176 every number from 0 to 100, hundred, thousand, lakh and crore is protected in English, Hindi and Hinglish")]
    [InlineData("he is thirteen", "he is thirty")]
    [InlineData("he is fourteen", "he is forty")]
    [InlineData("he is fifteen", "he is fifty")]
    [InlineData("he is sixteen", "he is sixty")]
    [InlineData("he is seventeen", "he is seventy")]
    [InlineData("he is eighteen", "he is eighty")]
    [InlineData("he is nineteen", "he is ninety")]
    [InlineData("वह सत्रह साल का है", "वह सत्तर साल का है")]
    [InlineData("वह उन्नीस साल का है", "वह उनतीस साल का है")]
    [InlineData("वह चालीस साल का है", "वह चवालीस साल का है")]
    [InlineData("वह बारह साल का है", "वह बाईस साल का है")]
    [InlineData("वह साठ साल का है", "वह सात साल का है")]
    [InlineData("wo satrah saal ka hai", "wo sattar saal ka hai")]
    [InlineData("wo unnis saal ka hai", "wo untis saal ka hai")]
    [InlineData("ek lakh rupaye", "ek crore rupaye")]
    [InlineData("एक लाख रुपये", "एक करोड़ रुपये")]
    [InlineData("two hundred kites", "two thousand kites")]
    public void NumbersThatSoundAlikeAreNotForgiven(string aText, string aHeard)
    {
        var vWords = Timed(aHeard);
        Assert.False(CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Ok, aHeard);
    }

    [Theory(DisplayName = "REQ-FN-176 a number is the same number in words, Hinglish or digits")]
    [InlineData("he is nineteen", "he is 19")]
    [InlineData("वह उन्नीस साल का है", "वह 19 साल का है")]
    [InlineData("wo unnis saal ka hai", "wo उन्नीस saal ka hai")]
    [InlineData("सौ रुपये", "100 रुपये")]
    public void ANumberIsTheSameInAnyWriting(string aText, string aHeard)
    {
        var vWords = Timed(aHeard);
        Assert.True(CartoonWords.Judge(aText, new CartoonHeard(vWords, vWords)).Ok, aHeard);
    }

    private static List<HeardWord> Timed(string aText)
        => aText.Split(' ').Select((aWord, aIndex) => new HeardWord(aWord, aIndex * 0.4, (aIndex * 0.4) + 0.3)).ToList();
}
