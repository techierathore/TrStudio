using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Chat;
using TrStudioUI.Services;
using Xunit;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>BRD-381: a text model of the model library is ready for Chat, and its Try it button opens Chat with exactly that version. Tiny made-up files only.</summary>
public sealed class TextModelForChatTests : IDisposable
{
    private readonly string strRoot = Directory.CreateTempSubdirectory("trstudio-chat-model-").FullName;
    private readonly TinyHub objHub = new();

    public void Dispose()
    {
        objHub.Dispose();
        Directory.Delete(strRoot, true);
    }

    [Theory]
    [InlineData("tiny/words-gguf", "words-q4_k_m.gguf")]
    [InlineData("tiny/words-onnx", "model.onnx", "model.onnx.data", "genai_config.json", "tokenizer.json", "tokenizer_config.json")]
    public async Task ATextModelIsReadyForChatAndOpensThere(string aRepository, params string[] aFiles)
    {
        for (var vIndex = 0; vIndex < aFiles.Length; vIndex++)
        {
            objHub.Add(aRepository, aFiles[vIndex], TinyHub.Bytes(vIndex + 1, 3000 + vIndex));
        }

        var vWithout = await GetAsync(Library("plain"), aRepository);
        Assert.NotEqual(StudioModelReadiness.Verified, vWithout.Readiness);

        var vVersion = await GetAsync(Library("chat", new ChatTextClaim(new FakeLocalEngine())), aRepository);

        Assert.Equal(StudioModelKind.Text, vVersion.Kind);
        Assert.True(vVersion.Readiness == StudioModelReadiness.Verified, vVersion.ReadinessLine);
        Assert.Equal(GenerationTaskType.TextChat, Assert.Single(vVersion.Tasks).Task);
        Assert.Equal(aFiles.Order(), vVersion.Parts.Select(aPart => aPart.FileName).Order());
        Assert.Equal($"/chat?version={Uri.EscapeDataString(vVersion.VersionId)}", StudioModelsClient.TryAddress(vVersion));
    }

    private LocalModelLibrary Library(string aName, params ILocalModelClaim[] aClaims) => new(
        new LocalModelOptions
        {
            ModelRoot = Path.Combine(strRoot, aName, "root"), StateFolder = Path.Combine(strRoot, aName, "state"),
            HuggingFace = objHub.Address, Civitai = objHub.Address, UsableBytes = () => 50_000_000_000,
        },
        () => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }), aClaims);

    private async Task<StudioModelVersion> GetAsync(LocalModelLibrary aLibrary, string aRepository)
    {
        var vFound = Assert.Single((await aLibrary.InspectAsync(new() { Address = $"{objHub.Address}/{aRepository}" }, "chat-user")).Versions);
        var vGet = await aLibrary.StartGetAsync(vFound.VersionId, "chat-user");
        for (var vTry = 0; vTry < 400; vTry++)
        {
            var vNow = (await aLibrary.GetTransfersAsync()).Single(aOne => aOne.TransferId == vGet.TransferId);
            if (vNow.State == StudioTransferState.Completed)
            {
                return await aLibrary.GetVersionAsync(vNow.VersionId);
            }

            Assert.False(vNow.State is StudioTransferState.Failed or StudioTransferState.Cancelled, vNow.Line);
            await Task.Delay(25);
        }

        throw new TimeoutException("The tiny model did not arrive.");
    }
}
