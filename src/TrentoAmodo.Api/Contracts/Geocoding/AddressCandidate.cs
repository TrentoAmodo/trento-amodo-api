using TrentoAmodo.Domain.Geocoding;

namespace TrentoAmodo.Api.Contracts.Geocoding;

/// <summary>An address the query may refer to.</summary>
/// <param name="Latitude">WGS84 latitude of the house number entrance, or of a point on the street.</param>
/// <param name="Longitude">WGS84 longitude.</param>
/// <param name="MatchType">
/// <c>Exact</c>: the requested house number; <c>NumberOnly</c>: the number exists but not with the requested
/// suffix (or only with a suffix); <c>Street</c>: the street only (no number requested, or not found on it).
/// </param>
/// <param name="Score">Confidence from 0 to 1, comparable across the candidates of one search.</param>
/// <param name="Label">Human-readable address, e.g. "Piazza C. Battisti 12, 38122 Trento".</param>
/// <param name="OfficialLabel">Official label of the house number ("PIAZZA C. BATTISTI, 12") or street name.</param>
/// <param name="StreetCode">Official street code.</param>
/// <param name="Street">Official street name.</param>
/// <param name="HouseNumber">Official house number ("12/A"), null for <c>Street</c> matches.</param>
/// <param name="PostalCode">Postal code, null for <c>Street</c> matches.</param>
/// <param name="Hamlet">Hamlet (sobborgo), null when unknown or ambiguous.</param>
public sealed record AddressCandidate(
    double Latitude,
    double Longitude,
    AddressMatchType MatchType,
    double Score,
    string Label,
    string OfficialLabel,
    int StreetCode,
    string Street,
    string? HouseNumber,
    string? PostalCode,
    string? Hamlet)
{
    public static AddressCandidate From(AddressMatch match)
    {
        var houseNumber = match.HouseNumber;
        var location = match.Location;
        return new AddressCandidate(
            Latitude: Math.Round(location.Latitude, 7),
            Longitude: Math.Round(location.Longitude, 7),
            MatchType: match.Type,
            Score: match.Score,
            Label: match.Label,
            OfficialLabel: houseNumber?.OfficialLabel ?? match.Street.Name,
            StreetCode: match.Street.Code,
            Street: match.Street.Name,
            HouseNumber: houseNumber?.NumberText,
            PostalCode: houseNumber?.PostalCode,
            Hamlet: houseNumber?.Hamlet ?? (match.Street.Hamlets.Count == 1 ? match.Street.Hamlets[0] : null));
    }
}
