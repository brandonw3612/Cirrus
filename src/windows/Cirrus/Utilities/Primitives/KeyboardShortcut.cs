using System.Text.Json.Serialization;
using Windows.System;
using Cirrus.Application.Controllers;
using Cirrus.LiveModels;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cirrus.Utilities.Primitives;

public delegate Task KeyboardShortcutAction();

public partial class KeyboardShortcut : ObservableObject
{
    private static Dictionary<string, KeyboardShortcutAction> SupportedActions { get; } = new()
    {
        ["PlayPause"] = static () => PlaybackController.Current.PlayPauseAsync(),
        ["Next"] = static () => PlaybackController.Current.NextAsync(),
        ["Previous"] = static () => PlaybackController.Current.PreviousAsync(),
        ["IncreaseVolume"] = static () => AdjustVolume(0.1d),
        ["DecreaseVolume"] = static () => AdjustVolume(-0.1d)
    };

    private static Task AdjustVolume(double delta)
    {
        var playback = PlaybackController.Current;
        // SetVolume clamps to [0, 1].
        playback.SetVolume(playback.State.Volume + delta);
        return Task.CompletedTask;
    }

    private VirtualKey? _dominantKey;

    public VirtualKey? DominantKey
    {
        get => _dominantKey;
        init => _dominantKey = value;
    }

    private VirtualKey[] _modifierKeys = [];

    public VirtualKey[] ModifierKeys
    {
        get => _modifierKeys;
        init => _modifierKeys = value;
    }

    [ObservableProperty] public partial string ActionKey { get; set; } = string.Empty;

    [JsonIgnore] public bool AreKeysValid => _dominantKey is not null;

    [JsonIgnore]
    public List<VirtualKey> Keys
    {
        get
        {
            List<VirtualKey> keys = [..ModifierKeys];
            if (DominantKey is not null) keys.Add(DominantKey.Value);
            return keys;
        }
        set
        {
            var dominantKeys = value.Where(LabeledVirtualKey.DominantKeyLabels.ContainsKey).ToArray();
            var modifierKeys = value.Select(LabeledVirtualKey.MapModifier)
                .Where(LabeledVirtualKey.ModifierKeyLabels.ContainsKey).Distinct().ToList();
            _dominantKey = dominantKeys.Length > 0 ? dominantKeys[0] : null;
            _modifierKeys = modifierKeys.ToArray();
        }
    }

    [JsonIgnore] public KeyboardShortcutAction? ShortcutAction { get; private set; }

    partial void OnActionKeyChanged(string value) =>
        ShortcutAction = SupportedActions!.GetValueOrDefault(value, null);
}