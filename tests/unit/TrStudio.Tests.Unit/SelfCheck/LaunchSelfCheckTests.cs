using System.Text.Json.Nodes;
using TrStudio.Engine.SelfCheck;

namespace TrStudio.Tests.Unit.SelfCheck;

/// <summary>REQ-NFR-028 (BRD-300): the --self-check launch option parses its arguments and prints one JSON object per line. Calls no service.</summary>
public class LaunchSelfCheckTests
{
    [Fact(DisplayName = "REQ-NFR-028 IsRequested_OnlyWithTheFlag")]
    public void REQ_NFR_028_IsRequested_OnlyWithTheFlag()
    {
        Assert.True(LaunchSelfCheck.IsRequested(["--self-check"]));
        Assert.False(LaunchSelfCheck.IsRequested(["--voice", "x"]));
    }

    [Fact(DisplayName = "REQ-NFR-028 Parse_WithNothingSavedHasNoAddress")]
    public void REQ_NFR_028_Parse_WithNothingSavedHasNoAddress()
    {
        // REQ-NFR-032: no address is written in the code, so with nothing saved the three addresses are empty.
        Assert.Equal(new SelfCheckOptions(string.Empty, string.Empty, string.Empty), LaunchSelfCheck.Parse(["--self-check"]));
    }

    [Fact(DisplayName = "REQ-FN-165 Parse_AsksTheSavedAddresses")]
    public void REQ_FN_165_Parse_AsksTheSavedAddresses()
    {
        var vSaved = new Dictionary<string, string>
        {
            ["LocalVoice:BaseUrl"] = "http://voice.test:1/",
            ["LocalVoice:SpeechCheckUrl"] = "http://speech.test:2",
            ["ComfyUI:Default"] = "http://comfy.test:3"
        };
        var vOptions = LaunchSelfCheck.Parse(["--self-check"], aKey => vSaved.GetValueOrDefault(aKey));
        Assert.Equal("http://voice.test:1/health", vOptions.VoiceUrl);
        Assert.Equal("http://speech.test:2/health", vOptions.SpeechUrl);
        Assert.Equal("http://comfy.test:3/system_stats", vOptions.ComfyUrl);
    }

    [Fact(DisplayName = "REQ-NFR-028 Parse_TakesOverrides")]
    public void REQ_NFR_028_Parse_TakesOverrides()
    {
        var vOptions = LaunchSelfCheck.Parse(["--self-check", "--voice", "http://v/", "--speech", "http://s/", "--comfy", "http://c/"]);
        Assert.Equal(new SelfCheckOptions("http://v/", "http://s/", "http://c/"), vOptions);
    }

    [Fact(DisplayName = "REQ-NFR-028 Line_IsOneJsonObjectWithCheckAndPass")]
    public void REQ_NFR_028_Line_IsOneJsonObjectWithCheckAndPass()
    {
        var vLine = LaunchSelfCheck.Line("comfy", true, new Dictionary<string, object?> { ["version"] = "0.3.1", ["status"] = 200 });
        Assert.DoesNotContain('\n', vLine);
        var vNode = JsonNode.Parse(vLine)!;
        Assert.Equal("comfy", (string?)vNode["check"]);
        Assert.True((bool?)vNode["pass"]);
        Assert.Equal("0.3.1", (string?)vNode["version"]);
        Assert.Equal(200, (int?)vNode["status"]);
    }
}
