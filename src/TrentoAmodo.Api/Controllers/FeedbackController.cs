using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TrentoAmodo.Application.Support;
using TrentoAmodo.Domain.Support;

namespace TrentoAmodo.Api.Controllers;

public record SubmitFeedbackRequest(
    [Required, EnumDataType(typeof(FeedbackType))] FeedbackType? Type,
    [Required] string Description);

[ApiController]
[Route("feedback")]
[EnableRateLimiting("feedback")]
public class FeedbackController(SubmitFeedbackHandler handler) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(32 * 1024)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Submit(SubmitFeedbackRequest request, CancellationToken ct) =>
        await handler.HandleAsync(request.Type!.Value, request.Description, ct)
            ? StatusCode(StatusCodes.Status201Created)
            : Problem(statusCode: 400,
                title: $"The description must have 1 to {FeedbackRules.MaxDescriptionLength} characters.");
}
