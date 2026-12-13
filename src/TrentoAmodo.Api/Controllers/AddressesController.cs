using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TrentoAmodo.Api.Contracts.Geocoding;
using TrentoAmodo.Application.Geocoding;
using TrentoAmodo.Domain.Geocoding;

namespace TrentoAmodo.Api.Controllers;

/// <summary>Address lookup over the official street directory and house numbers of Trento.</summary>
[ApiController]
[Route("[controller]")]
public sealed class AddressesController(SearchAddressesHandler searchAddresses) : ControllerBase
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
}
