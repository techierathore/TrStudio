using System.Globalization;

namespace TrStudioUI.Pages.Compare;

/// <summary>How the comparison screens write what was measured (REQ-UI-217). What is missing is said in words and never written as zero.</summary>
public static class CompareFormat
{
    /// <summary>The words for a value that was not measured.</summary>
    public const string NotMeasured = "Not measured";

    /// <summary>The words for a value that was not kept or not said.</summary>
    public const string NotKnown = "Not known";

    /// <summary>A time: "0.0 s", "12.4 s", "2 min 5 s".</summary>
    /// <param name="aSeconds">The seconds; null when not measured.</param>
    public static string Seconds(double? aSeconds) => aSeconds switch
    {
        null => NotMeasured,
        < 60 => string.Create(CultureInfo.InvariantCulture, $"{aSeconds.Value:0.0} s"),
        _ => $"{(int)(aSeconds.Value / 60)} min {(int)(aSeconds.Value % 60)} s",
    };

    /// <summary>A size in GB, or in MB below one tenth of a GB.</summary>
    /// <param name="aBytes">The bytes; null when not known.</param>
    /// <param name="aMissing">The words when it is null.</param>
    public static string Bytes(long? aBytes, string aMissing = NotMeasured) => aBytes switch
    {
        null => aMissing,
        < 100_000_000 => string.Create(CultureInfo.InvariantCulture, $"{aBytes.Value / 1e6:0.0} MB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{aBytes.Value / 1e9:0.0} GB"),
    };

    /// <summary>How a run started, in words.</summary>
    /// <param name="aStart">Cold, Warm or NotKnown.</param>
    public static string Start(string aStart) => aStart switch { "Cold" => "Cold (model loaded first)", "Warm" => "Warm (model was loaded)", _ => "Cold or warm not known" };

    /// <summary>A text, or the words for a missing one.</summary>
    /// <param name="aText">The text.</param>
    public static string Text(string? aText) => string.IsNullOrEmpty(aText) ? NotKnown : aText;

    /// <summary>A day and time on this Mac.</summary>
    /// <param name="aUtc">The time.</param>
    public static string When(DateTime aUtc) => aUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
}
