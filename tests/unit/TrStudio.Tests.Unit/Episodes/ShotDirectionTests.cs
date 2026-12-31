using System.Text;
using System.Text.Json;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>Owner brief of 4 Dec 2026: how a talking shot is planned and sent to a film shot (BRD-293 to BRD-296).</summary>
public sealed class ShotDirectionTests
{
    private static IReadOnlyList<EpisodeShotInfo> TeaStall()
    {
        var vFolder = new DirectoryInfo(AppContext.BaseDirectory);
        while (vFolder is not null && !File.Exists(Path.Combine(vFolder.FullName, "docs", "reference", "The-Tea-Stall-Part-1-1min.json")))
        {
            vFolder = vFolder.Parent;
        }

        Assert.NotNull(vFolder);
        var vPath = Path.Combine(vFolder!.FullName, "docs", "reference", "The-Tea-Stall-Part-1-1min.json");
        using var vDoc = JsonDocument.Parse(File.ReadAllText(vPath));
        return vDoc.RootElement.GetProperty("parts")[0].GetProperty("shots").EnumerateArray().Select(aShot => new EpisodeShotInfo
        {
            ShotNumber = aShot.GetProperty("shotNumber").GetInt32(),
            Seen = aShot.GetProperty("seen").GetString() ?? string.Empty,
            Characters = aShot.GetProperty("characters").EnumerateArray().Select(aName => aName.GetString()!).ToList(),
            Spoken = aShot.GetProperty("spoken").GetString() ?? string.Empty,
            SpokenBy = aShot.GetProperty("spokenBy").GetString(),
            Seconds = aShot.GetProperty("seconds").GetInt32()
        }).ToList();
    }

