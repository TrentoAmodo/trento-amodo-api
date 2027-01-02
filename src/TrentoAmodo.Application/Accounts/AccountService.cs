using System.Security.Cryptography;
using System.Text;
using TrentoAmodo.Domain.Accounts;

namespace TrentoAmodo.Application.Accounts;

public record AuthResult(string Email, string Token, DateTimeOffset ExpiresAt);

public class AccountService(IAccountStore store, IPasswordHasher hasher, IEmailSender email, TimeProvider clock)
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ResendDelay = TimeSpan.FromMinutes(1);
    private const int MaxCodeAttempts = 5;

    /// <summary>Returns null when the account already exists.</summary>
    public async Task<AuthResult?> RegisterAsync(string address, string password, CancellationToken ct)
    {
        if (!AccountRules.IsValidPassword(password))
            throw new ArgumentException("Invalid password.", nameof(password));

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = AccountRules.NormalizeEmail(address),
            PasswordHash = hasher.Hash(password),
            CreatedAt = clock.GetUtcNow()
        };
        return await store.TryAddUserAsync(user, ct) ? await StartSessionAsync(user, ct) : null;
    }

    public async Task<AuthResult?> LoginAsync(string address, string password, CancellationToken ct)
    {
        var user = await store.FindUserByEmailAsync(AccountRules.NormalizeEmail(address), ct);
        if (user is null)
        {
            hasher.Hash(password); // Same work as a real check, so timing does not reveal accounts.
            return null;
        }
        return hasher.Verify(password, user.PasswordHash) ? await StartSessionAsync(user, ct) : null;
    }

    public Task LogoutAsync(string token, CancellationToken ct) => store.RemoveSessionAsync(Sha256(token), ct);

    public async Task RequestPasswordResetAsync(string address, CancellationToken ct)
    {
        var user = await store.FindUserByEmailAsync(AccountRules.NormalizeEmail(address), ct);
        if (user is null) return;

        var now = clock.GetUtcNow();
        var previous = await store.FindResetAsync(user.Id, ct);
        if (previous is not null && now - previous.CreatedAt < ResendDelay) return;

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        await store.SaveResetAsync(new PasswordReset
        {
            UserId = user.Id,
            CodeHash = Sha256(code),
            CreatedAt = now,
            ExpiresAt = now + CodeLifetime
        }, ct);
        await email.SendPasswordResetCodeAsync(user.Email, code, ct);
    }

    public async Task<bool> ResetPasswordAsync(string address, string code, string newPassword, CancellationToken ct)
    {
        if (!AccountRules.IsValidPassword(newPassword))
            throw new ArgumentException("Invalid password.", nameof(newPassword));

        var user = await store.FindUserByEmailAsync(AccountRules.NormalizeEmail(address), ct);
        if (user is null) return false;

        var reset = await store.FindResetAsync(user.Id, ct);
        if (reset is null || reset.ExpiresAt < clock.GetUtcNow() || reset.FailedAttempts >= MaxCodeAttempts)
            return false;

        if (reset.CodeHash != Sha256(code.Trim()))
        {
            reset.FailedAttempts++;
            await store.SaveChangesAsync(ct);
            return false;
        }

        user.PasswordHash = hasher.Hash(newPassword);
        await store.SaveChangesAsync(ct);
        await store.RemoveResetAsync(user.Id, ct);
        await store.RemoveSessionsAsync(user.Id, ct);
        return true;
    }

    private async Task<AuthResult> StartSessionAsync(User user, CancellationToken ct)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expiresAt = clock.GetUtcNow() + SessionLifetime;
        await store.AddSessionAsync(new UserSession { TokenHash = Sha256(token), UserId = user.Id, ExpiresAt = expiresAt }, ct);
        return new AuthResult(user.Email, token, expiresAt);
    }

    private static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
