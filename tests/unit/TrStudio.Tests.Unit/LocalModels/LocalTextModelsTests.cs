#if TECHIERAG_MODEL_STORE
using System.Collections;
using System.Reflection;
using TechieRag.Local;
#endif
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Chat;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>REQ-UI-215, BRD-381: a text model TechieRag put into the shared folder is known by its exact files and can answer in Chat after the check.</summary>
public sealed class LocalTextModelsTests : IDisposable
{
    private readonly string strRoot = Path.Combine(TestTemp.Root, "text-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(strRoot))
        {
            Directory.Delete(strRoot, true);
        }
    }

#if TECHIERAG_MODEL_STORE
    // The published TechieRag has no such list yet, so this is compared only where the one that has it is built in.
    [Fact(DisplayName = "REQ-UI-215 ThePinnedTextModelsAreExactlyThoseOfThePackageThatIsBuiltIn")]
    public void SameAsThePackage()
    {
        const BindingFlags cAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static object? Of(object aOne, string aName) => aOne.GetType().GetProperty(aName, cAny)!.GetValue(aOne);
        var vPackage = new List<string>();
        foreach (var vModel in LocalModel.All.Where(static aModel => !(bool)Of(aModel, "RequiresGpu")!))
        {
            foreach (var vVariant in (IEnumerable)Of(vModel, "Variants")!)
            {
                foreach (var vFile in (IEnumerable)Of(vVariant, "Files")!)
                {
                    Assert.Equal("Sha256", Of(vFile, "HashKind")!.ToString());
                    vPackage.Add($"{vModel.Id} {Of(vVariant, "FolderName")}/{Of(vFile, "FileName")} {Of(vFile, "Bytes")} {Of(vFile, "Hash")} {Of(vVariant, "DefaultBaseUrl")}/{Of(vFile, "RemotePath")}");
                }
            }
        }

        var vPinned = LocalTextModels.GetDefinitions("https://huggingface.co", null)
            .SelectMany(aVersion => aVersion.Files.Select(aFile => $"{aVersion.ModelId} {aVersion.Folder}/{aFile.FileName} {aFile.SizeBytes} {aFile.Sha256} {aFile.SourceAddress}"));
        Assert.Equal(vPackage.Order(StringComparer.Ordinal), vPinned.Order(StringComparer.Ordinal));
    }
#endif

    [Fact(DisplayName = "REQ-UI-215 ATextModelOfTechieRagIsListedOnlyWhenItsFolderIsThereAndIsCheckedBeforeChatMayUseIt")]
    public async Task OnlyWhenItIsThere()
    {
        LocalModelLibrary Library() => new(new LocalModelOptions { ModelRoot = strRoot, StateFolder = Path.Combine(strRoot, ".state") }, () => throw new InvalidOperationException("The network was used."), [new ChatTextClaim(new FakeLocalEngine())]);
        Assert.DoesNotContain((await Library().GetCatalogueAsync()).Versions, static aVersion => aVersion.Kind == StudioModelKind.Text);

        // As long as the real files, on paper; they take no room.
        var vPhi = LocalTextModels.GetDefinitions("https://huggingface.co", null).Single(static aVersion => aVersion.ModelId == "phi-3.5-vision-instruct");
        foreach (var vFile in vPhi.Files)
        {
            var vPath = Path.Combine(strRoot, vPhi.Folder, vFile.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
            using var vLong = File.Create(vPath);
            vLong.SetLength(vFile.SizeBytes!.Value);
        }

        // The package's own mark is no proof for TrStudio, and it is no model.
        File.WriteAllText(Path.Combine(strRoot, vPhi.Folder, ".techierag-verified"), "yes");
        var vOne = Assert.Single((await Library().GetCatalogueAsync()).Versions, static aVersion => aVersion.Keeper != StudioModelKeeper.None);
        Assert.Equal((vPhi.VersionId, StudioModelKind.Text, StudioModelReadiness.Unknown, StudioModelKeeper.Linked, 0L, false), (vOne.VersionId, vOne.Kind, vOne.Readiness, vOne.Keeper, vOne.BytesLeft, vOne.IsOwnFile));
        Assert.Equal(GenerationTaskType.TextChat, Assert.Single(vOne.Tasks).Task);
        Assert.True(vOne.CanRun);
        Assert.All(vOne.Parts, aPart => Assert.Equal(Path.Combine(strRoot, vPhi.Folder, aPart.FileName), aPart.LocalPath));

        // One file away: it says what is missing and can be finished from its own source.
        File.Move(Path.Combine(strRoot, vPhi.Folder, "tokenizer.json"), Path.Combine(strRoot, ".away"));
        var vPartly = await Library().GetVersionAsync(vPhi.VersionId);
        Assert.Equal((StudioModelReadiness.Incomplete, 1_851_388L), (vPartly.Readiness, vPartly.BytesLeft));
    }
}
