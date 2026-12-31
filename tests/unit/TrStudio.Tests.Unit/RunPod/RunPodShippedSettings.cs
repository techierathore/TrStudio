using System.Text.Json;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.RunPod;

/// <summary>The RunPod options as the installed app builds them: from the committed settings file embedded in it.</summary>
internal static class RunPodShippedSettings
{
    /// <summary>The options read from the <c>RunPod</c> section of <c>src/TrStudio/appsettings.template.json</c>.</summary>
    public static RunPodOptions Options()
    {
        var vPath = Path.Combine(RepoPaths.Root, "src", "TrStudio", "appsettings.template.json");
        using var vDocument = JsonDocument.Parse(File.ReadAllText(vPath));
        var vSettings = vDocument.RootElement.GetProperty("RunPod").EnumerateObject()
            .ToDictionary(aProperty => "RunPod:" + aProperty.Name, aProperty => aProperty.Value.GetString());
        return RunPodOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(vSettings).Build());
    }
}
