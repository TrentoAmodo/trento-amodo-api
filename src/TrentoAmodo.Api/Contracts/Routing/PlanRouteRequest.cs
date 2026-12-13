using System.ComponentModel.DataAnnotations;
using TrentoAmodo.Domain.Geography;
using TrentoAmodo.Domain.Routing;
using RouteOptions = TrentoAmodo.Domain.Routing.RouteOptions;

namespace TrentoAmodo.Api.Contracts.Routing;

/// <summary>Walking route request: where from, where to, and what the user cares about.</summary>
public sealed record PlanRouteRequest
{
    [Required]
    public required CoordinateDto Origin { get; init; }

    [Required]
    public required CoordinateDto Destination { get; init; }

    /// <summary>How much longer a walk is acceptable for the preferences. Defaults to <c>Balanced</c>.</summary>
    [EnumDataType(typeof(RoutePriority))]
    public RoutePriority Priority { get; init; } = RoutePriority.Balanced;

    /// <summary>
    /// Any combination of <c>Brighter</c>, <c>Quieter</c>, <c>Shadier</c>, <c>Safer</c>, <c>Flatter</c>,
    /// <c>StepFree</c>. Empty (the default) yields the fastest route.
    /// </summary>
    public RoutePreference[] Preferences { get; init; } = [];

    public RouteOptions ToOptions() => new(Priority, Preferences);
}

/// <summary>A WGS84 coordinate.</summary>
public sealed record CoordinateDto
{
    [Required, Range(-90, 90)]
    public required double? Latitude { get; init; }

    [Required, Range(-180, 180)]
    public required double? Longitude { get; init; }

    public GeoPoint ToDomain() => new(Latitude!.Value, Longitude!.Value);
}
