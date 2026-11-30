namespace TrentoAmodo.Domain.Routing;

/// <summary>How much the user cares about a route criterion, at the cost of a longer walk.</summary>
public enum PreferenceLevel
{
    Off = 0,
    Low = 1,
    Medium = 2,
    High = 3,
}

/// <summary>
/// The user's route preferences. They can be freely combined; all <see cref="PreferenceLevel.Off"/>
/// yields the shortest walking route.
/// </summary>
/// <param name="Lighting">Prefer well-lit streets (e.g. walking home at night).</param>
/// <param name="Shade">Prefer tree-lined streets (e.g. hot summer days).</param>
/// <param name="Quiet">Prefer quieter areas, away from noise and busy roads.</param>
/// <param name="Safety">Prefer streets with fewer road incidents and less motor traffic.</param>
public sealed record RoutePreferences(
    PreferenceLevel Lighting = PreferenceLevel.Off,
    PreferenceLevel Shade = PreferenceLevel.Off,
    PreferenceLevel Quiet = PreferenceLevel.Off,
    PreferenceLevel Safety = PreferenceLevel.Off)
{
    public static RoutePreferences None { get; } = new();
}
