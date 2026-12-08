namespace TrentoAmodo.Domain.Routing;

/// <summary>
/// Business rule that turns route options into path-finding penalties. It is the single place that decides
/// how much detour each preference is worth; the routing engine only applies the result.
/// </summary>
public static class CostWeightPolicy
{
    /// <summary>Extra seconds per meter climbed for <see cref="RoutePreference.Flatter"/>, before the priority factor.</summary>
    public const double ClimbPenaltySecondsPerMeter = 8;

    // Step-free routing: stairs are practically excluded (taken only when nothing else connects), barriers
    // strongly avoided, slopes and rough surfaces weighed progressively.
    private const double StepsPenalty = 100;
    private const double BarrierPenalty = 20;
    private const double SlopePenalty = 3;
    private const double RoughPenalty = 1.5;

    /// <summary>Detour tolerance: with Comfort, a segment fully failing a preference costs 3.5x its time.</summary>
    public static double PriorityFactor(RoutePriority priority) => priority switch
    {
        RoutePriority.Fastest => 0,
        RoutePriority.Balanced => 1,
        RoutePriority.Comfort => 2.5,
        _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, "Unknown route priority."),
    };

    public static CostWeights From(RouteOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var factor = PriorityFactor(options.Priority);
        double When(RoutePreference preference, double weight) => options.Has(preference) ? weight : 0;

        var stepFree = options.Has(RoutePreference.StepFree);

        return new CostWeights(
            unlit: When(RoutePreference.Brighter, factor),
            unshaded: When(RoutePreference.Shadier, factor),
            noise: When(RoutePreference.Quieter, factor),
            danger: When(RoutePreference.Safer, factor),
            // Busy roads are both noisy and less safe: both preferences push away from them, without adding
            // up twice when both are set.
            traffic: Math.Max(When(RoutePreference.Quieter, factor), When(RoutePreference.Safer, factor)) / 2,
            slope: stepFree ? SlopePenalty : 0,
            rough: stepFree ? RoughPenalty : 0,
            steps: stepFree ? StepsPenalty : 0,
            barrier: stepFree ? BarrierPenalty : 0,
            climbSecondsPerMeter: When(RoutePreference.Flatter, ClimbPenaltySecondsPerMeter * factor));
    }
}
