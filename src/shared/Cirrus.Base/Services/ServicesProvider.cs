using Cirrus.Base.Exceptions;
using Microsoft.Extensions.DependencyInjection;

namespace Cirrus.Base.Services;

/// <summary>
/// Service provider for the current application using dependency injection.
/// </summary>
public class ServicesProvider : IServiceProvider
{
    private static ServicesProvider? _current;

    /// <summary>
    /// Global singleton of <see cref="ServicesProvider"/> object.
    /// </summary>
    private static ServicesProvider Current => _current ??= new();

    private readonly Lock _providerLock = new();
    private readonly IServiceCollection _collection;
    private ServiceProvider? _serviceProvider;
    private bool _isDisposed;

    private ServicesProvider()
    {
        _collection = new ServiceCollection();
        _collection.AddInfrastructureServices();
    }

    /// <summary>
    /// Registers services to the global service provider. Only available before the first use of the provider.
    /// </summary>
    /// <param name="registerAction">Action to register services.</param>
    /// <exception cref="ServiceProviderAlreadyBuiltException">Thrown when the provider is already built.</exception>
    public static void RegisterServices(Action<IServiceCollection> registerAction)
    {
        var current = Current;
        lock (current._providerLock)
        {
            if (current._serviceProvider is not null)
            {
                throw new ServiceProviderAlreadyBuiltException(
                    "No more services can be registered since the first use of the provider.");
            }
            registerAction.Invoke(current._collection);
        }
    }
    
    /// <summary>
    /// Tries to register services to the global service provider. Only available before the first use of the provider.
    /// </summary>
    /// <param name="registerAction">Action to register services.</param>
    /// <returns>Whether the registration is successful.</returns>
    public static bool TryRegisterServices(Action<IServiceCollection> registerAction)
    {
        var current = Current;
        lock (current._providerLock)
        {
            if (current._serviceProvider is not null || current._isDisposed) return false;
            registerAction.Invoke(current._collection);
            return true;
        }
    }

    /// <summary>
    /// Disposes the underlying DI container and all registered disposable singletons.
    /// Safe to call multiple times or before any service has been resolved.
    /// </summary>
    public static void Dispose()
    {
        var current = Volatile.Read(ref _current);
        if (current is null) return;

        ServiceProvider? providerToDispose;
        lock (current._providerLock)
        {
            if (current._isDisposed) return;
            current._isDisposed = true;
            providerToDispose = current._serviceProvider;
            current._serviceProvider = null;
        }

        providerToDispose?.Dispose();
    }

    /// <summary>
    /// Gets the service instance from the global service provider.
    /// </summary>
    /// <param name="serviceType">Type of the requested service.</param>
    /// <returns>Instance of the requested service, or <see langword="null"/> if unavailable or disposed.</returns>
    public object? GetService(Type serviceType)
    {
        ServiceProvider provider;
        lock (_providerLock)
        {
            if (_isDisposed) return null;
            provider = _serviceProvider ??= _collection.BuildServiceProvider();
        }
        return provider.GetService(serviceType);
    }
    
    public static T? GetService<T>() where T : class => Current.GetService<T>();
    
    public static IEnumerable<T> GetServices<T>() where T : class => Current.GetServices<T>();
}