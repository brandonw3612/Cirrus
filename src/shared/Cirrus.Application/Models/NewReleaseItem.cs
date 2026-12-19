using Cirrus.Models.Business.Album;

namespace Cirrus.Application.Models;

/// <summary>
/// A release by an artist the signed-in user subscribes to, shown as an album.
/// </summary>
/// <param name="Album">Album of the release. For a single, the album NetEase publishes it as.</param>
/// <param name="IsSingle">Whether the release is a single rather than an album.</param>
public sealed record NewReleaseItem(
    AlbumReference Album,
    bool IsSingle
)
{
    internal static NewReleaseItem FromBusinessModel(NewRelease release) => new(
        Album: AlbumReference.FromNewRelease(release),
        IsSingle: release.IsSingle
    );
}