namespace TrentoAmodo.Domain.Geocoding;

/// <summary>The house number closest to a point (reverse geocoding).</summary>
/// <param name="Street">The street of the house number.</param>
/// <param name="HouseNumber">The closest house number.</param>
/// <param name="Label">Human-readable address ("Via Roma 18, 38122 Trento").</param>
/// <param name="DistanceMeters">Distance from the point to the house number entrance.</param>
public sealed record NearestAddress(Street Street, HouseNumber HouseNumber, string Label, double DistanceMeters);
