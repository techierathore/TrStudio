using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>Tells the Models page which versions Chat's own engine opens. Without it every text model reads "Nothing in this app can run it yet" and is never Verified (REQ-UI-215, REQ-UI-216).</summary>
/// <param name="aEngine">The engine; without it nothing is claimed.</param>
internal sealed class ChatTextClaim(ILocalTextEngine? aEngine = null) : ILocalModelClaim
{
    private static readonly StudioModelTask[] ChatTasks = [new StudioModelTask { Task = GenerationTaskType.TextChat, TakesPrompt = true }];

    /// <inheritdoc/>
    public string Engine => LocalTextModels.Engine;

    /// <inheritdoc/>
    public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) => aEngine is not null && LocalModelAnswerer.CanOpen(aVersion) ? ChatTasks : [];
}
