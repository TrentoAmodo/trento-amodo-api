using System.Text;
using System.Text.RegularExpressions;

namespace TrentoAmodo.Domain.Geocoding;

/// <summary>
/// Human-readable labels from the official, all-caps and abbreviated names:
/// "P.ZZA C. BATTISTI" → "Piazza C. Battisti", "LOCALITA' GARDOLO" → "Località Gardolo".
/// Initials stay as they are: no full-name street directory exists to expand them.
/// </summary>
public static partial class AddressLabel
{
    private const string Municipality = "Trento";

    // Street-type abbreviations at the start of the official name.
    private static readonly Dictionary<string, string> LeadingTypes = new(StringComparer.Ordinal)
    {
        ["P.ZZA"] = "Piazza",
        ["P.ZA"] = "Piazza",
        ["P.TTA"] = "Piazzetta",
        ["P.LE"] = "Piazzale",
        ["V.LE"] = "Viale",
        ["VIC."] = "Vicolo",
        ["V.LO"] = "Vicolo",
        ["STR."] = "Strada",
        ["P.GGIO"] = "Passaggio",
        ["C.SO"] = "Corso",
        ["LOC."] = "Località",
        ["V."] = "Via",
    };

    private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["F.LLI"] = "F.lli",
        ["LOCALITA"] = "Località",
    };

    /// <summary>The street name in title case, with the leading street type spelled out.</summary>
    public static string FormatStreet(string officialName)
    {
        ArgumentNullException.ThrowIfNull(officialName);

        var words = officialName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var formatted = new List<string>(words.Length);
        for (var i = 0; i < words.Length; i++)
        {
            if (i == 0 && words.Length > 1 && LeadingTypes.TryGetValue(words[0], out var type))
                formatted.Add(type);
            else
                formatted.Add(FormatWord(words[i], isFirst: i == 0));
        }

        return string.Join(' ', formatted);
    }

    /// <summary>
    /// The full address: "Via Roma 18, 38122 Trento", with the hamlet when it isn't Trento itself
    /// ("Via Sabbioni 4, 38123 Trento (Povo)"), or the street alone.
    /// </summary>
    public static string Format(Street street, HouseNumber? houseNumber)
    {
        ArgumentNullException.ThrowIfNull(street);

        var name = FormatStreet(street.Name);
        if (houseNumber is null)
        {
            var hamlet = street.Hamlets.Count == 1 && street.Hamlets[0] != Municipality
                ? $" ({street.Hamlets[0]})"
                : string.Empty;
            return $"{name}, {Municipality}{hamlet}";
        }

        var suffix = houseNumber.Hamlet != Municipality ? $" ({houseNumber.Hamlet})" : string.Empty;
        return $"{name} {houseNumber.NumberText}, {houseNumber.PostalCode} {Municipality}{suffix}";
    }

    private static string FormatWord(string word, bool isFirst, bool isInitial = false)
    {
        if (Words.TryGetValue(word, out var known))
            return known;

        // Dotted chunks: "STEF.BELLESINI" → "Stef. Bellesini", "PROT.CIV." → "Prot. Civ.".
        if (word.Contains('.', StringComparison.Ordinal))
        {
            var parts = word.Split('.');
            var builder = new StringBuilder();
            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0)
                    continue;

                if (builder.Length > 0)
                    builder.Append(' ');
                builder.Append(FormatWord(parts[i], isFirst && i == 0, isInitial: i < parts.Length - 1));
                if (i < parts.Length - 1)
                    builder.Append('.');
            }

            return builder.ToString();
        }

        // Elisions: "DELL'ADIGE" → "dell'Adige", "D'AROGNO" → "d'Arogno"; a trailing apostrophe is an
        // accent: "LOCALITA'" → "Località", "FRA'" → "Frà".
        var apostrophe = word.IndexOf('\'', StringComparison.Ordinal);
        if (apostrophe >= 0 && apostrophe < word.Length - 1)
        {
            var head = word[..apostrophe];
            var tail = word[(apostrophe + 1)..];
            var formattedHead = head.Length == 0 ? string.Empty : FormatWord(head, isFirst);
            if (formattedHead.Length > 0 && !isFirst && AddressText.Stopwords.Contains(formattedHead.ToLowerInvariant()))
                formattedHead = formattedHead.ToLowerInvariant();
            return $"{formattedHead}'{FormatWord(tail, isFirst: false)}";
        }

        if (apostrophe == word.Length - 1 && word.Length > 1)
            return Accent(FormatWord(word[..^1], isFirst));

        if (IsRomanNumeral(word))
            return word;

        // An initial ("G." in "G.D. ROMAGNOSI").
        if (word.Length == 1 && char.IsLetter(word[0]) && isInitial)
            return word.ToUpperInvariant();

        var lower = word.ToLowerInvariant();
        if (!isFirst && AddressText.Stopwords.Contains(lower))
            return lower;

        return lower.Length == 0 ? lower : char.ToUpperInvariant(lower[0]) + lower[1..];
    }

    private static string Accent(string word)
    {
        if (word.Length == 0)
            return word;

        var last = word[^1] switch
        {
            'a' => 'à',
            'e' => 'è',
            'i' => 'ì',
            'o' => 'ò',
            'u' => 'ù',
            'A' => 'À',
            'E' => 'È',
            'I' => 'Ì',
            'O' => 'Ò',
            'U' => 'Ù',
            var other => other,
        };
        return word[..^1] + last;
    }

    // "II", "XXIV", ... (but not words like "VIC", "DI" or "CIVICO" that happen to use the same letters:
    // only valid numerals of two or more letters, and never Italian words).
    private static bool IsRomanNumeral(string word) =>
        word.Length >= 2 && !AddressText.Stopwords.Contains(word.ToLowerInvariant()) && RomanNumeral().IsMatch(word);

    [GeneratedRegex("^X{0,3}(IX|IV|V?I{0,3})$", RegexOptions.CultureInvariant)]
    private static partial Regex RomanNumeral();
}
