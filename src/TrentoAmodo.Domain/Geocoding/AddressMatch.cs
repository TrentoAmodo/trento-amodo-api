using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Geocoding;

/// <summary>How precisely a candidate answers the query.</summary>
public enum AddressMatchType
{
    /// <summary>The requested house number exists, suffix included.</summary>
    Exact,

    /// <summary>
    /// The number exists but not with the requested suffix (or the query had no suffix and only suffixed
    /// numbers exist, e.g. "12" → "12/A").
    /// </summary>
    NumberOnly,

    /// <summary>
    /// The street only: the query had no house number, or the requested one doesn't exist on the street.
    /// The location is a point on the street, never an interpolated house number.
    /// </summary>
    Street,
}

/// <summary>A geocoding candidate.</summary>
/// <param name="Type">How precisely it answers the query.</param>
/// <param name="Score">Confidence, from 0 to 1, comparable across the candidates of one search.</param>
/// <param name="Street">The matched street.</param>
/// <param name="HouseNumber">The matched house number, null for <see cref="AddressMatchType.Street"/>.</param>
/// <param name="Label">Human-readable address ("Piazza C. Battisti 12, 38122 Trento").</param>
public sealed record AddressMatch(
    AddressMatchType Type,
    double Score,
    Street Street,
    HouseNumber? HouseNumber,
    string Label)
{
    /// <summary>Where the candidate is: the house number entrance, or a point on the street.</summary>
    public GeoPoint Location => HouseNumber?.Location ?? Street.Location;
}
