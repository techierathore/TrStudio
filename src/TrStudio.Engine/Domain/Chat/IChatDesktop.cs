namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// Other programs on this Mac, for the desktop tools (BRD-393). The Mac app would supply it; without it there are no desktop tools. The rules
/// in <see cref="ChatToolRules"/> are checked before anything here is called.
/// </summary>
public interface IChatDesktop
{
    /// <summary>Whether the system marks this field as hiding what is typed.</summary>
    Task<bool> IsSecureFieldAsync(string aProgram, string aField, CancellationToken aCancellationToken);

    /// <summary>Reads one field's text.</summary>
    Task<string> ReadFieldAsync(string aProgram, string aField, CancellationToken aCancellationToken);

    /// <summary>Writes one field's text.</summary>
    Task WriteFieldAsync(string aProgram, string aField, string aText, CancellationToken aCancellationToken);
}
