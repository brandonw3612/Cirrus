using System.Collections.ObjectModel;
using Cirrus.Models.Abstract.Primitives;

namespace Cirrus.LiveModels;

/// <summary>
/// One section of a user's page (music preference, contributed or subscribed playlists),
/// as a group of the page's grouped grid.
/// </summary>
/// <param name="header">The section's header.</param>
public sealed partial class UserPlaylistGroup(string header) : ObservableCollection<INavigatiable>
{
    public string GroupHeader { get; } = header;
}
