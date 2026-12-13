using Npgsql;
using TrentoAmodo.Application.Geocoding;
using TrentoAmodo.Domain.Geocoding;
using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Infrastructure.Geocoding;

/// <summary>
/// <see cref="IAddressCatalog"/> adapter over the <c>geocoding</c> schema built by etl/build-geocoding.sh.
/// </summary>
public sealed class PostgresAddressCatalog(NpgsqlDataSource dataSource) : IAddressCatalog
{
    private const string StreetsSql = """
        SELECT code, name, hamlets, latitude, longitude
        FROM geocoding.streets
        ORDER BY code
        """;

    private const string HouseNumbersSql = """
        SELECT id, street_code, number, suffix, number_text, label, postal_code, hamlet, latitude, longitude
        FROM geocoding.house_numbers
        ORDER BY street_code, number, suffix NULLS FIRST
        """;

    public async Task<AddressCatalog> LoadAsync(CancellationToken cancellationToken)
    {
        var streets = new List<Street>();
        await using (var command = dataSource.CreateCommand(StreetsSql))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                streets.Add(new Street(
                    Code: reader.GetInt32(0),
                    Name: reader.GetString(1),
                    Hamlets: reader.GetFieldValue<string[]>(2),
                    Location: new GeoPoint(reader.GetDouble(3), reader.GetDouble(4))));
            }
        }

        var houseNumbers = new List<HouseNumber>(capacity: 30_000);
        await using (var command = dataSource.CreateCommand(HouseNumbersSql))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                houseNumbers.Add(new HouseNumber(
                    Id: reader.GetInt32(0),
                    StreetCode: reader.GetInt32(1),
                    Number: reader.GetInt32(2),
                    Suffix: reader.IsDBNull(3) ? null : reader.GetString(3),
                    NumberText: reader.GetString(4),
                    OfficialLabel: reader.GetString(5),
                    PostalCode: reader.GetString(6),
                    Hamlet: reader.GetString(7),
                    Location: new GeoPoint(reader.GetDouble(8), reader.GetDouble(9))));
            }
        }

        return new AddressCatalog(streets, houseNumbers);
    }
}
