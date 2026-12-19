using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Commanding.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Commanding;

/// <summary>
/// The parameter of <see cref="AddToPlaylistCommand"/>: the tracks to add, and the playlist to add them to.
/// </summary>
/// <param name="Playlist">One of <see cref="Application.Snapshots.LibrarySnapshot.EditablePlaylists"/>.</param>
/// <param name="TrackIds">IDs of the tracks to add.</param>
public sealed record AddToPlaylistRequest(PlaylistReference Playlist, IReadOnlyList<ulong> TrackIds);

/// <summary>
/// Adds tracks to one of the signed-in user's own playlists and reports the outcome in a notification.
/// </summary>
public sealed partial class AddToPlaylistCommand : CommandWrapper
{
    public static AddToPlaylistCommand Instance => field ??= new();

    public AddToPlaylistCommand()
    {
        InnerCommand = new AsyncRelayCommand<AddToPlaylistRequest>(static async request =>
        {
            if (request is null || WinApp.Current is not App) return;
            await AddTracksAsync(request.Playlist, request.TrackIds);
        });
    }

    /// <summary>
    /// Adds <paramref name="trackIds"/> to <paramref name="playlist"/> and reports the outcome in a notification.
    /// </summary>
    internal static async Task AddTracksAsync(PlaylistReference playlist, IReadOnlyList<ulong> trackIds)
    {
        if (trackIds.Count == 0) return;
        PlaylistTracksAddResult result;
        try
        {
            result = await LibraryController.Current.AddTracksToPlaylistAsync(playlist.PlaylistId, trackIds);
        }
        catch
        {
            result = PlaylistTracksAddResult.Rejected;
        }
        if (MainWindow.Current is not { } window) return;
        var (resourceKey, severity) = result switch
        {
            PlaylistTracksAddResult.Added => ("Notifications/PlaylistTracksAdditionSucceededFormat", InfoBarSeverity.Success),
            PlaylistTracksAddResult.AlreadyInPlaylist => ("Notifications/PlaylistTracksAlreadyAddedFormat", InfoBarSeverity.Informational),
            _ => ("Notifications/PlaylistTracksAdditionFailedFormat", InfoBarSeverity.Error)
        };
        window.ShowNotification(
            string.Format(resourceKey.GetLocalized() ?? "{InvalidResource}", playlist.Title),
            3000,
            severity
        );
    }
}
