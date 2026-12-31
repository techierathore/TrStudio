namespace TrStudio.Models.Enums;

/// <summary>
/// Whether a character is an adult or under 18, as the owner chose it (review of 31 Dec 2026). It is never guessed: until it is chosen no
/// voice consent is taken, because the words of the consent depend on it.
/// </summary>
public enum CharacterAge
{
    /// <summary>The owner has not said yet.</summary>
    NotChosen = 0,

    /// <summary>An adult: the person agrees.</summary>
    Adult = 1,

    /// <summary>Under 18: the parent or guardian agrees.</summary>
    Under18 = 2
}
