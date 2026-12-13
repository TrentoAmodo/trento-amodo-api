using TrentoAmodo.Domain.Geocoding;
using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Tests.Geocoding;

public class AddressLabelTests
{
    [Theory]
    [InlineData("VIA ROMA", "Via Roma")]
    [InlineData("P.ZZA C. BATTISTI", "Piazza C. Battisti")]
    [InlineData("VIC. BEATO STEF.BELLESINI", "Vicolo Beato Stef. Bellesini")]
    [InlineData("LOCALITA' GARDOLO", "Località Gardolo")]
    [InlineData("LOCALITA LASTE MATTARELLO", "Località Laste Mattarello")]
    [InlineData("VICOLO DELL'ADIGE", "Vicolo dell'Adige")]
    [InlineData("PIAZZA ADAMO D'AROGNO", "Piazza Adamo d'Arogno")]
    [InlineData("VIA DEI MILLE", "Via dei Mille")]
    [InlineData("VIA G.D. ROMAGNOSI", "Via G. D. Romagnosi")]
    [InlineData("VIA F.LLI BRONZETTI", "Via F.lli Bronzetti")]
    [InlineData("II ANDRONA BORGONUOVO", "II Androna Borgonuovo")]
    [InlineData("VIA RAGAZZI DEL '99", "Via Ragazzi del '99")]
    [InlineData("LUNGADIGE SAN NICOLO'", "Lungadige San Nicolò")]
    public void FormatStreet_title_cases_and_expands_the_street_type(string official, string expected)
    {
        Assert.Equal(expected, AddressLabel.FormatStreet(official));
    }

    [Fact]
    public void Format_includes_house_number_postal_code_and_hamlet_outside_the_city()
    {
        var point = new GeoPoint(46.07, 11.12);
        var street = new Street(1, "VIA BRENZ", ["Povo"], point);
        var number = new HouseNumber(1, 1, 1, null, "1", "VIA BRENZ, 1", "38123", "Povo", point);

        Assert.Equal("Via Brenz 1, 38123 Trento (Povo)", AddressLabel.Format(street, number));
        Assert.Equal("Via Brenz, Trento (Povo)", AddressLabel.Format(street, null));
    }

    [Fact]
    public void Format_omits_the_hamlet_in_the_city()
    {
        var point = new GeoPoint(46.07, 11.12);
        var street = new Street(1, "VIA ROMA", ["Trento"], point);
        var number = new HouseNumber(1, 1, 18, null, "18", "VIA ROMA, 18", "38122", "Trento", point);

        Assert.Equal("Via Roma 18, 38122 Trento", AddressLabel.Format(street, number));
    }
}
