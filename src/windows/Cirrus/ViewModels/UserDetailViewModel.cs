using Windows.System;
using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Application.Sessions;
using Cirrus.Application.Snapshots;
using Cirrus.Extensions;
using Cirrus.LiveModels;
using Cirrus.Models.Abstract.Primitives;
using Cirrus.Models.Shared.User;
using Cirrus.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinRT;

namespace Cirrus.ViewModels;

/// <summary>
/// User profile page, backed by <see cref="UserDetailSession"/>.
/// </summary>
/// <remarks>
/// On the signed-in user's own page the session also feeds the sidebar's quick-access list
/// (<c>LibraryController</c>) with the playlists it loads.
/// </remarks>
[GeneratedBindableCustomProperty([
    nameof(NavigatiableCardWidth)
], [])]
public sealed partial class UserDetailViewModel : SessionViewModel<ulong, UserDetailSession, UserDetailSnapshot>
{
    public override string ViewIdentifier => $"User{Parameter}";

    public override bool HasContent => Snapshot?.Profile is not null;

    [ObservableProperty] public partial UserProfile? Profile { get; private set; }

    /// <summary>
    /// The user's level, as <c>Lv.N</c>, or empty when unknown.
    /// </summary>
    [ObservableProperty] public partial string LevelText { get; private set; } = string.Empty;

    /// <summary>
    /// Whether the Follow button shows: on another user's page the signed-in user does not follow.
    /// </summary>
    [ObservableProperty] public partial bool IsFollowButtonVisible { get; private set; }

    /// <summary>
    /// Whether the Following (unfollow) button shows: on another user's page the signed-in user follows.
    /// </summary>
    [ObservableProperty] public partial bool IsUnfollowButtonVisible { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FollowCommand), nameof(UnfollowCommand))]
    public partial bool IsUpdatingFollow { get; private set; }

    [ObservableProperty] public partial double NavigatiableCardWidth { get; private set; }

    [ObservableProperty] public partial bool IsDescriptionTeachingTipOpen { get; set; }

    /// <summary>
    /// The page's sections: music preference (with the top chart first), contributed and subscribed playlists.
    /// </summary>
    public UserPlaylistGroup[] Playlists { get; } =
    [
        new("Views/UserDetailView/List/MusicTaste/Header".GetLocalized() ?? "{Invalid Resource}"),
        new("Views/UserDetailView/List/ContributedPlaylists/Header".GetLocalized() ?? "{Invalid Resource}"),
        new("Views/UserDetailView/List/SubscribedPlaylists/Header".GetLocalized() ?? "{Invalid Resource}")
    ];

    protected override UserDetailSession CreateSession(ulong parameter) => UserDetailSession.Create(parameter);

    protected override void ApplySnapshot(UserDetailSnapshot snapshot)
    {
        if (!ReferenceEquals(Profile, snapshot.Profile))
        {
            Profile = snapshot.Profile;
        }
        LevelText = snapshot.Level > 0 ? $"Lv.{snapshot.Level}" : string.Empty;
        var isFollowable = snapshot is { IsPersonalProfile: false, Profile: not null };
        IsFollowButtonVisible = isFollowable && !snapshot.Profile!.IsFollowing;
        IsUnfollowButtonVisible = isFollowable && snapshot.Profile!.IsFollowing;

        Playlists[0].SyncWith(
            (snapshot.TopChart is { } topChart
                ? snapshot.MusicPreferencePlaylists.Prepend<INavigatiable>(topChart)
                : snapshot.MusicPreferencePlaylists).ToArray());
        Playlists[1].SyncWith(snapshot.ContributedPlaylists.ToArray<INavigatiable>());
        Playlists[2].SyncWith(snapshot.SubscribedPlaylists.ToArray<INavigatiable>());
    }

    /// <summary>
    /// Drops playlists the signed-in user deletes or unsubscribes from (through the cards' context menus)
    /// from their own page. Other users' pages keep them: there they are that user's playlists.
    /// </summary>
    protected override void OnAllocated() => LibraryController.Current.PlaylistRemoved += OnPlaylistRemoved;

    protected override void OnRecycled() => LibraryController.Current.PlaylistRemoved -= OnPlaylistRemoved;

    /// <remarks>
    /// May run on any thread: the session is thread-safe and its snapshot reaches the UI through <see cref="ApplySnapshot"/>.
    /// </remarks>
    private void OnPlaylistRemoved(object? sender, ulong playlistId)
    {
        if (Session.Snapshot.IsPersonalProfile)
        {
            Session.RemovePlaylist(playlistId);
        }
    }

    [RelayCommand]
    private void ShowDescriptionTeachingTip() => IsDescriptionTeachingTipOpen = true;

    [RelayCommand]
    private void OnSizeChanged(SizeChangedEventArgs args)
    {
        var width = args.NewSize.Width - 8d * 2;
        var cardPerRow = Math.Ceiling(width / 240d);
        NavigatiableCardWidth = width / cardPerRow;
    }

    [RelayCommand(CanExecute = nameof(CanUpdateFollow))]
    private Task FollowAsync() => UpdateFollowAsync(true);

    [RelayCommand(CanExecute = nameof(CanUpdateFollow))]
    private Task UnfollowAsync() => UpdateFollowAsync(false);

    [RelayCommand]
    private async Task OpenInBrowserAsync() => await Launcher.LaunchUriAsync(new(Session.GetProfileShareUrl()));

    private bool CanUpdateFollow() => !IsUpdatingFollow;

    private async Task UpdateFollowAsync(bool follow)
    {
        if (IsUpdatingFollow || MainWindow.Current is not { } window) return;

        IsUpdatingFollow = true;
        bool succeeded;
        try
        {
            succeeded = await Session.SetFollowStatusAsync(follow);
        }
        catch
        {
            succeeded = false;
        }
        finally
        {
            IsUpdatingFollow = false;
        }

        var notificationKey = (follow, succeeded) switch
        {
            (true, true) => "Notifications/UserFollowSucceeded",
            (true, false) => "Notifications/UserFollowFailed",
            (false, true) => "Notifications/UserUnfollowSucceeded",
            (false, false) => "Notifications/UserUnfollowFailed"
        };
        window.ShowNotification(
            notificationKey.GetLocalized() ?? "{InvalidResource}",
            3000,
            succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error
        );
    }
}
