using Bunit;
using Microsoft.Extensions.DependencyInjection;
using TrBlazeUI.Primitives.Extensions;
using TrStudioUI.Components;

namespace TrStudio.Tests.Unit.Image;

/// <summary>
/// Codex check of 30 Dec 2026, point F2: Image studio's model list showed about seven names and did not scroll, so SD-Turbo, the last one,
/// could not be picked by click in the installed app. The open list is held to the window's height and scrolls.
/// </summary>
public sealed class StudioSelectScrollTests
{
    [Fact(DisplayName = "REQ-RAG-010 a long model list opens held to the window's height and scrolls, so the last model can be clicked")]
    public async Task ALongListScrolls()
    {
        await using var vContext = new BunitContext();
        vContext.JSInterop.Mode = JSRuntimeMode.Loose;
        vContext.Services.AddTrBlazeUIPrimitives();
        var vItems = Enumerable.Range(1, 12).Select(aIndex => ($"m{aIndex}", aIndex == 12 ? "SD-Turbo · This Mac (TechieRag)" : $"Model {aIndex}")).ToList();
        var vPage = vContext.Render<StudioSelect>(aSet => aSet.Add(aItem => aItem.Items, vItems).Add(aItem => aItem.TestId, "field-1"));

        vPage.Find("[data-testid=field-1]").Click();

        var vList = vPage.Find(".studio-select-content");
        Assert.Contains("studio-select-scroll", vList.ClassList);
        Assert.Contains("SD-Turbo · This Mac (TechieRag)", vList.TextContent, StringComparison.Ordinal);
        var vStyle = vPage.Find("style").TextContent;
        Assert.Matches(@"\.studio-select-scroll\s*\{[^}]*max-height:[^;}]*vh", vStyle);
        Assert.Matches(@"\.studio-select-scroll\s*\{[^}]*overflow-y:\s*auto", vStyle);
    }
}
