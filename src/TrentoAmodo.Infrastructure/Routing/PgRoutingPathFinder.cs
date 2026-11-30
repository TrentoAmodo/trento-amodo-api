using System.Text.Json;
using Npgsql;
using TrentoAmodo.Application.Routing;
using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Infrastructure.Routing;

/// <summary>
/// <see cref="IPathFinder"/> adapter backed by pgRouting: delegates to the <c>routing.plan_route</c> SQL
/// function (db/routing/functions.sql) over the dataset built by etl/build.sh.
/// </summary>
public sealed class PgRoutingPathFinder(NpgsqlDataSource dataSource) : IPathFinder
{
    private const string Sql = """
        SELECT street_name, length_m, lit, shade, noise, danger, traffic, geojson
        FROM routing.plan_route(
            origin_lon => $1, origin_lat => $2,
            destination_lon => $3, destination_lat => $4,
            w_unlit => $5, w_unshaded => $6, w_noise => $7, w_danger => $8, w_traffic => $9)
        ORDER BY seq
        """;

    public async Task<IReadOnlyList<RouteSegment>> FindPathAsync(
        GeoPoint origin,
        GeoPoint destination,
        CostWeights weights,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(Sql);
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = origin.Longitude });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = origin.Latitude });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = destination.Longitude });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = destination.Latitude });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = weights.Unlit });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = weights.Unshaded });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = weights.Noise });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = weights.Danger });
        command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = weights.Traffic });

        var segments = new List<RouteSegment>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var conditions = new SegmentConditions(
                Lit: reader.GetDouble(2),
                Shade: reader.GetDouble(3),
                Noise: reader.GetDouble(4),
                Danger: reader.GetDouble(5),
                Traffic: reader.GetDouble(6));

            segments.Add(new RouteSegment(
                streetName: reader.IsDBNull(0) ? null : reader.GetString(0),
                path: ParseLineString(reader.GetString(7)),
                lengthMeters: reader.GetDouble(1),
                conditions: conditions));
        }

        return segments;
    }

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
