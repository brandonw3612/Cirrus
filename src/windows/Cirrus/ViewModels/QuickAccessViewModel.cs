using System.Collections.ObjectModel;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
using Cirrus.LiveModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;

namespace Cirrus.ViewModels;

/// <summary>
/// App-wide, bindable view of the quick-access playlists published by <see cref="LibraryController"/>,
/// updated on the UI thread.
/// </summary>
public sealed partial class QuickAccessViewModel : ObservableObject
{
    private readonly LibraryController _controller = LibraryController.Current;
    private readonly DispatcherQueue _dispatcherQueue;
    private int _isUpdatePending;

    /// <summary>
    /// Quick-access playlists, kept as a stable collection so the list view only sees incremental changes.
    /// </summary>
    public ObservableCollection<QuickAccessPlaylist> Playlists { get; } = [];

    [ObservableProperty] public partial QuickAccessPlaylist? FavList { get; private set; }

    [ObservableProperty] public partial bool IsLoading { get; private set; }

    /// <summary>
    /// Whether a signed-in user's library has loaded, so that playlists can be created and added to.
    /// </summary>
    [ObservableProperty] public partial bool CanEditPlaylists { get; private set; }

    public QuickAccessViewModel(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
        // Subscribe before reading so no change between the two is missed.
        _controller.SnapshotChanged += OnSnapshotChanged;
        Apply(_controller.Snapshot);
    }

    // SnapshotChanged may be raised on any thread. Coalesce bursts into a single UI-thread update
    // that reads the latest snapshot, which also avoids applying out-of-order deliveries.
    private void OnSnapshotChanged(object? sender, LibrarySnapshot _)
    {
        if (Interlocked.Exchange(ref _isUpdatePending, 1) == 1) return;
        _dispatcherQueue.TryEnqueue(() =>
        {
            Volatile.Write(ref _isUpdatePending, 0);
            Apply(_controller.Snapshot);
        });
    }

    private void Apply(LibrarySnapshot snapshot)
    {
        IsLoading = snapshot.IsLoading;
        // The liked playlist is present whenever a signed-in user's library has loaded.
        CanEditPlaylists = snapshot.LikedPlaylist is not null || snapshot.EditablePlaylists.Length > 0;

        if (snapshot.LikedPlaylist is { } liked)
        {
            if (FavList?.PlaylistId == liked.PlaylistId)
            {
                UpdateItem(FavList, liked);
            }
            else
            {
                FavList = ToQuickAccess(liked);
            }
        }
        else
        {
            FavList = null;
        }

        // Reuse existing items so only real insertions, removals and moves reach the list view.
        var existing = Playlists.ToDictionary(p => p.PlaylistId);
        var target = snapshot.QuickAccessPlaylists
            .Select(p =>
            {
                if (!existing.TryGetValue(p.PlaylistId, out var item))
                {
                    return ToQuickAccess(p);
                }
                UpdateItem(item, p);
                return item;
            })
            .ToList();
        Playlists.SyncWith(target, QuickAccessPlaylistEqualityComparer.Default);
    }

    private static QuickAccessPlaylist ToQuickAccess(PlaylistReference playlist) => new()
    {
        PlaylistId = playlist.PlaylistId,
        Title = playlist.Title,
        CoverImageUrl = playlist.CoverImageUrl
    };

    private static void UpdateItem(QuickAccessPlaylist item, PlaylistReference playlist)
    {
        item.Title = playlist.Title;
        item.CoverImageUrl = playlist.CoverImageUrl;
    }
}
