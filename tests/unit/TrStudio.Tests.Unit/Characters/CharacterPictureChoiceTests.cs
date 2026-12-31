using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Sequences;
using TrStudio.Tests.Unit.Venice;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// 28 Nov run, points 3.2 to 3.4: the picture model is a choice that starts on the model used last
/// (REQ-UI-161), Regenerate lists the connected picture models (REQ-FN-137), and the Bible says what a
/// note is for (REQ-FN-138). A fake Venice answers; nothing leaves the machine.
/// </summary>
public class CharacterPictureChoiceTests
{
    private static CatalogModelResponse Row(string aId, string aName, GenerationTaskType aTask = GenerationTaskType.TextToImage,
        ProviderKind aKind = ProviderKind.Venice, bool aEnabled = true)
        => new() { Id = aId, DisplayName = aName, Task = aTask, ProviderKind = aKind, IsEnabled = aEnabled };

    private static readonly CatalogModelResponse[] Catalog =
    {
        Row("venice-flux-2-pro", "Flux 2 Pro"),
        Row("venice-z-image", "Z-Image"),
        Row("venice-off", "Switched off", aEnabled: false),
        Row("comfy-sdxl", "SDXL local", aKind: ProviderKind.ComfyUi),
        Row("venice-video", "Wan video", GenerationTaskType.TextToVideo),
    };

    /// <summary>REQ-FN-137: Regenerate lists only the connected picture models, by name.</summary>
    [Fact(DisplayName = "REQ-FN-137 RegenerateListsOnlyConnectedPictureModels")]
    public void RegenerateListsOnlyConnectedPictureModels()
    {
        var vListed = CharacterPictureChoice.Listed(Catalog);

        Assert.Equal(new[] { "venice-flux-2-pro", "venice-z-image" }, vListed.Select(aModel => aModel.Id));
    }

    /// <summary>REQ-UI-161: the choice starts on the model used last; with none (or it is gone) the first by name.</summary>
    [Fact(DisplayName = "REQ-UI-161 ChoiceStartsOnTheModelUsedLast")]
    public void ChoiceStartsOnTheModelUsedLast()
    {
        var vListed = CharacterPictureChoice.Listed(Catalog);

        Assert.Equal("venice-z-image", CharacterPictureChoice.StartOn(vListed, "venice-z-image"));
        Assert.Equal("venice-flux-2-pro", CharacterPictureChoice.StartOn(vListed, null));
        Assert.Equal("venice-flux-2-pro", CharacterPictureChoice.StartOn(vListed, "gone-model"));
        Assert.Null(CharacterPictureChoice.StartOn(Array.Empty<CatalogModelResponse>(), "venice-z-image"));
    }

    /// <summary>REQ-FN-137: the price line names the model and the price before anything is sent.</summary>
    [Fact(DisplayName = "REQ-FN-137 PriceLineNamesTheModelAndThePrice")]
    public void PriceLineNamesTheModelAndThePrice()
    {
        Assert.Equal("The picture is made on Z-Image. Price: about $0.04 for one picture.", CharacterPictureChoice.PriceLine("Z-Image", 0.04m));
    }

    /// <summary>REQ-FN-138: the line near "Add a note" says what a note is for and what script-assist does with it.</summary>
    [Fact(DisplayName = "REQ-FN-138 NoteHelpSaysWhatANoteIsFor")]
    public void NoteHelpSaysWhatANoteIsFor()
    {
        Assert.Contains("one fact about this character", CharacterPictureChoice.NoteHelp);
        Assert.Contains("Script-assist sends the notes with your script", CharacterPictureChoice.NoteHelp);
        Assert.Contains("edit a note to change one", CharacterPictureChoice.NoteHelp);
    }

    /// <summary>REQ-UI-161: with no choice made the picture starts on the first model by name; a chosen model is remembered and starts the next quote.</summary>
    [Fact(DisplayName = "REQ-UI-161 ChosenPictureModelIsRememberedForTheNextCharacter")]
    public async Task ChosenPictureModelIsRememberedForTheNextCharacter()
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("models", "{\"data\":[{\"id\":\"test-image-model\",\"type\":\"image\",\"model_spec\":{\"pricing\":{\"generation\":{\"usd\":0.04}}}}]}");
        vVenice.Json("image/generate", "{\"id\":\"g1\",\"images\":[\"" + Convert.ToBase64String(VeniceTestKit.Png(64, 48)) + "\"]}");
        await using var vKit = await SequenceKit.StartAsync(vVenice);
        var vRegistry = vKit.Engine.Host.Services.GetRequiredService<IRegistryRepository>();
        foreach (var (vId, vName) in new[] { ("venice-a-flux", "Flux 2 Pro"), ("venice-b-z", "Z-Image") })
        {
            await vRegistry.UpsertAsync(new RegistryModel
            {
                Id = vId, DisplayName = vName, Task = GenerationTaskType.TextToImage, ProviderKind = ProviderKind.Venice,
                Tier = GenerationTier.Premium, ProviderModelId = "test-image-model", IsEnabled = true, IsReady = true, AddedByUser = true,
                License = "Commercial API", SafetyClass = SafetyClass.SyntheticDefault,
                Params = new List<ModelParamSpec> { new() { Key = "prompt", Type = "text", Required = true } }
            });
        }

        var vFirst = await vKit.PostAsync("/api/v1/characters/picture/quote", new { });
        Assert.Equal("venice-a-flux", vFirst.GetProperty("modelId").GetString());

        var vCreate = await vKit.Client.PostAsJsonAsync("/api/v1/characters", new CharacterUpsertRequest { Name = "Arjun", Description = "Arjun, a friendly man", Realism = CharacterRealism.Stylized });
        Assert.True(vCreate.IsSuccessStatusCode, await vCreate.Content.ReadAsStringAsync());
        var vCharacter = (await vCreate.Content.ReadFromJsonAsync<CharacterResponse>())!;
        var vStarted = await vKit.PostAsync($"/api/v1/characters/{vCharacter.CharacterId}/picture", new { modelId = "venice-b-z" });
        await vKit.Engine.WaitForEndAsync(vStarted.GetProperty("jobId").GetGuid(), 30);

        var vNext = await vKit.PostAsync("/api/v1/characters/picture/quote", new { });
        Assert.Equal("venice-b-z", vNext.GetProperty("modelId").GetString());
        var vSettings = vKit.Engine.Host.Services.GetRequiredService<IAppSettingStore>();
        Assert.Equal("venice-b-z", await vSettings.GetAsync(CharacterPictureService.LastPictureModelKey));
        Assert.Equal("Characters:LastPictureModel", CharacterPictureService.LastPictureModelKey);
    }

    [Fact(DisplayName = "REQ-RAG-011 New Character says what is true: the picture is made on this Mac, and TechieRag first asks huggingface.co for the model's file list")]
    public void TheTechieRagLineSaysWhatIsTrue()
    {
        Assert.Contains("on this Mac", CharacterPictureChoice.TechieRagLine, StringComparison.Ordinal);
        Assert.Contains("huggingface.co", CharacterPictureChoice.TechieRagLine, StringComparison.Ordinal);
        Assert.Contains("list", CharacterPictureChoice.TechieRagLine, StringComparison.Ordinal);
        Assert.DoesNotContain("nothing leaves", CharacterPictureChoice.TechieRagLine, StringComparison.OrdinalIgnoreCase);
    }
}
