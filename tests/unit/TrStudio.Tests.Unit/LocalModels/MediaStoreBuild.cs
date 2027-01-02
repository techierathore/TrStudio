using TrStudio.Engine.Domain.ModelSources;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>Which list of versions this build has: TechieRag's own (a build with -p:TechieRagModelStore=true) or the app's shorter one.</summary>
internal static class MediaStoreBuild
{
    /// <summary>Whether TechieRag's own store is built in.</summary>
    public static bool HasStore { get; } = typeof(LocalModelLibrary).Assembly.GetType("TrStudio.Engine.Domain.Media.TechieRag.TechieRagModelStore") is not null;

    /// <summary>TechieRag's own store on a folder; null in a build without it.</summary>
    public static ILocalModelStore? Create(string aModelRoot) => typeof(LocalModelLibrary).Assembly.GetType("TrStudio.Engine.Domain.Media.TechieRag.TechieRagModelStore") is { } vStore
        ? (ILocalModelStore)Activator.CreateInstance(vStore, aModelRoot, "https://huggingface.co", null)! : null;

    /// <summary>The engine that makes an SD-Turbo picture.</summary>
    public static string PictureEngine => HasStore ? "techierag-media-sd" : "techierag-sd";

    /// <summary>The MiniMax H3 versions in the list: with the store seven that can run and four GGUF ones that are only listed.</summary>
    public static int H3Versions => HasStore ? 11 : 2;
}
