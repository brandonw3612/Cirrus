using Cirrus.Application.Sessions;
using Cirrus.Commanding.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Commanding;

/// <summary>
/// The parameter of <see cref="RemoveFromPlaylistCommand"/>: the playlist session, the tracks to remove,
/// and the playlist title shown in the notification.
/// </summary>
public sealed record RemoveFromPlaylistRequest(
    PlaylistDetailSession Session,
    IReadOnlyList<ulong> TrackIds,
    string PlaylistTitle
);

/// <summary>
/// Removes tracks from one of the signed-in user's own normal playlists and reports the outcome in a notification.
/// </summary>
public sealed partial class RemoveFromPlaylistCommand : CommandWrapper
{
    public static RemoveFromPlaylistCommand Instance => field ??= new();

    public RemoveFromPlaylistCommand()
    {
        InnerCommand = new AsyncRelayCommand<RemoveFromPlaylistRequest>(static async request =>
        {
            if (request is null || request.TrackIds.Count == 0 || WinApp.Current is not App) return;
            bool succeeded;
            try
            {
                succeeded = await request.Session.RemoveTracksAsync(request.TrackIds);
            }
            catch
            {
                succeeded = false;
            }
            if (MainWindow.Current is not { } window) return;
            var (resourceKey, severity) = succeeded
                ? ("Notifications/PlaylistTracksRemovalSucceededFormat", InfoBarSeverity.Success)
                : ("Notifications/PlaylistTracksRemovalFailedFormat", InfoBarSeverity.Error);
            window.ShowNotification(
                string.Format(resourceKey.GetLocalized() ?? "{InvalidResource}", request.PlaylistTitle),
                3000,
                severity
            );
        });
    }
}
