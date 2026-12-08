namespace TrentoAmodo.Domain.Routing;

/// <summary>Why a candidate route is proposed.</summary>
public enum AlternativeKind
{
    /// <summary>Computed with exactly the options the user chose: the one we suggest.</summary>
    Suggested,

    /// <summary>The quickest walk (keeping step-free if requested): the baseline the others compare to.</summary>
    Fastest,

    /// <summary>The user's preferences with the Comfort priority, for a stronger trade-off.</summary>
    MoreComfortable,

    /// <summary>Only one of the selected preferences (when several are selected).</summary>
    SinglePreference,
}

/// <summary>A set of options to compute an alternative route with.</summary>
public sealed record AlternativeCandidate(AlternativeKind Kind, RouteOptions Options, RoutePreference? Focus = null);

/// <summary>Business rules for proposing alternative routes next to the suggested one.</summary>
public static class RouteAlternatives
{
    /// <summary>The most routes shown to the user.</summary>
    public const int MaxRoutes = 3;

    /// <summary>
    /// Candidates in order of priority: suggested, fastest, more comfortable, then one per selected preference.
    /// Duplicate options are removed; duplicate resulting routes are removed by the caller.
    /// </summary>
    public static IReadOnlyList<AlternativeCandidate> CandidatesFor(RouteOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var stepFree = options.Has(RoutePreference.StepFree)
            ? new[] { RoutePreference.StepFree }
            : [];
        var tastes = options.Preferences.Where(p => p != RoutePreference.StepFree).ToList();

        var candidates = new List<AlternativeCandidate>
        {
            new(AlternativeKind.Suggested, options),
            new(AlternativeKind.Fastest, new RouteOptions(RoutePriority.Fastest, stepFree)),
        };

        if (tastes.Count > 0 && options.Priority != RoutePriority.Comfort)
            candidates.Add(new(AlternativeKind.MoreComfortable, new RouteOptions(RoutePriority.Comfort, options.Preferences)));

        if (tastes.Count > 1)
        {
            var priority = options.Priority == RoutePriority.Fastest ? RoutePriority.Balanced : options.Priority;
            candidates.AddRange(tastes.Select(p =>
                new AlternativeCandidate(AlternativeKind.SinglePreference, new RouteOptions(priority, stepFree.Append(p)), p)));
        }

        return candidates
            .GroupBy(c => c.Options)
            .Select(g => g.First())
            .ToList();
    }
}
