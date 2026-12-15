namespace TrentoAmodo.Api.Cors;

/// <summary>
/// CORS for browser clients (e.g. Flutter Web). Native mobile clients are not subject to CORS.
/// Configured by the <c>Cors</c> section:
/// <c>AllowedOrigins</c> lists exact origins; <c>AllowLoopbackOrigins</c> also allows any
/// localhost origin, on any port, as served by local dev servers.
/// </summary>
public static class CorsServiceCollectionExtensions
{
    public static IServiceCollection AddClientCors(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var allowLoopback = configuration.GetValue<bool>("Cors:AllowLoopbackOrigins");

        services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .SetIsOriginAllowed(origin => IsAllowed(origin, allowedOrigins, allowLoopback))
            .AllowAnyHeader()
            .AllowAnyMethod()));

        return services;
    }

    internal static bool IsAllowed(string origin, IReadOnlyCollection<string> allowedOrigins, bool allowLoopback) =>
        allowedOrigins.Contains(origin.TrimEnd('/'), StringComparer.OrdinalIgnoreCase)
        || (allowLoopback && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback);
}
