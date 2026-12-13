using System.Runtime.ExceptionServices;

namespace Cirrus.Application.Primitives;

/// <summary>
/// Base class for page-scoped application sessions that manage state synchronization,
/// single-flight cancellable loading, and immutable snapshot publication.
/// </summary>
/// <typeparam name="TSnapshot">Immutable snapshot DTO type exposed to UI layers.</typeparam>
public abstract class PageSession<TSnapshot> where TSnapshot : class, IPageSnapshot
{
    private TSnapshot? _snapshot;
    private CancellationTokenSource? _activeLoadCts;

    // Snapshot delivery state, guarded by StateLock. Only one thread delivers at a time and it always
    // delivers the newest pending snapshot, so subscribers never observe an older snapshot after a newer one.
    private TSnapshot? _pendingDelivery;
    private bool _isDelivering;

    /// <summary>
    /// Synchronization primitive guarding all mutable session state and snapshot construction.
    /// </summary>
    protected Lock StateLock { get; } = new();

    /// <summary>
    /// Gets whether a load operation managed by <see cref="LoadAsync"/> is currently in progress.
    /// Access only while holding <see cref="StateLock"/>.
    /// </summary>
    protected bool IsLoading { get; private set; }

    /// <summary>
    /// Gets or sets the current error message for the session.
    /// Access only while holding <see cref="StateLock"/>.
    /// </summary>
    protected string? ErrorMessage { get; set; }

    /// <summary>
    /// Gets the latest immutable snapshot of the page state.
    /// </summary>
    public TSnapshot Snapshot
    {
        get
        {
            lock (StateLock)
            {
                return _snapshot ??= BuildSnapshotLocked();
            }
        }
    }

    /// <summary>
    /// Raised whenever the session publishes a new immutable snapshot. May be raised on any thread.
    /// Snapshots are delivered in publication order; intermediate snapshots may be coalesced
    /// when newer ones are published while a handler is still running, so each one carries full state.
    /// </summary>
    public event EventHandler<TSnapshot>? SnapshotChanged;

    /// <summary>
    /// Loads or refreshes the page state, superseding any in-flight load before starting a new one.
    /// </summary>
    /// <remarks>
    /// If this load is still the active one when it fails, the failure is recorded in the snapshot's
    /// error message and the original exception is rethrown so callers can react to its type.
    /// A load superseded by a newer one completes quietly with the latest snapshot.
    /// </remarks>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<TSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? previousCts;
        CancellationTokenSource loadCts;

        lock (StateLock)
        {
            previousCts = _activeLoadCts;
            loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _activeLoadCts = loadCts;

            IsLoading = true;
            ErrorMessage = null;
            OnLoadStartingLocked();
        }

        CancelSafely(previousCts);
        PublishSnapshot();

        var token = loadCts.Token;
        ExceptionDispatchInfo? failure = null;
        try
        {
            await LoadCoreAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }
        catch (Exception ex)
        {
            lock (StateLock)
            {
                if (ReferenceEquals(_activeLoadCts, loadCts))
                {
                    ErrorMessage = ex.Message;
                    OnLoadFailedLocked(ex);
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            }
        }
        finally
        {
            bool shouldPublish = false;
            lock (StateLock)
            {
                if (ReferenceEquals(_activeLoadCts, loadCts))
                {
                    IsLoading = false;
                    _activeLoadCts = null;
                    OnLoadCompletedLocked();
                    shouldPublish = true;
                }
            }

            loadCts.Dispose();

            if (shouldPublish)
            {
                PublishSnapshot();
            }
        }

        failure?.Throw();
        return Snapshot;
    }

    /// <summary>
    /// Cancels any currently running load operation without throwing.
    /// </summary>
    public void CancelLoad()
    {
        CancellationTokenSource? activeCts;
        lock (StateLock)
        {
            activeCts = _activeLoadCts;
        }
        CancelSafely(activeCts);
        OnCancelLoad();
    }

    /// <summary>
    /// Rebuilds the immutable snapshot under <see cref="StateLock"/> and notifies subscribers outside the lock.
    /// </summary>
    protected void PublishSnapshot()
    {
        lock (StateLock)
        {
            PublishLocked();
        }

        DeliverPendingSnapshots();
    }

    /// <summary>
    /// Mutates session state under <see cref="StateLock"/> and optionally publishes an updated snapshot.
    /// </summary>
    protected void UpdateState(Action updateLocked, bool publish = true)
    {
        ArgumentNullException.ThrowIfNull(updateLocked);

        lock (StateLock)
        {
            updateLocked();
            if (!publish)
            {
                return;
            }
            PublishLocked();
        }

        DeliverPendingSnapshots();
    }

    /// <summary>
    /// Executes the page-specific loading workflow. Implementations should observe
    /// <paramref name="cancellationToken"/> and call <see cref="PublishSnapshot"/> for progressive updates.
    /// </summary>
    protected abstract Task LoadCoreAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Constructs a new immutable snapshot from the current session state.
    /// Always invoked while holding <see cref="StateLock"/>.
    /// </summary>
    protected abstract TSnapshot BuildSnapshotLocked();

    /// <summary>
    /// Invoked under <see cref="StateLock"/> before <see cref="LoadAsync"/> publishes the initial loading state.
    /// Override to reset page-specific transient state.
    /// </summary>
    protected virtual void OnLoadStartingLocked() { }

    /// <summary>
    /// Invoked under <see cref="StateLock"/> when <see cref="LoadCoreAsync"/> fails with a non-cancellation exception
    /// and this load is still the active load.
    /// </summary>
    protected virtual void OnLoadFailedLocked(Exception exception) { }

    /// <summary>
    /// Invoked under <see cref="StateLock"/> when the active load completes (succeeded, failed, or cancelled).
    /// Override to clear page-specific transient loading flags.
    /// </summary>
    protected virtual void OnLoadCompletedLocked() { }

    /// <summary>
    /// Invoked outside <see cref="StateLock"/> when <see cref="CancelLoad"/> is called.
    /// Override to cancel page-specific auxiliary loads such as pagination requests.
    /// </summary>
    protected virtual void OnCancelLoad() { }

    private void PublishLocked()
    {
        var snapshot = BuildSnapshotLocked();
        _snapshot = snapshot;
        _pendingDelivery = snapshot;
    }

    /// <summary>
    /// Raises <see cref="SnapshotChanged"/> outside <see cref="StateLock"/> for the newest pending snapshot.
    /// If another thread is already delivering, it picks up the pending snapshot after its current handler
    /// returns, so publishers never block on subscribers and delivery order follows publication order.
    /// </summary>
    private void DeliverPendingSnapshots()
    {
        lock (StateLock)
        {
            if (_isDelivering)
            {
                return;
            }
            _isDelivering = true;
        }

        try
        {
            while (true)
            {
                TSnapshot? next;
                lock (StateLock)
                {
                    next = _pendingDelivery;
                    _pendingDelivery = null;
                    if (next is null)
                    {
                        _isDelivering = false;
                        return;
                    }
                }

                SnapshotChanged?.Invoke(this, next);
            }
        }
        catch
        {
            lock (StateLock)
            {
                _isDelivering = false;
            }
            throw;
        }
    }

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The associated load already finished and disposed its CTS.
        }
    }
}
