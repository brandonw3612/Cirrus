using System.Collections.ObjectModel;
using Windows.ApplicationModel;
using Windows.System;
using Cirrus.Application.Controllers;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Commanding.Primitives;
using Cirrus.Dialogs;
using Cirrus.LiveModels;
using Cirrus.Models.Business.Appearance;
using Cirrus.Models.Shared.Track;
using Cirrus.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using AppInstance = Microsoft.Windows.AppLifecycle.AppInstance;

namespace Cirrus.ViewModels;

public partial class SettingsViewModel : ViewModel
{
    public override string ViewIdentifier => "Settings";

    private UserPreferenceService? _userPreferenceService;
    private readonly SettingsController _settingsController = SettingsController.Current;
    private readonly LastFmController _lastFmController = LastFmController.Current;

    [ObservableProperty] public partial bool IsLastFmConfigured { get; set; }

    [ObservableProperty] public partial bool IsLastFmAuthenticated { get; set; }

    [ObservableProperty] public partial string LastFmAccountName { get; set; } = string.Empty;

    public List<LocalizedText<DisplayTheme>> AvailableThemes { get; } =
    [
        new("Views/SettingsView/ThemeName/Default") { Attachment = DisplayTheme.System },
        new("Views/SettingsView/ThemeName/Light") { Attachment = DisplayTheme.Light },
        new("Views/SettingsView/ThemeName/Dark") { Attachment = DisplayTheme.Dark }
    ];

    private DisplayTheme ApplicationTheme
    {
        get => _userPreferenceService!.Appearance.DisplayTheme;
        set
        {
            _userPreferenceService!.Appearance.DisplayTheme = value;
            if (MainWindow.Current is not { } window) return;
            window.UpdateTheme(value);
        }
    }

    public LocalizedText ApplicationThemeBound
    {
        get => AvailableThemes.Find(t => t.Attachment == ApplicationTheme) ?? AvailableThemes[0];
        set => ApplicationTheme = value.Attachment as DisplayTheme? ?? DisplayTheme.System;
    }

    public List<StaticText<string>> AvailableLanguages { get; } =
    [
        new("Views/SettingsView/LanguageName/Default".GetLocalized()!),
        new("简体中文") { Attachment = "zh-Hans" },
        new("繁體中文") { Attachment = "zh-Hant" },
        new("English (United States)") { Attachment = "en-US" }
    ];

    private string? ApplicationLanguage
    {
        get => _userPreferenceService!.General.DisplayLanguage;
        set
        {
            _userPreferenceService!.General.DisplayLanguage = value;
            RequestRestart("MessageBoxes/RequestRestart/LanguageSwitch/Content".GetLocalized() ?? "{Invalid Resource}");
        }
    }

    public StaticText<string> ApplicationLanguageBound
    {
        get => AvailableLanguages.Find(l => l.Attachment == ApplicationLanguage) ?? AvailableLanguages[0];
        set => ApplicationLanguage = value.Attachment;
    }

    public List<StaticText<FontFamily>> AvailableFonts { get; } = [];

    private string? DisplayFont
    {
        get => _userPreferenceService!.Appearance.DisplayFont;
        set
        {
            _userPreferenceService!.Appearance.DisplayFont = value;
            RequestRestart("MessageBoxes/RequestRestart/FontSwitch/Content".GetLocalized() ?? "{Invalid Resource}");
        }
    }

    public StaticText<FontFamily> DisplayFontBound
    {
        get => AvailableFonts.FirstOrDefault(f => f.Attachment?.Source == DisplayFont) ?? AvailableFonts[0];
        set => DisplayFont = value.Attachment?.Source;
    }

    public bool IsBatterySaverEnabled
    {
        get => _userPreferenceService!.General.IsBatterySaverEnabled;
        set
        {
            _userPreferenceService!.General.IsBatterySaverEnabled = value;
            // TODO: Apply directly.
            OnPropertyChanged();
        }
    }

