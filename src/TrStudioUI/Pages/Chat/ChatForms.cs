using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

/// <summary>
/// What one user has typed beside the message box: titles, personas, memory lines and questions for Compare. It is kept like an unsent message, in memory
/// and while the window is open, so closing a panel, going to another project or a failed save takes nothing away. Text goes only after a confirmed save,
/// or by a click that says so.
/// </summary>
public sealed class ChatForms
{
    private readonly Dictionary<Guid, ChatPlaceForm> objPlaces = [];

    /// <summary>The titles that are being changed, by chat.</summary>
    public Dictionary<Guid, string> Titles { get; } = [];

    /// <summary>The persona fields.</summary>
    public ChatPersonaForms Personas { get; } = new();

    /// <summary>The fields of one place: a project, or the account.</summary>
    public ChatPlaceForm In(Guid? aProjectId) => objPlaces.TryGetValue(aProjectId ?? Guid.Empty, out var vForm) ? vForm : objPlaces[aProjectId ?? Guid.Empty] = new ChatPlaceForm();

    /// <summary>A title was saved. One that was typed after that stays.</summary>
    public void SavedTitle(Guid aSessionId, string aTitle)
    {
        if (Titles.GetValueOrDefault(aSessionId) == aTitle)
        {
            Titles.Remove(aSessionId);
        }
    }

    /// <summary>A persona was deleted, and with it what was typed for it. A memory line that was meant for it alone stays as it is.</summary>
    public void Deleted(Guid aPersonaId) => Personas.Drop(aPersonaId);
}

/// <summary>What is typed in the panels of one place.</summary>
public sealed class ChatPlaceForm
{
    /// <summary>The line to remember.</summary>
    public string Memory { get; set; } = string.Empty;

    /// <summary>The persona it is for; null for every persona.</summary>
    public Guid? MemoryFor { get; set; }

    /// <summary>The question for Compare.</summary>
    public string Question { get; set; } = string.Empty;

    /// <summary>The first model for Compare.</summary>
    public StudioChatModelChoice First { get; set; } = new();

    /// <summary>The second model for Compare.</summary>
    public StudioChatModelChoice Second { get; set; } = new();

    /// <summary>A line was saved. One that was typed after that stays.</summary>
    public void Remembered(string aText) => Memory = Memory == aText ? string.Empty : Memory;
}

/// <summary>The persona fields. A new persona and each one that is being changed have their own, so opening one never wipes another.</summary>
public sealed class ChatPersonaForms
{
    private readonly Dictionary<Guid, ChatPersonaForm> objAll = new() { [Guid.Empty] = new ChatPersonaForm() };

    /// <summary>The persona that is in the fields; empty for a new one.</summary>
    public Guid Open { get; private set; }

    /// <summary>What is in the fields now.</summary>
    public ChatPersonaForm Now => objAll[Open];

    /// <summary>Whether something was typed for this persona and not saved.</summary>
    public bool IsTouched(Guid aPersonaId) => objAll.GetValueOrDefault(aPersonaId)?.IsTouched == true;

    /// <summary>Puts a persona in the fields, with what was typed for it before.</summary>
    public void Change(ChatPersonaDto aPersona)
    {
        if (!IsTouched(aPersona.PersonaId))
        {
            objAll[aPersona.PersonaId] = new ChatPersonaForm(aPersona.Name, aPersona.Instructions);
        }

        Open = aPersona.PersonaId;
    }

    /// <summary>A persona was saved. What was typed after that stays.</summary>
    public void Saved(ChatPersonaDto aPersona)
    {
        if (objAll.TryGetValue(aPersona.PersonaId, out var vForm) && (vForm.Name, vForm.Text) == (aPersona.Name, aPersona.Instructions))
        {
            Drop(aPersona.PersonaId);
        }
    }

    /// <summary>Takes away what was typed for one persona. The fields go back to the new persona.</summary>
    public void Drop(Guid aPersonaId)
    {
        objAll.Remove(aPersonaId);
        objAll.TryAdd(Guid.Empty, new ChatPersonaForm());
        Open = Open == aPersonaId ? Guid.Empty : Open;
    }
}

/// <summary>A persona's name and text as they are typed.</summary>
/// <param name="aName">The name it was opened with.</param>
/// <param name="aText">The text it was opened with.</param>
public sealed class ChatPersonaForm(string aName = "", string aText = "")
{
    /// <summary>The name.</summary>
    public string Name { get; set; } = aName;

    /// <summary>How the persona talks and behaves.</summary>
    public string Text { get; set; } = aText;

    /// <summary>Whether anything was changed since it was opened.</summary>
    public bool IsTouched => (Name, Text) != (aName, aText);
}
