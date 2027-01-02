using TrentoAmodo.Domain.Accounts;

namespace TrentoAmodo.Application.Accounts;

public interface IAccountStore
{
    Task<User?> FindUserByEmailAsync(string email, CancellationToken ct);
    /// <summary>Returns false when the e-mail is already registered.</summary>
    Task<bool> TryAddUserAsync(User user, CancellationToken ct);
    Task AddSessionAsync(UserSession session, CancellationToken ct);
    Task RemoveSessionAsync(string tokenHash, CancellationToken ct);
    Task RemoveSessionsAsync(Guid userId, CancellationToken ct);
    Task<PasswordReset?> FindResetAsync(Guid userId, CancellationToken ct);
    Task SaveResetAsync(PasswordReset reset, CancellationToken ct);
    Task RemoveResetAsync(Guid userId, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public interface IEmailSender
{
    Task SendPasswordResetCodeAsync(string email, string code, CancellationToken ct);
}
