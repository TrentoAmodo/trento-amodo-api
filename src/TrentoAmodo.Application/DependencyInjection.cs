using Microsoft.Extensions.DependencyInjection;
using TrentoAmodo.Application.Routing;

namespace TrentoAmodo.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<PlanRouteHandler>();

        return services;
    }
}
