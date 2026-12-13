using TrentoAmodo.Domain.Geocoding;
using TrentoAmodo.Domain.Geography;
using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Application.Geocoding;

/// <summary>Request to find the house number closest to a point.</summary>
/// <param name="Point">Where the user is (e.g. their current position).</param>
/// <param name="MaxDistanceMeters">Search radius (up to <see cref="AddressIndex.MaxNearestDistanceMeters"/>).</param>
public sealed record FindNearestAddressQuery(
    GeoPoint Point,
    double MaxDistanceMeters = AddressIndex.DefaultNearestDistanceMeters);

/// <summary>Outcome of <see cref="FindNearestAddressHandler"/>.</summary>
public abstract record FindNearestAddressResult
{
    private FindNearestAddressResult()
    {
    }

    /// <summary>The closest house number.</summary>
    public sealed record Found(NearestAddress Address) : FindNearestAddressResult;

    /// <summary>The point is outside the area the service covers.</summary>
    public sealed record OutsideServiceArea : FindNearestAddressResult;

    /// <summary>No house number within the search radius.</summary>
    public sealed record NotFound : FindNearestAddressResult;
}

/// <summary>Use case: reverse geocoding, from a point to the closest house number.</summary>
public sealed class FindNearestAddressHandler(AddressIndexProvider indexProvider)
{
    public async Task<FindNearestAddressResult> HandleAsync(
        FindNearestAddressQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!ServiceArea.Trento.Contains(query.Point))
            return new FindNearestAddressResult.OutsideServiceArea();

        var index = await indexProvider.GetAsync(cancellationToken);
        return index.Nearest(query.Point, query.MaxDistanceMeters) is { } address
            ? new FindNearestAddressResult.Found(address)
            : new FindNearestAddressResult.NotFound();
    }
}
