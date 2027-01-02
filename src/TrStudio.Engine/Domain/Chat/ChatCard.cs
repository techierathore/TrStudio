using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// Reads a character card: a JSON file (version 1, 2 or 3), or a PNG that carries one (BRD-390). Taken are the name and the texts that say who the
/// character is. A card's own system prompt, its "after the chat" orders, its lore scripts and its extensions are not taken.
/// </summary>
internal static class ChatCard
{
    private const int LongestPart = 20_000;

    public static ChatPersona Read(ChatCardFile aFile)
    {
        try
        {
            using var vDocument = JsonDocument.Parse(aFile.Content is [0x89, 0x50, 0x4E, 0x47, ..] ? FromPng(aFile.Content) : aFile.Content, new JsonDocumentOptions { MaxDepth = 64 });
            var vRoot = vDocument.RootElement;
            var vCard = vRoot.ValueKind == JsonValueKind.Object && vRoot.TryGetProperty("data", out var vData) && vData.ValueKind == JsonValueKind.Object ? vData : vRoot;
            var vName = ChatToolRules.Show(Part(vCard, "name"), 79);
            if (vName.Length == 0)
            {
                throw ChatFailure.Invalid("This card names no character.");
            }

            var vText = new StringBuilder();
            foreach (var (vKey, vTitle) in new[] { ("description", "Who"), ("personality", "Nature"), ("scenario", "Situation"), ("first_mes", "How the character greets"), ("mes_example", "How the character talks") })
            {
                if (Part(vCard, vKey).Replace("{{char}}", vName, StringComparison.OrdinalIgnoreCase).Replace("{{user}}", "the user", StringComparison.OrdinalIgnoreCase).Trim() is { Length: > 0 } vPart)
                {
                    vText.Append(vTitle).Append(": ").AppendLine(vPart);
                }
            }

            if (vText.Length == 0)
            {
                throw ChatFailure.Invalid("This card does not describe its character.");
            }

            return new ChatPersona { Name = vName, Description = ChatToolRules.Show(Part(vCard, "description"), 160), Instructions = vText.ToString().Trim(), IsCard = true };
        }
        catch (Exception vException) when (vException is JsonException or InvalidDataException or FormatException or InvalidOperationException)
        {
            throw ChatFailure.Of(StudioErrorCode.InvalidRequest, $"{ChatToolRules.Show(aFile.FileName)} is not a character card.", false, vException.Message, vException);
        }
    }

    private static string Part(JsonElement aCard, string aName) =>
        aCard.ValueKind == JsonValueKind.Object && aCard.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.String ? (vValue.GetString() ?? string.Empty) is var vText && vText.Length > LongestPart ? vText[..LongestPart] : vText : string.Empty;

    /// <summary>The card stands as base64 text in a tEXt part of the picture named ccv3 or chara.</summary>
    private static byte[] FromPng(byte[] aPng)
    {
        byte[]? vFound = null;
        for (var vAt = 8; vAt + 12 <= aPng.Length;)
        {
            var vLength = BinaryPrimitives.ReadInt32BigEndian(aPng.AsSpan(vAt));
            if (vLength < 0 || vLength > aPng.Length - vAt - 12)
            {
                break;
            }

            if (Encoding.ASCII.GetString(aPng, vAt + 4, 4) == "tEXt")
            {
                var vPart = aPng.AsSpan(vAt + 8, vLength);
                var vEnd = vPart.IndexOf((byte)0);
                var vName = vEnd > 0 ? Encoding.Latin1.GetString(vPart[..vEnd]) : string.Empty;
                if (vName == "ccv3" || (vName == "chara" && vFound is null))
                {
                    vFound = Convert.FromBase64String(Encoding.Latin1.GetString(vPart[(vEnd + 1)..]));
                }
            }

            vAt += vLength + 12;
        }

        return vFound ?? throw new InvalidDataException("The picture carries no card.");
    }
}
