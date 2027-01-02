namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>Another agreed picture of a person, beside the first one.</summary>
/// <param name="Path">The picture's file.</param>
/// <param name="Kind">What it shows: "full-length" or "face".</param>
/// <param name="Shows">Whose likeness it is and from which photo, or null.</param>
public sealed record CartoonPicture(string Path, string Kind, Characters.DepictedPerson? Shows);
