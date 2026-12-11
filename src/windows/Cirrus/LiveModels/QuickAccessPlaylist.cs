using Cirrus.Models.Abstract;
using Cirrus.Models.Business.Playlist;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cirrus.LiveModels;

public partial class QuickAccessPlaylist : ObservableObject, IPlaylist
{
    public required ulong PlaylistId { get; init; }
    [ObservableProperty] public partial string Title { get; set; } = string.Empty;
    [ObservableProperty] public partial string? CoverImageUrl { get; set; }
}

public class QuickAccessPlaylistEqualityComparer : IEqualityComparer<QuickAccessPlaylist>
{
    public static QuickAccessPlaylistEqualityComparer Default => field ??= new();

    public bool Equals(QuickAccessPlaylist? x, QuickAccessPlaylist? y)
    {
        if (ReferenceEquals(x, y)) return true;
        if (ReferenceEquals(x, null)) return false;
        if (ReferenceEquals(y, null)) return false;
        if (x.GetType() != y.GetType()) return false;
        return x.PlaylistId == y.PlaylistId;
    }

    public int GetHashCode(QuickAccessPlaylist obj)
    {
        return obj.PlaylistId.GetHashCode();
    }
}

public static class QuickAccessPlaylistExtensions
{
    public static QuickAccessPlaylist ToQuickAccess(this OnlinePlaylist playlist) => new()
    {
        PlaylistId = playlist.PlaylistId,
        Title = playlist.Title,
        CoverImageUrl = playlist.CoverImageUrl
    };
}
