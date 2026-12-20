using Windows.Media;
using Windows.Storage;
using Windows.Storage.Streams;
using Cirrus.Models.Business.Playback;
using Cirrus.Playback.EventArgs;
using Cirrus.Playback.Primitives;
using Microsoft.UI.Xaml;

namespace Cirrus.Playback.Windows.SystemMediaControls;

/// <summary>
/// Windows System Media Transport Controls (SMTC) implementation of
/// <see cref="ISystemMediaControlsService{TTrackIdentifier}"/>.
/// </summary>
public sealed class WindowsSystemMediaControlsService : ISystemMediaControlsService<ulong>
{
    private static readonly string DefaultArtworkPath =
        Path.Join(AppContext.BaseDirectory, "Assets", "Images", "DefaultAlbumArtwork.png");

    private static RandomAccessStreamReference? _defaultArtworkThumbnail;
    private static Task<RandomAccessStreamReference?>? _defaultArtworkLoadTask;

    private readonly Lock _syncLock = new();
    private SystemMediaTransportControls? _controls;
    private SystemMediaControlCapabilities _lastCapabilities = SystemMediaControlCapabilities.Disabled;
    private SystemMediaPlaybackStatus _lastStatus = SystemMediaPlaybackStatus.Stopped;
    private (TimeSpan Current, TimeSpan Total)? _lastTimeline;
    private IAudioTrack<ulong>? _lastTrack;
    private bool _disposed;

    public event EventHandler<SystemMediaCommandEventArgs>? CommandReceived;

    /// <summary>
    /// Attaches SMTC to a WinUI <see cref="Window"/>.
    /// </summary>
    public void Initialize(Window window)
    {
        var windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        Initialize(windowHandle);
    }

    /// <summary>
    /// Attaches SMTC to a native Win32 window handle (<c>HWND</c>).
    /// </summary>
    public void Initialize(nint windowHandle)
    {
        lock (_syncLock)
        {
            if (_disposed || _controls is not null) return;

            var controls = SystemMediaTransportControlsInterop.GetForWindow(windowHandle);
            controls.ButtonPressed += OnButtonPressed;
            controls.PlaybackPositionChangeRequested += OnPlaybackPositionChangeRequested;
            _controls = controls;

            // Flush any state published before the window handle was attached.
            EnsureDefaultArtworkLoaded();
            ApplyCapabilitiesLocked(controls, _lastCapabilities);
            ApplyPlaybackStatusLocked(controls, _lastStatus);
            ApplyTimelineLocked(controls, _lastTimeline);
            ApplyMetadataLocked(controls, _lastTrack);
        }
    }

    public void UpdateCapabilities(SystemMediaControlCapabilities capabilities)
    {
        lock (_syncLock)
        {
            _lastCapabilities = capabilities;
            if (_controls is not null)
            {
                ApplyCapabilitiesLocked(_controls, capabilities);
            }
        }
    }

    public void UpdatePlaybackStatus(SystemMediaPlaybackStatus status)
    {
        lock (_syncLock)
        {
            _lastStatus = status;
            if (_controls is not null)
            {
                ApplyPlaybackStatusLocked(_controls, status);
            }
        }
    }

    public void UpdateTimeline((TimeSpan Current, TimeSpan Total)? position)
    {
        lock (_syncLock)
        {
            _lastTimeline = position;
            if (_controls is not null)
            {
                ApplyTimelineLocked(_controls, position);
            }
        }
    }

    public void UpdateMetadata(IAudioTrack<ulong>? track)
    {
        lock (_syncLock)
        {
            _lastTrack = track;
            if (_controls is not null)
            {
                ApplyMetadataLocked(_controls, track);
            }
        }
    }

    public void Reset()
    {
        lock (_syncLock)
        {
            _lastCapabilities = SystemMediaControlCapabilities.Disabled;
            _lastStatus = SystemMediaPlaybackStatus.Stopped;
            _lastTimeline = null;
            _lastTrack = null;

            if (_controls is null) return;

            ApplyCapabilitiesLocked(_controls, _lastCapabilities);
            ApplyPlaybackStatusLocked(_controls, _lastStatus);
            ApplyTimelineLocked(_controls, null);
            ApplyMetadataLocked(_controls, null);
        }
    }

    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        SystemMediaCommand? command = args.Button switch
        {
            SystemMediaTransportControlsButton.Play => SystemMediaCommand.Play,
            SystemMediaTransportControlsButton.Pause => SystemMediaCommand.Pause,
            SystemMediaTransportControlsButton.Stop => SystemMediaCommand.Stop,
            SystemMediaTransportControlsButton.Previous => SystemMediaCommand.Previous,
            SystemMediaTransportControlsButton.Next => SystemMediaCommand.Next,
            _ => null
        };

