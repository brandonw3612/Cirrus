using System.Collections.ObjectModel;
using System.ComponentModel;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Snapshots;
using Cirrus.LiveModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Dispatching;

namespace Cirrus.ViewModels;

public sealed partial class EqualizerBandItem : ObservableObject
{
    private readonly Action<int, double> _onGainChanged;
    private bool _suppressNotification;

    public int Index { get; }
    public string FrequencyLabel { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GainText))]
    public partial double Gain { get; set; }

    public string GainText => Math.Abs(Gain) < 0.05d
        ? "0"
        : Gain > 0d
            ? $"+{Gain:0.#}"
            : $"{Gain:0.#}";

    public EqualizerBandItem(int index, double frequencyHz, double initialGain, Action<int, double> onGainChanged)
    {
        Index = index;
        FrequencyLabel = frequencyHz >= 1000d
            ? $"{frequencyHz / 1000d:0.#}K"
            : $"{frequencyHz:0}";
        _onGainChanged = onGainChanged;
        _suppressNotification = true;
        Gain = initialGain;
        _suppressNotification = false;
    }

    internal void SetGainSilently(double gain)
    {
        if (Math.Abs(Gain - gain) < 1e-3d) return;
        _suppressNotification = true;
        try
        {
            Gain = gain;
        }
        finally
        {
            _suppressNotification = false;
        }
    }

    partial void OnGainChanged(double value)
    {
        if (_suppressNotification) return;
        _onGainChanged(Index, value);
    }
}

/// <summary>
/// Bindable view of the equalizer, audio output device and volume, backed by
/// <see cref="PlaybackController.AudioSettings"/> and updated on the UI thread.
/// </summary>
public sealed partial class AudioControlPanelViewModel : ObservableObject
{
    private readonly PlaybackController _controller = PlaybackController.Current;
    private readonly DispatcherQueue _dispatcherQueue;
    private int _isUpdatePending;
    private string? _selectedOutputDeviceId;
    private double _volumeBeforeMute = 0.5d;

    /// <summary>
    /// Set while a snapshot is being applied, so that the control updates it causes are not sent back as user changes.
    /// </summary>
    private bool _isApplying;

    public static AudioControlPanelViewModel Current { get; } = new();

    public PlaybackViewModel Playback { get; }

    #region Output Device

    [ObservableProperty] public partial bool IsSwitchingAudioOutputDevice { get; private set; }

    [ObservableProperty] public partial bool CanSelectAudioOutputDevice { get; private set; }

    /// <summary>
    /// The system default entry (with a <see langword="null"/> attachment), then the available devices by ID.
    /// </summary>
    public ObservableCollection<StaticText<string>> AvailableAudioOutputDevices { get; } = [];

    public StaticText<string>? SelectedAudioOutputDevice
    {
        get => AvailableAudioOutputDevices.FirstOrDefault(d =>
                   string.Equals(d.Attachment, _selectedOutputDeviceId, StringComparison.Ordinal))
               ?? AvailableAudioOutputDevices.FirstOrDefault();
        set
        {
            if (value is null || _isApplying) return;
            if (string.Equals(value.Attachment, _selectedOutputDeviceId, StringComparison.Ordinal)) return;
            // The controller publishes the switching state and the outcome; a failed switch reverts the selection.
            _ = _controller.SwitchOutputDeviceAsync(value.Attachment);
        }
    }

    #endregion

    #region Equalizer & Volume

    public List<LocalizedText<string>> AvailablePresets { get; }

    public List<EqualizerBandItem> Bands { get; }

    [ObservableProperty]
    public partial LocalizedText<string> SelectedPreset { get; set; } = null!;

    [ObservableProperty]
    public partial string VolumePercentageText { get; private set; } = "0%";

    #endregion

    private AudioControlPanelViewModel()
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        Playback = (WinApp.Current as App)!.Playback;

        // The preset keys and bands are fixed, so build them once.
        var settings = _controller.AudioSettings;
        AvailablePresets =
        [
            .. settings.AvailableEqualizerPresetKeys.Select(static key =>
                new LocalizedText<string>($"Controls/AudioControlPanel/Presets/{key}") { Attachment = key })
        ];
        Bands = [.. settings.EqualizerBandFrequencies.Select(CreateBand)];

