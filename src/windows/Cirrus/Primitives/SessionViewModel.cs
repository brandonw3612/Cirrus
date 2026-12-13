using Cirrus.Application.Primitives;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;

namespace Cirrus.Primitives;

/// <summary>
/// Non-generic view of a <see cref="SessionViewModel{TParameter, TSession, TSnapshot}"/>,
/// for page infrastructure that handles every session-backed page the same way.
/// </summary>
public interface ISessionViewModel
{
    /// <summary>
    /// Whether the page already shows content, so a failed load can leave the user on the page
    /// instead of navigating back.
    /// </summary>
    bool HasContent { get; }
}

/// <summary>
/// Base class for page view models backed by an application-layer <see cref="PageSession{TSnapshot}"/>.
/// The session owns loading and state; this class pushes each snapshot it publishes to the UI thread,
/// where <see cref="ApplySnapshot"/> turns it into bindable properties.
/// </summary>
/// <remarks>
/// <para>
/// The session is created on first use from <see cref="ViewModel{T}.Parameter"/>, so constructing
/// a view model (which the view base classes do more than once) stays cheap.
/// Pages navigated to without a parameter derive from <see cref="SessionViewModel{TSession, TSnapshot}"/> instead.
/// </para>
/// <para>
/// The view model follows snapshots only while allocated (see <see cref="ViewModel.TryAllocateDisposable"/>).
/// Recycling it stops following and cancels a running load; allocating it again (for example on backward
/// navigation) applies the latest snapshot and restarts a load that was cancelled that way.
/// </para>
/// <para>
/// All members are meant to be used on the UI thread.
/// </para>
/// </remarks>
public abstract partial class SessionViewModel<TParameter, TSession, TSnapshot>
    : ViewModel<TParameter>, ISessionViewModel
    where TSession : PageSession<TSnapshot>
    where TSnapshot : class, IPageSnapshot
{
    private TSession? _session;
    private DispatcherQueue? _dispatcherQueue;
    private bool _isFollowing;
    private int _loadsInFlight;
    private bool _isLoadInterrupted;
    private int _isUpdatePending;

    /// <summary>
    /// The latest snapshot applied on the UI thread, or <see langword="null"/> before the first one.
    /// </summary>
    [ObservableProperty] public partial TSnapshot? Snapshot { get; private set; }

    /// <summary>
    /// Message of the latest failed load, or <see langword="null"/>.
    /// </summary>
    [ObservableProperty] public partial string? ErrorMessage { get; private set; }

    /// <inheritdoc />
    public abstract bool HasContent { get; }

    /// <summary>
    /// The session backing this page, created from <see cref="ViewModel{T}.Parameter"/> on first use.
    /// </summary>
    protected TSession Session => _session ??= CreateSession(Parameter!);

    /// <summary>
    /// Loads or refreshes the page through the session, superseding a load already running.
    /// </summary>
    /// <remarks>
    /// Snapshots published while loading reach the UI only while the view model is allocated:
    /// allocate it before loading to show content progressively.
    /// Throws the load's exception if it fails; the failure is also kept in <see cref="ErrorMessage"/>.
    /// </remarks>
    public sealed override async Task LoadDataAsync()
    {
        _loadsInFlight++;
        try
        {
            await Session.LoadAsync();
        }
        finally
        {
            _loadsInFlight--;
            // The coalesced update may still be queued: apply the final state before the caller continues.
            if (_isFollowing)
            {
                ApplyLatestSnapshot();
            }
        }
    }

    /// <summary>
    /// Creates the session for the page's parameter.
    /// </summary>
    protected abstract TSession CreateSession(TParameter parameter);

    /// <summary>
    /// Updates the page's bindable state from <paramref name="snapshot"/>.
    /// Called on the UI thread after <see cref="Snapshot"/>, <see cref="ViewModel.IsLoading"/>
    /// and <see cref="ErrorMessage"/> are updated.
    /// </summary>
    /// <remarks>
    /// Consecutive snapshots are coalesced, so this may skip intermediate ones: treat each as the full state.
    /// Update collections in place (for example with <c>SyncWith</c>) so list views keep their scroll position.
    /// </remarks>
    protected abstract void ApplySnapshot(TSnapshot snapshot);

    /// <summary>
    /// Called when the view model is allocated, after it starts following the session.
    /// Override to register page-specific resources such as messenger handlers.
    /// </summary>
    protected virtual void OnAllocated()
    {
        // Do nothing.
    }

    /// <summary>
    /// Called when the view model is recycled, before it stops following the session.
    /// Override to release what <see cref="OnAllocated"/> registered.
    /// </summary>
    protected virtual void OnRecycled()
    {
        // Do nothing.
    }

    protected sealed override void AllocateDisposable()
    {
        StartFollowing();
        OnAllocated();

        if (_isLoadInterrupted)
        {
            _isLoadInterrupted = false;
            _ = ResumeLoadAsync();
        }
    }

    protected sealed override void RecycleDisposable()
    {
        OnRecycled();
        StopFollowing();

        if (_loadsInFlight > 0)
        {
            _isLoadInterrupted = true;
            Session.CancelLoad();
        }
    }

    private void StartFollowing()
    {
        if (_isFollowing) return;
        _isFollowing = true;
        _dispatcherQueue ??= DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();

        // Subscribe before reading so no change between the two is missed.
        Session.SnapshotChanged += OnSessionSnapshotChanged;
        ApplyLatestSnapshot();
    }

    private void StopFollowing()
    {
        if (!_isFollowing) return;
        _isFollowing = false;
        Session.SnapshotChanged -= OnSessionSnapshotChanged;
    }

    // SnapshotChanged may be raised on any thread. Coalesce bursts into a single UI-thread update
    // that reads the latest snapshot.
    private void OnSessionSnapshotChanged(object? sender, TSnapshot _)
    {
        if (Interlocked.Exchange(ref _isUpdatePending, 1) == 1) return;
        var enqueued = _dispatcherQueue?.TryEnqueue(() =>
        {
            Volatile.Write(ref _isUpdatePending, 0);
            if (_isFollowing)
            {
                ApplyLatestSnapshot();
            }
        }) ?? false;

        if (!enqueued)
        {
            // The dispatcher is shutting down: let a later publish try again.
            Volatile.Write(ref _isUpdatePending, 0);
        }
    }

    private void ApplyLatestSnapshot()
    {
        var snapshot = Session.Snapshot;
        Snapshot = snapshot;
        IsLoading = snapshot.IsLoading;
        ErrorMessage = snapshot.ErrorMessage;
        ApplySnapshot(snapshot);
    }

    private async Task ResumeLoadAsync()
    {
        try
        {
            await LoadDataAsync();
        }
        catch
        {
            // The page shows the failure through ErrorMessage; there is no navigation to report it to.
        }
    }
}

/// <summary>
/// Placeholder parameter for session-backed pages that are navigated to without one.
/// </summary>
public readonly struct NoParameter;

/// <summary>
/// Base class for session-backed page view models whose page is navigated to without a parameter,
/// such as the library. Shown by <see cref="View{TViewModel}"/>; everything else works as in
/// <see cref="SessionViewModel{TParameter, TSession, TSnapshot}"/>.
/// </summary>
public abstract class SessionViewModel<TSession, TSnapshot> : SessionViewModel<NoParameter, TSession, TSnapshot>
    where TSession : PageSession<TSnapshot>
    where TSnapshot : class, IPageSnapshot
{
    /// <summary>
    /// Creates the session for the page.
    /// </summary>
    protected abstract TSession CreateSession();

    protected sealed override TSession CreateSession(NoParameter parameter) => CreateSession();
}
