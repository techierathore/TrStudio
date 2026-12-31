using System.Net;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>Episodes opens on a Mac with no ComfyUI address saved: film shots are said to be not ready, nothing fails.</summary>
public sealed class NoComfyAddressTests
{
    [Fact(DisplayName = "REQ-UI-166 EpisodeOptionsAnswerWithNoComfyUiAddressSaved")]
    public async Task EpisodeOptionsAnswerWithNoComfyUiAddressSaved()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, "user-no-comfy"));

        using var vAnswer = await vClient.GetAsync("/api/v1/episodes/options");

        Assert.Equal(HttpStatusCode.OK, vAnswer.StatusCode);
        Assert.Contains("ComfyUI is not running", await vAnswer.Content.ReadAsStringAsync());
    }
}
