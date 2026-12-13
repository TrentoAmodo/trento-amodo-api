namespace TrentoAmodo.Domain.Geocoding;

/// <summary>
/// An official street name broken into normalized tokens, and the rule deciding whether (and how well) a
/// query names it.
/// </summary>
/// <remarks>
/// The rule is strict on content and tolerant on form: every significant word of the query must match a
/// distinct word of the name (exactly, as a prefix, against an initial, or with a small typo), and at
/// least one of them must be a real word of the name rather than an initial, otherwise the street is not a
/// candidate at all. Words of the name the query leaves out only lower the score.
/// Street types ("via", "piazza") may be omitted, and a wrong one only lowers the score.
/// </remarks>
internal sealed class StreetName
{
    private const double TypeMismatchPenalty = 0.1;
    private const double InitialCoverageWeight = 0.5;

    private readonly Token[] _tokens;
    private readonly double _significantWeight;

    public StreetName(string officialName)
    {
        _tokens = AddressText.TokenizeDetailed(officialName)
            .Select(t => new Token(t.Text, KindOf(t.Text), t.Abbreviated))
            .ToArray();
        _significantWeight = _tokens.Sum(t => CoverageWeight(t.Kind));
    }

    /// <summary>
    /// Scores how well <paramref name="queryTokens"/> name this street, or null when some significant query
    /// word matches nothing in the name.
    /// </summary>
    /// <param name="queryTokens">Normalized query tokens meant as the street name.</param>
    /// <param name="typeAhead">Whether the last token may be incomplete (still being typed).</param>
    public StreetNameMatch? Match(IReadOnlyList<string> queryTokens, bool typeAhead)
    {
        var used = new bool[_tokens.Length];
        var penalty = 0.0;
        var scores = new List<double>(queryTokens.Count);
        var matchedWeight = 0.0;
        var matchedWords = 0;
        var fuzzy = false;

        // Street types first: they may only match exactly, and a missing or different one is a penalty.
        for (var i = 0; i < queryTokens.Count; i++)
        {
            var q = queryTokens[i];
            if (!AddressText.StreetTypes.Contains(q))
                continue;

            var index = Array.FindIndex(_tokens, t => t.Text == q);
            if (index >= 0 && !used[index])
                used[index] = true;
            else
                penalty += TypeMismatchPenalty;
        }

        // Then the words, longest first (the most specific ones pick their match first).
        var words = queryTokens
            .Select((text, position) => (text, position))
            .Where(w => !AddressText.StreetTypes.Contains(w.text) && !AddressText.Stopwords.Contains(w.text))
            .OrderByDescending(w => w.text.Length)
            .ToList();
        if (words.Count == 0)
            return null;

        var last = queryTokens.Count - 1;
        foreach (var (text, position) in words)
        {
            var bestIndex = -1;
            var best = 0.0;
            var bestIsFuzzy = false;
            for (var i = 0; i < _tokens.Length; i++)
            {
                if (used[i])
                    continue;

                var (score, isFuzzy) = TokenScore(text, _tokens[i], typeAhead && position == last);
                if (score > best)
                {
                    best = score;
                    bestIndex = i;
                    bestIsFuzzy = isFuzzy;
                }
            }

            if (bestIndex < 0)
                return null;

            used[bestIndex] = true;
            scores.Add(best);
            fuzzy |= bestIsFuzzy;
            matchedWeight += CoverageWeight(_tokens[bestIndex].Kind);
            if (text.Length > 1 && _tokens[bestIndex].Kind is TokenKind.Word or TokenKind.Number)
                matchedWords++;
        }

        // Initials alone never identify a street: some whole word of the query must match a whole word of the
        // name ("belenzani" must not find "VIA B. KOFLER" through its "B.", nor "g. romagnosi" find
        // "VIA R. GUARDINI").
        if (matchedWords == 0)
            return null;

        var coverage = _significantWeight > 0 ? Math.Min(1, matchedWeight / _significantWeight) : 1;
        return new StreetNameMatch(Math.Max(0, scores.Average() * (0.75 + 0.25 * coverage) - penalty), fuzzy);
    }

    // The score of one query word against one word of the name (0 when they don't match), and whether
    // it's a fuzzy match: a typo, or a complete word that is only a prefix of the official one.
    private static (double Score, bool IsFuzzy) TokenScore(string q, Token official, bool isIncomplete)
    {
        var o = official.Text;
        if (q == o)
            return (1, false);

        var qNumeric = AddressText.IsNumeric(q);
        var oNumeric = official.Kind == TokenKind.Number;
        if (qNumeric || oNumeric)
            return (qNumeric && oNumeric && isIncomplete && o.StartsWith(q, StringComparison.Ordinal) ? 0.8 : 0, false);

        // Official initial ("C." in "PIAZZA C. BATTISTI") against the full name typed by the user.
        if (official.Kind == TokenKind.Initial)
            return (q[0] == o[0] ? 0.8 : 0, false);

        // The user typed an initial.
        if (q.Length == 1)
            return (o[0] == q[0] ? 0.7 : 0, false);

        // Incomplete word (type-ahead, or a shortened name like "battist").
        if ((q.Length >= 3 || isIncomplete) && o.StartsWith(q, StringComparison.Ordinal))
            return (0.75 + 0.2 * q.Length / o.Length, !isIncomplete);

        // Abbreviated official word ("STEF." for "stefano", "DIR." for "direzionale").
        if (official.Abbreviated && q.StartsWith(o, StringComparison.Ordinal))
            return (0.8, false);

        // Small typos, only on words long enough for them to be unambiguous.
        var maxDistance = q.Length >= 8 ? 2 : q.Length >= 4 ? 1 : 0;
        if (maxDistance > 0 && o.Length >= 4 && Math.Abs(q.Length - o.Length) <= maxDistance)
        {
            var distance = EditDistance(q, o, maxDistance);
            if (distance <= maxDistance)
                return (distance == 1 ? 0.8 : 0.65, true);
        }

        return (0, false);
    }

    // Optimal string alignment distance (Levenshtein plus adjacent transpositions), stopping early once it
    // can't be within maxDistance.
    private static int EditDistance(string a, string b, int maxDistance)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
            d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++)
            d[0, j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            var rowMin = int.MaxValue;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    value = Math.Min(value, d[i - 2, j - 2] + 1);
                d[i, j] = value;
                rowMin = Math.Min(rowMin, value);
            }

            if (rowMin > maxDistance)
                return rowMin;
        }

        return d[a.Length, b.Length];
    }

    private static TokenKind KindOf(string text) =>
        AddressText.StreetTypes.Contains(text) ? TokenKind.Type
        : AddressText.Stopwords.Contains(text) ? TokenKind.Stopword
        : AddressText.IsNumeric(text) ? TokenKind.Number
        : text.Length == 1 ? TokenKind.Initial
        : TokenKind.Word;

    private static double CoverageWeight(TokenKind kind) => kind switch
    {
        TokenKind.Word or TokenKind.Number => 1,
        TokenKind.Initial => InitialCoverageWeight,
        _ => 0,
    };

    private enum TokenKind
    {
        Type,
        Stopword,
        Word,
        Number,
        Initial,
    }

    private readonly record struct Token(string Text, TokenKind Kind, bool Abbreviated);
}

/// <summary>How well a query names a street.</summary>
/// <param name="Score">From 0 to 1.</param>
/// <param name="Fuzzy">Whether some word only matched fuzzily (typo, or a complete word as a prefix).</param>
internal readonly record struct StreetNameMatch(double Score, bool Fuzzy);
