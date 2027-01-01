using TrentoAmodo.Application.Accounts;
using TrentoAmodo.Domain.Accounts;

namespace TrentoAmodo.Application.Tests;

public class AccountServiceTests
{
    private const string Mail = "mario@example.com";
    private const string Password = "password-sicura-123";
    private const string NewPassword = "nuova-password-456";
    private static readonly CancellationToken Ct = CancellationToken.None;

    private readonly FakeStore _store = new();
    private readonly FakeEmail _email = new();
    private readonly FakeClock _clock = new();
    private readonly AccountService _service;

    public AccountServiceTests() =>
        _service = new AccountService(_store, new FakeHasher(), _email, _clock);

    [Fact]
    public async Task Register_ExistingEmail_ReturnsNull()
    {
        Assert.NotNull(await _service.RegisterAsync(Mail, Password, Ct));
        Assert.Null(await _service.RegisterAsync(" MARIO@example.com ", Password, Ct));
    }

    [Fact]
    public async Task Login_WrongPassword_ReturnsNull()
    {
        await _service.RegisterAsync(Mail, Password, Ct);
        Assert.Null(await _service.LoginAsync(Mail, NewPassword, Ct));
    }

    [Fact]
    public async Task Reset_ExpiredCode_Fails()
    {
        var code = await RegisterAndRequestCode();
        _clock.Advance(TimeSpan.FromMinutes(16));
        Assert.False(await _service.ResetPasswordAsync(Mail, code, NewPassword, Ct));
    }

    [Fact]
    public async Task Reset_TooManyAttempts_RejectsRightCode()
    {
        var code = await RegisterAndRequestCode();
        var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
            Assert.False(await _service.ResetPasswordAsync(Mail, wrong, NewPassword, Ct));

        Assert.False(await _service.ResetPasswordAsync(Mail, code, NewPassword, Ct));
    }

    [Fact]
    public async Task RequestReset_RespectsResendDelay()
    {
        await RegisterAndRequestCode();
        await _service.RequestPasswordResetAsync(Mail, Ct);
        Assert.Single(_email.Codes);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await _service.RequestPasswordResetAsync(Mail, Ct);
        Assert.Equal(2, _email.Codes.Count);
    }

    [Fact]
    public async Task Reset_Success_RevokesSessions()
    {
        var code = await RegisterAndRequestCode();
        Assert.NotEmpty(_store.Sessions);

        Assert.True(await _service.ResetPasswordAsync(Mail, code, NewPassword, Ct));
        Assert.Empty(_store.Sessions);
    }

    [Fact]
    public async Task Register_InvalidPassword_Throws() =>
        await Assert.ThrowsAsync<ArgumentException>(() => _service.RegisterAsync(Mail, "short", Ct));

    [Fact]
    public async Task Reset_InvalidPassword_Throws() =>
        await Assert.ThrowsAsync<ArgumentException>(() => _service.ResetPasswordAsync(Mail, "000000", "short", Ct));

    private async Task<string> RegisterAndRequestCode()
    {
        await _service.RegisterAsync(Mail, Password, Ct);
        await _service.RequestPasswordResetAsync(Mail, Ct);
        return _email.Codes[^1];
    }

    private class FakeClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private class FakeHasher : IPasswordHasher
    {
        public string Hash(string password) => "hash:" + password;
        public bool Verify(string password, string hash) => hash == Hash(password);
    }

    private class FakeEmail : IEmailSender
    {
        public List<string> Codes { get; } = [];

        public Task SendPasswordResetCodeAsync(string email, string code, CancellationToken ct)
        {
            Codes.Add(code);
            return Task.CompletedTask;
        }
    }

    private class FakeStore : IAccountStore
    {
        private readonly List<User> _users = [];
        private readonly Dictionary<Guid, PasswordReset> _resets = [];
        public List<UserSession> Sessions { get; } = [];

        public Task<User?> FindUserByEmailAsync(string email, CancellationToken ct) =>
            Task.FromResult(_users.SingleOrDefault(u => u.Email == email));

        public Task<bool> TryAddUserAsync(User user, CancellationToken ct)
        {
            if (_users.Any(u => u.Email == user.Email)) return Task.FromResult(false);
            _users.Add(user);
            return Task.FromResult(true);
        }

        public Task AddSessionAsync(UserSession session, CancellationToken ct)
        {
            Sessions.Add(session);
            return Task.CompletedTask;
        }

        public Task RemoveSessionAsync(string tokenHash, CancellationToken ct)
        {
            Sessions.RemoveAll(s => s.TokenHash == tokenHash);
            return Task.CompletedTask;
        }

        public Task RemoveSessionsAsync(Guid userId, CancellationToken ct)
        {
            Sessions.RemoveAll(s => s.UserId == userId);
            return Task.CompletedTask;
        }

        public Task<PasswordReset?> FindResetAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult(_resets.GetValueOrDefault(userId));

        public Task SaveResetAsync(PasswordReset reset, CancellationToken ct)
        {
            _resets[reset.UserId] = reset;
            return Task.CompletedTask;
        }

        public Task RemoveResetAsync(Guid userId, CancellationToken ct)
        {
            _resets.Remove(userId);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
