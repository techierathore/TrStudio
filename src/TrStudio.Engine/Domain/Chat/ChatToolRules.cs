using System.Globalization;
using System.Text;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// What a tool may never do, whatever the user or the model says (BRD-393): touch a protected program, read or write a field that holds a secret,
/// change something in read-only mode, or use other programs while desktop actions are off. Checked before the user is even asked.
/// </summary>
public static class ChatToolRules
{
    // Compared without spaces, signs and accents, so "Key chain Access.app" and "1 Password" are found too.
    private static readonly string[] ProtectedPrograms =
    [
        "keychain", "password", "bitwarden", "lastpass", "dashlane", "keepass", "enpass", "nordpass", "protonpass", "authenticator", "authy", "yubi", "gpg",
        "systemsettings", "systempreferences", "comapplesystempreferences", "comapplesecurity", "terminal", "iterm", "warp", "console", "diskutility", "activitymonitor", "installer",
        "directoryutility", "scripteditor", "automator", "wallet", "bank", "paypal", "upi", "metamask", "ledgerlive", "exodus", "trstudio",
    ];

    private static readonly string[] SecretFields =
    [
        "password", "passwort", "passcode", "passphrase", "pwd", "secret", "token", "apikey", "accesskey", "privatekey", "credential", "seedphrase", "recoveryphrase", "recoverykey", "recoverycode",
        "onetimecode", "verificationcode", "securitycode", "2fa", "otp", "cvv", "cvc", "cardnumber", "creditcard", "debitcard", "accountnumber", "routingnumber", "iban", "aadhaar", "aadhar", "socialsecurity",
        "ssn", "passport", "pannumber",
    ];

    /// <summary>Why this program may not be touched, or null.</summary>
    public static StudioError? CheckProgram(string? aProgram)
    {
        var vName = Plain(aProgram);
        if (vName.Length == 0)
        {
            return Denied("The tool did not name a program.");
        }

        return ProtectedPrograms.Any(vName.Contains) ? Denied($"{Show(aProgram)} is protected. Tools never look at it or use it.") : null;
    }

    /// <summary>Why this field may not be touched, or null.</summary>
    public static StudioError? CheckField(string? aField)
    {
        var vName = Plain(aField);
        if (vName.Length == 0)
        {
            return Denied("The tool did not name a field.");
        }

        // "pin" is only the whole name or a word of it: "shipping" is an address.
        var vIsPin = (aField ?? string.Empty).Split([' ', '-', '_', '.', ':', '/'], StringSplitOptions.RemoveEmptyEntries).Any(aWord => Plain(aWord) is "pin" or "pan" or "mpin");
        return vIsPin || SecretFields.Any(vName.Contains) ? Denied("That field holds a secret. Tools never read it or write it.") : null;
    }

    /// <summary>Why the settings do not let this tool run, or null.</summary>
    public static StudioError? CheckSettings(ChatToolInfo aTool, ChatToolSettings aSettings)
    {
        if (aTool.IsDesktop && !aSettings.DesktopActions)
        {
            return Denied($"\"{aTool.Title}\" uses other programs, and desktop actions are off.");
        }

        if (!aSettings.TurnedOn.Contains(aTool.Name))
        {
            return Denied($"\"{aTool.Title}\" is off. Turn it on under Tools first.");
        }

        return !aTool.IsReadOnly && aSettings.ReadOnly ? Denied($"\"{aTool.Title}\" changes something, and read-only mode is on.") : null;
    }

    /// <summary>A model's words as one short line for the screen: no line breaks, no hidden signs.</summary>
    public static string Show(string? aText, int aLongest = 120)
    {
        var vLine = new string((aText ?? string.Empty).Select(aSign => char.IsWhiteSpace(aSign) ? ' ' : aSign)
            .Where(aSign => !char.IsControl(aSign) && char.GetUnicodeCategory(aSign) != UnicodeCategory.Format).ToArray()).Trim();
        return vLine.Length > aLongest ? vLine[..aLongest] + "…" : vLine;
    }

    /// <summary>
    /// What a user typed, as one line. Signs that turn the direction of a text and others that cannot be seen go, as in <see cref="Show"/>. The two joining
    /// signs stay where they join: some Hindi and other Indian words, and emoji made of several, are not what was typed without them. It is never cut here.
    /// </summary>
    public static string Typed(string? aText)
    {
        // Everything else goes first, so each joining sign stands beside what it joins.
        var vSigns = (aText ?? string.Empty).EnumerateRunes().Select(aSign => Rune.IsWhiteSpace(aSign) ? new Rune(' ') : aSign)
            .Where(aSign => IsJoining(aSign) || !(Rune.IsControl(aSign) || (aSign.IsBmp && Rune.GetUnicodeCategory(aSign) == UnicodeCategory.Format))).ToArray();
        var vLine = new StringBuilder(vSigns.Length);
        for (var vAt = 0; vAt < vSigns.Length; vAt++)
        {
            if (!IsJoining(vSigns[vAt]) || (vAt > 0 && Joins(vSigns[vAt - 1]) && (IsVirama(vSigns[vAt - 1]) || vSigns.Skip(vAt).SkipWhile(IsJoining).Take(1).Any(Joins))))
            {
                vLine.Append(vSigns[vAt]);
            }
        }

        return vLine.ToString().Trim();
    }

    /// <summary>The two signs that say whether the letters beside them are written together: U+200D joins, U+200C keeps them apart.</summary>
    public static bool IsJoining(Rune aSign) => aSign.Value is 0x200C or 0x200D;

    /// <summary>A letter, a mark, an emoji or its skin colour.</summary>
    private static bool Joins(Rune aSign) => aSign.Value is >= 0x1F3FB and <= 0x1F3FF || Rune.IsLetter(aSign)
        || Rune.GetUnicodeCategory(aSign) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.OtherSymbol;

    /// <summary>The sign that takes the vowel from an Indian letter. After it a joining sign also counts at the end of a word: it shows the half letter.</summary>
    private static bool IsVirama(Rune aSign) => aSign.Value is 0x094D or 0x09CD or 0x0A4D or 0x0ACD or 0x0B4D or 0x0BCD or 0x0C4D or 0x0CCD or 0x0D4D or 0x0DCA;

    private static StudioError Denied(string aLine) => new(StudioErrorCode.PermissionDenied, aLine);

    private static string Plain(string? aText) => new((aText ?? string.Empty).Normalize(NormalizationForm.FormKD).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