    [Fact(DisplayName = "REQ-FN-158 EveryShotWithALineIsACloseUpOfItsSpeaker")]
    public void EveryShotWithALineIsACloseUpOfItsSpeaker()
    {
        foreach (var vShot in TeaStall().Where(aShot => aShot.Spoken.Length > 0 && ShotDirection.Speaker(aShot) is not null))
        {
            var vDirected = ShotDirection.Direct(vShot);
            Assert.True(vDirected.LipSync, $"shot {vShot.ShotNumber}");
            Assert.Matches("close-up", vDirected.Camera);
            Assert.Contains("face", vDirected.Camera);
            Assert.DoesNotContain("wide", vDirected.Description.Split('.')[0], StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "REQ-FN-158 AWideShotNeverCarriesLipSyncedSpeech")]
    public void AWideShotNeverCarriesLipSyncedSpeech()
    {
        var vWide = new EpisodeShotInfo { ShotNumber = 1, Seen = "Wide shot: Meera walks to the stall.", Characters = new[] { "Meera" }, Spoken = "Baba.", SpokenBy = "Meera", Seconds = 5 };
        var vDirected = ShotDirection.Direct(vWide);
        Assert.True(vDirected.LipSync);
        Assert.StartsWith("Medium close-up of Meera", vDirected.Description);
        Assert.DoesNotContain("Wide shot", vDirected.Description);

        var vOverVoice = new EpisodeShotInfo { ShotNumber = 2, Seen = "Wide shot: the empty road.", Characters = new[] { "Meera" }, Spoken = "Ten years.", SpokenBy = "voice-over", Seconds = 5 };
        var vHeard = ShotDirection.Direct(vOverVoice);
        Assert.False(vHeard.LipSync);
        Assert.Contains("turned away from the camera", vHeard.Description);
    }

    [Fact(DisplayName = "REQ-FN-159 WhoSpeaksToSomeoneIsFramedAloneLookingTowardsThem")]
    public void WhoSpeaksToSomeoneIsFramedAloneLookingTowardsThem()
    {
        var vShot8 = TeaStall().Single(aShot => aShot.ShotNumber == 8);
        var vDirected = ShotDirection.Direct(vShot8);
        Assert.Equal("Sunil", vDirected.Speaker);
        Assert.Equal("Meera", vDirected.Listener);
        Assert.Contains("Medium close-up of Sunil, face large in the frame, looking a little off camera towards Meera", vDirected.Description);
        Assert.DoesNotContain("two-shot", vDirected.Description);
        Assert.DoesNotContain("both faces", vDirected.Description);
    }

    [Fact(DisplayName = "REQ-FN-160 EveryNamedCharacterIsItsOwnPictureInOrder")]
    public void EveryNamedCharacterIsItsOwnPictureInOrder()
    {
        var vShot8 = TeaStall().Single(aShot => aShot.ShotNumber == 8);
        var vOrder = ShotDirection.PictureOrder(vShot8);
        Assert.Equal(new[] { "Sunil", "Meera" }, vOrder);

        var vDirected = ShotDirection.Direct(vShot8);
        var vPrompt = ClipPlan.Prompt(vDirected.Description, new[] { ("Sunil", "a thin man"), ("Meera", "a slim woman") }, vOrder, "Sunil", vShot8.Spoken, "Hindi", null, vDirected.Camera);
        Assert.Contains("Picture 1 is Sunil, Picture 2 is Meera.", vPrompt);
        Assert.Contains("Sunil speaks, lips matching the voice in Audio 1", vPrompt);
        Assert.Contains("Meera listens with the mouth closed", vPrompt);

        // The request carries one --ref-image per picture, in that order.
        var vRequest = new ClipRequest(vPrompt, new[] { "/a/sunil.png", "/a/meera.png" }, new[] { "/a/voice.wav" }, 480, 864, 107, 1, "/a/out.mp4");
        Assert.Equal(new[] { "/a/sunil.png", "/a/meera.png" }, vRequest.ReferenceImages);
    }

    [Fact(DisplayName = "REQ-FN-161 TheDescriptionNamesWhatTheLineSpeaksOfWithOneAction")]
    public void TheDescriptionNamesWhatTheLineSpeaksOfWithOneAction()
    {
        var vShots = TeaStall();
        var vSunil = ShotDirection.Direct(vShots.Single(aShot => aShot.ShotNumber == 2));
        Assert.Contains("milk boiling in the steel vessel", vSunil.Description);
        Assert.Contains("crushed ginger", vSunil.Description);

        var vRavi = ShotDirection.Direct(vShots.Single(aShot => aShot.ShotNumber == 1));
        Assert.Contains("the flame on the burner under the pot", vRavi.Description);
        Assert.Contains("lights the stove", vRavi.Description);
        Assert.DoesNotContain("lifts the shutter", vRavi.Description);
    }

    [Fact(DisplayName = "REQ-FN-155 VoiceShorterThanTwoSecondsIsPaddedInCSharp")]
    public void VoiceShorterThanTwoSecondsIsPaddedInCSharp()
    {
        var vWav = Wav(16000, 0.5);
        var vFitted = ClipAudio.Fit(vWav, 2.1, 14.9);
        Assert.NotNull(vFitted);
        Assert.Equal((int)Math.Ceiling(2.1 * 16000) * 2 + 44, vFitted!.Length);
        Assert.Equal(vFitted.Length - 8, BitConverter.ToInt32(vFitted, 4));
        Assert.Equal(vFitted.Length - 44, BitConverter.ToInt32(vFitted, 40));
        Assert.All(vFitted.Skip(44 + 16000).ToArray(), aByte => Assert.Equal(0, aByte));
        Assert.Same(vWav, ClipAudio.Fit(vWav, 0.1, 14.9));
        Assert.Null(ClipAudio.Fit(new byte[100], 2, 15));
    }

    private static byte[] Wav(int aRate, double aSeconds)
    {
        var vSamples = (int)(aRate * aSeconds);
        using var vStream = new MemoryStream();
        using var vWriter = new BinaryWriter(vStream);
        vWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
        vWriter.Write(36 + vSamples * 2);
        vWriter.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        vWriter.Write(16);
        vWriter.Write((short)1);
        vWriter.Write((short)1);
        vWriter.Write(aRate);
        vWriter.Write(aRate * 2);
        vWriter.Write((short)2);
        vWriter.Write((short)16);
        vWriter.Write(Encoding.ASCII.GetBytes("data"));
        vWriter.Write(vSamples * 2);
        for (var vIndex = 0; vIndex < vSamples; vIndex++)
        {
            vWriter.Write((short)(vIndex % 100 + 1));
        }

        return vStream.ToArray();
    }
}
