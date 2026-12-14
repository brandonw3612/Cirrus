using Cirrus.Application.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Themes;

public sealed partial class LibraryCollectionItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? AlbumTemplate { get; set; }
    public DataTemplate? ArtistTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) =>
        item switch
        {
            AlbumReference => AlbumTemplate,
            ArtistReference => ArtistTemplate,
            _ => null
        } ?? base.SelectTemplateCore(item, container);
}