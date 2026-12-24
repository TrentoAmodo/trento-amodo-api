using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TrentoAmodo.Application.Accounts;
using TrentoAmodo.Infrastructure.Accounts;
using TrentoAmodo.Application.Geocoding;
using TrentoAmodo.Application.Routing;
using TrentoAmodo.Infrastructure.Geocoding;
using TrentoAmodo.Infrastructure.Persistence;
using TrentoAmodo.Infrastructure.Routing;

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
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("database");

        return services;
    }
}
