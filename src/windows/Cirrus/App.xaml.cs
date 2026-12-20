using Cirrus.Application.Controllers;
using Cirrus.Application.Extensions;
using Cirrus.Base.Services.Abstract;
using Cirrus.Base.Services;
using Cirrus.Data;
using Cirrus.Network;
using Cirrus.Playback.Primitives;
using Cirrus.Playback.Windows.Codecs;
using Cirrus.Playback.Windows.Devices;
using Cirrus.Playback.Windows.SystemMediaControls;
using Cirrus.Playback.X;
using Cirrus.Services;
using Cirrus.Utilities;
using Cirrus.ViewModels;
using Cirrus.Views;
using H.NotifyIcon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using SoundFlow.Interfaces;

namespace Cirrus;

public sealed partial class App
{
    public MainWindow? MainWindow { get; private set; }

    /// <summary>
    /// App-wide account state. Available once <see cref="OnLaunched"/> has restored the session.
    /// </summary>
    public AccountViewModel Account { get; private set; } = null!;

    /// <summary>
    /// App-wide quick-access playlists. Available once <see cref="OnLaunched"/> has restored the session.
    /// </summary>
    public QuickAccessViewModel QuickAccess { get; private set; } = null!;

    /// <summary>
    /// App-wide playback state and transport controls. Available once <see cref="OnLaunched"/> has restored the session.
    /// </summary>
    public PlaybackViewModel Playback { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        ServicesProvider.TryRegisterServices(static col =>
            col.AddApplicationServices()
                .AddSingleton<IPreferenceAccessService, PreferenceAccessService>()
                .AddSingleton<ILocalizationService, LocalizationService>()
                // Codec factory using Windows Media Foundation.
                .AddSingleton<ICodecFactory, MediaFoundationCodecFactory>()
                // Media player service via SMTC.
                .AddSingleton<ISystemMediaControlsService<ulong>, WindowsSystemMediaControlsService>()
                // Audio device monitor.
                .AddSingleton<ISystemAudioDeviceMonitor, WindowsSystemAudioDeviceMonitor>()
                .AddSingleton<IPlaybackService<ulong>, NocturnePlaybackService>()
                .AddSingleton<ICacheService>(new SqliteCacheService(AppEnvironment.LocalCacheFolder))
        // .AddSingleton<ISoftwareUpdateService, SoftwareUpdateService>()
        // .RegisterHttpClientForConsumerService<SoftwareUpdateService>()
        );
        if (UserPreferenceService.GetService() is { } userPreferenceService)
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride =
                LanguageUtility.GetSupportedSystemLanguage(userPreferenceService.General.DisplayLanguage);
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (UserPreferenceService.GetService() is not { } userPreferenceService) return;
        if (userPreferenceService.Appearance.DisplayFont is { } fontName)
        {
            FontFamily font = new(fontName);
            Resources["ContentControlThemeFontFamily"] = font;
            Resources.MergedDictionaries.Add(XamlReader.Load("""
                <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                    <Style TargetType="MenuFlyoutPresenter" BasedOn="{StaticResource DefaultMenuFlyoutPresenterStyle}">
                        <Setter Property="FontFamily" Value="{StaticResource ContentControlThemeFontFamily}" />
                    </Style>
                    <Style TargetType="MenuFlyoutItem" BasedOn="{StaticResource DefaultMenuFlyoutItemStyle}">
                        <Setter Property="FontFamily" Value="{StaticResource ContentControlThemeFontFamily}" />
                    </Style>
                    <Style TargetType="MenuFlyoutSubItem" BasedOn="{StaticResource DefaultMenuFlyoutSubItemStyle}">
                        <Setter Property="FontFamily" Value="{StaticResource ContentControlThemeFontFamily}" />
                    </Style>
                    <Style TargetType="ToggleMenuFlyoutItem" BasedOn="{StaticResource DefaultToggleMenuFlyoutItemStyle}">
                        <Setter Property="FontFamily" Value="{StaticResource ContentControlThemeFontFamily}" />
                    </Style>
                </ResourceDictionary>
                """) as ResourceDictionary);
        }
        var mainInstance = AppInstance.FindOrRegisterForKey("CirrusMainInstance");
        if (!mainInstance.IsCurrent)
        {
            var activatedEventArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            await mainInstance.RedirectActivationToAsync(activatedEventArgs);
            Environment.Exit(0);
        }
        mainInstance.Activated += OnActivated;
        await Client.Initialize();
        var dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        Account = new AccountViewModel(dispatcherQueue);
        QuickAccess = new QuickAccessViewModel(dispatcherQueue);
        Playback = new PlaybackViewModel(dispatcherQueue);
        // The cache must be ready before the account is touched: restoring reads it, and reloading writes to it.
        if (ICacheService.GetService() is { } cacheService)
        {
            await cacheService.InitializeAsync();
        }
        // Settle the login state before creating the window: its first navigation depends on it.
        var account = AccountController.Current;
        try
        {
            await account.RestoreCachedSessionAsync();
        }
        catch
        {
            // A broken cache only costs the shortcut: the reload below still settles the account.
        }
        if (account.IsLoggedIn)
        {
            // Signed in from the cache: show the window now and refresh the account in the background.
            _ = ReloadAccountAsync(account);
        }
        else
        {
            await ReloadAccountAsync(account);
        }
        MainWindow = new MainWindow();
        MainWindow.Activate();
        if (ServicesProvider.GetService<ISystemMediaControlsService<ulong>>() is WindowsSystemMediaControlsService smtc)
        {
            smtc.Initialize(MainWindow);
        }
        if (ServicesProvider.GetService<IPlaybackService<ulong>>() is NocturnePlaybackService playbackService)
        {
            await playbackService.InitializeAsync();
        }
    }
    
    /// <summary>
    /// Refreshes the account online. Offline or transient failures keep the current state
    /// (the cached account, or signed out); the user can retry from the account button.
    /// </summary>
    private static async Task ReloadAccountAsync(AccountController account)
    {
        try
        {
            await account.ReloadAsync();
        }
        catch
        {
            // Keep the current state.
        }
    }

    private void OnActivated(object? sender, AppActivationArguments e)
    {
        if (MainWindow is not { } window) return;
        window.DispatcherQueue.TryEnqueue(() =>
        {
            window.Show();
            window.Activate();
        });
    }
}