    public bool IsBxbLyricsEnabled
    {
        get => _userPreferenceService!.Appearance.IsBxbLyricsEnabled;
        set => _userPreferenceService!.Appearance.IsBxbLyricsEnabled = value;
    }

    public bool IsDynaBackEnabled
    {
        get => _userPreferenceService!.Appearance.IsDynaBackEnabled;
        set => _userPreferenceService!.Appearance.IsDynaBackEnabled = value;
    }

    public bool RunsInBackground
    {
        get => _userPreferenceService!.General.RunsInBackground;
        set
        {
            if (_userPreferenceService!.General.RunsInBackground == value) return;
            _userPreferenceService!.General.RunsInBackground = value;
            if (MainWindow.Current is not { } window) return;
            window.UpdateRunsInBackground(value);
        }
    }

    [ObservableProperty] public partial bool IsHotLyricInstalled { get; set; }

    public bool IsHotLyricAutoLaunched
    {
        get => _userPreferenceService!.General.AutoLaunchesHotLyric;
        set
        {
            _userPreferenceService!.General.AutoLaunchesHotLyric = value;
            if (value) LaunchHotLyric();
        }
    }

    public ObservableCollection<LocalizedText> AvailableAudioQualities { get; } =
    [
        CreateAudioQualityOption(AudioQuality.Standard),
        CreateAudioQualityOption(AudioQuality.Higher)
    ];

    private AudioQuality PreferredAudioQuality
    {
        get => _settingsController.State.AudioQuality;
        set => _settingsController.SetAudioQuality(value);
    }

    public LocalizedText PreferredAudioQualityBound
    {
        get => AvailableAudioQualities.FirstOrDefault(q => PreferredAudioQuality.Equals(q.Attachment)) ??
               AvailableAudioQualities.ElementAtOrDefault(1) ??
               AvailableAudioQualities[0];
        set => PreferredAudioQuality = value.Attachment as AudioQuality? ?? AudioQuality.Higher;
    }

    public bool IsDirectSwitchEnabled
    {
        get => _settingsController.State.IsDirectSwitchEnabled;
        set => _settingsController.SetDirectSwitchEnabled(value);
    }

    public bool IsAudioCrossfadeEnabled
    {
        get => _settingsController.State.IsAudioCrossfadeEnabled;
        set
        {
            if (_settingsController.State.IsAudioCrossfadeEnabled == value) return;
            _settingsController.SetAudioCrossfadeEnabled(value);
            OnPropertyChanged();
        }
    }

    public double AudioCrossfadeDuration
    {
        get => _settingsController.State.AudioCrossfadeDuration;
        set => _settingsController.SetAudioCrossfadeDuration(value);
    }

    public bool IsIpFixOn
    {
        get => _settingsController.State.IsIpFixEnabled;
        set => _settingsController.SetIpFixEnabled(value);
    }

    public bool IsHttpFallbackEnabled
    {
        get => _settingsController.State.IsHttpFallbackEnabled;
        set => _settingsController.SetHttpFallbackEnabled(value);
    }

    public string ApplicationName => Package.Current.DisplayName;
    public string FrameworkVersion => Environment.Version.ToString();
    public string ApplicationVersion => Package.Current.Id.Version.ToFormattedString();
    public string InstalledDate => Package.Current.InstalledDate.ToLocalTime().ToString("yyyy-MM-dd");

    public override async Task LoadDataAsync()
    {
        if (UserPreferenceService.GetService() is not { } service)
        {
            throw new Exception("Internal fatal error: Could not load preference service.");
        }

        _userPreferenceService = service;
        ApplySettingsState(_settingsController.State);
        ApplyLastFmState(_lastFmController.State);

        var systemFonts = Microsoft.Graphics.Canvas.Text.CanvasTextFormat.GetSystemFontFamilies()
            .Where(static f => f is { Length: > 0 }).Distinct().OrderBy(static f => f).ToArray();
        var defaultFont = systemFonts.Contains("Segoe UI Variable") ? "Segoe UI Variable" : "Segoe UI";
        AvailableFonts.Clear();
        AvailableFonts.Add(new("Views/SettingsView/Appearance/FontName/Default".GetLocalized()!)
            { Attachment = new(defaultFont) });
        AvailableFonts.AddRange(systemFonts.Select(f => new StaticText<FontFamily>(f) { Attachment = new(f) }));

        IsHotLyricInstalled =
            await Launcher.QueryUriSupportAsync(new Uri("hot-lyric://"), LaunchQuerySupportType.Uri) is
                LaunchQuerySupportStatus.Available;
    }

