using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TrentoAmodo.Application.Accounts;
using TrentoAmodo.Domain.Accounts;

namespace TrentoAmodo.Api.Controllers;

public record LoginRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, MaxLength(AccountRules.MaxPasswordLength)] string Password);

public record RegisterRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, MinLength(AccountRules.MinPasswordLength), MaxLength(AccountRules.MaxPasswordLength)] string Password);

public record ForgotPasswordRequest([Required, EmailAddress, MaxLength(254)] string Email);

public record ResetPasswordRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, MaxLength(12)] string Code,
    [Required, MinLength(AccountRules.MinPasswordLength), MaxLength(AccountRules.MaxPasswordLength)] string NewPassword);

[ApiController]
[Route("[controller]")]
[EnableRateLimiting("auth")]
public class AuthController(AccountService accounts) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResult>> Register(RegisterRequest request, CancellationToken ct) =>
        await accounts.RegisterAsync(request.Email, request.Password, ct) is { } result
            ? Ok(result)
            : Problem(statusCode: 409, title: "An account with this e-mail already exists.");

    [HttpPost("login")]
    public async Task<ActionResult<AuthResult>> Login(LoginRequest request, CancellationToken ct) =>
        await accounts.LoginAsync(request.Email, request.Password, ct) is { } result
            ? Ok(result)
            : Problem(statusCode: 401, title: "Wrong e-mail or password.");

    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromHeader] string? authorization, CancellationToken ct)
    {
        if (authorization?.StartsWith("Bearer ") == true) await accounts.LogoutAsync(authorization[7..], ct);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await accounts.RequestPasswordResetAsync(request.Email, ct);
        return Accepted(); // Same answer whether or not the account exists.
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct) =>
        await accounts.ResetPasswordAsync(request.Email, request.Code, request.NewPassword, ct)
            ? NoContent()
            : Problem(statusCode: 400, title: "Invalid or expired code.");
}
