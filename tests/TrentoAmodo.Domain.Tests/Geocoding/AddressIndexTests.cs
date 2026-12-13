using TrentoAmodo.Domain.Geocoding;
using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Tests.Geocoding;

/// <summary>
/// Search behavior on a small catalogue of real Trento street names, chosen for the traps they set
/// (initials, abbreviations, digits in names, suffixes, hamlets, look-alike names).
/// </summary>
public class AddressIndexTests
{
    private static readonly AddressIndex Index = BuildIndex();

    [Theory]
    // Form never decides: case, punctuation, commas, abbreviations, accents.
    [InlineData("via roma 18", "Via Roma 18, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("Via Roma, 18", "Via Roma 18, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("VIA ROMA,18.", "Via Roma 18, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("18 via roma", "Via Roma 18, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("via roma 18 trento", "Via Roma 18, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("p.zza battisti 12", "Piazza C. Battisti 12, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("piazza cesare battisti", "Piazza C. Battisti, Trento", AddressMatchType.Street)]
    [InlineData("località gardolo", "Località Gardolo, Trento", AddressMatchType.Street)]
    [InlineData("vicolo beato stefano bellesini", "Vicolo Beato Stef. Bellesini, Trento", AddressMatchType.Street)]
    [InlineData("piazza santa maria maggiore", "Piazza S. Maria Maggiore, Trento", AddressMatchType.Street)]
    [InlineData("piazza silvio pellico", "Piazza S. Pellico, Trento", AddressMatchType.Street)]
    // Digits and number words inside street names.
    [InlineData("via 4 novembre 7", "Via 4 Novembre 7, 38121 Trento (Gardolo)", AddressMatchType.Exact)]
    [InlineData("via quattro novembre", "Via 4 Novembre, Trento (Gardolo)", AddressMatchType.Street)]
    [InlineData("piazzetta 2 settembre 1943", "Piazzetta Due Settembre 1943, Trento", AddressMatchType.Street)]
    // House number suffixes.
    [InlineData("via abba 2/1", "Via C. Abba 2/1, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("via kofler 12a", "Via B. Kofler 12/A, 38121 Trento (Cognola)", AddressMatchType.Exact)]
    [InlineData("via kofler 12 A", "Via B. Kofler 12/A, 38121 Trento (Cognola)", AddressMatchType.Exact)]
    [InlineData("via kofler 12", "Via B. Kofler 12/A, 38121 Trento (Cognola)", AddressMatchType.NumberOnly)]
    [InlineData("via belenzani 12/b", "Via R. Belenzani 12, 38122 Trento", AddressMatchType.NumberOnly)]
    // A missing house number falls back to the street, never to another street with that number.
    [InlineData("via orsi 10", "Via P. Orsi, Trento", AddressMatchType.Street)]
    // Small typos.
    [InlineData("via belenzzani 12", "Via R. Belenzani 12, 38122 Trento", AddressMatchType.Exact)]
    [InlineData("via grazoli 25", "Via Don Giuseppe Grazioli 25, 38122 Trento", AddressMatchType.Exact)]
    // Hamlets and postal codes.
    [InlineData("via brenz 1 povo", "Via Brenz 1, 38123 Trento (Povo)", AddressMatchType.Exact)]
    [InlineData("via al bersalio baselga del bondone", "Via al Bersalio, Trento (Baselga del Bondone)", AddressMatchType.Street)]
    [InlineData("via grazioli 25 38122", "Via Don Giuseppe Grazioli 25, 38122 Trento", AddressMatchType.Exact)]
    // Hamlet and municipality names that are part of a street name.
    [InlineData("povo", "Povo, Trento", AddressMatchType.Street)]
    [InlineData("via antonio da trento", "Via Antonio da Trento, Trento", AddressMatchType.Street)]
    public void Search_finds_the_address(string query, string expectedLabel, AddressMatchType expectedType)
    {
        var first = Assert.IsType<AddressMatch>(Index.Search(query).FirstOrDefault());

        Assert.Equal(expectedLabel, first.Label);
        Assert.Equal(expectedType, first.Type);
    }

    [Theory]
    [InlineData("via inesistente 5")]
    [InlineData("asdfgh qwerty")]
    [InlineData("via")]
    [InlineData("piazza")]
    [InlineData("  , . ")]
    // Initials alone never identify a street.
    [InlineData("via c")]
    public void Search_returns_nothing_for_unknown_addresses(string query)
    {
        Assert.Empty(Index.Search(query));
    }

    [Fact]
    public void Search_never_matches_a_street_through_an_initial_alone()
    {
        // "B." of VIA B. KOFLER must not stand for "belenzani"; "R." of VIA R. BELENZANI must not stand for
        // "romagnosi".
        Assert.All(Index.Search("via belenzani 12"), m => Assert.Equal("VIA R. BELENZANI", m.Street.Name));
        Assert.All(Index.Search("via g.d. romagnosi 5"), m => Assert.Equal("VIA G.D. ROMAGNOSI", m.Street.Name));
    }

    [Fact]
    public void Search_prefers_exact_words_to_typos()
    {
        var results = Index.Search("via orsi 10");

        Assert.DoesNotContain(results, m => m.Street.Name == "VIA DEGLI ORBI");
    }

    [Fact]
    public void Search_suggests_completions_while_typing_but_not_once_the_word_is_complete()
    {
        Assert.Contains(Index.Search("via roma"), m => m.Street.Name == "VIA G.D. ROMAGNOSI");
        Assert.DoesNotContain(Index.Search("via roma "), m => m.Street.Name == "VIA G.D. ROMAGNOSI");
        Assert.DoesNotContain(Index.Search("via roma trento"), m => m.Street.Name == "VIA G.D. ROMAGNOSI");
        Assert.Equal("VIA ROMA", Index.Search("via roma").First().Street.Name);
    }

    [Fact]
    public void Search_ranks_a_street_in_the_wrong_hamlet_below_full_matches()
    {
        var wrongHamlet = Assert.Single(Index.Search("via roma 3 povo"));
        var right = Index.Search("via roma 3").First();

        Assert.Equal(AddressMatchType.Exact, wrongHamlet.Type);
        Assert.True(wrongHamlet.Score < right.Score);
    }

    [Fact]
    public void Search_ranks_the_shorter_name_first_on_ties()
    {
        var results = Index.Search("piazza dante");

        Assert.Equal(["PIAZZA DANTE", "GIARDINO DI PIAZZA DANTE"], results.Select(m => m.Street.Name));
    }

    [Fact]
    public void Search_locates_house_numbers_at_their_entrance_and_streets_on_the_street()
    {
        var number = Index.Search("via roma 18").First();
        var street = Index.Search("via roma").First();

        Assert.Equal(number.HouseNumber!.Location, number.Location);
        Assert.Equal(street.Street.Location, street.Location);
        Assert.Null(street.HouseNumber);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(AddressIndex.MaxLimit + 1)]
    public void Search_rejects_an_invalid_limit(int limit)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Index.Search("via roma", limit));
    }

    [Fact]
    public void Search_honors_the_limit()
    {
        Assert.Single(Index.Search("via ro", limit: 1));
    }

    [Fact]
    public void Nearest_finds_the_house_number_at_the_point()
    {
        var target = Index.Search("via brenz 1").First().HouseNumber!;

        var nearest = Assert.IsType<NearestAddress>(Index.Nearest(target.Location));

        Assert.Equal(target, nearest.HouseNumber);
        Assert.Equal("VIA BRENZ", nearest.Street.Name);
        Assert.Equal("Via Brenz 1, 38123 Trento (Povo)", nearest.Label);
        Assert.Equal(0, nearest.DistanceMeters, precision: 3);
    }

    [Fact]
    public void Nearest_finds_the_closest_house_number_a_few_meters_away()
    {
        var target = Index.Search("via roma 18").First().HouseNumber!;
        // About 20 m north of the entrance: still closer to it than to any other house number.
        var point = new GeoPoint(target.Location.Latitude + 0.00018, target.Location.Longitude);

        var nearest = Assert.IsType<NearestAddress>(Index.Nearest(point));

        Assert.Equal(target, nearest.HouseNumber);
        Assert.InRange(nearest.DistanceMeters, 19, 21);
    }

    [Fact]
    public void Nearest_returns_nothing_beyond_the_maximum_distance()
    {
        var target = Index.Search("via roma 18").First().HouseNumber!;
        var point = new GeoPoint(target.Location.Latitude - 0.01, target.Location.Longitude - 0.01);

        Assert.Null(Index.Nearest(point));
        Assert.Null(Index.Nearest(point, maxDistanceMeters: 50));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(AddressIndex.MaxNearestDistanceMeters + 1)]
    [InlineData(double.NaN)]
    public void Nearest_rejects_an_invalid_maximum_distance(double maxDistanceMeters)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Index.Nearest(new GeoPoint(46, 11), maxDistanceMeters));
    }

    private static AddressIndex BuildIndex()
    {
        var streets = new List<Street>();
        var numbers = new List<HouseNumber>();
        var nextId = 1;

        void Add(string name, string hamlet, string postalCode, params string[] houseNumbers)
        {
            var code = streets.Count + 1;
            var location = new GeoPoint(46 + code / 1000.0, 11 + code / 1000.0);
            streets.Add(new Street(code, name, houseNumbers.Length > 0 ? [hamlet] : [], location));
            foreach (var text in houseNumbers)
            {
                var parts = text.Split('/');
                numbers.Add(new HouseNumber(
                    Id: nextId++,
                    StreetCode: code,
                    Number: int.Parse(parts[0]),
                    Suffix: parts.Length > 1 ? parts[1] : null,
                    NumberText: text,
                    OfficialLabel: $"{name}, {text}",
                    PostalCode: postalCode,
                    Hamlet: hamlet,
                    Location: new GeoPoint(location.Latitude + nextId / 1e6, location.Longitude)));
            }
        }

        Add("VIA ROMA", "Trento", "38122", "3", "18");
        Add("VIA G.D. ROMAGNOSI", "Trento", "38122", "5", "18");
        Add("PIAZZA C. BATTISTI", "Trento", "38122", "12");
        Add("VIA R. BELENZANI", "Trento", "38122", "12");
        Add("VIA B. KOFLER", "Cognola", "38121", "12/A");
        Add("VIA 4 NOVEMBRE", "Gardolo", "38121", "7", "21/1");
        Add("CORSO 3 NOVEMBRE", "Trento", "38122");
        Add("VIA P. ORSI", "Trento", "38122", "3");
        Add("VIA DEGLI ORBI", "Trento", "38122", "10");
        Add("VIA C. ABBA", "Trento", "38122", "2/1", "4");
        Add("VIA A. GRAMSCI", "Trento", "38123", "2/1");
        Add("VIA BRENZ", "Povo", "38123", "1");
        Add("LOCALITA' GARDOLO", "Gardolo", "38121");
        Add("VIC. BEATO STEF.BELLESINI", "Trento", "38122");
        Add("PIAZZA S. MARIA MAGGIORE", "Trento", "38122");
        Add("PIAZZA S. PELLICO", "Trento", "38122");
        Add("P.TTA DUE SETTEMBRE 1943", "Trento", "38122");
        Add("VIA ANTONIO DA TRENTO", "Trento", "38122");
        Add("POVO", "Povo", "38123");
        Add("VIA DON GIUSEPPE GRAZIOLI", "Trento", "38122", "25");
        Add("VIA AL BERSALIO", "Baselga del Bondone", "38123", "1");
        Add("PIAZZA DANTE", "Trento", "38122");
        Add("GIARDINO DI PIAZZA DANTE", "Trento", "38122");

        return new AddressIndex(streets, numbers);
    }
}