    protected override void AllocateDisposable()
    {
        _settingsController.StateChanged += OnSettingsStateChanged;
        _lastFmController.StateChanged += OnLastFmStateChanged;
        // Catch up with any change that happened while the view model was recycled.
        ApplySettingsState(_settingsController.State);
        ApplyLastFmState(_lastFmController.State);
    }

    protected override void RecycleDisposable()
    {
        _settingsController.StateChanged -= OnSettingsStateChanged;
        _lastFmController.StateChanged -= OnLastFmStateChanged;
    }

    private void OnSettingsStateChanged(object? sender, SettingsSnapshot state) =>
        DispatcherQueue?.TryEnqueue(() => ApplySettingsState(state));

    private void ApplySettingsState(SettingsSnapshot state)
    {
        var currentQualities = AvailableAudioQualities
            .Select(static item => item.Attachment)
            .OfType<AudioQuality>()
            .ToArray();
        if (!currentQualities.SequenceEqual(state.AvailableAudioQualities))
        {
            AvailableAudioQualities.Clear();
            foreach (var quality in state.AvailableAudioQualities)
            {
                AvailableAudioQualities.Add(CreateAudioQualityOption(quality));
            }
        }

        OnPropertyChanged(nameof(PreferredAudioQualityBound));
        OnPropertyChanged(nameof(IsDirectSwitchEnabled));
        OnPropertyChanged(nameof(IsAudioCrossfadeEnabled));
        OnPropertyChanged(nameof(AudioCrossfadeDuration));
        OnPropertyChanged(nameof(IsIpFixOn));
        OnPropertyChanged(nameof(IsHttpFallbackEnabled));
    }

    private static LocalizedText CreateAudioQualityOption(AudioQuality quality) => new(quality switch
    {
        AudioQuality.Standard => "Views/SettingsView/AudioQuality/Standard",
        AudioQuality.Higher => "Views/SettingsView/AudioQuality/Higher",
        AudioQuality.Lossless => "Views/SettingsView/AudioQuality/Lossless",
        AudioQuality.HiRes => "Views/SettingsView/AudioQuality/HiRes",
        AudioQuality.Spatial => "Views/SettingsView/AudioQuality/Spatial",
        AudioQuality.Surround => "Views/SettingsView/AudioQuality/Surround",
        AudioQuality.Master => "Views/SettingsView/AudioQuality/Master",
        _ => "Views/SettingsView/AudioQuality/Higher"
    }) { Attachment = quality };

    // StateChanged may be raised from a thread-pool thread; marshal back to the UI thread.
    private void OnLastFmStateChanged(object? sender, LastFmStateSnapshot state) =>
        DispatcherQueue?.TryEnqueue(() => ApplyLastFmState(state));

    private void ApplyLastFmState(LastFmStateSnapshot state)
    {
        IsLastFmConfigured = state.IsConfigured;
        IsLastFmAuthenticated = state.IsAuthenticated;
        LastFmAccountName = state.Username ?? string.Empty;
    }

    private static RelayCommandEx<FrameworkElement, RoutedEventArgs>? _showAttachedFlyoutCommand;

    public RelayCommandEx<FrameworkElement, RoutedEventArgs> ShowAttachedFlyoutCommand => _showAttachedFlyoutCommand ??=
        new((sender, _) =>
        {
            if (sender is null) return;
            FlyoutBase.GetAttachedFlyout(sender).ShowAt(sender);
        });

