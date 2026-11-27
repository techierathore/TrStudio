namespace TrStudioUI.Pages.Avatar;

/// <summary>The name a new character starts with on Character library (REQ-UI-135). It is only a suggestion; the creator types the real name.</summary>
public static class CharacterNaming
{
    /// <summary>
    /// A suggested name from the start of the prompt: the words before the first comma, full stop or
    /// semicolon, at most three of them.
    /// </summary>
    /// <param name="aPrompt">The image-gen prompt.</param>
    /// <returns>The suggestion; empty when the prompt is empty.</returns>
    public static string Suggest(string? aPrompt)
    {
        if (string.IsNullOrWhiteSpace(aPrompt))
        {
            return string.Empty;
        }

        var vFirstPart = aPrompt.Split(new[] { ',', '.', ';', ':', '\n' }, 2)[0];
        var vWords = vFirstPart.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', vWords.Take(3)).Trim('!', '?', ' ');
    }
}
