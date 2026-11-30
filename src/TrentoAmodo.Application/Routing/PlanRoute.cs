using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Application.Routing;

/// <summary>Request to plan a walking route.</summary>
public sealed record PlanRouteCommand(GeoPoint Origin, GeoPoint Destination, RoutePreferences Preferences);

/// <summary>Outcome of <see cref="PlanRouteHandler"/>.</summary>
public abstract record PlanRouteResult
{
    private PlanRouteResult()
    {
    }

    public sealed record Found(Route Route) : PlanRouteResult;

    /// <summary>Origin and/or destination lie outside the area the service covers.</summary>
    public sealed record OutsideServiceArea(bool OriginOutside, bool DestinationOutside) : PlanRouteResult;

    /// <summary>No walkable path connects the two points.</summary>
    public sealed record NoRouteFound : PlanRouteResult;
}

/// <summary>Use case: plan a walking route that honors the user's preferences.</summary>
public sealed class PlanRouteHandler(IPathFinder pathFinder)
{
    public async Task<PlanRouteResult> HandleAsync(PlanRouteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var area = ServiceArea.Trento;
        var originOutside = !area.Contains(command.Origin);
        var destinationOutside = !area.Contains(command.Destination);
        if (originOutside || destinationOutside)
            return new PlanRouteResult.OutsideServiceArea(originOutside, destinationOutside);

        var weights = CostWeightPolicy.From(command.Preferences);
        var segments = await pathFinder.FindPathAsync(command.Origin, command.Destination, weights, cancellationToken);

        return segments.Count == 0
            ? new PlanRouteResult.NoRouteFound()
            : new PlanRouteResult.Found(Route.FromSegments(segments));
    }
}
