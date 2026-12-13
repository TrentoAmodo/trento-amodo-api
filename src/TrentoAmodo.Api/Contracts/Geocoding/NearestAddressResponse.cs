using TrentoAmodo.Domain.Geocoding;

namespace TrentoAmodo.Api.Contracts.Geocoding;

/// <summary>The house number closest to the requested point.</summary>
/// <param name="Latitude">WGS84 latitude of the house number entrance.</param>
/// <param name="Longitude">WGS84 longitude of the house number entrance.</param>
/// <param name="DistanceMeters">Distance from the requested point to the entrance.</param>
/// <param name="Label">Human-readable address, e.g. "Via Roma 18, 38122 Trento".</param>
/// <param name="OfficialLabel">Official label of the house number ("VIA ROMA, 18").</param>
/// <param name="StreetCode">Official street code.</param>
/// <param name="Street">Official street name.</param>
/// <param name="HouseNumber">Official house number ("12/A").</param>
/// <param name="PostalCode">Postal code.</param>
/// <param name="Hamlet">Hamlet (sobborgo).</param>
public sealed record NearestAddressResponse(
    double Latitude,
    double Longitude,
    double DistanceMeters,
    string Label,
    string OfficialLabel,
    int StreetCode,
    string Street,
    string HouseNumber,
    string PostalCode,
    string Hamlet)
{
    public static NearestAddressResponse From(NearestAddress nearest)
    {
        var houseNumber = nearest.HouseNumber;
        return new NearestAddressResponse(
            Latitude: Math.Round(houseNumber.Location.Latitude, 7),
            Longitude: Math.Round(houseNumber.Location.Longitude, 7),
            DistanceMeters: Math.Round(nearest.DistanceMeters, 1),
            Label: nearest.Label,
            OfficialLabel: houseNumber.OfficialLabel,
            StreetCode: nearest.Street.Code,
            Street: nearest.Street.Name,
            HouseNumber: houseNumber.NumberText,
            PostalCode: houseNumber.PostalCode,
            Hamlet: houseNumber.Hamlet);
    }
}
