using Route = TrentoAmodo.Domain.Routing.Route;

namespace TrentoAmodo.Api.Contracts.Routing;

/// <summary>A planned route as a GeoJSON Feature (RFC 7946): a LineString with the route details as properties.</summary>
public sealed record RouteFeature(LineStringGeometry Geometry, RouteProperties Properties)
{
    public string Type => "Feature";

    public static RouteFeature From(Route route) => new(
        new LineStringGeometry(route.Path.Select(p => new[] { p.Longitude, p.Latitude }).ToArray()),
        new RouteProperties(
            LengthMeters: Math.Round(route.LengthMeters, 1),
            DurationSeconds: Math.Round(route.EstimatedDuration.TotalSeconds),
            Summary: new RouteSummaryDto(
                LitShare: Round(route.Summary.LitShare),
                ShadeShare: Round(route.Summary.ShadeShare),
                AverageNoise: Round(route.Summary.AverageNoise),
                AverageDanger: Round(route.Summary.AverageDanger),
                AverageTraffic: Round(route.Summary.AverageTraffic)),
            Segments: route.Segments.Select(s => new RouteSegmentDto(
                StreetName: s.StreetName,
                LengthMeters: Math.Round(s.LengthMeters, 1),
                Lit: Round(s.Conditions.Lit),
                Shade: Round(s.Conditions.Shade),
                Noise: Round(s.Conditions.Noise),
                Danger: Round(s.Conditions.Danger),
                Traffic: Round(s.Conditions.Traffic))).ToArray()));

    private static double Round(double value) => Math.Round(value, 3);
}

/// <summary>GeoJSON LineString; positions are [longitude, latitude].</summary>
public sealed record LineStringGeometry(double[][] Coordinates)
{
    public string Type => "LineString";
}

public sealed record RouteProperties(
    double LengthMeters,
    double DurationSeconds,
    RouteSummaryDto Summary,
    RouteSegmentDto[] Segments);

/// <summary>Length-weighted averages along the route, each in [0, 1].</summary>
public sealed record RouteSummaryDto(
    double LitShare,
    double ShadeShare,
    double AverageNoise,
    double AverageDanger,
    double AverageTraffic);

/// <summary>A piece of the route along one street, in travel order; conditions are in [0, 1].</summary>
public sealed record RouteSegmentDto(
    string? StreetName,
    double LengthMeters,
    double Lit,
    double Shade,
    double Noise,
    double Danger,
    double Traffic);
