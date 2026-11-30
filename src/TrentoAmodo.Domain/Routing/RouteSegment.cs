namespace TrentoAmodo.Domain.Routing;

/// <summary>A piece of a route along a single street, oriented in the direction of travel.</summary>
public sealed record RouteSegment
{
    public RouteSegment(string? streetName, IReadOnlyList<GeoPoint> path, double lengthMeters, SegmentConditions conditions)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(conditions);
        if (path.Count < 2)
            throw new ArgumentException("A segment needs at least two points.", nameof(path));
        if (!double.IsFinite(lengthMeters) || lengthMeters < 0)
            throw new ArgumentOutOfRangeException(nameof(lengthMeters), lengthMeters, "Length must be finite and non-negative.");

        StreetName = streetName;
        Path = path;
        LengthMeters = lengthMeters;
        Conditions = conditions;
    }

    public string? StreetName { get; }

    public IReadOnlyList<GeoPoint> Path { get; }

    public double LengthMeters { get; }

    public SegmentConditions Conditions { get; }
}
