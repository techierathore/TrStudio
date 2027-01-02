using System.Text.Json;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>Where a tool works: this user, this chat, and its project or the account.</summary>
internal sealed record ChatPlace(string UserId, Guid SessionId, Guid? ProjectId)
{
    /// <summary>The place in words.</summary>
    public string Line => ProjectId is null ? "outside projects" : "in this project";
}

/// <summary>What a tool gave back.</summary>
/// <param name="ForModel">The text for the model.</param>
/// <param name="Sources">Where it came from, for the user.</param>
internal sealed record ChatToolResult(string ForModel, IReadOnlyList<string> Sources);

/// <summary>One tool. Its scope is a sentence the user reads before saying yes.</summary>
internal interface IChatTool
{
    ChatToolInfo Info { get; }

    string SchemaJson { get; }

    /// <summary>Whether it can work now.</summary>
    bool IsThere { get; }

    /// <summary>In plain words, what this call would read or change.</summary>
    string Scope(JsonElement aArguments, ChatPlace aPlace);

    /// <summary>What it would touch that it never may; null when nothing.</summary>
    Task<StudioError?> CheckAsync(JsonElement aArguments, CancellationToken aStop);

    Task<ChatToolResult> RunAsync(JsonElement aArguments, ChatPlace aPlace, CancellationToken aStop);
}

/// <summary>The tools of Chat. All of them work on this Mac.</summary>
internal sealed class ChatTools
{
    public ChatTools(ChatStore aStore, IAssetRepository? aAssets = null, IChatDesktop? aDesktop = null) =>
        All = [new SearchLibrary(aAssets), new SearchChats(aStore), new Remember(aStore), new ReadField(aDesktop), new WriteField(aDesktop)];

    public IReadOnlyList<IChatTool> All { get; }

    public IChatTool? Find(string aName) => All.FirstOrDefault(aTool => aTool.IsThere && aTool.Info.Name == aName);

    private static string Word(JsonElement aArguments, string aName) =>
        aArguments.ValueKind == JsonValueKind.Object && aArguments.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.String ? vValue.GetString() ?? string.Empty : string.Empty;

    private static string Schema(params (string Name, string Line)[] aFields) => JsonSerializer.Serialize(new
    {
        type = "object",
        properties = aFields.ToDictionary(aField => aField.Name, aField => new { type = "string", description = aField.Line }),
        required = aFields.Select(aField => aField.Name),
        additionalProperties = false,
    });

    private sealed class SearchLibrary(IAssetRepository? aAssets) : IChatTool
    {
        public ChatToolInfo Info { get; } = new("search-library", "Looks through your pictures and clips by their words. It reads names and prompts, not the files.", true, false, "Search my library");

        public string SchemaJson { get; } = Schema(("words", "Words to look for"));

        public bool IsThere => aAssets is not null;

        public string Scope(JsonElement aArguments, ChatPlace aPlace) => $"Read the names of your pictures and clips {aPlace.Line} that match \"{ChatToolRules.Show(Word(aArguments, "words"))}\"";

        public Task<StudioError?> CheckAsync(JsonElement aArguments, CancellationToken aStop) => Task.FromResult<StudioError?>(null);

        public async Task<ChatToolResult> RunAsync(JsonElement aArguments, ChatPlace aPlace, CancellationToken aStop)
        {
            var vFound = await aAssets!.ListAsync(new AssetFilterRequest { Search = Word(aArguments, "words"), ProjectId = aPlace.ProjectId, PageSize = 50 }, aPlace.UserId, aStop).ConfigureAwait(false);
            // The library's filter with no project means every project, so the place is checked here again.
            var vItems = vFound.Items.Where(aItem => aItem.ProjectId == aPlace.ProjectId && aItem.UserId == aPlace.UserId).Take(10).ToArray();
            return new ChatToolResult(
                vItems.Length == 0 ? "Nothing was found." : string.Join("\n", vItems.Select(aItem => $"- {aItem.Kind} {aItem.AssetId:N}, made {aItem.CreatedUtc:yyyy-MM-dd}, {ChatToolRules.Show(aItem.ParamsJson, 300)}")),
                vItems.Select(aItem => $"{aItem.Kind} of {aItem.CreatedUtc:yyyy-MM-dd} ({aItem.AssetId:N})").ToArray());
        }
    }

    private sealed class SearchChats(ChatStore aStore) : IChatTool
    {
        public ChatToolInfo Info { get; } = new("search-chats", "Looks through your other chats in the same place.", true, false, "Search my other chats");

        public string SchemaJson { get; } = Schema(("words", "Words to look for"));

        public bool IsThere => true;

        public string Scope(JsonElement aArguments, ChatPlace aPlace) => $"Read your other chats {aPlace.Line} that contain \"{ChatToolRules.Show(Word(aArguments, "words"))}\"";

        public Task<StudioError?> CheckAsync(JsonElement aArguments, CancellationToken aStop) => Task.FromResult<StudioError?>(null);

        public async Task<ChatToolResult> RunAsync(JsonElement aArguments, ChatPlace aPlace, CancellationToken aStop)
        {
            var vWords = Word(aArguments, "words").Trim();
            var vFound = vWords.Length == 0 ? [] : await aStore.SearchAsync(vWords, aPlace, aStop).ConfigureAwait(false);
            return new ChatToolResult(
                vFound.Count == 0 ? "Nothing was found." : string.Join("\n", vFound.Select(aHit => $"- chat \"{ChatToolRules.Show(aHit.Title)}\", {aHit.Role}: {ChatToolRules.Show(aHit.Text, 400)}")),
                vFound.Select(aHit => $"chat \"{ChatToolRules.Show(aHit.Title)}\" of {aHit.CreatedUtc:yyyy-MM-dd}").Distinct().ToArray());
        }
    }

