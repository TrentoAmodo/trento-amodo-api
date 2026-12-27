using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TrentoAmodo.Application.Accounts;
using TrentoAmodo.Infrastructure.Accounts;
using TrentoAmodo.Application.Geocoding;
using TrentoAmodo.Application.Routing;
using TrentoAmodo.Application.Support;
using TrentoAmodo.Infrastructure.Geocoding;
using TrentoAmodo.Infrastructure.Persistence;
using TrentoAmodo.Infrastructure.Routing;
using TrentoAmodo.Infrastructure.Support;

namespace TrentoAmodo.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

        // Raw Npgsql access for the pgRouting queries, which EF Core can't express.
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddScoped<IPathFinder, PgRoutingPathFinder>();
        // Singleton: only read once, by the singleton AddressIndexProvider.
        services.AddSingleton<IAddressCatalog, PostgresAddressCatalog>();

        services.AddScoped<IAccountStore, EfAccountStore>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        // E-mails are sent by a background worker, so response times do not reveal which accounts exist.
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<EmailQueue>());
        services.AddHostedService<EmailWorker>();
        services.AddScoped<IFeedbackStore, EfFeedbackStore>();

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("database");

        return services;
    }
}
