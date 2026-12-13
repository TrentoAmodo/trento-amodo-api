using TrentoAmodo.Domain.Geocoding;

namespace TrentoAmodo.Domain.Tests.Geocoding;

public class AddressTextTests
{
    [Theory]
    [InlineData("PIAZZA C. BATTISTI", "piazza c battisti")]
    [InlineData("P.ZZA C.BATTISTI", "piazza c battisti")]
    [InlineData("  Piazza, C.   Battisti!! ", "piazza c battisti")]
    [InlineData("pzza c battisti", "piazza c battisti")]
    [InlineData("VIC. BEATO STEF.BELLESINI", "vicolo beato stef bellesini")]
    [InlineData("LOCALITA' GARDOLO", "localita gardolo")]
    [InlineData("Località Gardolo", "localita gardolo")]
    [InlineData("P.TTA DUE SETTEMBRE 1943", "piazzetta 2 settembre 1943")]
    [InlineData("via quattro novembre", "via 4 novembre")]
    [InlineData("VIA F.LLI BRONZETTI", "via fratelli bronzetti")]
    [InlineData("VIA DELL'ADIGE", "via dell adige")]
    [InlineData("VIA RAGAZZI DEL '99", "via ragazzi del 99")]
    [InlineData("via belenzani 12/a", "via belenzani 12 a")]
    [InlineData("via belenzani 12a", "via belenzani 12 a")]
    [InlineData("SANT'ANNA", "san anna")]
    [InlineData("santa anna", "san anna")]
    [InlineData("V. ROMA", "via roma")]
    [InlineData("VIA V. ALFIERI", "via v alfieri")]
    [InlineData("PIAZZA S. PELLICO", "piazza s pellico")]
    public void Tokenize_normalizes_form(string text, string expected)
    {
        Assert.Equal(expected, string.Join(' ', AddressText.Tokenize(text)));
    }

    [Fact]
    public void Tokenize_returns_nothing_for_blank_text()
    {
        Assert.Empty(AddressText.Tokenize("  ,. "));
        Assert.Empty(AddressText.Tokenize(null));
    }

    [Fact]
    public void TokenizeDetailed_flags_abbreviated_words_only()
    {
        var tokens = AddressText.TokenizeDetailed("VIC. BEATO STEF.BELLESINI");

        Assert.Equal(
            [("vicolo", false), ("beato", false), ("stef", true), ("bellesini", false)],
            tokens.Select(t => (t.Text, t.Abbreviated)));
    }
}
