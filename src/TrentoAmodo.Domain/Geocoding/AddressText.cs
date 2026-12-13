using System.Globalization;
using System.Text;

namespace TrentoAmodo.Domain.Geocoding;

/// <summary>
/// Normalization of Italian address text, applied identically to the official street names and to the
/// user's query, so that form (case, accents, punctuation, abbreviations, number words) never decides a
/// match: "P.ZZA C. BATTISTI", "piazza  c battisti," and "Piazza C.Battisti" give the same tokens.
/// </summary>
public static class AddressText
{
    // Abbreviations found in the official names (and commonly typed), keyed without dots.
    // Matched on whole dotted chunks ("p.zza") before splitting on dots.
    private static readonly Dictionary<string, string> Abbreviations = new(StringComparer.Ordinal)
    {
        ["pzza"] = "piazza",
        ["pza"] = "piazza",
        ["ptta"] = "piazzetta",
        ["pta"] = "piazzetta",
        ["ple"] = "piazzale",
        ["vle"] = "viale",
        ["vlo"] = "vicolo",
        ["vic"] = "vicolo",
        ["cso"] = "corso",
        ["str"] = "strada",
        ["pggio"] = "passaggio",
        ["loc"] = "localita",
        ["lgo"] = "largo",
        ["gall"] = "galleria",
        ["flli"] = "fratelli",
        ["fratelli"] = "fratelli",
        ["dott"] = "dottor",
        ["prof"] = "professor",
        ["mons"] = "monsignor",
        ["gen"] = "generale",
    };

    // Abbreviations that are ambiguous with initials ("V." is both "VIA" and "Vittorio"), so they're only
    // expanded as the first word of the name.
    private static readonly Dictionary<string, string> LeadingAbbreviations = new(StringComparer.Ordinal)
    {
        ["v"] = "via",
        ["p"] = "piazza",
    };

    // Variants of one word, reduced to a single form. "S." is deliberately not expanded: in the official
    // names it's both "San"/"Santa" ("S. MARIA MAGGIORE") and an initial ("S. PELLICO"), so it stays an
    // initial and matches either.
    private static readonly Dictionary<string, string> Variants = new(StringComparer.Ordinal)
    {
        ["santo"] = "san",
        ["santa"] = "san",
        ["sant"] = "san",
    };

    private static readonly Dictionary<string, string> NumberWords = new(StringComparer.Ordinal)
    {
        ["uno"] = "1", ["primo"] = "1", ["due"] = "2", ["tre"] = "3", ["quattro"] = "4", ["cinque"] = "5",
        ["sei"] = "6", ["sette"] = "7", ["otto"] = "8", ["nove"] = "9", ["dieci"] = "10", ["undici"] = "11",
        ["dodici"] = "12", ["tredici"] = "13", ["quattordici"] = "14", ["quindici"] = "15", ["sedici"] = "16",
        ["diciassette"] = "17", ["diciotto"] = "18", ["diciannove"] = "19", ["venti"] = "20",
        ["ventuno"] = "21", ["ventidue"] = "22", ["ventitre"] = "23", ["ventiquattro"] = "24",
        ["venticinque"] = "25", ["ventisei"] = "26", ["ventisette"] = "27", ["ventotto"] = "28",
        ["ventinove"] = "29", ["trenta"] = "30", ["trentuno"] = "31",
    };

    /// <summary>Words naming the kind of street ("via", "piazza", ...), in canonical form.</summary>
    public static IReadOnlySet<string> StreetTypes { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "via", "viale", "piazza", "piazzetta", "piazzale", "vicolo", "strada", "salita", "localita", "largo",
        "passaggio", "lungadige", "galleria", "corso", "tangenziale", "androna", "sponda", "sottoportico",
        "rione", "parco", "giardino", "rotatoria", "rotonda", "contrada", "sentiero", "ponte", "cavalcavia",
        "sottopasso", "piazzola", "borgo",
    };

