using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TrentoAmodo.Api.Contracts.Geocoding;
using TrentoAmodo.Application.Geocoding;
using TrentoAmodo.Domain.Geocoding;
using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Api.Controllers;

/// <summary>Address lookup over the official street directory and house numbers of Trento.</summary>
[ApiController]
[Route("[controller]")]
public sealed class AddressesController(
    SearchAddressesHandler searchAddresses,
    FindNearestAddressHandler findNearestAddress) : ControllerBase
{
    /// <summary>
    /// Finds the addresses a free-text query refers to (forward geocoding), the most likely first.
    /// Tolerant on form (case, accents, punctuation, abbreviations, small typos), strict on content: a street
    /// is returned only if every significant word of the query matches its name.
    /// </summary>
    /// <param name="q">What the user typed, e.g. "via Belenzani 12/a", "p.zza battisti", "via roma 3 povo".</param>
    /// <param name="limit">Maximum number of candidates (1-20, default 5).</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="200">The candidates, possibly none.</response>
    /// <response code="400">Invalid query or limit.</response>
    [HttpGet("search")]
    [ProducesResponseType<AddressCandidate[]>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AddressCandidate[]>> Search(
        [FromQuery, Required, StringLength(200, MinimumLength = 2)] string q,
        [FromQuery, Range(1, AddressIndex.MaxLimit)] int limit = AddressIndex.DefaultLimit,
        CancellationToken cancellationToken = default)
    {
        var matches = await searchAddresses.HandleAsync(new SearchAddressesQuery(q, limit), cancellationToken);
        return Ok(matches.Select(AddressCandidate.From).ToArray());
    }

    /// <summary>
    /// Finds the house number closest to a point (reverse geocoding), e.g. to name the user's current position.
    /// </summary>
    /// <param name="lat">WGS84 latitude.</param>
    /// <param name="lon">WGS84 longitude.</param>
    /// <param name="maxDistance">Search radius in meters (up to 500, default 100).</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="200">The closest house number and its distance.</response>
    /// <response code="400">Invalid coordinates or distance.</response>
    /// <response code="404">No house number within the search radius.</response>
    /// <response code="422">The point is outside the service area (Trento).</response>
    [HttpGet("reverse")]
    [ProducesResponseType<NearestAddressResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Reverse(
        [FromQuery, Required, Range(-90, 90)] double? lat,
        [FromQuery, Required, Range(-180, 180)] double? lon,
        [FromQuery, Range(1, AddressIndex.MaxNearestDistanceMeters)] double maxDistance = AddressIndex.DefaultNearestDistanceMeters,
        CancellationToken cancellationToken = default)
    {
        var query = new FindNearestAddressQuery(new GeoPoint(lat!.Value, lon!.Value), maxDistance);
        var result = await findNearestAddress.HandleAsync(query, cancellationToken);

        return result switch
        {
            FindNearestAddressResult.Found found => Ok(NearestAddressResponse.From(found.Address)),
            FindNearestAddressResult.OutsideServiceArea => Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Outside the service area",
                detail: "The point is outside the area covered by the service (Trento)."),
            FindNearestAddressResult.NotFound => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "No address nearby",
                detail: $"No house number within {maxDistance:0.#} m of the point."),
            _ => throw new InvalidOperationException($"Unhandled result {result.GetType().Name}."),
        };
    }
}
