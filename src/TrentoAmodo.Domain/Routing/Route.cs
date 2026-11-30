namespace TrentoAmodo.Domain.Routing;

/// <summary>A planned walking route, with a summary of the conditions along it.</summary>
public sealed class Route
{
    /// <summary>Average walking speed used to estimate the duration (4.5 km/h).</summary>
    public const double WalkingSpeedMetersPerSecond = 4.5 * 1000 / 3600;

    private Route(IReadOnlyList<GeoPoint> path, IReadOnlyList<RouteSegment> segments, double lengthMeters, RouteSummary summary)
    {
        Path = path;
        Segments = segments;
        LengthMeters = lengthMeters;
        Summary = summary;
    }

    /// <summary>The whole route as a single polyline, from origin to destination.</summary>
    public IReadOnlyList<GeoPoint> Path { get; }

    public IReadOnlyList<RouteSegment> Segments { get; }

    public double LengthMeters { get; }

    public TimeSpan EstimatedDuration => TimeSpan.FromSeconds(LengthMeters / WalkingSpeedMetersPerSecond);

    public RouteSummary Summary { get; }

    /// <summary>Builds a route from consecutive segments (each one starting where the previous ends).</summary>
    public static Route FromSegments(IReadOnlyList<RouteSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        if (segments.Count == 0)
            throw new ArgumentException("A route needs at least one segment.", nameof(segments));

        var path = new List<GeoPoint>();
        foreach (var point in segments.SelectMany(s => s.Path))
        {
            // Consecutive segments share their junction point: keep it once.
            if (path.Count == 0 || path[^1] != point)
                path.Add(point);
        }

        var length = segments.Sum(s => s.LengthMeters);
        double LengthWeighted(Func<SegmentConditions, double> selector) =>
            length > 0 ? segments.Sum(s => selector(s.Conditions) * s.LengthMeters) / length : 0;

        var summary = new RouteSummary(
            LitShare: LengthWeighted(c => c.Lit),
            ShadeShare: LengthWeighted(c => c.Shade),
            AverageNoise: LengthWeighted(c => c.Noise),
            AverageDanger: LengthWeighted(c => c.Danger),
            AverageTraffic: LengthWeighted(c => c.Traffic));

        return new Route(path, segments, length, summary);
    }
}

/// <summary>Length-weighted averages of the segment conditions along a route, each in [0, 1].</summary>
public sealed record RouteSummary(
    double LitShare,
    double ShadeShare,
    double AverageNoise,
    double AverageDanger,
    double AverageTraffic);
