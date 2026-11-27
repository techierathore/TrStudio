using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using TechieRag.Abstractions;
using TechieRag.Models;
using TrStudio.Engine.Domain.Rag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Sequences;
using TrStudio.Tests.Unit.Venice;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// Character library from the 26 Nov run: the picture is made from the prompt (price first), the name is
/// typed, multi-shot sends that picture and refuses without one, and Bible notes reach script-assist.
/// A fake Venice answers; nothing leaves the machine.
/// </summary>
public class CharacterPictureTests
{
    private const string PictureModelId = "venice-test-picture";

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static async Task AddPictureModelAsync(SequenceKit aKit)
    {
        await aKit.Engine.Host.Services.GetRequiredService<IRegistryRepository>().UpsertAsync(new RegistryModel
        {
            Id = PictureModelId,
            DisplayName = "Venice test picture",
            Task = GenerationTaskType.TextToImage,
            ProviderKind = ProviderKind.Venice,
            Tier = GenerationTier.Premium,
            ProviderModelId = "test-image-model",
            IsEnabled = true,
            IsReady = true,
            AddedByUser = true,
            License = "Commercial API",
            SafetyClass = SafetyClass.SyntheticDefault,
            Params = new List<ModelParamSpec> { new() { Key = "prompt", Type = "text", Required = true } }
        });
    }

