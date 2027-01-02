namespace TrStudio.Models.Contracts;

/// <summary>One view of a sheet.</summary>
/// <param name="Index">Its place on the sheet, from 0.</param>
/// <param name="Label">What it shows, for example Face.</param>
/// <param name="Path">The picture's own file.</param>
public sealed record FilmSheetPanel(int Index, string Label, string Path);

/// <summary>One sheet as the person looks at it.</summary>
/// <param name="Name">Its name in the plan, for example character_mira.</param>
/// <param name="Title">Its name as people say it.</param>
/// <param name="Model">The exact version that drew it; empty when it was drawn before this was kept.</param>
/// <param name="Path">The file with all its views.</param>
/// <param name="Views">Its views, each a picture of its own.</param>
/// <param name="Version">The version these files belong to.</param>
/// <param name="Approved">Whether exactly these files were approved.</param>
/// <param name="Changed">It replaces one that was approved.</param>
public sealed record FilmSheetCard(string Name, string Title, string Model, string Path, IReadOnlyList<FilmSheetPanel> Views, Guid Version, bool Approved, bool Changed);

/// <summary>All sheets of one film for the person's look.</summary>
/// <param name="ReelId">The film.</param>
/// <param name="Revision">The state of the plan that was read; an approval names it again.</param>
/// <param name="Sheets">The sheets: the people, the places and the things.</param>
/// <param name="Approved">Whether every sheet is approved as it is now.</param>
/// <param name="Message">What is good to know, in plain words; empty when nothing is.</param>
public sealed record FilmSheetReview(Guid ReelId, Guid Revision, IReadOnlyList<FilmSheetCard> Sheets, bool Approved, string Message);

/// <summary>Approves exactly these versions; anything else that was made in the meantime is not approved.</summary>
/// <param name="Revision">The revision the person looked at.</param>
/// <param name="Versions">Each sheet's version, by its name.</param>
public sealed record FilmSheetApproval(Guid Revision, IReadOnlyDictionary<string, Guid> Versions);

/// <summary>Asks for one sheet again, or for one view of it.</summary>
/// <param name="Revision">The revision the person looked at.</param>
/// <param name="Sheet">The sheet's name.</param>
/// <param name="View">The view's place, or null for the whole sheet.</param>
public sealed record FilmSheetRetake(Guid Revision, string Sheet, int? View);
