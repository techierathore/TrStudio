using System.Net.Sockets;
using System.Text.Json.Nodes;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>A ComfyUI server brings its own models (REQ-UI-193), and a blocked home network is told apart (REQ-UI-196).</summary>
public class ServerModelsTests
{
    // The folders and files the owner's mini listed on 11 Dec 2026.
    private static Dictionary<string, List<string>> MiniFiles() => new()
    {
        ["checkpoints"] = new() { "Juggernaut-XL_v9_RunDiffusionPhoto_v2.safetensors", "RealVisXL_V5.0_fp16.safetensors", "ace_step_1.5_turbo_aio.safetensors" },
        ["diffusion_models"] = new() { "flux-2-klein-base-4b.safetensors", "flux3-image-klein-bf16.safetensors" },
        ["text_encoders"] = new() { "qwen_3_4b.safetensors" },
        ["vae"] = new() { "flux2-vae.safetensors", "wan_2.1_vae.safetensors", "wan2.2_vae.safetensors" }
    };

    [Fact(DisplayName = "REQ-UI-193 The mini's files become pickable models, the music model is not a picture model")]
    public void TheMinisFilesBecomeModels()
    {
        var vModels = ServerModels.Recognise(MiniFiles());

        Assert.Contains(vModels, aModel => aModel.Name == "FLUX.2 klein (Local)" && aModel.Task == GenerationTaskType.TextToImage);
        Assert.Contains(vModels, aModel => aModel.Task == GenerationTaskType.ImageToImage);
        Assert.Equal(2, vModels.Count(aModel => aModel.File.EndsWith("XL_v9_RunDiffusionPhoto_v2.safetensors") || aModel.File.StartsWith("RealVisXL")));
        Assert.DoesNotContain(vModels, aModel => aModel.File.Contains("ace_step"));
        // The mini holds no video model file for ComfyUI.
        Assert.DoesNotContain(vModels, aModel => aModel.Task == GenerationTaskType.ImageToVideo);
        Assert.NotNull(ServerModels.MusicFile(MiniFiles()));
    }

    [Fact(DisplayName = "REQ-UI-193 A RunPod computer with one checkpoint brings that one model, at its own size")]
    public void ASingleCheckpointRunsAtItsOwnSize()
    {
        var vModel = Assert.Single(ServerModels.Recognise(new Dictionary<string, List<string>> { ["checkpoints"] = new() { "v1-5-pruned-emaonly-fp16.safetensors" } }));

        var vRow = ServerModels.ToRegistryModel(vModel, new[] { Guid.NewGuid() });
        var vRun = ServerModels.FromRef(vRow.WorkflowRef);

        Assert.NotNull(vRun);
        var vGraph = JsonNode.Parse(vRun!.Value.Graph)!;
        Assert.Equal("v1-5-pruned-emaonly-fp16.safetensors", (string?)vGraph["1"]!["inputs"]!["ckpt_name"]);
        Assert.Equal(512, (int)vGraph["4"]!["inputs"]!["width"]!);
        Assert.True(vRow.IsReady && vRow.IsEnabled && vRow.AddedByUser);
        Assert.All(vRow.Params, aSpec => Assert.Null(aSpec.NodeInput));
    }

    [Fact(DisplayName = "REQ-UI-193 A server that is removed or does not answer takes its models with it")]
    public async Task OnlyAnsweringServersBringModels()
    {
        var vUp = new ComfyServerView { ServerId = Guid.NewGuid(), Name = "Mini", LastTest = new ComfyServerTestResult { Reached = true, Files = MiniFiles() } };
        var vDown = new ComfyServerView { ServerId = Guid.NewGuid(), Name = "Off", LastTest = new ComfyServerTestResult { Reached = false } };
        var vStore = Substitute.For<IComfyServerStore>();
        vStore.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<ComfyServerView> { vUp, vDown });
        var vStored = Substitute.For<IRegistryRepository>();
        vStored.ListAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(new List<RegistryModel>());
        var vRepository = new ServerModelRegistryRepository(vStored, vStore);

        // TechieRag's two models are always listed (BRD-363, owner 29 Dec 2026): they belong to no server, so only server rows are looked at.
        static List<RegistryModel> ServerRows(IEnumerable<RegistryModel> aRows) => aRows.Where(aRow => aRow.ProviderKind != TrStudio.Models.Enums.ProviderKind.TechieRag).ToList();
        var vRows = ServerRows(await vRepository.ListAsync(true));

        Assert.NotEmpty(vRows);
        Assert.All(vRows, aRow => Assert.Equal(vUp.ServerId, Assert.Single(aRow.ServerIds)));
        vStore.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<ComfyServerView> { vDown });
        Assert.Empty(ServerRows(await vRepository.ListAsync(true)));
    }

    [Theory(DisplayName = "REQ-UI-196 A refused home-network call is read as macOS blocking; a closed port and an internet address are not")]
    [InlineData("http://192.168.1.5:8188", SocketError.HostUnreachable, true)]
    [InlineData("http://192.168.1.5:8188", SocketError.ConnectionRefused, false)]
    [InlineData("https://abc-8188.proxy.runpod.net", SocketError.HostUnreachable, false)]
    [InlineData("http://127.0.0.1:8188", SocketError.HostUnreachable, false)]
    public void ABlockedHomeNetworkIsToldApart(string aAddress, SocketError aError, bool aBlocked)
        => Assert.Equal(aBlocked, HomeNetworkBlock.Looks(aAddress, new HttpRequestException("call failed", new SocketException((int)aError)), true));
}
