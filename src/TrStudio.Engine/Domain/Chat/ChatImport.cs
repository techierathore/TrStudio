using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>One chat read from a file.</summary>
internal sealed record ImportedChat(string Title, DateTime CreatedUtc, IReadOnlyList<ImportedMessage> Messages);

/// <summary>One message read from a file; the role is user or assistant.</summary>
internal sealed record ImportedMessage(string Role, string Text, DateTime CreatedUtc);

/// <summary>What was read.</summary>
internal sealed record ImportedFile(string Origin, IReadOnlyList<ImportedChat> Chats, int LeftOut, int Attachments);

/// <summary>
/// Reads the exports of ChatGPT, Claude and Gemini, and TrStudio's own (BRD-391). It only reads text: nothing is unpacked to disk, no address in it
/// is opened, no attachment is fetched, and system messages, tool calls and hidden thinking are left out and counted.
/// </summary>
internal static partial class ChatImport
{
    private const int LongestText = 200_000;
    private const int MostChats = 5_000;
    private const long MostBytes = 256L * 1024 * 1024;
    private static readonly JsonDocumentOptions Reading = new() { MaxDepth = 128 };

    public static ImportedFile Read(string aFileName, byte[] aContent)
    {
        if (aContent.Length == 0)
        {
            throw ChatFailure.Invalid("The file is empty.");
        }

        try
        {
            var vParts = aContent is [0x50, 0x4B, ..] ? Unzip(aContent) : [aContent];
            var vReads = vParts.Select(ReadJson).ToArray();
            if (vReads.Length == 0 || vReads.Any(aRead => aRead.Origin != vReads[0].Origin))
            {
                throw Unknown();
            }

            var vChats = vReads.SelectMany(aRead => aRead.Chats).Where(aChat => aChat.Messages.Count > 0).ToArray();
            if (vChats.Length == 0)
            {
                throw ChatFailure.Invalid("There is no chat in this file.");
            }

            if (vChats.Length > MostChats)
            {
                throw ChatFailure.Invalid($"The file holds {vChats.Length} chats. At most {MostChats} can be opened at once.");
            }

            return new ImportedFile(vReads[0].Origin, vChats, vReads.Sum(aRead => aRead.LeftOut), vReads.Sum(aRead => aRead.Attachments));
        }
        catch (Exception vException) when (vException is JsonException or InvalidDataException or InvalidOperationException or ArgumentException or FormatException or RegexMatchTimeoutException)
        {
            throw ChatFailure.Of(StudioErrorCode.InvalidRequest, $"{ChatToolRules.Show(aFileName)} could not be read. Choose the export file as you got it: the zip, or the JSON file in it.", false, vException.Message, vException);
        }
    }

    private static IReadOnlyList<byte[]> Unzip(byte[] aContent)
    {
        using var vZip = new ZipArchive(new MemoryStream(aContent, false), ZipArchiveMode.Read);
        var vFound = new List<byte[]>();
        var vLeft = MostBytes;
        foreach (var vEntry in vZip.Entries.Where(aEntry => ChatFileName().IsMatch(aEntry.Name)).OrderBy(aEntry => aEntry.FullName, StringComparer.Ordinal))
        {
            using var vIn = vEntry.Open();
            using var vOut = new MemoryStream();
            var vPiece = new byte[81920];
            for (int vRead; (vRead = vIn.Read(vPiece)) > 0;)
            {
                // The size a zip states can be a lie, so what really comes out is counted.
                vLeft -= vRead;
                if (vLeft < 0)
                {
                    throw ChatFailure.Invalid("The file is too large to open.");
                }

                vOut.Write(vPiece, 0, vRead);
            }

            vFound.Add(vOut.ToArray());
        }

        return vFound;
    }

    private static ImportedFile ReadJson(byte[] aContent)
    {
        using var vDocument = JsonDocument.Parse(aContent is [0xEF, 0xBB, 0xBF, ..] ? aContent.AsMemory(3) : aContent, Reading);
        var vRoot = vDocument.RootElement;
        if (vRoot.ValueKind == JsonValueKind.Object && Text(vRoot, "program") == "TrStudio")
        {
            return ReadOwn(vRoot);
        }

        var vItems = vRoot.ValueKind == JsonValueKind.Array ? vRoot.EnumerateArray().Where(aItem => aItem.ValueKind == JsonValueKind.Object).ToArray() : [vRoot];
        if (vItems.Any(aItem => Has(aItem, "mapping", JsonValueKind.Object)))
        {
            return ReadChatGpt(vItems);
        }

        if (vItems.Any(aItem => Has(aItem, "chat_messages", JsonValueKind.Array)))
        {
            return ReadClaude(vItems);
        }

        return vItems.Any(aItem => Text(aItem, "header").Contains("Gemini", StringComparison.OrdinalIgnoreCase) || Text(aItem, "header").Contains("Bard", StringComparison.OrdinalIgnoreCase)) ? ReadGemini(vItems) : throw Unknown();
    }