        if (command is { } cmd)
        {
            CommandReceived?.Invoke(this, new SystemMediaCommandEventArgs(cmd));
        }
    }

    private void OnPlaybackPositionChangeRequested(
        SystemMediaTransportControls sender,
        PlaybackPositionChangeRequestedEventArgs args)
    {
        CommandReceived?.Invoke(
            this,
            new SystemMediaCommandEventArgs(SystemMediaCommand.Seek, args.RequestedPlaybackPosition));
    }

    private static void ApplyCapabilitiesLocked(
        SystemMediaTransportControls controls,
        SystemMediaControlCapabilities capabilities)
    {
        controls.IsEnabled = capabilities.IsEnabled;
        if (!capabilities.IsEnabled) return;

        controls.IsPlayEnabled = capabilities.CanPlay;
        controls.IsPauseEnabled = capabilities.CanPause;
        controls.IsStopEnabled = capabilities.CanStop;
        controls.IsNextEnabled = capabilities.CanNext;
        controls.IsPreviousEnabled = capabilities.CanPrevious;
    }

    private static void ApplyPlaybackStatusLocked(
        SystemMediaTransportControls controls,
        SystemMediaPlaybackStatus status)
    {
        controls.PlaybackStatus = status switch
        {
            SystemMediaPlaybackStatus.Playing => MediaPlaybackStatus.Playing,
            SystemMediaPlaybackStatus.Paused => MediaPlaybackStatus.Paused,
            SystemMediaPlaybackStatus.Buffering => MediaPlaybackStatus.Changing,
            _ => MediaPlaybackStatus.Stopped
        };
    }

    private static void ApplyTimelineLocked(
        SystemMediaTransportControls controls,
        (TimeSpan Current, TimeSpan Total)? position)
    {
        controls.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
        {
            StartTime = TimeSpan.Zero,
            MinSeekTime = TimeSpan.Zero,
            Position = position?.Current ?? TimeSpan.Zero,
            MaxSeekTime = position?.Total ?? TimeSpan.Zero,
            EndTime = position?.Total ?? TimeSpan.Zero
        });
    }

    private static void ApplyMetadataLocked(
        SystemMediaTransportControls controls,
        IAudioTrack<ulong>? track)
    {
        var updater = controls.DisplayUpdater;
        updater.Type = MediaPlaybackType.Music;
        updater.MusicProperties.Title = track?.Title ?? string.Empty;
        updater.MusicProperties.AlbumTitle = track?.DisplayAlbum ?? string.Empty;
        updater.MusicProperties.Artist = track?.DisplayArtist ?? string.Empty;

        // Pass track ID to HotLyric.
        updater.MusicProperties.Genres.Clear();
        if (track is not null)
        {
            updater.MusicProperties.Genres.Add($"NCM-{track.TrackId}");
        }

        if (HasRemoteArtwork(track, out var artworkUri))
        {
            updater.Thumbnail = RandomAccessStreamReference.CreateFromUri(new Uri($"{artworkUri}?param=200y200"));
        }
        else
        {
            updater.Thumbnail = _defaultArtworkThumbnail;
        }
        updater.Update();
    }

    private static bool HasRemoteArtwork(IAudioTrack<ulong>? track, out Uri artworkUri)
    {
        if (track?.AlbumArtworkUri is { } uri &&
            uri.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            artworkUri = uri;
            return true;
        }

        artworkUri = null!;
        return false;
    }

    private void EnsureDefaultArtworkLoaded()
    {
        if (_defaultArtworkThumbnail is not null || _defaultArtworkLoadTask is not null) return;
        _defaultArtworkLoadTask = LoadDefaultArtworkAsync();
        _ = _defaultArtworkLoadTask.ContinueWith(task =>
        {
            if (task.Status != TaskStatus.RanToCompletion || task.Result is not { } thumbnail) return;
            lock (_syncLock)
            {
                if (_disposed || _controls is null) return;
                if (!HasRemoteArtwork(_lastTrack, out _))
                {
                    _controls.DisplayUpdater.Thumbnail = thumbnail;
                    _controls.DisplayUpdater.Update();
                }
            }
        }, TaskScheduler.Default);
    }

    private static async Task<RandomAccessStreamReference?> LoadDefaultArtworkAsync()
    {
        try
        {
            if (!File.Exists(DefaultArtworkPath)) return null;
            var file = await StorageFile.GetFileFromPathAsync(DefaultArtworkPath);
            var thumbnail = RandomAccessStreamReference.CreateFromFile(file);
            _defaultArtworkThumbnail = thumbnail;
            return thumbnail;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        lock (_syncLock)
        {
            if (_disposed) return;
            _disposed = true;

            if (_controls is null) return;
            _controls.ButtonPressed -= OnButtonPressed;
            _controls.PlaybackPositionChangeRequested -= OnPlaybackPositionChangeRequested;
            _controls.IsEnabled = false;
            _controls = null;
        }
    }
}
