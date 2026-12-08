namespace TrentoAmodo.Domain.Routing;

/// <summary>
/// Penalties applied by the path-finding engine to each street segment. The base cost is the walking time in
/// the direction of travel; then
/// <c>cost = time * (1 + Unlit*(1-lit) + Unshaded*(1-shade) + Noise*noise + Danger*danger + Traffic*traffic
///                    + Slope*slope + Rough*rough + Steps*isSteps + Barrier*hasBarrier)
///        + ClimbSecondsPerMeter * climb</c>,
/// where every condition is in [0, 1] (see <see cref="SegmentConditions"/>).
/// A multiplier of 2 means a segment that fully fails that criterion "feels" three times as long as it is.
/// </summary>
public sealed record CostWeights
{
    public CostWeights(
        double unlit = 0,
        double unshaded = 0,
        double noise = 0,
        double danger = 0,
        double traffic = 0,
        double slope = 0,
        double rough = 0,
        double steps = 0,
        double barrier = 0,
        double climbSecondsPerMeter = 0)
    {
        Unlit = RequireNonNegative(unlit, nameof(unlit));
        Unshaded = RequireNonNegative(unshaded, nameof(unshaded));
        Noise = RequireNonNegative(noise, nameof(noise));
        Danger = RequireNonNegative(danger, nameof(danger));
        Traffic = RequireNonNegative(traffic, nameof(traffic));
        Slope = RequireNonNegative(slope, nameof(slope));
        Rough = RequireNonNegative(rough, nameof(rough));
        Steps = RequireNonNegative(steps, nameof(steps));
        Barrier = RequireNonNegative(barrier, nameof(barrier));
        ClimbSecondsPerMeter = RequireNonNegative(climbSecondsPerMeter, nameof(climbSecondsPerMeter));
    }

    public static CostWeights FastestPath { get; } = new();

    public double Unlit { get; }

    public double Unshaded { get; }

    public double Noise { get; }

    public double Danger { get; }

    public double Traffic { get; }

    public double Slope { get; }

    public double Rough { get; }

    public double Steps { get; }

    public double Barrier { get; }

    /// <summary>Extra cost, in seconds, per meter climbed.</summary>
    public double ClimbSecondsPerMeter { get; }

    private static double RequireNonNegative(double value, string name) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "Cost weights must be finite and non-negative.");
}
