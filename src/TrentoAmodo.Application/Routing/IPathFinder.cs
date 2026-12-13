using TrentoAmodo.Domain.Geography;
using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Application.Routing;

/// <summary>
/// Outbound port to the path-finding engine over the walkable network.
/// </summary>
public interface IPathFinder
{
    /// <summary>
    /// Finds the cheapest walking path between two points under the given cost weights.
    /// </summary>
    /// <returns>
    /// The path as consecutive segments in travel order, or an empty list when no path exists (e.g. a point
    /// is too far from the network, or both points snap onto the same location).
    /// </returns>
    Task<IReadOnlyList<RouteSegment>> FindPathAsync(
        GeoPoint origin,
        GeoPoint destination,
        CostWeights weights,
        CancellationToken cancellationToken);
}
