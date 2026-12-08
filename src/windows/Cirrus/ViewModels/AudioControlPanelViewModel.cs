using System.Collections.ObjectModel;
using System.ComponentModel;
using Cirrus.Base.Services;
using Cirrus.LiveModels;
using Cirrus.Playback.Primitives;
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

public sealed partial class AudioControlPanelViewModel : ObservableObject
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly IPlaybackService<ulong> _playbackService;
    private readonly IAudioOutputDeviceProvider? _audioOutputDeviceProvider;
    private bool _isSyncingFromService;
    private bool _isRefreshingAudioOutputDevices;
    private double _volumeBeforeMute = 0.5d;

    public static AudioControlPanelViewModel Current { get; } = new();

    public PlaybackServiceBridge PlaybackServiceBridge => PlaybackServiceBridge.Current;

    #region Output Device

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelectAudioOutputDevice))]
    public partial bool IsSwitchingAudioOutputDevice { get; set; }

    public bool CanSelectAudioOutputDevice => _audioOutputDeviceProvider is not null && !IsSwitchingAudioOutputDevice;

    public ObservableCollection<StaticText<string>> AvailableAudioOutputDevices { get; } = [];

    public StaticText<string>? SelectedAudioOutputDevice
    {
        get
        {
            var savedId = NormalizeAudioOutputDeviceId(_playbackService.AudioOutputDeviceId);
            if (savedId is not null)
            {
                var matched = AvailableAudioOutputDevices.FirstOrDefault(d =>
                    string.Equals(d.Attachment, savedId, StringComparison.Ordinal));
                if (matched is not null) return matched;
            }

            return AvailableAudioOutputDevices.FirstOrDefault();
        }
        set
        {
            if (value is null || _isRefreshingAudioOutputDevices || _audioOutputDeviceProvider is null) return;
            var targetId = NormalizeAudioOutputDeviceId(value.Attachment);
            var currentId = NormalizeAudioOutputDeviceId(_playbackService.AudioOutputDeviceId);
            if (string.Equals(targetId, currentId, StringComparison.Ordinal)) return;
            SwitchAudioOutputDeviceAsync(targetId);
        }
    }

    #endregion

    #region Equalizer & Volume

    public List<LocalizedText<string>> AvailablePresets { get; }

    public List<EqualizerBandItem> Bands { get; }

    [ObservableProperty]
    public partial LocalizedText<string> SelectedPreset { get; set; } = null!;

    [ObservableProperty]
    public partial string VolumePercentageText { get; set; } = "0%";

    #endregion

    private AudioControlPanelViewModel()
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _playbackService = ServicesProvider.GetService<IPlaybackService<ulong>>()!;
        _audioOutputDeviceProvider = _playbackService as IAudioOutputDeviceProvider;

        AvailablePresets = BuildPresetList();
        Bands = new List<EqualizerBandItem>(AudioEqualizerPresets.BandCount);
        for (var i = 0; i < AudioEqualizerPresets.BandCount; i++)
        {
            Bands.Add(new EqualizerBandItem(i, AudioEqualizerPresets.FrequencyCenters[i], 0d, OnBandGainChangedByUser));
        }

        RefreshAudioOutputDevices();
        SyncEqualizerFromService();
        SyncVolumeDisplay();

        _playbackService.PropertyChanged += OnPlaybackServicePropertyChanged;
    }

    [RelayCommand]
    public void RefreshAudioOutputDevices()
    {
        var defaultLabel =
            "Views/SettingsView/Playback/AudioOutputDeviceSubmodule/DefaultDevice".GetLocalized() ?? "System default";

        List<StaticText<string>> updated =
        [
            new(defaultLabel) { Attachment = null }
        ];

        if (_audioOutputDeviceProvider is not null)
        {
            foreach (var device in _audioOutputDeviceProvider.GetAvailableOutputDevices())
            {
                updated.Add(new(device.Name) { Attachment = device.Id });
            }
        }

        var hasChanged = updated.Count != AvailableAudioOutputDevices.Count;
        if (!hasChanged)
        {
            for (var i = 0; i < updated.Count; i++)
            {
                if (!string.Equals(updated[i].Attachment, AvailableAudioOutputDevices[i].Attachment, StringComparison.Ordinal) ||
                    !string.Equals(updated[i].DisplayText, AvailableAudioOutputDevices[i].DisplayText, StringComparison.Ordinal))
                {
                    hasChanged = true;
                    break;
                }
            }
        }

        if (hasChanged)
        {
            _isRefreshingAudioOutputDevices = true;
            try
            {
                AvailableAudioOutputDevices.Clear();
                foreach (var item in updated)
                {
                    AvailableAudioOutputDevices.Add(item);
                }
            }
            finally
            {
                _isRefreshingAudioOutputDevices = false;
            }
        }

        OnPropertyChanged(nameof(CanSelectAudioOutputDevice));
        OnPropertyChanged(nameof(SelectedAudioOutputDevice));
    }

    private async void SwitchAudioOutputDeviceAsync(string? deviceId)
    {
        if (_audioOutputDeviceProvider is null || IsSwitchingAudioOutputDevice) return;
        IsSwitchingAudioOutputDevice = true;
        try
        {
            var succeeded = await _audioOutputDeviceProvider.SwitchOutputDeviceAsync(deviceId);
            if (!succeeded)
            {
                RefreshAudioOutputDevices();
            }
        }
        finally
        {
            IsSwitchingAudioOutputDevice = false;
            OnPropertyChanged(nameof(SelectedAudioOutputDevice));
        }
    }

    partial void OnSelectedPresetChanged(LocalizedText<string> value)
    {
        if (_isSyncingFromService || value?.Attachment is not { } presetKey) return;

        _isSyncingFromService = true;
        try
        {
            if (presetKey is "Custom" && _playbackService.CustomEqualizerEffect is null)
            {
                _playbackService.CustomEqualizerEffect = CaptureCurrentBandGains();
            }

            _playbackService.EqualizerEffectKey = presetKey;
            ApplyGainsToBands(AudioEqualizerPresets.ResolveGains(presetKey, _playbackService.CustomEqualizerEffect));
        }
        finally
        {
            _isSyncingFromService = false;
        }
    }

    [RelayCommand]
    private void ToggleMute()
    {
        if (_playbackService.Volume > 0.001d)
        {
            _volumeBeforeMute = _playbackService.Volume;
            _playbackService.Volume = 0d;
        }
        else
        {
            _playbackService.Volume = _volumeBeforeMute > 0.001d ? _volumeBeforeMute : 0.5d;
        }
    }

    private void OnBandGainChangedByUser(int index, double gain)
    {
        if (_isSyncingFromService) return;

        var gains = CaptureCurrentBandGains();
        gains[index] = Math.Clamp(gain, -AudioEqualizerPresets.MaxGainAbsolute, AudioEqualizerPresets.MaxGainAbsolute);

        _isSyncingFromService = true;
        try
        {
            _playbackService.CustomEqualizerEffect = gains;
            _playbackService.EqualizerEffectKey = "Custom";
            SelectedPreset = FindPreset("Custom");
        }
        finally
        {
            _isSyncingFromService = false;
        }
    }

    private void OnPlaybackServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            switch (e.PropertyName)
            {
                case nameof(IPlaybackService<ulong>.Volume):
                    SyncVolumeDisplay();
                    break;
                case nameof(IPlaybackService<ulong>.AudioOutputDeviceId):
                    OnPropertyChanged(nameof(SelectedAudioOutputDevice));
                    break;
                case nameof(IPlaybackService<ulong>.EqualizerEffectKey):
                case nameof(IPlaybackService<ulong>.CustomEqualizerEffect):
                    if (!_isSyncingFromService)
                    {
                        SyncEqualizerFromService();
                    }
                    break;
            }
        });
    }

    private void SyncVolumeDisplay()
    {
        var volume = Math.Clamp(_playbackService.Volume, 0d, 1d);
        VolumePercentageText = $"{(int)Math.Round(volume * 100d)}%";
    }

    private void SyncEqualizerFromService()
    {
        _isSyncingFromService = true;
        try
        {
            var effectKey = string.IsNullOrWhiteSpace(_playbackService.EqualizerEffectKey)
                ? "Off"
                : _playbackService.EqualizerEffectKey;
            var preset = FindPreset(effectKey);
            SelectedPreset = preset;

            var resolved = AudioEqualizerPresets.ResolveGains(
                preset.Attachment ?? "Off",
                _playbackService.CustomEqualizerEffect);
            ApplyGainsToBands(resolved);
        }
        finally
        {
            _isSyncingFromService = false;
        }
    }

    private void ApplyGainsToBands(double[] gains)
    {
        for (var i = 0; i < Bands.Count && i < gains.Length; i++)
        {
            Bands[i].SetGainSilently(gains[i]);
        }
    }

    private double[] CaptureCurrentBandGains()
    {
        var gains = new double[AudioEqualizerPresets.BandCount];
        for (var i = 0; i < Bands.Count; i++)
        {
            gains[i] = Bands[i].Gain;
        }

        return gains;
    }

    private LocalizedText<string> FindPreset(string key) =>
        AvailablePresets.Find(p => string.Equals(p.Attachment, key, StringComparison.Ordinal))
        ?? AvailablePresets[0];

    private static string? NormalizeAudioOutputDeviceId(string? deviceId) =>
        string.IsNullOrWhiteSpace(deviceId) || deviceId is "Default" ? null : deviceId;

    private static List<LocalizedText<string>> BuildPresetList()
    {
        List<LocalizedText<string>> presets =
        [
            new("Controls/AudioControlPanel/Presets/Off") { Attachment = "Off" }
        ];

        foreach (var key in AudioEqualizerPresets.PresetGains.Keys)
        {
            if (key is "Off") continue;
            presets.Add(new($"Controls/AudioControlPanel/Presets/{key}") { Attachment = key });
        }

        presets.Add(new("Controls/AudioControlPanel/Presets/Custom") { Attachment = "Custom" });
        return presets;
    }
}
