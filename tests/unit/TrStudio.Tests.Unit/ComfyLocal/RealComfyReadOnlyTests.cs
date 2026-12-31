using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Venice;
using Xunit.Abstractions;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>
/// Opt-in check against a real ComfyUI: put its address (e.g. http://127.0.0.1:8188) in tests/.artifacts/tmp/real-comfy-address.txt (tests read no environment variables). It only
/// READS (the template and saved-workflow lists, the workflows, <c>/object_info</c>): it never sends a prompt, an upload or an
/// interrupt. The converted graphs are written under tests/.artifacts/tmp/night/converted for comparison.
/// </summary>
public class RealComfyReadOnlyTests
{
    private readonly ITestOutputHelper objOutput;

    public RealComfyReadOnlyTests(ITestOutputHelper aOutput) => objOutput = aOutput;

    [Fact]
    public async Task ReadsAndConvertsTheRealTemplatesAndTheSavedWorkflow()
    {
        var vAddressFile = Path.Combine(RepoPaths.Root, "tests", ".artifacts", "tmp", "real-comfy-address.txt");
        var vAddress = File.Exists(vAddressFile) ? File.ReadAllText(vAddressFile).Trim() : null;
        if (string.IsNullOrWhiteSpace(vAddress))
        {
            return; // Not asked for: nothing to check.
        }

        var vFactory = new ServiceCollection().AddHttpClient().BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        var vParser = new ComfyWorkflowParser();
        var vService = new ComfyPipelineService(
            vParser, new ComfyParamMapper(vParser), new ComfyDependencyScanner(vParser), new ComfyGraphBuilder(),
            Substitute.For<IComfyWorkflowRepository>(), Substitute.For<IRegistryRepository>(),
            new ComfyUiOptions { BaseUrl = vAddress }, NullLogger<ComfyPipelineService>.Instance, vFactory);

        var vList = await vService.ListSourcesAsync();
        objOutput.WriteLine($"connected={vList.Connected} items={vList.Items.Count} message={vList.Message}");
        Assert.True(vList.Connected);

        var vOut = Path.Combine(RepoPaths.Root, "tests", ".artifacts", "tmp", "night", "converted");
        Directory.CreateDirectory(vOut);
        var vWanted = new (string Source, string Name, string Purpose)[]
        {
            ("template", "image_flux2_klein_text_to_image", ComfyPurpose.CharacterPicture),
            ("template", "image_flux2_klein_image_edit_4b_base", ComfyPurpose.KeepFacePicture),
            ("template", "video_wan2_2_5B_ti2v", ComfyPurpose.LocalVideo),
            ("saved", "FLUX3 Klein bf16 Mac - text to image.json", ComfyPurpose.CharacterPicture)
        };
        foreach (var (vSource, vName, vPurpose) in vWanted)
        {
            var vFetched = await vService.FetchAsync(new ComfyFetchRequest { Source = vSource, Name = vName, Purpose = vPurpose });
            Assert.True(vFetched.Ok, $"{vName}: {vFetched.Error}");
            Assert.True(vParser.Parse(vFetched.WorkflowJson).Ok);
            await File.WriteAllTextAsync(Path.Combine(vOut, Path.GetFileNameWithoutExtension(vName) + ".api.json"), vFetched.WorkflowJson);

            var vChoices = await vService.GetChoicesAsync(new ComfyChoicesRequest { WorkflowJson = vFetched.WorkflowJson, Purpose = vPurpose });
            objOutput.WriteLine($"{vName}: nodes={vParser.Parse(vFetched.WorkflowJson).NodeCount} warnings=[{string.Join("; ", vFetched.Warnings)}]");
            foreach (var vInput in vChoices.Inputs.Where(aInput => aInput.Reason is not null))
            {
                objOutput.WriteLine($"  {vInput.NodeInput} {vInput.Current} -> {vInput.Suggested ?? "(none)"} : {vInput.Reason}");
            }

            objOutput.WriteLine("  controls: " + string.Join(", ", vChoices.Suggested.Select(aMapping => $"{aMapping.Key}={aMapping.ParamKey}")));
            var vDependencies = await vService.ScanDependenciesAsync(vFetched.WorkflowJson);
            objOutput.WriteLine($"  missing nodes: [{string.Join(", ", vDependencies.MissingCustomNodes.Select(aNode => aNode.Name))}] missing files: [{string.Join(", ", vDependencies.MissingModelFiles.Select(aFile => aFile.Name))}]");
        }
    }
}
