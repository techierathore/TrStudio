using System.Net;
using TrStudio.Models;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>REQ-FN-196: TechieRag's own fetch, which may write over a file of another size, is asked for by nothing in the app.</summary>
public sealed class OlderGetTests
{
    [Fact(DisplayName = "REQ-FN-196 models are fetched only by Model Library's Get: the older Get is not in the app and its address answers nothing")]
    public async Task TheOlderGetIsGone()
    {
        var vFiles = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(static aPath => aPath.EndsWith(".cs", StringComparison.Ordinal) || aPath.EndsWith(".razor", StringComparison.Ordinal))
            .Where(static aPath => !aPath.Contains("/obj/", StringComparison.Ordinal) && !aPath.Contains("/bin/", StringComparison.Ordinal)).ToArray();
        Assert.True(vFiles.Length > 500, $"{vFiles.Length} files were read");
        Assert.Contains(vFiles, static aPath => aPath.EndsWith("TechieRagEndpoints.cs", StringComparison.Ordinal));
        Assert.Empty(vFiles.Where(static aPath => File.ReadAllText(aPath) is var vText && (vText.Contains("EnsureModelAsync", StringComparison.Ordinal) || vText.Contains("StartFetch", StringComparison.Ordinal))).Select(Path.GetFileName));

        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner));
        Assert.Equal(HttpStatusCode.NotFound, (await vClient.PostAsync($"{ApiRoutes.TechieRag}/models/picture/get", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vClient.PostAsync($"{ApiRoutes.TechieRag}/models/picture/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await vClient.GetAsync($"{ApiRoutes.TechieRag}/models")).StatusCode);
    }
}
