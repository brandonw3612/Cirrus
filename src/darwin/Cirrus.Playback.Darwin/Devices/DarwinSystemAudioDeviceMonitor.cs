using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Cirrus.Playback.Primitives;
using static Cirrus.Playback.Darwin.Interops.CoreAudioInterop;

namespace Cirrus.Playback.Darwin.Devices;

/// <summary>
/// macOS implementation of <see cref="ISystemAudioDeviceMonitor"/> backed by CoreAudio's
/// <c>kAudioHardwarePropertyDefaultOutputDevice</c> property listener.
/// </summary>
public sealed class DarwinSystemAudioDeviceMonitor : ISystemAudioDeviceMonitor
{
    private static readonly TimeSpan DebounceInterval = TimeSpan.FromMilliseconds(150);

    private static readonly AudioObjectPropertyAddress DefaultOutputDeviceAddress = new()
    {
        Selector = AudioHardwarePropertyDefaultOutputDevice,
        Scope = AudioObjectPropertyScopeGlobal,
        Element = AudioObjectPropertyElementMain
    };

    private readonly Lock _syncLock = new();
    private GCHandle _selfHandle;
    private bool _listenerRegistered;
    private CancellationTokenSource? _debounceCts;
    private int _disposed;

    /// <inheritdoc />
    public event EventHandler? DefaultOutputDeviceChanged;

    /// <summary>
    /// Initializes a new instance of <see cref="DarwinSystemAudioDeviceMonitor"/> and registers
    /// a CoreAudio listener for default output device changes.
    /// </summary>
    public unsafe DarwinSystemAudioDeviceMonitor()
    {
        _selfHandle = GCHandle.Alloc(this);
        var address = DefaultOutputDeviceAddress;
        var status = AudioObjectAddPropertyListener(
            AudioObjectSystemObject,
            in address,
            &OnDefaultOutputDeviceChangedNative,
            (void*)GCHandle.ToIntPtr(_selfHandle));

        if (status == 0)
        {
            _listenerRegistered = true;
        }
        else
        {
            _selfHandle.Free();
            _selfHandle = default;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe int OnDefaultOutputDeviceChangedNative(
        uint inObjectID,
        uint inNumberAddresses,
        AudioObjectPropertyAddress* inAddresses,
        void* inClientData)
    {
        if (inClientData == null) return 0;

        try
        {
            if (GCHandle.FromIntPtr((nint)inClientData).Target is DarwinSystemAudioDeviceMonitor monitor)
            {
                monitor.OnDefaultOutputDeviceChanged();
            }
        }
        catch
        {
            // Never allow managed exceptions to cross native CoreAudio callback boundaries.
        }

        return 0;
    }

    private void OnDefaultOutputDeviceChanged()
    {
        if (Volatile.Read(ref _disposed) != 0) return;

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

    /// <inheritdoc />
    public unsafe void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        if (_listenerRegistered && _selfHandle.IsAllocated)
        {
            var address = DefaultOutputDeviceAddress;
            AudioObjectRemovePropertyListener(
                AudioObjectSystemObject,
                in address,
                &OnDefaultOutputDeviceChangedNative,
                (void*)GCHandle.ToIntPtr(_selfHandle));
            _listenerRegistered = false;
        }

        if (_selfHandle.IsAllocated)
        {
            _selfHandle.Free();
            _selfHandle = default;
        }

        lock (_syncLock)
        {
            CancelAndDispose(_debounceCts);
            _debounceCts = null;
        }
    }
}