    /// <summary>Articles and prepositions: optional on both sides ("via del Brennero" = "via Brennero").</summary>
    public static IReadOnlySet<string> Stopwords { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "di", "del", "dello", "della", "dei", "degli", "delle", "dell", "d",
        "al", "allo", "alla", "ai", "agli", "alle", "all",
        "da", "dal", "dallo", "dalla", "dai", "dagli", "dalle", "dall",
        "in", "nel", "nella", "nei", "negli", "nelle", "nell",
        "su", "sul", "sulla", "sui", "sugli", "sulle", "sull",
        "per", "e", "ed", "il", "lo", "la", "i", "gli", "le", "l",
    };

    /// <summary>
    /// Splits the text into normalized tokens: lowercase, no diacritics, no punctuation, abbreviations
    /// expanded, number words as digits, letters and digits split apart ("12a" → "12", "a").
    /// </summary>
    public static IReadOnlyList<string> Tokenize(string? text) =>
        TokenizeDetailed(text).Select(t => t.Text).ToList();

    /// <summary>
    /// Like <see cref="Tokenize"/>, also telling which tokens were written abbreviated, i.e. followed by a
    /// dot that isn't a known abbreviation ("STEF." in "VIC. BEATO STEF.BELLESINI", "DIR.", "C.").
    /// </summary>
    public static IReadOnlyList<AddressToken> TokenizeDetailed(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var cleaned = Clean(text);
        var tokens = new List<AddressToken>();
        foreach (var chunk in cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var key = chunk.Replace(".", string.Empty, StringComparison.Ordinal);
            if (key.Length == 0)
                continue;

            if (tokens.Count == 0 && chunk.Contains('.', StringComparison.Ordinal) &&
                LeadingAbbreviations.TryGetValue(key, out var leading))
            {
                tokens.Add(new AddressToken(leading, false));
                continue;
            }

            if (Abbreviations.TryGetValue(key, out var expanded) && (chunk.Contains('.') || key.Length > 3))
            {
                tokens.Add(new AddressToken(expanded, false));
                continue;
            }

            var parts = chunk.Split('.');
            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0)
                    continue;

                var abbreviated = i < parts.Length - 1;
                var pieces = SplitLettersAndDigits(parts[i]).ToList();
                for (var j = 0; j < pieces.Count; j++)
                {
                    var piece = NumberWords.GetValueOrDefault(pieces[j]) ?? Variants.GetValueOrDefault(pieces[j], pieces[j]);
                    tokens.Add(new AddressToken(piece, abbreviated && j == pieces.Count - 1));
                }
            }
        }

        // "pzza", "vle", ... typed without dots are unambiguous only as the first word.
        if (tokens.Count > 1 && Abbreviations.TryGetValue(tokens[0].Text, out var first) && StreetTypes.Contains(first))
            tokens[0] = new AddressToken(first, false);

        return tokens;
    }

    /// <summary>Whether the token is made of digits only.</summary>
    public static bool IsNumeric(string token) => token.Length > 0 && token.All(char.IsAsciiDigit);

    // Lowercase, strips diacritics, keeps letters, digits and dots, everything else becomes a space.
    // Dots stay inside their chunk ("p.zza", "stef.bellesini") so abbreviations can be recognized before
    // the chunk is split on them.
    private static string Clean(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            builder.Append(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '.' ? c : ' ');
        }

        return builder.ToString();
    }

    private static IEnumerable<string> SplitLettersAndDigits(string part)
    {
        var start = 0;
        for (var i = 1; i < part.Length; i++)
        {
            if (char.IsAsciiDigit(part[i]) != char.IsAsciiDigit(part[i - 1]))
            {
                yield return part[start..i];
                start = i;
            }
        }

        yield return part[start..];
    }
}

/// <summary>A normalized address token.</summary>
/// <param name="Text">The token.</param>
/// <param name="Abbreviated">Whether it was written abbreviated (followed by a dot).</param>
public readonly record struct AddressToken(string Text, bool Abbreviated);
