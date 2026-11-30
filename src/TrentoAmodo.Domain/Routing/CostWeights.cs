namespace TrentoAmodo.Domain.Routing;

/// <summary>
/// Penalty multipliers applied by the path-finding engine to each street segment:
/// <c>cost = length * (1 + Unlit*(1-lit) + Unshaded*(1-shade) + Noise*noise + Danger*danger + Traffic*traffic)</c>,
/// where every condition is in [0, 1] (see <see cref="SegmentConditions"/>).
/// A weight of 2 means a segment that fully fails that criterion "feels" three times as long as it is.
/// </summary>
public sealed record CostWeights
{
    public CostWeights(double unlit, double unshaded, double noise, double danger, double traffic)
    {
        Unlit = RequireNonNegative(unlit, nameof(unlit));
        Unshaded = RequireNonNegative(unshaded, nameof(unshaded));
        Noise = RequireNonNegative(noise, nameof(noise));
        Danger = RequireNonNegative(danger, nameof(danger));
        Traffic = RequireNonNegative(traffic, nameof(traffic));
    }

    public static CostWeights ShortestPath { get; } = new(0, 0, 0, 0, 0);

    public double Unlit { get; }

    public double Unshaded { get; }

    public double Noise { get; }

    public double Danger { get; }

    public double Traffic { get; }

    private static double RequireNonNegative(double value, string name) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "Cost weights must be finite and non-negative.");
}
