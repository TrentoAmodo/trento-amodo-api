namespace TrentoAmodo.Domain.Routing;

/// <summary>How much longer a walk the user accepts in exchange for their preferences.</summary>
public enum RoutePriority
{
    /// <summary>Quickest walk; preferences are only reported, except <see cref="RoutePreference.StepFree"/>.</summary>
    Fastest,

    /// <summary>Weighs walking time against the selected preferences.</summary>
    Balanced,

    /// <summary>Favors the selected preferences, accepting noticeably longer walks.</summary>
    Comfort,
}

/// <summary>A criterion the user wants the route to favor. Preferences can be freely combined.</summary>
public enum RoutePreference
{
    /// <summary>Streets near mapped street lamps (e.g. walking home at night).</summary>
    Brighter,

    /// <summary>Away from noisy areas and busy roads.</summary>
    Quieter,

    /// <summary>Tree-lined streets (e.g. hot summer days).</summary>
    Shadier,

    /// <summary>Streets with fewer road incidents and less motor traffic.</summary>
    Safer,

    /// <summary>Less climbing.</summary>
    Flatter,

    /// <summary>
    /// Avoids stairs, barriers, steep slopes and rough surfaces (wheelchairs, strollers, reduced mobility).
    /// A need rather than a taste: it applies whatever the priority.
    /// </summary>
    StepFree,
}

/// <summary>What the user asks of a route: a priority plus any combination of preferences.</summary>
public sealed record RouteOptions
{
    public RouteOptions(RoutePriority priority, IEnumerable<RoutePreference> preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (!Enum.IsDefined(priority))
            throw new ArgumentOutOfRangeException(nameof(priority), priority, "Unknown route priority.");

        var set = new SortedSet<RoutePreference>();
        foreach (var preference in preferences)
        {
            if (!Enum.IsDefined(preference))
                throw new ArgumentOutOfRangeException(nameof(preferences), preference, "Unknown route preference.");
            set.Add(preference);
        }

        Priority = priority;
        Preferences = set;
    }

    public static RouteOptions Fastest { get; } = new(RoutePriority.Fastest, []);

    public RoutePriority Priority { get; }

    public IReadOnlySet<RoutePreference> Preferences { get; }

    public bool Has(RoutePreference preference) => Preferences.Contains(preference);

    public bool Equals(RouteOptions? other) =>
        other is not null && Priority == other.Priority && Preferences.SetEquals(other.Preferences);

    public override int GetHashCode() =>
        Preferences.Aggregate(Priority.GetHashCode(), (hash, preference) => HashCode.Combine(hash, preference));
}
