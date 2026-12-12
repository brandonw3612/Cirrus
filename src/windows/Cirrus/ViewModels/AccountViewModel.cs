using Cirrus.Application.Controllers;
using Cirrus.Application.Snapshots;
using Cirrus.Models.Shared.User;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;

namespace Cirrus.ViewModels;

/// <summary>
/// App-wide, bindable view of <see cref="AccountController"/> state, updated on the UI thread.
/// </summary>
public sealed partial class AccountViewModel : ObservableObject
{
    private readonly AccountController _controller = AccountController.Current;
    private readonly DispatcherQueue _dispatcherQueue;
    private int _isUpdatePending;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(User), nameof(UserId), nameof(IsLoggedIn))]
    public partial AccountSnapshot Snapshot { get; private set; }

    public UserProfile? User => Snapshot.User;

    public ulong? UserId => Snapshot.User?.UserId;

    public bool IsLoggedIn => Snapshot.User is not null;

    public AccountViewModel(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
        // Subscribe before reading so no change between the two is missed.
        _controller.SnapshotChanged += OnSnapshotChanged;
        Snapshot = _controller.Snapshot;
    }

    // SnapshotChanged may be raised on any thread. Coalesce bursts into a single UI-thread update
    // that reads the latest snapshot, which also avoids applying out-of-order deliveries.
    private void OnSnapshotChanged(object? sender, AccountSnapshot _)
    {
        if (Interlocked.Exchange(ref _isUpdatePending, 1) == 1) return;
        _dispatcherQueue.TryEnqueue(() =>
        {
            Volatile.Write(ref _isUpdatePending, 0);
            Snapshot = _controller.Snapshot;
        });
    }
}
