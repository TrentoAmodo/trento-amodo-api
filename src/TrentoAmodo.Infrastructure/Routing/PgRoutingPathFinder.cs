using System.Text.Json;
using Npgsql;
using TrentoAmodo.Application.Routing;
using TrentoAmodo.Domain.Geography;
using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Infrastructure.Routing;

/// <summary>
/// <see cref="IPathFinder"/> adapter backed by pgRouting: delegates to the <c>routing.plan_route</c> SQL
/// function (db/routing/functions.sql) over the dataset built by etl/build.sh.
/// </summary>
public sealed class PgRoutingPathFinder(NpgsqlDataSource dataSource) : IPathFinder
{
    private const string Sql = """
        SELECT kind, name, length_m, duration_s, ascent_m, descent_m,
               lit, shade, noise, danger, traffic, max_grade, rough, has_barrier, has_elevation, geojson
        FROM routing.plan_route(
            origin_lon => $1, origin_lat => $2,
            destination_lon => $3, destination_lat => $4,
            w_unlit => $5, w_unshaded => $6, w_noise => $7, w_danger => $8, w_traffic => $9,
            w_slope => $10, w_rough => $11, w_steps => $12, w_barrier => $13, w_climb => $14)
        ORDER BY seq
        """;

    public async Task<IReadOnlyList<RouteSegment>> FindPathAsync(
        GeoPoint origin,
        GeoPoint destination,
        CostWeights weights,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(Sql);
        foreach (var value in new[]
                 {
                     origin.Longitude, origin.Latitude, destination.Longitude, destination.Latitude,
                     weights.Unlit, weights.Unshaded, weights.Noise, weights.Danger, weights.Traffic,
                     weights.Slope, weights.Rough, weights.Steps, weights.Barrier, weights.ClimbSecondsPerMeter,
                 })
        {
            command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = value });
        }

        var segments = new List<RouteSegment>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var conditions = new SegmentConditions(
                Lit: reader.GetDouble(6),
                Shade: reader.GetDouble(7),
                Noise: reader.GetDouble(8),
                Danger: reader.GetDouble(9),
                Traffic: reader.GetDouble(10),
                MaxGrade: reader.GetDouble(11),
                Rough: reader.GetDouble(12),
                HasBarrier: reader.GetBoolean(13),
                HasElevation: reader.GetBoolean(14));

            segments.Add(new RouteSegment(
                kind: ParseKind(reader.GetString(0)),
                name: reader.IsDBNull(1) ? null : reader.GetString(1),
                path: ParseLineString(reader.GetString(15)),
                lengthMeters: reader.GetDouble(2),
                duration: TimeSpan.FromSeconds(reader.GetDouble(3)),
                ascentMeters: reader.GetDouble(4),
                descentMeters: reader.GetDouble(5),
                conditions: conditions));
        }

        return segments;
    }

    private static SegmentKind ParseKind(string kind) => kind switch
    {
        "street" => SegmentKind.Street,
        "path" => SegmentKind.Path,
        "steps" => SegmentKind.Steps,
        _ => throw new InvalidOperationException($"Unknown edge kind '{kind}' in the routing dataset."),
    };

    // Parses a GeoJSON LineString ({"type":"LineString","coordinates":[[lon,lat],...]}).
    private static List<GeoPoint> ParseLineString(string geoJson)
    {
        using var document = JsonDocument.Parse(geoJson);
        var coordinates = document.RootElement.GetProperty("coordinates");

        var points = new List<GeoPoint>(coordinates.GetArrayLength());
        foreach (var position in coordinates.EnumerateArray())
            points.Add(new GeoPoint(latitude: position[1].GetDouble(), longitude: position[0].GetDouble()));

        return points;
    }
}
