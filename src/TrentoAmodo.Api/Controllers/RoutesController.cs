using Microsoft.AspNetCore.Mvc;
using TrentoAmodo.Api.Contracts.Routing;
using TrentoAmodo.Application.Routing;

namespace TrentoAmodo.Api.Controllers;

/// <summary>Walking route planning.</summary>
[ApiController]
[Route("[controller]")]
public sealed class RoutesController(PlanRouteHandler planRoute) : ControllerBase
{
    /// <summary>
    /// Plans a walking route between two points, honoring the given priority and preferences, with up to two
    /// distinct alternatives (the fastest route among them) to compare against.
    /// </summary>
    /// <response code="200">The routes, as a GeoJSON FeatureCollection, the suggested one first.</response>
    /// <response code="400">Invalid request.</response>
    /// <response code="404">No walkable route connects the two points.</response>
    /// <response code="422">Origin or destination is outside the service area (Trento).</response>
    [HttpPost]
    [ProducesResponseType<RouteFeatureCollection>(StatusCodes.Status200OK, "application/geo+json", "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Plan([FromBody] PlanRouteRequest request, CancellationToken cancellationToken)
    {
        var command = new PlanRouteCommand(
            request.Origin.ToDomain(),
            request.Destination.ToDomain(),
            request.ToOptions());

        var result = await planRoute.HandleAsync(command, cancellationToken);

        return result switch
        {
            PlanRouteResult.Found found => Ok(RouteFeatureCollection.From(found.Routes)),
            PlanRouteResult.OutsideServiceArea outside => Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Outside the service area",
                detail: (outside.OriginOutside, outside.DestinationOutside) switch
                {
                    (true, true) => "Origin and destination are outside the area covered by the service (Trento).",
                    (true, false) => "The origin is outside the area covered by the service (Trento).",
                    _ => "The destination is outside the area covered by the service (Trento).",
                }),
            PlanRouteResult.NoRouteFound => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "No route found",
                detail: "No walkable route connects the two points, or they are too far from the street network."),
            _ => throw new InvalidOperationException($"Unhandled result {result.GetType().Name}."),
        };
    }
}