    [RelayCommand]
    private async Task ConnectLastFmAsync()
    {
        if (MainWindow.Current is not { } window || !_lastFmController.State.IsConfigured) return;
        WebLoginWindow loginWindow = new();
        await loginWindow.ShowAtAsync(window);
    }

    [RelayCommand]
    private void DisconnectLastFm() => _lastFmController.LogOut();

    [RelayCommand]
    private async Task ShowKeyboardShortcutsCustomizationDialog()
    {
        if (MainWindow.Current is not { } window) return;
        ContentDialog dialog = new()
        {
            Title = "Dialogs/KeyboardShortcutsCustomizationDialog/Title".GetLocalized(),
            Content = new KeyboardShortcutsCustomizationDialogContent(),
            PrimaryButtonText = "Controls/Buttons/Save/Content".GetLocalized(),
            CloseButtonText = "Controls/Buttons/Cancel/Content".GetLocalized(),
            DefaultButton = ContentDialogButton.Primary,
        };

        static async void OnDialogOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            if (sender.Content is not KeyboardShortcutsCustomizationDialogContent content) return;
            await content.LoadConfigAsync();
            sender.Opened -= OnDialogOpened;
        }

        static async void OnPrimaryButtonClicked(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            args.Cancel = true;
            if (sender.Content is not KeyboardShortcutsCustomizationDialogContent content) return;
            if (!content.TryExportConfig(out var config)) return;
            if (MainWindow.Current is { } w) w.ApplyKeyboardHandler(config);
            await config.SaveAsync();
            sender.PrimaryButtonClick -= OnPrimaryButtonClicked;
            sender.Hide();
        }

        dialog.PrimaryButtonClick += OnPrimaryButtonClicked;
        dialog.Opened += OnDialogOpened;
        await window.DialogController.ShowCustomContentDialogAsync(dialog);
    }

    [RelayCommand]
    private async Task LaunchStoreForHotLyric()
    {
        await Launcher.LaunchUriAsync(new("ms-windows-store://pdp/?ProductId=9MXFFHVQVBV9&mode=mini"));
    }

    [RelayCommand]
    private async Task ShowNetworkProxyConfigDialog()
    {
        if (MainWindow.Current is not { } window) return;
        var content = new NetworkProxyConfigDialogContent();
        ContentDialog dialog = new()
        {
            Title = "Dialogs/NetworkProxyConfigDialog/Title".GetLocalized(),
            Content = content,
            CloseButtonText = "Controls/Buttons/Save/Content".GetLocalized(),
            CloseButtonCommand = new RelayCommand(content.ViewModel.UpdateSettings),
            DefaultButton = ContentDialogButton.Close,
        };
        await window.DialogController.ShowCustomContentDialogAsync(dialog);
    }

    [RelayCommand]
    private void GoToUpdatesAndExperiences()
    {
        if (MainWindow.Current is not { } window) return;
        window.Navigate(typeof(SoftwareUpdateView));
    }

    [RelayCommand]
    private async Task ViewOnGitHub()
    {
        await Launcher.LaunchUriAsync(new("https://github.com/brandonw3612/Cirrus"));
    }

    private static async void LaunchHotLyric()
    {
        var queryResults = await Launcher.QueryUriSupportAsync(new("hot-lyric://"), LaunchQuerySupportType.Uri);
        if (queryResults is not LaunchQuerySupportStatus.Available) return;
        await Launcher.LaunchUriAsync(new("hot-lyric:///?from=17588BrandonWong.Cirrus_13cqesaq5mk46"));
    }

    private static async void RequestRestart(string content)
    {
        if (MainWindow.Current is not { } window) return;
        await window.DialogController.ShowMessageBoxAsync(
            "MessageBoxes/RequestRestart/Title".GetLocalized() ?? "{Invalid Resource}",
            content,
            "MessageBoxes/RequestRestart/PrimaryButtonText".GetLocalized() ?? "{Invalid Resource}",
            "MessageBoxes/RequestRestart/CancelButtonText".GetLocalized() ?? "{Invalid Resource}",
            () => { AppInstance.Restart(string.Empty); }
        );
    }
}
