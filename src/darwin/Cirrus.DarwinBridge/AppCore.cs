using Cirrus.Application.Controllers;
using Cirrus.Application.Extensions;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.DarwinBridge.Services;
using Cirrus.Data;
using Cirrus.Playback.Darwin.Codecs;
using Cirrus.Playback.Darwin.Devices;
using Cirrus.Playback.Darwin.SystemMediaControls;
using Cirrus.Playback.Primitives;
using Cirrus.Playback.X;
using DotSwift.Attributes;
using Microsoft.Extensions.DependencyInjection;
using SoundFlow.Interfaces;

namespace Cirrus.DarwinBridge;

[SwiftExport(Name = "AppCore")]
public static class AppCore
{
    private static readonly Lock BootstrapLock = new();
    private static bool _isBootstrapped;
    private static bool _isShutDown;
    private static bool _isCacheInitialized;
    private static Task? _initializeServicesTask;

    /// <summary>
    /// Synchronously registers core services, builds the preference/DI foundation,
    /// initializes the network client and local cache schema, and restores any cached account
    /// session. Safe to call before any window is created.
    /// </summary>
    public static void Bootstrap(
        Func<ILocalizationService> localizationServiceF,
        Func<ISystemMediaControlsBridge> systemMediaControlsBridgeF
    )
    {
        lock (BootstrapLock)
        {
            if (_isBootstrapped || _isShutDown) return;

            var localDataFolder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var prefDir = Path.Join(localDataFolder, "preferences");
            var cacheDir = Path.Join(localDataFolder, "cache");
            ServicesProvider.TryRegisterServices(s => s
                .AddApplicationServices()
                .AddSingleton<IPreferenceAccessService>(_ => new PreferenceAccessService(prefDir))
                .AddSingleton<ICacheService>(_ => new SqliteCacheService(cacheDir))
                .AddSingleton<ILocalizationService>(_ => localizationServiceF())
                // Codec factory using macOS AudioToolbox.
                .AddSingleton<ICodecFactory, AudioToolboxCodecFactory>()
                // Media control service via NowPlaying Info Center on macOS
                .AddSingleton<ISystemMediaControlsService<ulong>>(_ => new DarwinSystemMediaControlsService(systemMediaControlsBridgeF()))
                // Audio device monitor via CoreAudio.
                .AddSingleton<ISystemAudioDeviceMonitor, DarwinSystemAudioDeviceMonitor>()
                .AddSingleton<IPlaybackService<ulong>, NocturnePlaybackService>()
            );
            Network.Client.Initialize().GetAwaiter().GetResult();
            try
            {
                if (ICacheService.GetService() is { } cacheService)
                {
                    cacheService.InitializeAsync().AsTask().GetAwaiter().GetResult();
                    _isCacheInitialized = true;
                    Console.WriteLine("Cache service initialized.");
                }
                AccountController.Current.RestoreCachedSessionAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AppCore] Failed to restore cached account session: {ex.Message}");
            }
            _isBootstrapped = true;
        }
    }

    /// <summary>
    /// Asynchronously initializes I/O- and hardware-backed services (SQLite cache fallback and playback engine).
    /// Must be called after <see cref="Bootstrap"/>.
    /// </summary>
    public static Task InitializeServicesAsync()
    {
        lock (BootstrapLock)
        {
            if (_isShutDown) return Task.CompletedTask;
            if (!_isBootstrapped)
            {
                throw new InvalidOperationException("AppCore.Bootstrap must be called before InitializeServicesAsync.");
            }
            return _initializeServicesTask ??= InitializeServicesCoreAsync();
        }
    }

    /// <summary>
    /// Gracefully shuts down core services (fading out and stopping the audio playback device,
    /// releasing CoreAudio listeners, and clearing system media controls) before process exit.
    /// Safe to call multiple times or before <see cref="Bootstrap"/>.
    /// </summary>
    public static void Shutdown()
    {
        lock (BootstrapLock)
        {
            if (_isShutDown) return;
            _isShutDown = true;
            if (!_isBootstrapped) return;
        }

        ServicesProvider.Dispose();
    }

    public static Task InitializeAsync(
        Func<ILocalizationService> localizationServiceF,
        Func<ISystemMediaControlsBridge> systemMediaControlsBridgeF
    )
    {
        Bootstrap(localizationServiceF, systemMediaControlsBridgeF);
        return InitializeServicesAsync();
    }

    private static async Task InitializeServicesCoreAsync()
    {
        try
        {
            if (!_isCacheInitialized && ICacheService.GetService() is { } cacheService)
            {
                await cacheService.InitializeAsync().ConfigureAwait(false);
                _isCacheInitialized = true;
                Console.WriteLine("Cache service initialized.");
            }
            if (ServicesProvider.GetService<IPlaybackService<ulong>>() is NocturnePlaybackService playbackService)
            {
                await playbackService.InitializeAsync().ConfigureAwait(false);
                Console.WriteLine("Playback service initialized.");
            }
        }
        catch
        {
            lock (BootstrapLock)
            {
                _initializeServicesTask = null;
            }
            throw;
        }
    }
}
