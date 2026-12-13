using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Routing;

/// <summary>What a segment is, as walked.</summary>
public enum SegmentKind
{
    /// <summary>A street of the municipal road graph.</summary>
    Street,

    /// <summary>A pedestrian way: footway, path, pedestrian area...</summary>
    Path,

    /// <summary>Stairs.</summary>
    Steps,
}

/// <summary>
/// Conditions along a street segment. Shares and levels are normalized to [0, 1].
/// </summary>
/// <param name="Lit">Share of the segment near a street lamp.</param>
/// <param name="Shade">Share of the segment near trees.</param>
/// <param name="Noise">Acoustic exposure (0 = quiet, 1 = loud).</param>
/// <param name="Danger">Road incident density (0 = none, 1 = among the worst).</param>
/// <param name="Traffic">Motor traffic, from the road hierarchy (0 = none, 1 = state/provincial road).</param>
/// <param name="MaxGrade">Steepest stretch, as a ratio (0.08 = 8%).</param>
/// <param name="Rough">Surface difficulty for wheels (0 = smooth, 1 = unsuitable).</param>
/// <param name="HasBarrier">A barrier a wheelchair can't pass (raised kerb, blocks...) is on the segment.</param>
/// <param name="HasElevation">Elevation data covers the segment (otherwise grades and climbs are unknown and taken as flat).</param>
public sealed record SegmentConditions(
    double Lit,
    double Shade,
    double Noise,
    double Danger,
    double Traffic,
    double MaxGrade,
    double Rough,
    bool HasBarrier,
    bool HasElevation);

/// <summary>A piece of a route along a single street or way, oriented in the direction of travel.</summary>
public sealed record RouteSegment
{
    public RouteSegment(
        SegmentKind kind,
        string? name,
        IReadOnlyList<GeoPoint> path,
        double lengthMeters,
        TimeSpan duration,
        double ascentMeters,
        double descentMeters,
        SegmentConditions conditions)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(conditions);
        if (path.Count < 2)
            throw new ArgumentException("A segment needs at least two points.", nameof(path));
        RequireNonNegative(lengthMeters, nameof(lengthMeters));
        RequireNonNegative(ascentMeters, nameof(ascentMeters));
        RequireNonNegative(descentMeters, nameof(descentMeters));
        if (duration < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration), duration, "Duration must be non-negative.");

        Kind = kind;
        Name = name;
        Path = path;
        LengthMeters = lengthMeters;
        Duration = duration;
        AscentMeters = ascentMeters;
        DescentMeters = descentMeters;
        Conditions = conditions;
    }

    public SegmentKind Kind { get; }

    public string? Name { get; }

    public IReadOnlyList<GeoPoint> Path { get; }

    public double LengthMeters { get; }

    /// <summary>Walking time in the direction of travel (slope-aware).</summary>
    public TimeSpan Duration { get; }

    public double AscentMeters { get; }

    public double DescentMeters { get; }

    public SegmentConditions Conditions { get; }

    public bool IsSteps => Kind == SegmentKind.Steps;

    private static void RequireNonNegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0)
            throw new ArgumentOutOfRangeException(name, value, "Value must be finite and non-negative.");
    }
}