    private static ImportedFile ReadChatGpt(IReadOnlyList<JsonElement> aItems)
    {
        var (vChats, vLeftOut, vAttachments) = (new List<ImportedChat>(), 0, 0);
        foreach (var vItem in aItems.Where(aItem => Has(aItem, "mapping", JsonValueKind.Object)))
        {
            var vCreated = Unix(vItem, "create_time") ?? DateTime.UtcNow;
            var vNodes = vItem.GetProperty("mapping").EnumerateObject().ToDictionary(aNode => aNode.Name, aNode => aNode.Value);
            var vMessages = new List<ImportedMessage>();

            // The tree holds every edited branch; the one the user last saw ends at current_node. A node is visited once, so a loop ends.
            var vSeen = new HashSet<string>();
            for (var vAt = Text(vItem, "current_node"); vNodes.TryGetValue(vAt, out var vNode) && vSeen.Add(vAt); vAt = Text(vNode, "parent"))
            {
                if (!Has(vNode, "message", JsonValueKind.Object))
                {
                    continue;
                }

                var vMessage = vNode.GetProperty("message");
                var vRole = Has(vMessage, "author", JsonValueKind.Object) ? Text(vMessage.GetProperty("author"), "role") : string.Empty;
                var vContent = Has(vMessage, "content", JsonValueKind.Object) ? vMessage.GetProperty("content") : default;
                var vIsHidden = Has(vMessage, "metadata", JsonValueKind.Object) && Has(vMessage.GetProperty("metadata"), "is_visually_hidden_from_conversation", JsonValueKind.True);
                var vIsWords = vContent.ValueKind == JsonValueKind.Object && Text(vContent, "content_type") is "text" or "multimodal_text" && Has(vContent, "parts", JsonValueKind.Array);
                var vParts = vIsWords ? vContent.GetProperty("parts").EnumerateArray().ToArray() : [];
                vAttachments += vParts.Count(aPart => aPart.ValueKind == JsonValueKind.Object);
                var vText = Clean(string.Join("\n", vParts.Where(aPart => aPart.ValueKind == JsonValueKind.String).Select(aPart => aPart.GetString())));
                if (vRole is not ("user" or "assistant") || vIsHidden || vText.Length == 0)
                {
                    vLeftOut++;
                    continue;
                }

                vMessages.Add(new ImportedMessage(vRole, vText, Unix(vMessage, "create_time") ?? vCreated));
            }

            vMessages.Reverse();
            vChats.Add(new ImportedChat(Text(vItem, "title"), vCreated, vMessages));
        }

        return new ImportedFile("ChatGPT", vChats, vLeftOut, vAttachments);
    }

    private static ImportedFile ReadClaude(IReadOnlyList<JsonElement> aItems)
    {
        var (vChats, vLeftOut, vAttachments) = (new List<ImportedChat>(), 0, 0);
        foreach (var vItem in aItems.Where(aItem => Has(aItem, "chat_messages", JsonValueKind.Array)))
        {
            var vCreated = Time(vItem, "created_at") ?? DateTime.UtcNow;
            var vMessages = new List<ImportedMessage>();
            foreach (var vMessage in vItem.GetProperty("chat_messages").EnumerateArray().Where(aOne => aOne.ValueKind == JsonValueKind.Object))
            {
                vAttachments += Count(vMessage, "attachments") + Count(vMessage, "files");

                // The content list names each part; only its words are taken, not the tools or the thinking beside them.
                var vText = Has(vMessage, "content", JsonValueKind.Array) && vMessage.GetProperty("content").GetArrayLength() > 0
                    ? string.Join("\n", vMessage.GetProperty("content").EnumerateArray().Where(aPart => aPart.ValueKind == JsonValueKind.Object && Text(aPart, "type") == "text").Select(aPart => Text(aPart, "text")))
                    : Text(vMessage, "text");
                vText = Clean(vText);
                var vRole = Text(vMessage, "sender") switch { "human" => "user", "assistant" => "assistant", _ => string.Empty };
                if (vRole.Length == 0 || vText.Length == 0)
                {
                    vLeftOut++;
                    continue;
                }

                vMessages.Add(new ImportedMessage(vRole, vText, Time(vMessage, "created_at") ?? vCreated));
            }

            vChats.Add(new ImportedChat(Text(vItem, "name"), vCreated, vMessages));
        }

        return new ImportedFile("Claude", vChats, vLeftOut, vAttachments);
    }

