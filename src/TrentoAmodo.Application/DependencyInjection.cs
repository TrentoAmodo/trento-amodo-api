using Microsoft.Extensions.DependencyInjection;
using TrentoAmodo.Application.Geocoding;
using TrentoAmodo.Application.Routing;

namespace TrentoAmodo.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<PlanRouteHandler>();

        // The address index is built once and shared by every request.
        services.AddSingleton<AddressIndexProvider>();
        services.AddScoped<SearchAddressesHandler>();
        services.AddScoped<FindNearestAddressHandler>();

        return services;
    }
}
