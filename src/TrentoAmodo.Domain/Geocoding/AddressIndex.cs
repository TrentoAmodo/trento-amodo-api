using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Geocoding;

/// <summary>
/// Geocoding over the official street directory and house numbers: turns free text into ranked address
/// candidates (<see cref="Search"/>), and a point into the closest house number (<see cref="Nearest"/>).
/// </summary>
/// <remarks>
/// The query is read in every plausible way (with or without a house number, with or without a hamlet,
/// postal code or "Trento"), each reading is matched against every street with <see cref="StreetName"/>,
/// and the requested house number is then looked up on the street. A street is a candidate only when all
/// the significant words of the query are accounted for, so unrelated streets never show up just because
/// they share a word. Fuzzy matching is a fallback: when some street matches precisely, streets that only
/// match through a typo, or through a complete word being a mere prefix of theirs, are dropped ("via orsi"
/// is Via P. Orsi, not Via degli Orbi). Candidates far below the best one are dropped.
/// </remarks>
public sealed class AddressIndex
{
    public const int DefaultLimit = 5;
    public const int MaxLimit = 20;

    /// <summary>
    /// Default search radius of <see cref="Nearest"/>: wide enough for the inaccuracy of a phone's position,
    /// narrow enough not to name an address the user isn't at.
    /// </summary>
    public const double DefaultNearestDistanceMeters = 100;

    public const double MaxNearestDistanceMeters = 500;

    // Below this the candidate is noise, whatever the others score.
    private const double MinScore = 0.5;

    // Candidates scoring more than this below the best one are dropped.
    private const double MaxGapFromBest = 0.25;

    // How the house number outcome weighs on the street score.
    private const double NumberOnlyFactor = 0.9;
    private const double NumberNotFoundFactor = 0.7;

    // A hamlet requested on a street without house numbers can't be checked.
    private const double UncheckedHamletPenalty = 0.1;

    // The hamlet or postal code typed doesn't match the street: likely a user mistake, so the street is
    // still proposed, well below the streets where it does match.
    private const double MismatchedPlacePenalty = 0.3;

