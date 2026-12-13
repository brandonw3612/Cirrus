namespace Cirrus.Application.Models;

public sealed record AlbumDiscGroup(
    string DiscTitle,
    TrackItem[] Tracks
);
