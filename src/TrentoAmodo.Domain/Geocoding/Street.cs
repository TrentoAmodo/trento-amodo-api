using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Geocoding;

/// <summary>A street of the municipal street directory.</summary>
/// <param name="Code">Official street code.</param>
/// <param name="Name">Official name, as written by the municipality ("PIAZZA C. BATTISTI").</param>
/// <param name="Hamlets">Hamlets its house numbers belong to (empty when it has none).</param>
/// <param name="Location">A point on the street, used when no house number is requested or found.</param>
public sealed record Street(int Code, string Name, IReadOnlyList<string> Hamlets, GeoPoint Location);
