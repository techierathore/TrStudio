using System.Text;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// Takes a block of raw thinking out of the start of an answer. Some models write it between think tags in the answer itself. Tags may be cut
/// between pieces, so a start that could still become a tag is held back. A think tag later in the answer is the model's own text and stays.
/// </summary>
internal sealed class ThinkingFilter
{
    private const string Open = "<think>";
    private const string Close = "</think>";
    private readonly StringBuilder objHeld = new();
    private int intPlace;

    /// <summary>Whether a block was taken out.</summary>
    public bool TookThinking { get; private set; }

    /// <summary>Takes the next piece and gives back what may be shown.</summary>
    public string Take(string aPiece)
    {
        if (intPlace == 2)
        {
            return aPiece;
        }

        objHeld.Append(aPiece);
        var vText = objHeld.ToString();
        if (intPlace == 0)
        {
            var vStart = vText.TrimStart();
            if (vStart.Length < Open.Length && Open.StartsWith(vStart, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            if (!vStart.StartsWith(Open, StringComparison.OrdinalIgnoreCase))
            {
                return Pass(vText);
            }

            TookThinking = true;
            intPlace = 1;
        }

        var vEnd = vText.IndexOf(Close, StringComparison.OrdinalIgnoreCase);
        return vEnd < 0 ? string.Empty : PassAfterThinking(vText[(vEnd + Close.Length)..]);
    }

    /// <summary>What was held back and never became a tag.</summary>
    public string Finish() => intPlace == 0 ? Pass(objHeld.ToString()) : string.Empty;

    private string PassAfterThinking(string aRest)
    {
        // The empty lines after the block may come in a later piece.
        var vRest = aRest.TrimStart();
        if (vRest.Length == 0)
        {
            objHeld.Clear().Append(Open).Append(Close);
            return string.Empty;
        }

        return Pass(vRest);
    }

    private string Pass(string aText)
    {
        intPlace = 2;
        objHeld.Clear();
        return aText;
    }
}
