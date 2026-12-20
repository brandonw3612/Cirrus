using Cirrus.Application.Actions;
using Cirrus.Commanding.Primitives;
using Cirrus.Models.Abstract;
using Cirrus.Models.Abstract.Primitives;
using CommunityToolkit.Mvvm.Input;

namespace Cirrus.Commanding;

public sealed partial class PlayCollectionCommand : CommandWrapper
{
    private static PlayCollectionCommand? _instance;
    public static PlayCollectionCommand Instance => _instance ??= new();

    public PlayCollectionCommand()
    {
        InnerCommand = new RelayCommand<IPlayable>(
            async playable =>
            {
                if (playable is null) return;
                switch (playable)
                {
                    case IPlaylist playlist:
                        await PlaybackActions.PlayPlaylistAsync(playlist.PlaylistId);
                        break;
                    case ITopChart playbackRecord:
                        await PlaybackActions.PlayUserTopChartAsync(playbackRecord.UserId, playbackRecord.Nickname);
                        break;
                    case IAlbum album:
                        await PlaybackActions.PlayAlbumAsync(album.AlbumId);
                        break;
                    default:
                        throw new NotSupportedException("Playable type not supported.");
                }
            },
            playable => playable is not null &&
                playable is not ITopChart { IsAccessible: false }
        );
    }
}
