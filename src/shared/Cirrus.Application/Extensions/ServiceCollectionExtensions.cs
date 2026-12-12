using Cirrus.Application.Services;
using Cirrus.Base.Services.Abstract;
using Microsoft.Extensions.DependencyInjection;

namespace Cirrus.Application.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the cross-platform services provided by the Application layer.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddSingleton<IConfigurationService, ConfigurationService>();

        // A single LastFmService instance is shared by LastFmController (resolved as the concrete type)
        // and the playback service (resolved as one of the IScrobbleService implementations).
        services.AddSingleton<LastFmService>();
        services.AddSingleton<IScrobbleService>(static sp => sp.GetRequiredService<LastFmService>());

        return services;
    }
}
