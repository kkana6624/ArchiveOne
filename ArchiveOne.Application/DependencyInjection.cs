using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace ArchiveOne.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Use Cases
        services.AddTransient<IRipDiscUseCase, RipDiscUseCase>();
        services.AddTransient<LoadDiscUseCase>();

        // Application Services
        services.AddScoped<IMetadataService, MetadataService>();

        return services;
    }
}
