using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>Writes one chat as a file (BRD-391).</summary>
internal static class ChatExporter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static ChatExport Write(StoredChat aChat, IReadOnlyList<StoredMessage> aMessages, ChatExportKind aKind)
    {
        var vTitle = aChat.Session.Title.Length > 0 ? aChat.Session.Title : "Chat";
        return aKind == ChatExportKind.Json
            ? new ChatExport(FileName(vTitle, "json"), "application/json", JsonSerializer.SerializeToUtf8Bytes(new
            {
                program = "TrStudio", version = 1, title = vTitle, createdUtc = aChat.CreatedUtc, origin = aChat.Origin, instructions = aChat.Session.Instructions,
                messages = aMessages.Select(aOne => new
                {
                    role = aOne.Message.Role, speaker = aOne.SpeakerName, text = aOne.Message.Text, model = aOne.Message.Model, isWhole = aOne.Message.IsWhole, pictures = aOne.Message.PictureAssetIds.Count, createdUtc = aOne.Message.CreatedUtc,
                }),
            }, Json))
            : new ChatExport(FileName(vTitle, "md"), "text/markdown", Encoding.UTF8.GetBytes(Markdown(vTitle, aMessages)));
    }

    /// <summary>Saves the file in the library's own folder for exported chats. A file that is there already is kept, and the new one gets a number.</summary>
    public static async Task<ChatExport> SaveAsync(ChatExport aFile, string aLibrary, CancellationToken aStop)
    {
        var vFolder = Directory.CreateDirectory(Path.Combine(aLibrary, "chat-exports")).FullName;
        var (vName, vEnd) = (Path.GetFileNameWithoutExtension(aFile.FileName), Path.GetExtension(aFile.FileName));
        for (var vNumber = 1; ; vNumber++)
        {
            var vPath = Path.Combine(vFolder, vNumber == 1 ? aFile.FileName : $"{vName}-{vNumber}{vEnd}");
            if (File.Exists(vPath))
            {
                continue;
            }

            await using var vOut = new FileStream(vPath, FileMode.CreateNew, FileAccess.Write);
            await vOut.WriteAsync(aFile.Content, aStop).ConfigureAwait(false);
            return aFile with { SavedAt = vPath };
        }
    }

    private static string Markdown(string aTitle, IReadOnlyList<StoredMessage> aMessages)
    {
        var vText = new StringBuilder($"# {ChatToolRules.Typed(aTitle)}\n");
        foreach (var vOne in aMessages)
        {
            var vWho = vOne.Message.Role switch { "user" => "You", "tool" => "Tool", _ => vOne.SpeakerName ?? vOne.Message.Model?.ModelId ?? "Answer" };
            vText.Append($"\n## {vWho}, {vOne.Message.CreatedUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC{(vOne.Message.IsWhole ? string.Empty : ", not whole")}\n\n{vOne.Message.Text}\n");
            if (vOne.Message.PictureAssetIds.Count > 0)
            {
                vText.Append($"\n({vOne.Message.PictureAssetIds.Count} picture(s), kept in the library)\n");
            }
        }

        return vText.ToString();
    }

    private static string FileName(string aTitle, string aEnd)
    {
        var vName = string.Join("-", new string(aTitle.Select(aSign => char.IsLetterOrDigit(aSign) || char.GetUnicodeCategory(aSign) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark ? aSign : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(8));
        return $"{(vName.Length == 0 ? "chat" : vName.Length > 60 ? vName[..60] : vName)}.{aEnd}";
    }
}
