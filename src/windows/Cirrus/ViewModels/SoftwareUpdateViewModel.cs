using System.Collections.ObjectModel;
using Windows.UI;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Commanding;
using Cirrus.Models.Business.Developer;
using Cirrus.Primitives;
using Cirrus.Services;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.ViewModels;

public partial class SoftwareUpdateViewModel : ViewModel
{
    public override string ViewIdentifier => "SoftwareUpdate";

    public ObservableCollection<ISoftwareUpdate> AvailableUpdates { get; } = new();

    [ObservableProperty] public partial Color IndicatorBackgroundColor { get; set; } = Colors.Transparent;
    [ObservableProperty] public partial string IndicatorText { get; set; } = string.Empty;
    [ObservableProperty] public partial string IndicatorIconGlyph { get; set; } = string.Empty;
    [ObservableProperty] public partial string LastCheckedTime { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    public partial bool IsChecking { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyPropertyChangedFor(nameof(CanApplyCustomUpdateSource))]
    public partial bool IsDownloading { get; set; }

    [ObservableProperty] public partial int DownloadProgress { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomUpdateSourceSelected))]
    [NotifyPropertyChangedFor(nameof(CanApplyCustomUpdateSource))]
    public partial int SelectedUpdateSourceModeIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdateSourceValidationError))]
    [NotifyPropertyChangedFor(nameof(CanApplyCustomUpdateSource))]
    public partial string CustomUpdateSourceInput { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdateSourceValidationError))]
    [NotifyPropertyChangedFor(nameof(CanApplyCustomUpdateSource))]
    public partial string UpdateSourceValidationError { get; set; } = string.Empty;

    public ResolvedUpdateSource ActiveUpdateSource { get; private set; } = VelopackSoftwareUpdateService.DefaultSource;

    public bool IsBusy => IsChecking || IsDownloading;

    public bool IsCustomUpdateSourceSelected => SelectedUpdateSourceModeIndex == 1;

    public bool HasUpdateSourceValidationError => !string.IsNullOrEmpty(UpdateSourceValidationError);

    public bool CanApplyCustomUpdateSource
    {
        get
        {
            if (IsDownloading || !IsCustomUpdateSourceSelected) return false;
            if (!VelopackSoftwareUpdateService.TryResolveUpdateSource(CustomUpdateSourceInput, out var resolved) ||
                resolved is null)
            {
                return false;
            }

            return ActiveUpdateSource != resolved;
        }
    }

    public bool ArePreviewBuildsEnabled
    {
        get => _userPreferenceService?.General.ArePreviewBuildsEnabled ?? false;
        set
        {
            if (_userPreferenceService is null || _userPreferenceService.General.ArePreviewBuildsEnabled == value)
            {
                return;
            }

            _userPreferenceService.General.ArePreviewBuildsEnabled = value;
            OnPropertyChanged();
            _ = GetUpdates();
        }
    }

    private UserPreferenceService? _userPreferenceService;
    private ISoftwareUpdateService? _softwareUpdateService;
    private CancellationTokenSource? _checkCancellation;
    private bool _isSyncingUpdateSource;

    public SoftwareUpdateViewModel()
    {
        SetIndicatorStatus(IndicatorStatus.Checking);
        LastCheckedTime = string.Empty;
        IsChecking = false;
        IsDownloading = false;
    }

    partial void OnSelectedUpdateSourceModeIndexChanged(int value)
    {
        if (_isSyncingUpdateSource) return;

        UpdateSourceValidationError = string.Empty;

        if (value == 0)
        {
            if (ActiveUpdateSource.Kind != UpdateSourceKind.OfficialGitHub && _userPreferenceService is not null)
            {
                ActiveUpdateSource = VelopackSoftwareUpdateService.DefaultSource;
                _userPreferenceService.General.UpdateSource = ActiveUpdateSource.DisplayValue;
                OnPropertyChanged(nameof(CanApplyCustomUpdateSource));
                _ = GetUpdates();
            }
            return;
        }

        if (string.IsNullOrWhiteSpace(CustomUpdateSourceInput) &&
            ActiveUpdateSource.Kind == UpdateSourceKind.CustomStaticMirror)
        {
            _isSyncingUpdateSource = true;
            CustomUpdateSourceInput = ActiveUpdateSource.DisplayValue;
            _isSyncingUpdateSource = false;
        }
    }

    partial void OnCustomUpdateSourceInputChanged(string value)
    {
        if (_isSyncingUpdateSource) return;
        ValidateCustomUpdateSourceInput(value);
    }

    public override async Task LoadDataAsync()
    {
        _userPreferenceService = UserPreferenceService.GetService();
        if (_userPreferenceService is null) throw new Exception("Internal fatal error: Could not load preference service.");
        _softwareUpdateService = ISoftwareUpdateService.GetService();
        if (_softwareUpdateService is null) throw new Exception("Internal fatal error: Could not load software update service.");

        var effectiveSource = VelopackSoftwareUpdateService.ResolveEffectiveUpdateSource(
            _userPreferenceService.General.UpdateSource);

        _isSyncingUpdateSource = true;
        ActiveUpdateSource = effectiveSource;
        SelectedUpdateSourceModeIndex = effectiveSource.Kind == UpdateSourceKind.CustomStaticMirror ? 1 : 0;
        CustomUpdateSourceInput = effectiveSource.Kind == UpdateSourceKind.CustomStaticMirror
            ? effectiveSource.DisplayValue
            : string.Empty;
        UpdateSourceValidationError = string.Empty;
        _isSyncingUpdateSource = false;
        OnPropertyChanged(nameof(CanApplyCustomUpdateSource));

        OnPropertyChanged(nameof(ArePreviewBuildsEnabled));
        await GetUpdates();
    }

    protected override void RecycleDisposable()
    {
        _checkCancellation?.Cancel();
        _checkCancellation?.Dispose();
        _checkCancellation = null;
    }

    [RelayCommand]
    private async Task ApplyCustomUpdateSource()
    {
        if (IsDownloading || _userPreferenceService is null) return;

        if (!VelopackSoftwareUpdateService.TryResolveUpdateSource(CustomUpdateSourceInput, out var resolved) ||
            resolved is null)
        {
            var errorText = "Notifications/InvalidUpdateSource".GetLocalized()
                            ?? "Enter a valid HTTP/HTTPS URL.";
            UpdateSourceValidationError = errorText;
            MainWindow.Current?.ShowNotification(errorText, 4000, InfoBarSeverity.Warning);
            return;
        }

        _isSyncingUpdateSource = true;
        UpdateSourceValidationError = string.Empty;
        ActiveUpdateSource = resolved;
        SelectedUpdateSourceModeIndex = resolved.Kind == UpdateSourceKind.CustomStaticMirror ? 1 : 0;
        CustomUpdateSourceInput = resolved.Kind == UpdateSourceKind.CustomStaticMirror
            ? resolved.DisplayValue
            : string.Empty;
        _isSyncingUpdateSource = false;

        _userPreferenceService.General.UpdateSource = resolved.DisplayValue;
        OnPropertyChanged(nameof(CanApplyCustomUpdateSource));
        await GetUpdates();
    }

    private void ValidateCustomUpdateSourceInput(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || VelopackSoftwareUpdateService.TryResolveUpdateSource(value, out _))
        {
            UpdateSourceValidationError = string.Empty;
            return;
        }

        UpdateSourceValidationError = "Notifications/InvalidUpdateSource".GetLocalized()
                                      ?? "Enter a valid HTTP/HTTPS URL.";
    }

    [RelayCommand]
    private async Task DownloadUpdate(ISoftwareUpdate update)
    {
        if (IsBusy) return;

        if (_softwareUpdateService is VelopackSoftwareUpdateService velopackService &&
            update is VelopackSoftwareUpdate { CanApplyInPlace: true } velopackUpdate)
        {
            IsDownloading = true;
            DownloadProgress = 0;
            try
            {
                await velopackService.DownloadAndApplyUpdateAsync(
                    velopackUpdate,
                    onProgress: progress => DispatcherQueue?.TryEnqueue(() => DownloadProgress = progress),
                    beforeRestart: () => MainWindow.Current?.DisposeTrayIcons());
            }
            catch
            {
                SetIndicatorStatus(IndicatorStatus.ServiceError);
                IsDownloading = false;
            }
            return;
        }

        NavigateCommand.Instance.Execute(update);
    }

    [RelayCommand]
    private async Task GetUpdates()
    {
        if (IsDownloading) return;

        _checkCancellation?.Cancel();
        _checkCancellation?.Dispose();
        var cts = new CancellationTokenSource();
        _checkCancellation = cts;

        IsChecking = true;
        if (_softwareUpdateService is null)
        {
            SetIndicatorStatus(IndicatorStatus.ServiceError);
            IsChecking = false;
            return;
        }

        SetIndicatorStatus(IndicatorStatus.Checking);
        AvailableUpdates.Clear();

        try
        {
            bool hasUpdates;
            if (_softwareUpdateService is VelopackSoftwareUpdateService velopackService)
            {
                var result = await velopackService.CheckForUpdatesAsync(
                    ArePreviewBuildsEnabled,
                    cancellationToken: cts.Token);
                if (cts.IsCancellationRequested) return;

                foreach (var update in result.Updates.OrderDescending())
                {
                    AvailableUpdates.Add(update);
                }

                hasUpdates = result.HasUpdates;
            }
            else
            {
                List<ISoftwareUpdate> updateList = [];
                await foreach (var update in _softwareUpdateService.FetchUpdatesAsync(ArePreviewBuildsEnabled))
                {
                    updateList.Add(update);
                }

                if (cts.IsCancellationRequested) return;

                foreach (var update in updateList.OrderDescending())
                {
                    AvailableUpdates.Add(update);
                }

                hasUpdates = AvailableUpdates.Count > 0 && AvailableUpdates[0].IsUpdatable;
            }

            SetIndicatorStatus(hasUpdates ? IndicatorStatus.UpdatesAvailable : IndicatorStatus.UpToDate);
            var updatedTime = DateTimeOffset.Now;
            _userPreferenceService!.General.UpdateCheckedTime = updatedTime;
            LastCheckedTime =
                string.Format("Views/SoftwareUpdateView/UpdateCheckedTimeFormatString".GetLocalized() ?? "{0}",
                    updatedTime.ToLocalTime().ToString("g"));
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer check (e.g., toggling preview or changing mirror URL).
        }
        catch
        {
            if (!cts.IsCancellationRequested)
            {
                SetIndicatorStatus(IndicatorStatus.ServiceError);
            }
        }
        finally
        {
            if (ReferenceEquals(_checkCancellation, cts))
            {
                IsChecking = false;
            }
        }
    }

    private void SetIndicatorStatus(IndicatorStatus status)
    {
        IndicatorBackgroundColor = status switch
        {
            IndicatorStatus.UpToDate => Color.FromArgb(100, 82, 204, 0),
            IndicatorStatus.Checking => Color.FromArgb(100, 0, 163, 204),
            IndicatorStatus.UpdatesAvailable => Color.FromArgb(100, 204, 163, 0),
            _ => Color.FromArgb(100, 204, 0, 0)
        };

        var textKey = status switch
        {
            IndicatorStatus.UpToDate => "UpToDate",
            IndicatorStatus.Checking => "Checking",
            IndicatorStatus.UpdatesAvailable => "UpdatesAvailable",
            _ => "ServiceError"
        };
        IndicatorText = ("Views/SoftwareUpdateView/IndicatorText/" + textKey).GetLocalized() ?? "{Invalid Resource}";

        IndicatorIconGlyph = status switch
        {
            IndicatorStatus.UpToDate => "\uE920",
            IndicatorStatus.Checking => "\uE921",
            IndicatorStatus.UpdatesAvailable => "\uE922",
            _ => "\uE923"
        };
    }
    
    private enum IndicatorStatus
    {
        UpToDate, UpdatesAvailable, ServiceError, Checking
    }
}