namespace TrStudio.Models;

/// <summary>
/// The local studio's routes below the bases in <see cref="ApiRoutes"/> (BRD-374). Events routes take <c>?after={number}</c> and answer at
/// once with a StudioEventPage. A failure answers with a StudioError as JSON.
/// </summary>
public static class StudioRoutes
{
    /// <summary>Models, GET <c>?kind=</c>: StudioModelCatalogue.</summary>
    public const string ModelCatalogue = "";

    /// <summary>Models, GET: StudioModelVersion.</summary>
    public const string ModelVersion = "versions/{aVersionId}";

    /// <summary>Models, POST StudioModelInspectRequest: StudioModelInspection.</summary>
    public const string ModelInspect = "inspect";

    /// <summary>Models, POST: StudioModelTransfer.</summary>
    public const string ModelGet = "versions/{aVersionId}/get";

    /// <summary>Models, GET: a list of StudioModelTransfer.</summary>
    public const string ModelTransfers = "transfers";

    /// <summary>Models, POST: StudioModelTransfer.</summary>
    public const string ModelTransferResume = "transfers/{aTransferId}/resume";

    /// <summary>Models, POST: StudioModelTransfer.</summary>
    public const string ModelTransferCancel = "transfers/{aTransferId}/cancel";

    /// <summary>Models, POST: StudioModelRemovalPreview.</summary>
    public const string ModelRemovalPreview = "versions/{aVersionId}/removal-preview";

    /// <summary>Models, POST: StudioModelRemoval.</summary>
    public const string ModelRemovalConfirm = "removal-previews/{aPreviewId}/confirm";

    /// <summary>Models, POST: StudioModelVersion.</summary>
    public const string ModelRemovalUndo = "removals/{aRemovalId}/undo";

    /// <summary>Models, GET: a list of HeavyModelQueueEntry.</summary>
    public const string ModelQueue = "queue";

    /// <summary>Generations, POST StudioGenerationRequest: StudioGenerationCheck.</summary>
    public const string GenerationCheck = "check";

    /// <summary>Generations, POST StudioGenerationRequest: StudioGenerationJob.</summary>
    public const string GenerationStart = "";

    /// <summary>Generations, GET: StudioGenerationJob.</summary>
    public const string GenerationJob = "{aJobId}";

    /// <summary>Generations, GET: a page of StudioGenerationEvent.</summary>
    public const string GenerationEvents = "{aJobId}/events";

    /// <summary>Generations, POST: StudioGenerationJob.</summary>
    public const string GenerationCancel = "{aJobId}/cancel";

    /// <summary>Voice, GET: StudioVoiceStatus.</summary>
    public const string VoiceStatus = "status";

    /// <summary>Voice, POST: StudioVoiceStatus.</summary>
    public const string VoiceStart = "start";

    /// <summary>Voice, POST: StudioVoiceStatus.</summary>
    public const string VoiceStop = "stop";

    /// <summary>Voice, POST StudioListenRequest: StudioStreamStarted.</summary>
    public const string VoiceListen = "listen";

    /// <summary>Voice, POST StudioListenAudio: 204.</summary>
    public const string VoiceListenAudio = "listen/{aStreamId}/audio";

    /// <summary>Voice, GET: a page of StudioListenEvent.</summary>
    public const string VoiceListenEvents = "listen/{aStreamId}/events";

    /// <summary>Voice, POST StudioSpeakRequest: StudioStreamStarted.</summary>
    public const string VoiceSpeak = "speak";

    /// <summary>Voice, GET: a page of StudioSpeakEvent.</summary>
    public const string VoiceSpeakEvents = "speak/{aStreamId}/events";

    /// <summary>Voice, POST: true when something was interrupted.</summary>
    public const string VoiceInterrupt = "sessions/{aSessionId}/interrupt";

    /// <summary>Chat, GET: a list of StudioChatModel.</summary>
    public const string ChatModels = "models";

    /// <summary>Chat, GET <c>?projectId=</c>: a list of StudioChatSession; POST StudioChatSessionRequest: StudioChatSession.</summary>
    public const string ChatSessions = "sessions";

    /// <summary>Chat, GET: StudioChatSession; DELETE: 204.</summary>
    public const string ChatSession = "sessions/{aSessionId}";

    /// <summary>Chat, PUT StudioChatModelChoice: StudioChatSession.</summary>
    public const string ChatSessionModel = "sessions/{aSessionId}/model";

    /// <summary>Chat, PUT PromptChatSessionRenameRequest: StudioChatSession.</summary>
    public const string ChatSessionTitle = "sessions/{aSessionId}/title";

    /// <summary>Chat, POST StudioChatSendRequest: StudioStreamStarted.</summary>
    public const string ChatMessages = "sessions/{aSessionId}/messages";

    /// <summary>Chat, GET: a page of StudioChatEvent.</summary>
    public const string ChatEvents = "sessions/{aSessionId}/answers/{aStreamId}/events";

    /// <summary>Chat, POST: true when an answer was stopped.</summary>
    public const string ChatStop = "sessions/{aSessionId}/stop";

    /// <summary>Chat, POST StudioToolAnswer: 204.</summary>
    public const string ChatToolAnswer = "sessions/{aSessionId}/tools/{aCallId}";
}
