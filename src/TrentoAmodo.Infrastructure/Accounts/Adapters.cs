using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TrentoAmodo.Application.Accounts;
using TrentoAmodo.Domain.Accounts;
using TrentoAmodo.Infrastructure.Persistence;

namespace TrentoAmodo.Infrastructure.Accounts;

public class EfAccountStore(AppDbContext db) : IAccountStore
{
    public Task<User?> FindUserByEmailAsync(string email, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);

    public async Task<bool> TryAddUserAsync(User user, CancellationToken ct)
    {
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.Entry(user).State = EntityState.Detached;
            return false;
        }
    }

    public async Task AddSessionAsync(UserSession session, CancellationToken ct)
    {
        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);
    }

    public Task RemoveSessionAsync(string tokenHash, CancellationToken ct) =>
        db.Sessions.Where(s => s.TokenHash == tokenHash).ExecuteDeleteAsync(ct);

    public Task RemoveSessionsAsync(Guid userId, CancellationToken ct) =>
        db.Sessions.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);

    public Task<PasswordReset?> FindResetAsync(Guid userId, CancellationToken ct) =>
        db.PasswordResets.SingleOrDefaultAsync(r => r.UserId == userId, ct);

    public async Task SaveResetAsync(PasswordReset reset, CancellationToken ct)
    {
        var existing = await FindResetAsync(reset.UserId, ct);
        if (existing is null) db.PasswordResets.Add(reset);
        else db.Entry(existing).CurrentValues.SetValues(reset);
        await db.SaveChangesAsync(ct);
    }

    public Task RemoveResetAsync(Guid userId, CancellationToken ct) =>
        db.PasswordResets.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int Iterations = 600_000;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string hash)
    {
        var parts = hash.Split('.');
        var key = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(parts[0]), Iterations, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(key, Convert.FromBase64String(parts[1]));
    }
}
