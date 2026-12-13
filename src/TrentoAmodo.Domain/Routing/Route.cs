using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Routing;

/// <summary>A planned walking route.</summary>
public sealed class Route
{
    private Route(IReadOnlyList<GeoPoint> path, IReadOnlyList<RouteSegment> segments)
    {
        Path = path;
        Segments = segments;
        LengthMeters = segments.Sum(s => s.LengthMeters);
        Duration = TimeSpan.FromTicks(segments.Sum(s => s.Duration.Ticks));
        AscentMeters = segments.Sum(s => s.AscentMeters);
        DescentMeters = segments.Sum(s => s.DescentMeters);
    }

    /// <summary>The whole route as a single polyline, from origin to destination.</summary>
    public IReadOnlyList<GeoPoint> Path { get; }

    public IReadOnlyList<RouteSegment> Segments { get; }

    public double LengthMeters { get; }

    /// <summary>Estimated walking time, slope-aware.</summary>
    public TimeSpan Duration { get; }

    public double AscentMeters { get; }

    public double DescentMeters { get; }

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

        return new Route(path, segments);
    }

    /// <summary>Share of the route length for which <paramref name="predicate"/> holds, in [0, 1].</summary>
    public double ShareWhere(Func<RouteSegment, bool> predicate) => WeightedShare(s => predicate(s) ? 1 : 0);

    /// <summary>Length-weighted average of <paramref name="value"/> over the segments.</summary>
    public double WeightedShare(Func<RouteSegment, double> value) =>
        LengthMeters > 0 ? Segments.Sum(s => value(s) * s.LengthMeters) / LengthMeters : 0;

    /// <summary>
    /// Whether two routes follow essentially the same streets: at least <paramref name="threshold"/> of the
    /// length of each runs within <paramref name="toleranceMeters"/> of the other (so a sidewalk and the
    /// street it runs along count as the same way).
    /// </summary>
    public bool IsSimilarTo(Route other, double threshold = 0.85, double toleranceMeters = 15)
    {
        ArgumentNullException.ThrowIfNull(other);

        return OverlapShare(this, other, toleranceMeters) >= threshold
            && OverlapShare(other, this, toleranceMeters) >= threshold;
    }

    // Share of a's length whose segment midpoints lie within tolerance of b.
    private static double OverlapShare(Route a, Route b, double toleranceMeters)
    {
        var projection = new LocalProjection(a.Path[0]);
        var bPoints = b.Path.Select(projection.Project).ToArray();
        var aPoints = a.Path.Select(projection.Project).ToArray();

        double total = 0, overlapping = 0;
        for (var i = 1; i < aPoints.Length; i++)
        {
            var length = Distance(aPoints[i - 1], aPoints[i]);
            var midpoint = ((aPoints[i - 1].X + aPoints[i].X) / 2, (aPoints[i - 1].Y + aPoints[i].Y) / 2);
            total += length;
            if (DistanceToPolyline(midpoint, bPoints) <= toleranceMeters)
                overlapping += length;
        }

        return total > 0 ? overlapping / total : 1;
    }

    private static double DistanceToPolyline((double X, double Y) point, (double X, double Y)[] line)
    {
        if (line.Length == 1)
            return Distance(point, line[0]);

        var best = double.MaxValue;
        for (var i = 1; i < line.Length; i++)
            best = Math.Min(best, DistanceToSegment(point, line[i - 1], line[i]));
        return best;
    }

    private static double DistanceToSegment((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var lengthSquared = dx * dx + dy * dy;
        var t = lengthSquared > 0 ? Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared, 0, 1) : 0;
        return Distance(p, (a.X + t * dx, a.Y + t * dy));
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // Equirectangular projection to meters around a reference point: accurate enough within a city.
    private readonly struct LocalProjection(GeoPoint origin)
    {
        private const double MetersPerDegree = 111_320;
        private readonly double _cosLatitude = Math.Cos(origin.Latitude * Math.PI / 180);

        public (double X, double Y) Project(GeoPoint point) => (
            (point.Longitude - origin.Longitude) * MetersPerDegree * _cosLatitude,
            (point.Latitude - origin.Latitude) * MetersPerDegree);
    }
}
