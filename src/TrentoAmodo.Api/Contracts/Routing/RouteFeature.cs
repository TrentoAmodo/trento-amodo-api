using TrentoAmodo.Application.Routing;
using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Api.Contracts.Routing;

/// <summary>The proposed routes as a GeoJSON FeatureCollection (RFC 7946), the suggested one first.</summary>
public sealed record RouteFeatureCollection(RouteFeature[] Features)
{
    public string Type => "FeatureCollection";

    public static RouteFeatureCollection From(IReadOnlyList<PlannedRoute> routes) =>
        new(routes.Select(RouteFeature.From).ToArray());
}

/// <summary>One route: a LineString with the route details as properties.</summary>
public sealed record RouteFeature(LineStringGeometry Geometry, RouteProperties Properties)
{
    public string Type => "Feature";

    public static RouteFeature From(PlannedRoute planned)
    {
        var route = planned.Route;
        return new RouteFeature(
            new LineStringGeometry(route.Path.Select(p => new[] { p.Longitude, p.Latitude }).ToArray()),
            new RouteProperties(
                Kind: planned.Kind,
                Focus: planned.Focus,
                Suggested: planned.IsSuggested,
                LengthMeters: Math.Round(route.LengthMeters, 1),
                DurationSeconds: Math.Round(route.Duration.TotalSeconds),
                AscentMeters: Math.Round(route.AscentMeters, 1),
                DescentMeters: Math.Round(route.DescentMeters, 1),
                ComparedToFastest: new ComparisonDto(
                    ExtraSeconds: Math.Round(planned.ExtraDuration.TotalSeconds),
                    ExtraMeters: Math.Round(planned.ExtraMeters, 1)),
                Preferences: planned.Assessments
                    .Select(a => new PreferenceAssessmentDto(a.Preference, Round(a.Share), Round(a.DataCoverage)))
                    .ToArray(),
                Warnings: planned.Warnings.ToArray(),
                Segments: route.Segments.Select(s => new RouteSegmentDto(
                    Kind: s.Kind,
                    Name: s.Name,
                    LengthMeters: Math.Round(s.LengthMeters, 1),
                    DurationSeconds: Math.Round(s.Duration.TotalSeconds, 1),
                    AscentMeters: Math.Round(s.AscentMeters, 1),
                    DescentMeters: Math.Round(s.DescentMeters, 1),
                    Lit: Round(s.Conditions.Lit),
                    Shade: Round(s.Conditions.Shade),
                    Noise: Round(s.Conditions.Noise),
                    Danger: Round(s.Conditions.Danger),
                    Traffic: Round(s.Conditions.Traffic),
                    MaxGrade: Round(s.Conditions.MaxGrade),
                    Rough: Round(s.Conditions.Rough),
                    HasBarrier: s.Conditions.HasBarrier)).ToArray()));
    }

    private static double Round(double value) => Math.Round(value, 3);
}

/// <summary>GeoJSON LineString; positions are [longitude, latitude].</summary>
public sealed record LineStringGeometry(double[][] Coordinates)
{
    public string Type => "LineString";
}

/// <param name="Kind">Why the route is proposed: <c>Suggested</c>, <c>Fastest</c>, <c>MoreComfortable</c> or <c>SinglePreference</c>.</param>
/// <param name="Focus">For <c>SinglePreference</c>, the preference it favors.</param>
/// <param name="Suggested">Whether this is the route computed with exactly the requested options.</param>
/// <param name="ComparedToFastest">Difference from the fastest route (zero for the fastest itself).</param>
/// <param name="Preferences">How well the route satisfies each preference, selected or not.</param>
/// <param name="Warnings">Selected preferences the route can't fully honor, or data gaps.</param>
public sealed record RouteProperties(
    AlternativeKind Kind,
    RoutePreference? Focus,
    bool Suggested,
    double LengthMeters,
    double DurationSeconds,
    double AscentMeters,
    double DescentMeters,
    ComparisonDto ComparedToFastest,
    PreferenceAssessmentDto[] Preferences,
    RouteWarning[] Warnings,
    RouteSegmentDto[] Segments);

public sealed record ComparisonDto(double ExtraSeconds, double ExtraMeters);

/// <param name="Share">Share of the route length satisfying the preference, in [0, 1] (0.9 = "90% well-lit").</param>
/// <param name="DataCoverage">Share of the route length with data to judge it, in [0, 1].</param>
public sealed record PreferenceAssessmentDto(RoutePreference Preference, double Share, double DataCoverage);

/// <summary>A piece of the route along one street or way, in travel order; conditions are in [0, 1].</summary>
public sealed record RouteSegmentDto(
    SegmentKind Kind,
    string? Name,
    double LengthMeters,
    double DurationSeconds,
    double AscentMeters,
    double DescentMeters,
    double Lit,
    double Shade,
    double Noise,
    double Danger,
    double Traffic,
    double MaxGrade,
    double Rough,
    bool HasBarrier);
