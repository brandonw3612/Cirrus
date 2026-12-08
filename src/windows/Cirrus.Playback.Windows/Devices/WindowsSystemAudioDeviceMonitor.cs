using Windows.Media.Devices;
using Cirrus.Playback.Primitives;

namespace Cirrus.Playback.Windows.Devices;

/// <summary>
/// Windows implementation of <see cref="ISystemAudioDeviceMonitor"/> backed by
/// <see cref="MediaDevice.DefaultAudioRenderDeviceChanged"/>.
/// </summary>
public sealed class WindowsSystemAudioDeviceMonitor : ISystemAudioDeviceMonitor
{
    private static readonly TimeSpan DebounceInterval = TimeSpan.FromMilliseconds(150);

    private readonly Lock _syncLock = new();
    private CancellationTokenSource? _debounceCts;
    private int _disposed;

    public event EventHandler? DefaultOutputDeviceChanged;

    public WindowsSystemAudioDeviceMonitor()
    {
        MediaDevice.DefaultAudioRenderDeviceChanged += OnDefaultAudioRenderDeviceChanged;
    }

    private void OnDefaultAudioRenderDeviceChanged(object sender, DefaultAudioRenderDeviceChangedEventArgs args)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        if (args.Role is not AudioDeviceRole.Default) return;

        CancellationToken token;
        lock (_syncLock)
        {
            if (Volatile.Read(ref _disposed) != 0) return;

            var previous = _debounceCts;
            _debounceCts = new CancellationTokenSource();
            token = _debounceCts.Token;
            CancelAndDispose(previous);
        }

        _ = RaiseDebouncedAsync(token);
    }

    private async Task RaiseDebouncedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(DebounceInterval, cancellationToken).ConfigureAwait(false);
            if (Volatile.Read(ref _disposed) != 0 || cancellationToken.IsCancellationRequested) return;

            DefaultOutputDeviceChanged?.Invoke(this, System.EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            // Coalesced by a newer default device change event.
        }
        catch
        {
            // Ignored on background notification task.
        }
    }

    private static void CancelAndDispose(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try { cts.Cancel(); } catch { /* Ignored. */ }
        try { cts.Dispose(); } catch { /* Ignored. */ }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        MediaDevice.DefaultAudioRenderDeviceChanged -= OnDefaultAudioRenderDeviceChanged;

        lock (_syncLock)
        {
            CancelAndDispose(_debounceCts);
            _debounceCts = null;
        }
    }
}
