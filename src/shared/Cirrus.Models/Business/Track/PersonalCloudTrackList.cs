namespace Cirrus.Models.Business.Track;

/// <summary>
/// What the cloud drive records about one of its tracks besides the track itself.
/// </summary>
public sealed class CloudTrackInfo
{
    public ulong TrackId { get; init; }

    /// <summary>
    /// Title from the uploaded file's metadata.
    /// </summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// Artist name from the uploaded file's metadata.
    /// </summary>
    public string ArtistName { get; init; } = string.Empty;

    /// <summary>
    /// Album title from the uploaded file's metadata.
    /// </summary>
    public string AlbumTitle { get; init; } = string.Empty;

    /// <summary>
    /// Size of the uploaded file, in bytes.
    /// </summary>
    public long FileSize { get; init; }
}

/// <summary>
/// A track in the signed-in user's cloud drive, with what the drive records about it.
/// </summary>
public sealed record PersonalCloudTrack(OnlineTrack Track, CloudTrackInfo Info);

/// <summary>
/// The complete list of the signed-in user's cloud drive tracks as of its last full synchronization, read from the local cache.
/// </summary>
/// <param name="Tracks">Every cloud drive track, in the order the service returned them.</param>
/// <param name="FullTrackCount">Total track count the service reported during that synchronization.</param>
/// <param name="UpdatedAt">When that synchronization completed.</param>
public sealed record PersonalCloudTrackList(
    PersonalCloudTrack[] Tracks,
    int FullTrackCount,
    DateTimeOffset UpdatedAt
);

/// <summary>
/// Cache payload indexing a <see cref="PersonalCloudTrackList"/>: the cloud records of its tracks in order.
/// The tracks themselves are stored as <see cref="OnlineTrack"/> entries.
/// </summary>
public sealed class PersonalCloudTrackListIndex
{
    public CloudTrackInfo[] Tracks { get; init; } = [];
    public int FullTrackCount { get; init; }
}
