using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Models;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>The Models page as the owner asked for it on 1 January 2027: four equal boxes, one table, numbers that add up, and no download of what nothing can run.</summary>
public sealed partial class StudioScreenTests
{
    [Fact(DisplayName = "REQ-UI-215 TheModelsPageHasFourBoxesAndOneTableWithWhatIsHereFirstAndTryItOpensThatExactVersion")]
    public async Task ModelsPage()
    {
        var vPage = Render<AdminModels>();
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "table-models")));
        Assert.Equal(["card-sources", "card-destination", "card-downloads", "card-registry"], vPage.FindAll("[data-testid=model-boxes] > *").Select(aBox => aBox.GetAttribute("data-testid")));
        Assert.Equal("Model Library", vPage.Find("h1").TextContent.Trim());
        Assert.Single(vPage.FindAll("table"));
        Assert.Equal(["Model", "Type", "Source", "Details", "Parts and size", "State", "Action"], vPage.FindAll("[data-testid=table-models] th").Select(aHead => aHead.TextContent.Trim()));
        foreach (var vGone in new[] { "no-sources-empty", "card-models-available", "card-model-links", "alert-info", "alert-warn", "page-needs", "btn-link-folder", "btn-choose-folder", "card-find-model" })
        {
            Assert.Empty(Named(vPage, vGone));
        }

        Assert.DoesNotContain("icense", vPage.Markup, StringComparison.Ordinal);
        Assert.Matches("Built-in list: [0-9]+ versions, downloaded from Hugging Face. You added no other source.", Text(vPage, "text-sources-line"));
        Assert.DoesNotContain("0 sources", vPage.Markup, StringComparison.Ordinal);
        Assert.Equal("/admin/sources", vPage.Find("[data-testid=link-manage-sources]").GetAttribute("href"));
        Assert.Equal("/admin/registry", vPage.Find("[data-testid=link-registry-providers]").GetAttribute("href"));

        // What is on this Mac stands first.
        var vRows = vPage.FindAll("[data-testid=table-models] tbody[data-here]").Select(aRow => aRow.GetAttribute("data-here")).ToArray();
        Assert.Equal(4, vRows.Count(aHere => aHere == "1"));
        Assert.All(vRows[..4], aHere => Assert.Equal("1", aHere));
        Assert.Equal("Can be downloaded", Text(vPage, "row-techierag-picture-state"));
        Assert.Equal("Download 5.2 GB", Text(vPage, "btn-techierag-picture-get"));
        Assert.Contains("stabilityai/sd-turbo", Text(vPage, "row-techierag-picture"), StringComparison.Ordinal);

        var vMover = await VersionAsync("mover");
        Assert.Equal("Needs checking", Text(vPage, $"row-{vMover}-state"));
        Assert.Contains("words", Text(vPage, $"row-{vMover}"), StringComparison.Ordinal);
        Assert.DoesNotContain("/models/mover", vPage.Markup, StringComparison.Ordinal);
        await ClickAsync(vPage, $"btn-{vMover}-details");
        Assert.EndsWith("/models/mover", Text(vPage, $"text-{vMover}-folder"), StringComparison.Ordinal);
        Assert.Contains("w.gguf", Text(vPage, $"parts-{vMover}"), StringComparison.Ordinal);
        Assert.Empty(objHub.Requests);

        await ClickAsync(vPage, $"btn-try-{vMover}");
        Assert.EndsWith($"/video?version={vMover}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(objEngine.Works);
    }

    [Fact(DisplayName = "REQ-UI-215 TheThreeNumbersAddUpWithATypeAndASearchAndWhatNothingCanRunHasNoDownload")]
    public async Task NumbersAddUp()
    {
        // One version no engine of this app runs has a file here; the other ones have none.
        var vLoose = Path.Combine(strFolder, "models", "trstudio", "ltx-video-2b-0.9.8-distilled", "ltxv-2b-0.9.8-distilled.safetensors");
        Directory.CreateDirectory(Path.GetDirectoryName(vLoose)!);
        await File.WriteAllBytesAsync(vLoose, new byte[300]);
        var vPage = Render<TechieRagModelsCard>();
        Wait(vPage, () => Assert.NotEmpty(Named(vPage, "table-models")));
        int Number(string aName) => int.Parse(Regex.Match(Text(vPage, aName), "[0-9]+$").Value, System.Globalization.CultureInfo.InvariantCulture);
        int Rows() => vPage.FindAll("[data-testid=table-models] tbody[data-version]").Count;
        int Hidden() => Named(vPage, "btn-cannot-run") is [{ } vLine] ? int.Parse(Regex.Match(vLine.TextContent, "[0-9]+").Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        async Task AddsUpAsync()
        {
            foreach (var vShow in new[] { "btn-here", "btn-get", "btn-all" })
            {
                await ClickAsync(vPage, vShow);
                Assert.Equal(Number(vShow), Rows());
            }

            Assert.Equal(Number("btn-all"), Number("btn-here") + Number("btn-get"));
        }

        await AddsUpAsync();
        Assert.Equal(5, Number("btn-here"));
        Assert.True(Hidden() > 0);
        var (vAll, vHidden) = (Number("btn-all"), Hidden());

        var vRow = vPage.Find("[data-testid=table-models] tbody[data-version^='ltx-video--']");
        Assert.Equal("1", vRow.GetAttribute("data-here"));
        Assert.Contains("Unavailable", vRow.TextContent, StringComparison.Ordinal);
        Assert.Contains("Nothing in this app can run it yet", vRow.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("ownload", vRow.TextContent, StringComparison.Ordinal);

        // With a type and with a search the same sums hold, and the quiet line follows them.
        await vPage.InvokeAsync(() => Select(vPage, "select-model-type").ValueChanged.InvokeAsync("voice"));
        await AddsUpAsync();
        Assert.Equal((0, 3), (Number("btn-here"), Number("btn-get") + Hidden()));
        await vPage.InvokeAsync(() => Select(vPage, "select-model-type").ValueChanged.InvokeAsync("video"));
        await AddsUpAsync();
        Assert.Equal(3, Number("btn-here"));
        vPage.Find("[data-testid='field-search-models-e-g-avatar']").Input("ltx");
        await AddsUpAsync();
        Assert.Equal(1, Number("btn-here"));
        vPage.Find("[data-testid='field-search-models-e-g-avatar']").Input("no such model");
        await AddsUpAsync();
        Assert.Equal((0, 0), (Number("btn-all"), Hidden()));
        Assert.Contains("No model fits", Text(vPage, "text-no-models"), StringComparison.Ordinal);
        vPage.Find("[data-testid='field-search-models-e-g-avatar']").Input(string.Empty);
        await vPage.InvokeAsync(() => Select(vPage, "select-model-type").ValueChanged.InvokeAsync("all"));
        Assert.Equal((vAll, vHidden), (Number("btn-all"), Hidden()));

        // The quiet line opens the others, each with its reason and none with a button.
        Assert.Contains("that nothing in this app can run yet", Text(vPage, "btn-cannot-run"), StringComparison.Ordinal);
        Assert.Empty(Named(vPage, "list-cannot-run"));
        await ClickAsync(vPage, "btn-cannot-run");
        Assert.Equal(vHidden, vPage.FindAll("[data-testid=list-cannot-run] [data-version]").Count);
        Assert.Empty(vPage.FindAll("[data-testid=list-cannot-run] button"));
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-UI-215 TheSourcesThatAreOnAreNamedInTheirBoxAndTheirModelsStandInTheSameTableWithoutARequest")]
    public async Task SourcesInTheTable()
    {
        using (var vClient = Services.GetRequiredService<IHttpClientFactory>().CreateClient("TrStudioApi"))
        {
            (await vClient.PostAsJsonAsync(ApiRoutes.Sources, new ModelSource { Name = "Hugging Face", Kind = ModelSourceKind.HuggingFace, BaseUrl = objHub.Address, IsEnabled = true })).EnsureSuccessStatusCode();
        }

        var vPage = Render<AdminModels>();
        Wait(vPage, () => Assert.Contains("Added by you: Hugging Face", Text(vPage, "text-sources-line"), StringComparison.Ordinal));
        Wait(vPage, () => Assert.NotEmpty(vPage.FindAll("[data-testid=table-models] tbody[data-server]")));
        Assert.Single(vPage.FindAll("table"));
        var vServer = vPage.FindAll("[data-testid=table-models] tbody[data-server]");
        Assert.NotEmpty(vServer);
        Assert.All(vServer, aRow => Assert.Contains("ComfyUI", aRow.TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain("icense", vPage.Markup, StringComparison.Ordinal);
        int Number(string aName) => int.Parse(Regex.Match(Text(vPage, aName), "[0-9]+$").Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(Number("btn-all"), Number("btn-here") + Number("btn-get"));
        Assert.Equal(Number("btn-all"), vPage.FindAll("[data-testid=table-models] tbody[data-here]").Count);

        // The search of a source stands under Add a model, and only with a source that is on.
        await ClickAsync(vPage, "btn-add-model");
        Assert.NotEmpty(Named(vPage, "card-find-model"));
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-UI-215 TheGuideOpensItsChapterOnThePage")]
    public async Task GuideOpens()
    {
        var vSheets = Render<TrBlazeUI.Primitives.Services.PortalHost>();
        var vPage = Render<AdminModels>();
        Assert.Empty(Named(vSheets, "sheet-guide"));
        await ClickAsync(vPage, "btn-guide");
        Wait(vSheets, () => Assert.Contains("Can be downloaded", Text(vSheets, "sheet-guide"), StringComparison.Ordinal));
        Assert.Contains("Nothing is downloaded before", Text(vSheets, "sheet-guide"), StringComparison.Ordinal);
    }
}
