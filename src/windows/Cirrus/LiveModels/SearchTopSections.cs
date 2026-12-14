using Cirrus.Application.Models;

namespace Cirrus.LiveModels;

/// <summary>
/// A section of a search's top results, in the order the server ranks them.
/// Each kind of section is its own type, so the results list picks its template by type.
/// </summary>
public abstract record SearchTopSection;

public sealed record SearchTopArtistsSection(ArtistReference[] Artists) : SearchTopSection;

public sealed record SearchTopAlbumsSection(AlbumReference[] Albums) : SearchTopSection;

public sealed record SearchTopTracksSection(TrackItem[] Tracks) : SearchTopSection;

public sealed record SearchTopPlaylistsSection(PlaylistReference[] Playlists) : SearchTopSection;

public sealed record SearchTopUsersSection(UserReference[] Users) : SearchTopSection;

public sealed record SearchSimilarQueriesSection(string[] Keywords) : SearchTopSection;
