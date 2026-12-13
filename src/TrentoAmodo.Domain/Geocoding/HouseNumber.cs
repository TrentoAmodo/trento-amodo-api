using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Geocoding;

/// <summary>An official house number.</summary>
/// <param name="Id">Identifier in the dataset.</param>
/// <param name="StreetCode">Code of the <see cref="Street"/> it belongs to.</param>
/// <param name="Number">Numeric part ("12" for "12/A").</param>
/// <param name="Suffix">Letter or number after it ("A", "1"), or null.</param>
/// <param name="NumberText">Full official house number ("12/A").</param>
/// <param name="OfficialLabel">Official label ("VIA ROMA, 18").</param>
/// <param name="PostalCode">Postal code (CAP).</param>
/// <param name="Hamlet">Hamlet (sobborgo), e.g. "Trento", "Povo".</param>
/// <param name="Location">Position of the entrance.</param>
public sealed record HouseNumber(
    int Id,
    int StreetCode,
    int Number,
    string? Suffix,
    string NumberText,
    string OfficialLabel,
    string PostalCode,
    string Hamlet,
    GeoPoint Location);
