using System.Runtime.CompilerServices;
using TrStudio.Models.Contracts;
using TrStudioUI.Auth;

namespace TrStudioUI.Pages.Cartoons;

/// <summary>The story that is not shown now: the words from before, or the scenes written from them.</summary>
internal sealed record OtherStory(string Text, string FileName, string FileText, bool IsScenes);

/// <summary>What stands in the form of Films: the story with its title, its file and its words from before, the look, what it is made on, who writes, and the chat it came from.</summary>
internal sealed record FilmDraft
{
    public string Title { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;

    public string FileName { get; init; } = string.Empty;

    public string FileText { get; init; } = string.Empty;

    public OtherStory? Other { get; init; }

    public FilmFromChat? FromChat { get; init; }

    /// <summary>Who writes the scenes.</summary>
    public StudioChatModelChoice Model { get; init; } = new();

    /// <summary>The model the chat had when it was looked at last; a change made there since counts here too.</summary>
    public StudioChatModelChoice? ChatHad { get; init; }

    public bool Cartoon { get; init; }

    public string ShotsOn { get; init; } = string.Empty;

    /// <summary>Who plays whom, as name and character, in the order of the names.</summary>
    public string Cast { get; init; } = string.Empty;

    /// <summary>Whether there is a story, and not only a look.</summary>
    public bool HasStory => Title.Trim().Length > 0 || Text.Trim().Length > 0 || FileName.Length > 0;

    /// <summary>The same look and engine with another draft's story.</summary>
    public FilmDraft WithStoryOf(FilmDraft aOther) => aOther with { Cartoon = Cartoon, ShotsOn = ShotsOn, Cast = Cast };
}

/// <summary>
/// The film one user has begun and not made (REQ-UI-220): it is there again when Films is opened after another page. It is kept in memory only, while the
/// app's window is open and that user is signed in. It is never written to the disk or to a log.
/// </summary>
internal sealed class FilmDrafts
{
    // The signed-in session lives as long as the window, and this goes with it, as for Chat.
    private static readonly ConditionalWeakTable<IAuthSession, Dictionary<string, FilmDrafts>> Windows = new();

    /// <summary>What was in the form when Films was left; null when nothing of the user's own was.</summary>
    public FilmDraft? Form { get; set; }

    /// <summary>The stories that other ones took the place of, the newest first. Each stays until it is made into a film or the user throws it away.</summary>
    public List<FilmDraft> Aside { get; } = [];

    /// <summary>Keeps a story, once.</summary>
    /// <param name="aStory">The story.</param>
    public void Keep(FilmDraft aStory)
    {
        Drop(aStory);
        Aside.Insert(0, aStory);
    }

    /// <summary>Lets a story go: it stands in the form again, in a film, or is thrown away.</summary>
    /// <param name="aStory">The story; the look and the engine it was kept with do not matter.</param>
    public void Drop(FilmDraft aStory) => Aside.RemoveAll(aOne => aStory.WithStoryOf(aOne).Equals(aStory));

    /// <summary>The film that was open.</summary>
    public Guid? Open { get; set; }

    /// <summary>Whether scenes were being written when Films was left. That ends with the page.</summary>
    public bool WasWriting { get; set; }

    /// <summary>What one user has begun in this window, and nobody else.</summary>
    /// <param name="aWindow">The window's session.</param>
    /// <param name="aUserId">The user the page was opened for.</param>
    public static FilmDrafts Of(IAuthSession aWindow, string? aUserId)
    {
        if (aUserId is not { Length: > 0 } vUser)
        {
            return new FilmDrafts();
        }

        var vUsers = Windows.GetOrCreateValue(aWindow);
        lock (vUsers)
        {
            return vUsers.TryGetValue(vUser, out var vOwn) ? vOwn : vUsers[vUser] = new FilmDrafts();
        }
    }

    /// <summary>Forgets everything of this window: somebody signs out. A page that closes after this keeps nothing either.</summary>
    /// <param name="aWindow">The window's session.</param>
    public static void Forget(IAuthSession aWindow) => Windows.Remove(aWindow);
}