    /// <summary>Google's file is a list of single questions with no chat number, newest first. The questions of one day become one chat.</summary>
    private static ImportedFile ReadGemini(IReadOnlyList<JsonElement> aItems)
    {
        var (vMessages, vLeftOut, vAttachments) = (new List<ImportedMessage>(), 0, 0);
        foreach (var vItem in aItems.Select(aItem => (Item: aItem, At: Time(aItem, "time") ?? DateTime.UnixEpoch)).OrderBy(aPair => aPair.At))
        {
            var vTitle = Text(vItem.Item, "title");
            var vAsked = Clean(Prompted().Replace(vTitle, string.Empty, 1));
            vAttachments += Count(vItem.Item, "attachedFiles") + (Text(vItem.Item, "imageFile").Length > 0 ? 1 : 0);
            if (!Prompted().IsMatch(vTitle) || vAsked.Length == 0)
            {
                vLeftOut++;
                continue;
            }

            vMessages.Add(new ImportedMessage("user", vAsked, vItem.At));
            var vAnswer = Has(vItem.Item, "safeHtmlItem", JsonValueKind.Array)
                ? Clean(Plain(string.Join("\n", vItem.Item.GetProperty("safeHtmlItem").EnumerateArray().Where(aPart => aPart.ValueKind == JsonValueKind.Object).Select(aPart => Text(aPart, "html"))))) : string.Empty;
            if (vAnswer.Length > 0)
            {
                vMessages.Add(new ImportedMessage("assistant", vAnswer, vItem.At));
            }
        }

        var vChats = vMessages.GroupBy(aMessage => aMessage.CreatedUtc.Date)
            .Select(aDay => new ImportedChat($"Gemini, {aDay.Key.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}", aDay.First().CreatedUtc, aDay.ToArray())).ToArray();
        return new ImportedFile("Gemini", vChats, vLeftOut, vAttachments);
    }

    private static ImportedFile ReadOwn(JsonElement aRoot)
    {
        var vCreated = Time(aRoot, "createdUtc") ?? DateTime.UtcNow;
        var vMessages = Has(aRoot, "messages", JsonValueKind.Array)
            ? aRoot.GetProperty("messages").EnumerateArray().Where(aOne => aOne.ValueKind == JsonValueKind.Object).Select(aOne => new ImportedMessage(Text(aOne, "role"), Clean(Text(aOne, "text")), Time(aOne, "createdUtc") ?? vCreated)).ToArray() : [];
        var vTaken = vMessages.Where(aOne => aOne.Role is "user" or "assistant" && aOne.Text.Length > 0).ToArray();
        return new ImportedFile("TrStudio", [new ImportedChat(Text(aRoot, "title"), vCreated, vTaken)], vMessages.Length - vTaken.Length, 0);
    }

    /// <summary>HTML as plain text. The screens show it as text too, so nothing in it can run.</summary>
    private static string Plain(string aHtml)
    {
        var vText = HiddenHtml().Replace(aHtml, string.Empty);
        vText = LineHtml().Replace(vText, "\n");
        return WebUtility.HtmlDecode(AnyTag().Replace(vText, string.Empty));
    }

    private static string Clean(string aText)
    {
        var vText = new StringBuilder(Math.Min(aText.Length, LongestText));
        foreach (var vSign in aText.AsSpan(0, Math.Min(aText.Length, LongestText)))
        {
            if (!char.IsControl(vSign) || vSign is '\n' or '\t')
            {
                vText.Append(vSign);
            }
        }

        return vText.ToString().Trim();
    }

    private static bool Has(JsonElement aItem, string aName, JsonValueKind aKind) => aItem.ValueKind == JsonValueKind.Object && aItem.TryGetProperty(aName, out var vValue) && vValue.ValueKind == aKind;

    private static string Text(JsonElement aItem, string aName) => Has(aItem, aName, JsonValueKind.String) ? aItem.GetProperty(aName).GetString() ?? string.Empty : string.Empty;

    private static int Count(JsonElement aItem, string aName) => Has(aItem, aName, JsonValueKind.Array) ? aItem.GetProperty(aName).GetArrayLength() : 0;

    private static DateTime? Unix(JsonElement aItem, string aName) =>
        Has(aItem, aName, JsonValueKind.Number) && aItem.GetProperty(aName).TryGetDouble(out var vSeconds) && vSeconds is > 0 and < 32_503_680_000 ? DateTime.UnixEpoch.AddSeconds(vSeconds) : null;

    private static DateTime? Time(JsonElement aItem, string aName) =>
        DateTimeOffset.TryParse(Text(aItem, aName), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var vTime) ? vTime.UtcDateTime : null;

    private static StudioContractException Unknown() => ChatFailure.Invalid("This is not an export of ChatGPT, Claude, Gemini or TrStudio.");

    [GeneratedRegex(@"^(conversations[-_\d]*|My ?Activity)\.json$", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex ChatFileName();

    [GeneratedRegex(@"^(Prompted|Said|Asked)\s+", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Prompted();

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?(</\1\s*>|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline, 5000)]
    private static partial Regex HiddenHtml();

    [GeneratedRegex(@"<br\s*/?>|</(p|div|li|h[1-6]|tr|pre)\s*>", RegexOptions.IgnoreCase, 5000)]
    private static partial Regex LineHtml();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.None, 5000)]
    private static partial Regex AnyTag();
}
