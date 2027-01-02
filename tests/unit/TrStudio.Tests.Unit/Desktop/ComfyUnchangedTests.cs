using System.Security.Cryptography;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Phase 3: REQ-NFR-021 — ComfyUI behaves exactly as before. The five ComfyUI test files and the
/// provider keep the content they had when phase 3 started (sha256 taken on 2026-11-14 before any
/// phase-3 change); the 16 ComfyUI tests themselves run in the same suite. The provider's hash was renewed on 2 Dec 2026 when the
/// stub became the real local-ComfyUI provider (owner brief of the night run); the new tests live in the ComfyLocal folder. It was renewed again on 2 Dec 2026 when the provider gained SubmitGraph (the import screen's real
/// test run goes through the same path as a job) and shares its graph builder with the exact-JSON view. Renewed on 9 Dec 2026: the provider takes its address from the ComfyUI server picked for the job (REQ-FN-165) and has no written address (REQ-NFR-032). Renewed on 11 Dec 2026: a model read from a ComfyUI server carries its own workflow (REQ-UI-193). Renewed on 23 Dec 2026: a render on a rented computer is followed while ComfyUI still lists it, not to the local time limit (REQ-FN-169).
/// Renewed on 1 Jan 2027: the files of one run are all stored, under the number of the call, before the first of them is listed (REQ-NFR-007), so a run whose
/// rows could not be written is finished from its files and not started again. What is sent to ComfyUI and what is read back did not change.
/// Renewed again on 1 Jan 2027: before a job with words from a chat is sent, the rule is asked for the very address it goes to (REQ-UI-221).
/// </summary>
public class ComfyUnchangedTests
{
    private static readonly (string Path, string Sha256)[] Baseline =
    {
        ("tests/unit/TrStudio.Tests.Unit/Comfy/ComfyDependencyScannerTests.cs", "71b3a07f210e7d46070738988eb84e9896e4eed688365a32c06d811006d81142"),
        ("tests/unit/TrStudio.Tests.Unit/Comfy/ComfyParamMapperTests.cs", "dd99a2568496f06deb9a20e43c8335e8b78dcc2136800b1df5fa066c03603080"),
        ("tests/unit/TrStudio.Tests.Unit/Comfy/ComfyPipelineServiceTests.cs", "f43ea049a585e1f77f527470d7a97cf1b5d97ba32e756f199862391f659cb92d"),
        ("tests/unit/TrStudio.Tests.Unit/Comfy/ComfyUiProviderTests.cs", "a35f88cc83cf2c692a0584c35c7fc8531a61f512461b24545c1b4fbf677776c5"),
        ("tests/unit/TrStudio.Tests.Unit/Comfy/ComfyWorkflowParserTests.cs", "50420d3166f0cc58cf496bbe77b188ad4176d70eeab90a8165734a8abf51976b"),
        ("src/TrStudio.Engine/Providers/ComfyUiProvider.cs", "29585636447281d4206fd4685b5ffc5fcd14a54ea76b1ecd3be857a693f404ff")
    };

    /// <summary>REQ-NFR-021: no ComfyUI test file and not the ComfyUI provider changed.</summary>
    [Fact(DisplayName = "REQ-NFR-021 ComfyUI test files and provider are unchanged")]
    public void ComfyUiFilesAreUnchanged()
    {
        foreach (var (vPath, vExpected) in Baseline)
        {
            var vActual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(RepoPaths.Root, vPath)))).ToLowerInvariant();
            Assert.True(vActual == vExpected, $"{vPath} changed");
        }

        Assert.Equal(5, Directory.GetFiles(Path.Combine(RepoPaths.Root, "tests", "unit", "TrStudio.Tests.Unit", "Comfy"), "*.cs").Length);
    }
}
