namespace TrentoAmodo.Domain.Routing;

/// <summary>
/// Business rule that turns user preferences into path-finding penalties. It is the single place that
/// decides how much detour each preference is worth; the routing engine only applies the result.
/// </summary>
public static class CostWeightPolicy
{
    // Detour tolerance per level: with High, a segment that fully fails the criterion costs 4x its length.
    private static double Weight(PreferenceLevel level) => level switch
    {
        PreferenceLevel.Off => 0,
        PreferenceLevel.Low => 0.5,
        PreferenceLevel.Medium => 1.5,
        PreferenceLevel.High => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown preference level."),
    };

    public static CostWeights From(RoutePreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var quiet = Weight(preferences.Quiet);
        var safety = Weight(preferences.Safety);

        return new CostWeights(
            unlit: Weight(preferences.Lighting),
            unshaded: Weight(preferences.Shade),
            noise: quiet,
            danger: safety,
            // Busy roads are both noisy and less safe for pedestrians: both preferences push away from them,
            // without adding up twice when both are set.
            traffic: Math.Max(quiet, safety) / 2);
    }
}
