using System.ComponentModel.DataAnnotations;
using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Api.Contracts.Routing;

/// <summary>Walking route request: where from, where to, and what the user cares about.</summary>
public sealed record PlanRouteRequest
{
    [Required]
    public required CoordinateDto Origin { get; init; }

    [Required]
    public required CoordinateDto Destination { get; init; }

    /// <summary>Optional; omitted preferences default to <c>Off</c> (shortest route).</summary>
    public PreferencesDto Preferences { get; init; } = new();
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

/// <summary>Route preferences; each one is <c>Off</c>, <c>Low</c>, <c>Medium</c> or <c>High</c>.</summary>
public sealed record PreferencesDto
{
    [EnumDataType(typeof(PreferenceLevel))]
    public PreferenceLevel Lighting { get; init; } = PreferenceLevel.Off;

    [EnumDataType(typeof(PreferenceLevel))]
    public PreferenceLevel Shade { get; init; } = PreferenceLevel.Off;

    [EnumDataType(typeof(PreferenceLevel))]
    public PreferenceLevel Quiet { get; init; } = PreferenceLevel.Off;

    [EnumDataType(typeof(PreferenceLevel))]
    public PreferenceLevel Safety { get; init; } = PreferenceLevel.Off;

    public RoutePreferences ToDomain() => new(Lighting, Shade, Quiet, Safety);
}
