using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudioUI.Pages.Avatar;

/// <summary>A saved realistic character and where it stands, as the server says (BRD-375, BRD-379).</summary>
/// <param name="Character">The character.</param>
/// <param name="Standing">Whether the realistic look may be used, and what is missing.</param>
public sealed record RealisticPerson(CharacterResponse Character, PhotoStanding Standing)
{
    /// <summary>Where the list is read.</summary>
    public const string Route = ApiRoutes.Characters + "/realistic";
}

/// <summary>Where a character stands for the realistic look.</summary>
/// <param name="CharacterId">The character.</param>
/// <param name="FromPhoto">A real person's likeness.</param>
/// <param name="PhotoHash">The hash of the photo that the agreement is for.</param>
/// <param name="Age">Adult, under 18 or not chosen.</param>
/// <param name="AgreedUtc">When the agreement in force was given.</param>
/// <param name="Allowed">Whether the realistic look may be used.</param>
/// <param name="Line">What is missing, in plain words.</param>
public sealed record PhotoStanding(Guid CharacterId, bool FromPhoto, string PhotoHash, CharacterAge Age, DateTime? AgreedUtc, bool Allowed, string Line);
