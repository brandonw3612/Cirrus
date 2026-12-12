using Cirrus.Base.Services.Abstract;
using Microsoft.Extensions.Configuration;

namespace Cirrus.Application.Services;

/// <summary>
/// Loads embedded application configuration from <c>app.config.json</c>.
/// </summary>
internal sealed class ConfigurationService : IConfigurationService
{
    private const string ConfigResourceName = "Cirrus.Configuration";

    private readonly IConfiguration _configurationRoot = BuildConfiguration();

    public IConfiguration GetConfiguration() => _configurationRoot;

    private static IConfiguration BuildConfiguration()
    {
        var builder = new ConfigurationBuilder();
        using var stream = typeof(ConfigurationService).Assembly.GetManifestResourceStream(ConfigResourceName);
        if (stream is not null)
        {
            builder.AddJsonStream(stream);
        }
        return builder.Build();
    }
}
