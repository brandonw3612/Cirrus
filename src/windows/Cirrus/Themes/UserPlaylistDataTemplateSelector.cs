using Cirrus.Models.Abstract;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Themes;

public partial class UserPlaylistDataTemplateSelector : DataTemplateSelector
{
    public DataTemplate? PlaybackRecordTemplate { get; set; }
    public DataTemplate? PlaylistTemplate { get; set; }
    
    protected override DataTemplate SelectTemplateCore(object item) =>
        item switch
        {
            ITopChart => PlaybackRecordTemplate,
            IPlaylist => PlaylistTemplate,
            _ => null
        } ?? base.SelectTemplateCore(item);
}