    private static FakeVeniceHandler PictureVenice()
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("models", "{\"data\":[{\"id\":\"test-image-model\",\"type\":\"image\",\"model_spec\":{\"pricing\":{\"generation\":{\"usd\":0.04}}}}]}");
        vVenice.Json("image/generate", "{\"id\":\"g1\",\"images\":[\"" + Convert.ToBase64String(VeniceTestKit.Png(64, 48)) + "\"]}");
        return vVenice;
    }

    private static async Task<CharacterResponse> CreateAsync(HttpClient aClient, string aName, string aDescription)
    {
        var vResponse = await aClient.PostAsJsonAsync("/api/v1/characters", new CharacterUpsertRequest { Name = aName, Description = aDescription, Realism = CharacterRealism.Stylized });
        Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
        return (await vResponse.Content.ReadFromJsonAsync<CharacterResponse>(WebJson))!;
    }

    private static async Task<string> WaitForJobAsync(SequenceKit aKit, Guid aJobId)
        => await aKit.Engine.WaitForEndAsync(aJobId, 30);

    /// <summary>REQ-FN-124: the price is asked and shown first; only then is the picture job queued, on the prompt, and its picture kept as the reference.</summary>
    [Fact(DisplayName = "REQ-FN-124 PictureIsMadeFromThePromptAfterThePriceIsAsked")]
    public async Task PictureIsMadeFromThePromptAfterThePriceIsAsked()
    {
        var vVenice = PictureVenice();
        await using var vKit = await SequenceKit.StartAsync(vVenice);
        await AddPictureModelAsync(vKit);
        var vCharacter = await CreateAsync(vKit.Client, "Arjun", "Arjun, a friendly Indian man in his thirties, warm smile");

        var vQuote = await vKit.PostAsync("/api/v1/characters/picture/quote", new { });
        Assert.True(vQuote.GetProperty("available").GetBoolean());
        Assert.Equal(0.04m, vQuote.GetProperty("priceUsd").GetDecimal());
        Assert.Equal(PictureModelId, vQuote.GetProperty("modelId").GetString());
        Assert.Empty(vVenice.To("image/generate"));

        var vStarted = await vKit.PostAsync($"/api/v1/characters/{vCharacter.CharacterId}/picture", new { });
        var vJobId = vStarted.GetProperty("jobId").GetGuid();
        Assert.Equal("Succeeded", await WaitForJobAsync(vKit, vJobId));
        var vKept = await vKit.PostAsync($"/api/v1/characters/{vCharacter.CharacterId}/picture/keep", new { jobId = vJobId });

        var vBody = JsonDocument.Parse(Assert.Single(vVenice.To("image/generate")).Body!).RootElement;
        Assert.Contains("friendly Indian man", vBody.GetProperty("prompt").GetString());
        Assert.True(vVenice.Requests.FindIndex(aRequest => aRequest.Path.EndsWith("/models")) < vVenice.Requests.FindIndex(aRequest => aRequest.Path.EndsWith("/image/generate")),
            "the price was asked before the picture was sent");
        var vReference = Assert.Single(vKept.GetProperty("referenceAssets").EnumerateArray()).GetString()!;
        Assert.True(Guid.TryParse(vReference, out var vAssetId), "the reference is a stored picture, so the card shows it");
        Assert.Equal("image", vKit.Engine.Scalar($"SELECT \"Kind\" FROM \"GeneratedAsset\" WHERE \"GeneratedAssetId\" = '{vAssetId:D}'"));
        Assert.True(File.Exists(vKit.AssetPath(vAssetId)));
    }

    /// <summary>REQ-FN-124: with no picture model connected the answer names what to connect, and nothing is sent.</summary>
    [Fact(DisplayName = "REQ-FN-124 NoPictureModelSaysWhatToConnectAndSendsNothing")]
    public async Task NoPictureModelSaysWhatToConnectAndSendsNothing()
    {
        var vVenice = PictureVenice();
        await using var vKit = await SequenceKit.StartAsync(vVenice);
        var vCharacter = await CreateAsync(vKit.Client, "Arjun", "Arjun, a friendly Indian man");

        var vQuote = await vKit.PostAsync("/api/v1/characters/picture/quote", new { });
        var vStart = await vKit.Client.PostAsJsonAsync($"/api/v1/characters/{vCharacter.CharacterId}/picture", new { });

        Assert.False(vQuote.GetProperty("available").GetBoolean());
        Assert.Contains("connect Venice", vQuote.GetProperty("message").GetString());
        Assert.Contains("text-to-image", vQuote.GetProperty("message").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, vStart.StatusCode);
        Assert.Empty(vVenice.Requests);
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GenerationJob\""));
    }

    /// <summary>REQ-UI-135: the name is the one typed; the prompt's first words are only the suggestion.</summary>
    [Fact(DisplayName = "REQ-UI-135 NameIsTypedAndPromptOnlySuggestsOne")]
    public async Task NameIsTypedAndPromptOnlySuggestsOne()
    {
        Assert.Equal("Arjun", CharacterNaming.Suggest("Arjun, an Indian man in his thirties"));
        Assert.Equal("A young woman", CharacterNaming.Suggest("A young woman with red hair"));
        Assert.Equal(string.Empty, CharacterNaming.Suggest("   "));

        await using var vKit = await SequenceKit.StartAsync(PictureVenice());
        var vCharacter = await CreateAsync(vKit.Client, "Arjun Sharma", "Arjun, an Indian man in his thirties");

        Assert.Equal("Arjun Sharma", vCharacter.Name);
        Assert.Equal("Arjun, an Indian man in his thirties", vCharacter.Description);
    }

    /// <summary>REQ-FN-125: shot 1 is sent with the character's picture as its start picture.</summary>
    [Fact(DisplayName = "REQ-FN-125 ShotOneCarriesTheCharacterPicture")]
    public async Task ShotOneCarriesTheCharacterPicture()
    {
        await using var vKit = await SequenceKit.StartAsync(SequenceKit.HappyVenice());
        var vCharacter = await vKit.AddCharacterAsync();

        var vSequence = await vKit.RunToEndAsync(new { characterId = vCharacter, shots = new[] { new { prompt = "walks in" }, new { prompt = "waves" } } });

        Assert.Equal("Succeeded", vSequence.GetProperty("state").GetString());
        var vFirst = JsonDocument.Parse(vKit.Venice.To("video/queue")[0].Body!).RootElement;
        var vPicture = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(vKit.Engine.Folder, "character.png")));
        Assert.EndsWith(vPicture, vFirst.GetProperty("image_url").GetString());
    }

    /// <summary>REQ-FN-125: a character with no picture stops the price and the start with one plain sentence, before anything is sent.</summary>
    [Fact(DisplayName = "REQ-FN-125 CharacterWithNoPictureStopsBeforeAnythingIsSent")]
    public async Task CharacterWithNoPictureStopsBeforeAnythingIsSent()
    {
        var vVenice = SequenceKit.HappyVenice();
        await using var vKit = await SequenceKit.StartAsync(vVenice);
        var vCharacter = await CreateAsync(vKit.Client, "Arjun", "Arjun, an Indian man");
        var vBody = new { characterId = vCharacter.CharacterId, shots = new[] { new { prompt = "walks in" }, new { prompt = "waves" } } };

        var vQuote = await vKit.Client.PostAsJsonAsync("/api/v1/avatar/sequences/quote", vBody);
        var vStart = await vKit.Client.PostAsJsonAsync("/api/v1/avatar/sequences", vBody);

        foreach (var vResponse in new[] { vQuote, vStart })
        {
            Assert.Equal(HttpStatusCode.BadRequest, vResponse.StatusCode);
            var vError = JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString();
            Assert.Equal("Arjun has no picture yet. Open Characters and make one first.", vError);
        }

        Assert.Empty(vVenice.Requests);
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"ClipSequence\""));
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GenerationJob\""));
    }

    /// <summary>REQ-FN-126: notes can be added, changed and deleted in a character's Bible.</summary>
    [Fact(DisplayName = "REQ-FN-126 BibleNotesCanBeAddedChangedAndDeleted")]
    public async Task BibleNotesCanBeAddedChangedAndDeleted()
    {
        await using var vKit = await SequenceKit.StartAsync(PictureVenice());
        var vCharacter = await CreateAsync(vKit.Client, "Arjun", "Arjun, an Indian man");
        var vRoute = $"/api/v1/characters/{vCharacter.CharacterId}/bible";

        var vAdded = await vKit.PostAsync(vRoute, new { title = "Note", content = "speaks simple Hindi, short sentences" });
        var vEntryId = vAdded.GetProperty("entryId").GetGuid();
        var vChange = await vKit.Client.PutAsJsonAsync($"/api/v1/characters/bible/{vEntryId}", new { title = "Note", content = "speaks simple Hindi, very short sentences" });
        Assert.Equal(HttpStatusCode.OK, vChange.StatusCode);
        var vListed = JsonDocument.Parse(await vKit.Client.GetStringAsync(vRoute)).RootElement;
        Assert.Equal("speaks simple Hindi, very short sentences", Assert.Single(vListed.EnumerateArray()).GetProperty("content").GetString());

        var vDelete = await vKit.Client.DeleteAsync($"/api/v1/characters/bible/{vEntryId}");
        Assert.Equal(HttpStatusCode.NoContent, vDelete.StatusCode);
        Assert.Empty(JsonDocument.Parse(await vKit.Client.GetStringAsync(vRoute)).RootElement.EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await vKit.Client.PutAsJsonAsync($"/api/v1/characters/bible/{vEntryId}", new { title = "Note", content = "x" })).StatusCode);
    }

    /// <summary>REQ-FN-126: the prompt sent to the text model carries the chosen character's notes, and only theirs.</summary>
    [Fact(DisplayName = "REQ-FN-126 ScriptAssistSendsTheCharactersNotesToTheTextModel")]
    public async Task ScriptAssistSendsTheCharactersNotesToTheTextModel()
    {
        var vPrompts = new List<string>();
        var vLlm = Substitute.For<ILlmProvider>();
        vLlm.ModelName.Returns("fake-text-model");
        vLlm.CompleteAsync(Arg.Any<string>(), Arg.Any<LlmCompletionOptions?>(), Arg.Any<CancellationToken>())
            .Returns(aCall =>
            {
                vPrompts.Add(aCall.ArgAt<string>(0));
                return Task.FromResult(new LlmResponse { Content = "SCENE 1", Usage = new TokenUsage { InputTokens = 1, OutputTokens = 1, ModelName = "fake-text-model" } });
            });
        var vSource = Substitute.For<ITextModelSource>();
        vSource.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<(ILlmProvider Provider, string ModelId)?>((vLlm, "fake-text-model")));
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: aServices =>
        {
            aServices.RemoveAll<ITextModelSource>();
            aServices.AddSingleton(vSource);
        });
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator));
        var vArjun = await CreateAsync(vClient, "Arjun", "Arjun, an Indian man");
        var vNova = await CreateAsync(vClient, "Nova", "Nova, a robot");
        await vClient.PostAsJsonAsync($"/api/v1/characters/{vArjun.CharacterId}/bible", new { title = "Note", content = "speaks simple Hindi, short sentences" });
        await vClient.PostAsJsonAsync($"/api/v1/characters/{vNova.CharacterId}/bible", new { title = "Note", content = "always beeps twice" });

        var vResponse = await vClient.PostAsJsonAsync("/api/v1/rag/script", new ScriptGenerationRequest { Brief = "AI agent versus chatbot", Language = "hi", CharacterId = vArjun.CharacterId });
        Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
        await vClient.PostAsJsonAsync("/api/v1/rag/script", new ScriptGenerationRequest { Brief = "AI agent versus chatbot", Language = "hi" });

        Assert.Equal(2, vPrompts.Count);
        Assert.Contains("speaks simple Hindi, short sentences", vPrompts[0]);
        Assert.Contains("AI agent versus chatbot", vPrompts[0]);
        Assert.DoesNotContain("beeps", vPrompts[0]);
        Assert.DoesNotContain("speaks simple Hindi", vPrompts[1]);
    }
}
