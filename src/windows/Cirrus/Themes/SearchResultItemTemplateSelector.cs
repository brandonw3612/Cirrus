using Cirrus.Application.Models;
using Cirrus.LiveModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Themes;

public sealed partial class SearchResultItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? TopArtistModuleTemplate { get; set; }
    public DataTemplate? TopAlbumModuleTemplate { get; set; }
    public DataTemplate? TopTrackModuleTemplate { get; set; }
    public DataTemplate? TopPlaylistModuleTemplate { get; set; }
    public DataTemplate? TopUserModuleTemplate { get; set; }
    public DataTemplate? QuerySuggestionsModuleTemplate { get; set; }
    public DataTemplate? ArtistTemplate { get; set; }
    public DataTemplate? AlbumTemplate { get; set; }
    public DataTemplate? TrackTemplate { get; set; }
    public DataTemplate? PlaylistTemplate { get; set; }
    public DataTemplate? UserTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => item switch
    {
        SearchTopArtistsSection => TopArtistModuleTemplate,
        SearchTopAlbumsSection => TopAlbumModuleTemplate,
        SearchTopTracksSection => TopTrackModuleTemplate,
        SearchTopPlaylistsSection => TopPlaylistModuleTemplate,
        SearchTopUsersSection => TopUserModuleTemplate,
        SearchSimilarQueriesSection => QuerySuggestionsModuleTemplate,
        ArtistReference => ArtistTemplate,
        AlbumReference => AlbumTemplate,
        TrackRow => TrackTemplate,
        PlaylistReference => PlaylistTemplate,
        UserReference => UserTemplate,
        _ => null
    } ?? base.SelectTemplateCore(item, container);
}