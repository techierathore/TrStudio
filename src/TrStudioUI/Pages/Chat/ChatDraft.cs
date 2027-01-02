namespace TrStudioUI.Pages.Chat;

/// <summary>
/// What is being written in one chat and is not sent yet. Each chat, and each place without an open chat, has its own. Work that ends later (an
/// upload, listening) holds on to the draft it began with, so it can never end up in another chat.
/// </summary>
internal sealed class ChatDraft
{
    /// <summary>The words in the text box.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The pictures that go with them.</summary>
    public List<Guid> Pictures { get; set; } = [];

    /// <summary>Whether the next messages may use tools.</summary>
    public bool UseTools { get; set; }

    /// <summary>The chosen effort.</summary>
    public string Effort { get; set; } = ChatPage.NoEffort;

    /// <summary>Whether anything is in it.</summary>
    public bool HasContent => Text.Trim().Length > 0 || Pictures.Count > 0;

    /// <summary>Whether the user changed anything in it.</summary>
    public bool IsTouched => HasContent || UseTools || Effort != ChatPage.NoEffort;

    /// <summary>Adds what was written somewhere else for the same message.</summary>
    public void Add(ChatDraft aMore)
    {
        Text = Text.Trim().Length == 0 ? aMore.Text : aMore.Text.Trim().Length == 0 ? Text : $"{Text.TrimEnd()} {aMore.Text}";
        Pictures = [.. Pictures.Union(aMore.Pictures)];
    }
}