        // Subscribe before reading so no change between the two is missed.
        _controller.AudioSettingsChanged += OnAudioSettingsChanged;
        Playback.PropertyChanged += OnPlaybackPropertyChanged;
        Apply(_controller.AudioSettings);
        UpdateVolumePercentageText();
    }

    /// <summary>
    /// Re-enumerates the output devices. Call on the UI thread, for example as the panel opens.
    /// </summary>
    [RelayCommand]
    public void RefreshAudioOutputDevices()
    {
        _controller.RefreshOutputDevices();
        // Show the refreshed list right away rather than on the next dispatcher turn.
        Apply(_controller.AudioSettings);
    }

    [RelayCommand]
    private void ToggleMute()
    {
        // Read the controller rather than the view model, which may not have caught up with a previous click.
        var volume = _controller.State.Volume;
        if (volume > 0.001d)
        {
            _volumeBeforeMute = volume;
            _controller.SetVolume(0d);
        }
        else
        {
            _controller.SetVolume(_volumeBeforeMute > 0.001d ? _volumeBeforeMute : 0.5d);
        }
    }

    partial void OnSelectedPresetChanged(LocalizedText<string> value)
    {
        if (_isApplying || value?.Attachment is not { } presetKey) return;
        _controller.SelectEqualizerPreset(presetKey);
    }

    private EqualizerBandItem CreateBand(double frequencyHz, int index) =>
        new(index, frequencyHz, 0d, OnBandGainChangedByUser);

    private void OnBandGainChangedByUser(int index, double gain)
    {
        if (_isApplying) return;
        _controller.SetEqualizerBandGain(index, gain);
    }

    private void OnPlaybackPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlaybackViewModel.Volume) or null or "")
        {
            UpdateVolumePercentageText();
        }
    }

    private void UpdateVolumePercentageText()
    {
        VolumePercentageText = $"{(int)Math.Round(Math.Clamp(Playback.Volume, 0d, 1d) * 100d)}%";
    }

    // AudioSettingsChanged may be raised on any thread. Coalesce bursts into a single UI-thread update
    // that reads the latest snapshot, which also avoids applying out-of-order deliveries.
    private void OnAudioSettingsChanged(object? sender, AudioSettingsSnapshot _)
    {
        if (Interlocked.Exchange(ref _isUpdatePending, 1) == 1) return;
        _dispatcherQueue.TryEnqueue(() =>
        {
            Volatile.Write(ref _isUpdatePending, 0);
            Apply(_controller.AudioSettings);
        });
    }

    private void Apply(AudioSettingsSnapshot settings)
    {
        _isApplying = true;
        try
        {
            SelectedPreset = FindPreset(settings.EqualizerPresetKey);
            for (var i = 0; i < Bands.Count && i < settings.EqualizerBandGains.Length; i++)
            {
                Bands[i].SetGainSilently(settings.EqualizerBandGains[i]);
            }

            var devicesChanged = SyncOutputDevices(settings.AvailableOutputDevices);
            var selectionChanged = !string.Equals(
                _selectedOutputDeviceId,
                settings.SelectedOutputDeviceId,
                StringComparison.Ordinal
            );
            // Re-sync the selection when a switch ends, so a failed switch reverts the combo box.
            var switchEnded = IsSwitchingAudioOutputDevice && !settings.IsSwitchingOutputDevice;

            _selectedOutputDeviceId = settings.SelectedOutputDeviceId;
            IsSwitchingAudioOutputDevice = settings.IsSwitchingOutputDevice;
            CanSelectAudioOutputDevice = settings.CanSelectOutputDevice;

            if (devicesChanged || selectionChanged || switchEnded)
            {
                OnPropertyChanged(nameof(SelectedAudioOutputDevice));
            }
        }
        finally
        {
            _isApplying = false;
        }
    }

    /// <returns>Whether the list changed.</returns>
    private bool SyncOutputDevices(AudioOutputDeviceOption[] devices)
    {
        var defaultLabel =
            "Views/SettingsView/Playback/AudioOutputDeviceSubmodule/DefaultDevice".GetLocalized() ?? "System default";
        List<(string? Id, string Name)> target = [(null, defaultLabel), .. devices.Select(static d => (d.Id, d.Name))];

        var isSame = target.Count == AvailableAudioOutputDevices.Count &&
                     target.Select((t, i) => (t, AvailableAudioOutputDevices[i])).All(static pair =>
                         string.Equals(pair.t.Id, pair.Item2.Attachment, StringComparison.Ordinal) &&
                         string.Equals(pair.t.Name, pair.Item2.DisplayText, StringComparison.Ordinal));
        if (isSame) return false;

        AvailableAudioOutputDevices.Clear();
        foreach (var (id, name) in target)
        {
            AvailableAudioOutputDevices.Add(new(name) { Attachment = id });
        }
        return true;
    }

    private LocalizedText<string> FindPreset(string key) =>
        AvailablePresets.Find(p => string.Equals(p.Attachment, key, StringComparison.Ordinal))
        ?? AvailablePresets[0];
}
