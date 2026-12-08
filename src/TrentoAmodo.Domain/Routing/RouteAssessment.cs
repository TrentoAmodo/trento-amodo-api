namespace TrentoAmodo.Domain.Routing;

/// <summary>How well a route satisfies one preference.</summary>
/// <param name="Preference">The preference assessed.</param>
/// <param name="Share">Share of the route length that satisfies it, in [0, 1] (e.g. 0.9 = "90% well-lit").</param>
/// <param name="DataCoverage">
/// Share of the route length for which the underlying data is available, in [0, 1]. Below 1, the share is
/// partly an estimate.
/// </param>
public sealed record PreferenceAssessment(RoutePreference Preference, double Share, double DataCoverage);

/// <summary>Something the user should know about a route, typically a preference it can't fully honor.</summary>
public enum RouteWarning
{
    /// <summary>Step-free was requested, but the route still takes stairs (no alternative connects).</summary>
    StepsOnRoute,

    /// <summary>Step-free was requested, but the route passes a mapped barrier.</summary>
    BarrierOnRoute,

    /// <summary>Step-free was requested, but the route has stretches steeper than 8%.</summary>
    SteepSections,

    /// <summary>Elevation data doesn't cover the whole route: climbs, grades and time are partly estimated.</summary>
    IncompleteElevationData,
}

/// <summary>Business rules that judge a route against the preferences.</summary>
public static class RouteAssessment
{
    /// <summary>Grade above which a stretch is considered steep for wheelchairs (ramps: 5-8%).</summary>
    public const double SteepGrade = 0.08;

    /// <summary>Grade up to which a stretch counts as flat.</summary>
    public const double FlatGrade = 0.05;

    public static PreferenceAssessment Assess(Route route, RoutePreference preference)
    {
        ArgumentNullException.ThrowIfNull(route);

        var elevationCoverage = route.ShareWhere(s => s.Conditions.HasElevation);

        return preference switch
        {
            RoutePreference.Brighter => new(preference, route.WeightedShare(s => s.Conditions.Lit), 1),
            RoutePreference.Shadier => new(preference, route.WeightedShare(s => s.Conditions.Shade), 1),
            // Zoning class 3 or lower, and not along a main road.
            RoutePreference.Quieter => new(preference,
                route.ShareWhere(s => s.Conditions.Noise <= 0.4 && s.Conditions.Traffic < 0.5), 1),
            RoutePreference.Safer => new(preference,
                route.ShareWhere(s => s.Conditions.Danger < 0.25 && s.Conditions.Traffic < 0.7), 1),
            RoutePreference.Flatter => new(preference,
                route.ShareWhere(s => s.Conditions.MaxGrade <= FlatGrade), elevationCoverage),
            RoutePreference.StepFree => new(preference,
                route.ShareWhere(IsStepFree), elevationCoverage),
            _ => throw new ArgumentOutOfRangeException(nameof(preference), preference, "Unknown route preference."),
        };
    }

    public static IReadOnlyList<PreferenceAssessment> AssessAll(Route route) =>
        Enum.GetValues<RoutePreference>().Select(p => Assess(route, p)).ToList();

    public static IReadOnlyList<RouteWarning> WarningsFor(Route route, RouteOptions options)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(options);

        var warnings = new List<RouteWarning>();
        if (options.Has(RoutePreference.StepFree))
        {
            if (route.Segments.Any(s => s.IsSteps))
                warnings.Add(RouteWarning.StepsOnRoute);
            if (route.Segments.Any(s => s.Conditions.HasBarrier))
                warnings.Add(RouteWarning.BarrierOnRoute);
            if (route.Segments.Any(s => s.Conditions.MaxGrade > SteepGrade))
                warnings.Add(RouteWarning.SteepSections);
        }

        if ((options.Has(RoutePreference.StepFree) || options.Has(RoutePreference.Flatter))
            && route.ShareWhere(s => s.Conditions.HasElevation) < 0.9)
            warnings.Add(RouteWarning.IncompleteElevationData);

        return warnings;
    }

    private static bool IsStepFree(RouteSegment segment) =>
        !segment.IsSteps
        && !segment.Conditions.HasBarrier
        && segment.Conditions.MaxGrade <= SteepGrade
        && segment.Conditions.Rough < 0.7;
}