    private const int MaxHouseNumberDigits = 4;
    private const string Municipality = "trento";

    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal) { Municipality, "tn", "italia", "italy" };

    private readonly List<IndexedStreet> _streets;
    private readonly Dictionary<int, Street> _streetsByCode;
    private readonly List<HouseNumber> _houseNumbers;
    private readonly List<(string[] Tokens, string Hamlet)> _hamletPhrases;

    public AddressIndex(IEnumerable<Street> streets, IEnumerable<HouseNumber> houseNumbers)
    {
        ArgumentNullException.ThrowIfNull(streets);
        ArgumentNullException.ThrowIfNull(houseNumbers);

        var numbersByStreet = houseNumbers.GroupBy(h => h.StreetCode).ToDictionary(g => g.Key, g => g.ToList());
        _streets = streets
            .Select(s => new IndexedStreet(s, new StreetName(s.Name), numbersByStreet.GetValueOrDefault(s.Code) ?? []))
            .ToList();

        _streetsByCode = _streets.ToDictionary(s => s.Street.Code, s => s.Street);
        _houseNumbers = numbersByStreet
            .Where(entry => _streetsByCode.ContainsKey(entry.Key))
            .SelectMany(entry => entry.Value)
            .ToList();
        HouseNumberCount = _houseNumbers.Count;

        // "Trento" is the municipality as a whole when typed, not the hamlet of the city centre.
        _hamletPhrases = _streets
            .SelectMany(s => s.Street.Hamlets)
            .Distinct(StringComparer.Ordinal)
            .Where(h => !string.Equals(h, Municipality, StringComparison.OrdinalIgnoreCase))
            .SelectMany(h =>
            {
                var tokens = AddressText.Tokenize(h).ToArray();
                var withoutStopwords = tokens.Where(t => !AddressText.Stopwords.Contains(t)).ToArray();
                return withoutStopwords.Length == tokens.Length
                    ? [(tokens, h)]
                    : new[] { (tokens, h), (withoutStopwords, h) };
            })
            .ToList();
    }

    public int StreetCount => _streets.Count;

    public int HouseNumberCount { get; }

    /// <summary>Finds the addresses the query may refer to, the most likely first.</summary>
    /// <param name="query">Free text, e.g. "via Belenzani 12/a", "p.zza battisti", "via roma 3 povo".</param>
    /// <param name="limit">Maximum number of candidates, 1 to <see cref="MaxLimit"/>.</param>
    /// <returns>The candidates, possibly none; never unrelated streets.</returns>
    public IReadOnlyList<AddressMatch> Search(string query, int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (limit is < 1 or > MaxLimit)
            throw new ArgumentOutOfRangeException(nameof(limit), limit, $"Limit must be between 1 and {MaxLimit}.");

        var tokens = AddressText.Tokenize(query);
        if (tokens.Count == 0)
            return [];

        // A trailing space means the last word is complete.
        var typeAhead = !char.IsWhiteSpace(query[^1]) && char.IsLetterOrDigit(query[^1]);

        var best = new Dictionary<(int Street, int HouseNumber), (AddressMatch Match, bool Fuzzy)>();
        foreach (var reading in Readings(tokens))
        {
            foreach (var street in _streets)
            {
                if (Resolve(street, reading, typeAhead) is not var (match, fuzzy))
                    continue;

                var key = (street.Street.Code, match.HouseNumber?.Id ?? 0);
                if (!best.TryGetValue(key, out var existing) || match.Score > existing.Match.Score)
                    best[key] = (match, fuzzy);
            }
        }

        if (best.Count == 0)
            return [];

        var anyPrecise = best.Values.Any(c => !c.Fuzzy);
        var candidates = best.Values.Where(c => !anyPrecise || !c.Fuzzy).Select(c => c.Match).ToList();

        var top = candidates.Max(m => m.Score);
        var threshold = Math.Max(MinScore, top - MaxGapFromBest);
        return candidates
            .Where(m => m.Score >= threshold)
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Type)
            .ThenBy(m => m.Street.Name.Length)
            .ThenBy(m => m.Label, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
    }

    /// <summary>Finds the house number closest to <paramref name="point"/> (reverse geocoding).</summary>
    /// <param name="point">Where the user is.</param>
    /// <param name="maxDistanceMeters">
    /// Search radius, greater than 0 and at most <see cref="MaxNearestDistanceMeters"/>.
    /// </param>
    /// <returns>The closest house number, or null when none is within the radius.</returns>
    public NearestAddress? Nearest(GeoPoint point, double maxDistanceMeters = DefaultNearestDistanceMeters)
    {
        if (double.IsNaN(maxDistanceMeters) || maxDistanceMeters <= 0 || maxDistanceMeters > MaxNearestDistanceMeters)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxDistanceMeters), maxDistanceMeters,
                $"The distance must be greater than 0 and at most {MaxNearestDistanceMeters} m.");
        }

        // A linear scan: tens of thousands of points take well under a millisecond.
        HouseNumber? closest = null;
        var closestDistance = double.MaxValue;
        foreach (var houseNumber in _houseNumbers)
        {
            var distance = point.DistanceMetersTo(houseNumber.Location);
            if (distance < closestDistance)
            {
                closest = houseNumber;
                closestDistance = distance;
            }
        }

        if (closest is null || closestDistance > maxDistanceMeters)
            return null;

        var street = _streetsByCode[closest.StreetCode];
        return new NearestAddress(street, closest, AddressLabel.Format(street, closest), closestDistance);
    }

    private static (AddressMatch Match, bool Fuzzy)? Resolve(IndexedStreet street, Reading reading, bool typeAhead)
    {
        // The last word of the street may be incomplete only if it's the last word typed.
        if (street.Name.Match(reading.StreetTokens, typeAhead && reading.EndsAtQueryEnd) is not { } nameMatch)
            return null;

        var match = ResolveNumber(street, reading, nameMatch.Score);
        return match is null ? null : (match, nameMatch.Fuzzy);
    }

    private static AddressMatch? ResolveNumber(IndexedStreet street, Reading reading, double score)
    {
        var candidates = (IEnumerable<HouseNumber>)street.HouseNumbers;
        if (reading.Hamlet is not null)
        {
            if (street.Street.Hamlets.Count == 0)
                score -= UncheckedHamletPenalty;
            else if (street.Street.Hamlets.Contains(reading.Hamlet))
                candidates = candidates.Where(h => h.Hamlet == reading.Hamlet);
            else
                score -= MismatchedPlacePenalty;
        }

        if (reading.PostalCode is not null && street.HouseNumbers.Count > 0)
        {
            if (street.HouseNumbers.Any(h => h.PostalCode == reading.PostalCode))
                candidates = candidates.Where(h => h.PostalCode == reading.PostalCode);
            else
                score -= MismatchedPlacePenalty;
        }

        if (reading.Number is not { } number)
            return Build(AddressMatchType.Street, score, street.Street, null);

        var sameNumber = candidates.Where(h => h.Number == number).ToList();
        if (sameNumber.Count == 0)
            return Build(AddressMatchType.Street, score * NumberNotFoundFactor, street.Street, null);

        var exact = sameNumber.FirstOrDefault(h => SameSuffix(h.Suffix, reading.Suffix));
        if (exact is not null)
            return Build(AddressMatchType.Exact, score, street.Street, exact);

        // The plain number when it exists, otherwise the first suffixed one ("12" → "12/A").
        var closest = sameNumber
            .OrderBy(h => h.Suffix is null ? 0 : 1)
            .ThenBy(h => h.Suffix, StringComparer.Ordinal)
            .First();
        return Build(AddressMatchType.NumberOnly, score * NumberOnlyFactor, street.Street, closest);
    }

    private static AddressMatch Build(AddressMatchType type, double score, Street street, HouseNumber? houseNumber) =>
        new(type, Math.Round(Math.Clamp(score, 0, 1), 3), street, houseNumber, AddressLabel.Format(street, houseNumber));

    private static bool SameSuffix(string? official, string? requested) =>
        string.Equals(official ?? string.Empty, requested ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    // Every plausible way to read the query: which tokens are the house number (and its suffix), the
    // hamlet, the postal code and fillers like "Trento", the rest being the street name.
    private IEnumerable<Reading> Readings(IReadOnlyList<string> tokens)
    {
        var all = tokens.Select((text, index) => new QueryToken(text, index)).ToList();
        var lastIndex = all.Count - 1;

        var postalCode = tokens.FirstOrDefault(IsPostalCode);
        var withoutPostalCode = all.Where(t => !IsPostalCode(t.Text)).ToList();

        var hamletOptions = new List<(List<QueryToken> Tokens, string? Hamlet)> { (withoutPostalCode, null) };
        foreach (var (phrase, hamlet) in _hamletPhrases)
        {
            var start = IndexOf(withoutPostalCode, phrase);
            if (start >= 0)
            {
                var rest = withoutPostalCode.Take(start).Concat(withoutPostalCode.Skip(start + phrase.Length)).ToList();
                hamletOptions.Add((rest, hamlet));
            }
        }

        foreach (var (hamletTokens, hamlet) in hamletOptions)
        {
            var fillerOptions = new List<List<QueryToken>> { hamletTokens };
            if (hamletTokens.Any(t => Fillers.Contains(t.Text)))
                fillerOptions.Add(hamletTokens.Where(t => !Fillers.Contains(t.Text)).ToList());

            foreach (var rest in fillerOptions)
            {
                foreach (var reading in NumberReadings(rest, hamlet, postalCode, lastIndex))
                    yield return reading;
            }
        }
    }

    private static IEnumerable<Reading> NumberReadings(
        List<QueryToken> tokens, string? hamlet, string? postalCode, int queryLastIndex)
    {
        if (tokens.Count == 0)
            yield break;

        Reading Make(List<QueryToken> street, int? number, string? suffix) =>
            new(street.Select(t => t.Text).ToList(), street.Count > 0 && street[^1].Index == queryLastIndex,
                number, suffix, hamlet, postalCode);

        // No house number: all tokens name the street ("via 4 novembre").
        yield return Make(tokens, null, null);

        // House number at the end, possibly followed by its suffix ("roma 12", "belenzani 12 a", "abba 2/1").
        var last = tokens.Count - 1;
        if (last > 0 && IsHouseNumber(tokens[last].Text))
            yield return Make(tokens[..last], int.Parse(tokens[last].Text), null);

        if (last > 1 && IsHouseNumber(tokens[last - 1].Text) && IsSuffix(tokens[last].Text))
            yield return Make(tokens[..(last - 1)], int.Parse(tokens[last - 1].Text), tokens[last].Text.ToUpperInvariant());

        // House number first ("12 via roma").
        if (last > 0 && IsHouseNumber(tokens[0].Text) && !AddressText.IsNumeric(tokens[1].Text))
            yield return Make(tokens[1..], int.Parse(tokens[0].Text), null);
    }

    private static bool IsHouseNumber(string token) =>
        AddressText.IsNumeric(token) && token.Length <= MaxHouseNumberDigits && token[0] != '0';

    private static bool IsSuffix(string token) =>
        (token.Length == 1 && char.IsAsciiLetter(token[0])) ||
        (AddressText.IsNumeric(token) && token.Length <= 2) ||
        token is "bis" or "ter";

    private static bool IsPostalCode(string token) =>
        token.Length == 5 && token.StartsWith("381", StringComparison.Ordinal) && AddressText.IsNumeric(token);

    private static int IndexOf(List<QueryToken> tokens, string[] phrase)
    {
        for (var i = 0; i + phrase.Length <= tokens.Count; i++)
        {
            var found = true;
            for (var j = 0; j < phrase.Length && found; j++)
                found = tokens[i + j].Text == phrase[j];
            if (found)
                return i;
        }

        return -1;
    }

    private sealed record IndexedStreet(Street Street, StreetName Name, List<HouseNumber> HouseNumbers);

    private readonly record struct QueryToken(string Text, int Index);

    // One way to read the query. EndsAtQueryEnd: the street's last word is the last word typed, so it may
    // be incomplete.
    private sealed record Reading(
        List<string> StreetTokens,
        bool EndsAtQueryEnd,
        int? Number,
        string? Suffix,
        string? Hamlet,
        string? PostalCode);
}