    private sealed class Remember(ChatStore aStore) : IChatTool
    {
        public ChatToolInfo Info { get; } = new("remember", "Adds a line to what is remembered in this place. You can forget it again.", false, false, "Remember a line");

        public string SchemaJson { get; } = Schema(("text", "One short line to remember"));

        public bool IsThere => true;

        public string Scope(JsonElement aArguments, ChatPlace aPlace) => $"Remember {aPlace.Line}: \"{ChatToolRules.Show(Word(aArguments, "text"), 500)}\"";

        public Task<StudioError?> CheckAsync(JsonElement aArguments, CancellationToken aStop) =>
            Task.FromResult(Word(aArguments, "text").Trim().Length is 0 or > 500 ? new StudioError(StudioErrorCode.InvalidRequest, "The line to remember is empty or too long.") : null);

        public async Task<ChatToolResult> RunAsync(JsonElement aArguments, ChatPlace aPlace, CancellationToken aStop)
        {
            await aStore.AddMemoryAsync(new ChatMemory { MemoryId = Guid.NewGuid(), ProjectId = aPlace.ProjectId, Text = ChatToolRules.Show(Word(aArguments, "text"), 500), CreatedUtc = DateTime.UtcNow }, aPlace.UserId, aStop).ConfigureAwait(false);
            return new ChatToolResult("It is remembered.", ["memory " + aPlace.Line]);
        }
    }

    private abstract class DesktopTool(IChatDesktop? aDesktop) : IChatTool
    {
        protected IChatDesktop Desktop => aDesktop!;

        public abstract ChatToolInfo Info { get; }

        public abstract string SchemaJson { get; }

        public bool IsThere => aDesktop is not null;

        public abstract string Scope(JsonElement aArguments, ChatPlace aPlace);

        public virtual async Task<StudioError?> CheckAsync(JsonElement aArguments, CancellationToken aStop)
        {
            var (vProgram, vField) = (Word(aArguments, "program"), Word(aArguments, "field"));
            if ((ChatToolRules.CheckProgram(vProgram) ?? ChatToolRules.CheckField(vField)) is { } vRefusal)
            {
                return vRefusal;
            }

            return await Desktop.IsSecureFieldAsync(vProgram, vField, aStop).ConfigureAwait(false)
                ? new StudioError(StudioErrorCode.PermissionDenied, "That field hides what is typed. Tools never read it or write it.") : null;
        }

        public abstract Task<ChatToolResult> RunAsync(JsonElement aArguments, ChatPlace aPlace, CancellationToken aStop);

        protected static string Field(JsonElement aArguments) => $"\"{ChatToolRules.Show(Word(aArguments, "field"))}\" in {ChatToolRules.Show(Word(aArguments, "program"))}";
    }

    private sealed class ReadField(IChatDesktop? aDesktop) : DesktopTool(aDesktop)
    {
        public override ChatToolInfo Info { get; } = new("read-field", "Reads the text of one field in another program.", true, true, "Read a field in another program");

        public override string SchemaJson { get; } = Schema(("program", "The program's name"), ("field", "The field's name"));

        public override string Scope(JsonElement aArguments, ChatPlace aPlace) => $"Read the field {Field(aArguments)}";

        public override async Task<ChatToolResult> RunAsync(JsonElement aArguments, ChatPlace aPlace, CancellationToken aStop)
        {
            var vText = await Desktop.ReadFieldAsync(Word(aArguments, "program"), Word(aArguments, "field"), aStop).ConfigureAwait(false);
            return new ChatToolResult(vText.Length > 8000 ? vText[..8000] : vText, ["the field " + Field(aArguments)]);
        }
    }

    private sealed class WriteField(IChatDesktop? aDesktop) : DesktopTool(aDesktop)
    {
        private const int Longest = 500;

        public override ChatToolInfo Info { get; } = new("write-field", "Writes text into one field in another program.", false, true, "Write in a field of another program");

        public override string SchemaJson { get; } = Schema(("program", "The program's name"), ("field", "The field's name"), ("text", "The text"));

        public override string Scope(JsonElement aArguments, ChatPlace aPlace) => $"Write \"{Shown(aArguments)}\" into the field {Field(aArguments)}";

        public override async Task<StudioError?> CheckAsync(JsonElement aArguments, CancellationToken aStop) => Word(aArguments, "text").Trim().Length is 0 or > Longest
            ? new StudioError(StudioErrorCode.InvalidRequest, "The text to write is empty, or too long to show you whole.") : await base.CheckAsync(aArguments, aStop).ConfigureAwait(false);

        public override async Task<ChatToolResult> RunAsync(JsonElement aArguments, ChatPlace aPlace, CancellationToken aStop)
        {
            await Desktop.WriteFieldAsync(Word(aArguments, "program"), Word(aArguments, "field"), Shown(aArguments), aStop).ConfigureAwait(false);
            return new ChatToolResult("It is written.", ["the field " + Field(aArguments)]);
        }

        /// <summary>The yes is for the line the user sees, so exactly that line is written.</summary>
        private static string Shown(JsonElement aArguments) => ChatToolRules.Show(Word(aArguments, "text"), Longest);
    }
}
