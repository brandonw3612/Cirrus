using Cirrus.Models.Network.Public;

namespace Cirrus.Application.Models;

/// <summary>
/// Resource kind a browse banner links to.
/// </summary>
public enum BrowseBannerTargetKind
{
    Unknown,
    Track,
    Album,
    Artist,
    Playlist,
    WebLink
}

/// <summary>
/// A featured promotional banner shown on the Browse page.
/// </summary>
public sealed record BrowseBanner(
    string ImageUrl,
    string? TypeTitle,
    ulong TargetId,
    BrowseBannerTargetKind TargetKind,
    string? TargetUrl,
    bool IsExclusive
)
{
    internal static BrowseBanner? FromNetworkBanner(Banner banner)
    {
        if (string.IsNullOrWhiteSpace(banner.BannerImageUrl))
        {
            return null;
        }

        var kind = banner.TargetType switch
        {
            1 when banner.TargetId > 0 => BrowseBannerTargetKind.Track,
            10 when banner.TargetId > 0 => BrowseBannerTargetKind.Album,
            100 when banner.TargetId > 0 => BrowseBannerTargetKind.Artist,
            1000 when banner.TargetId > 0 => BrowseBannerTargetKind.Playlist,
            3000 when !string.IsNullOrWhiteSpace(banner.TargetUrl) => BrowseBannerTargetKind.WebLink,
            _ when !string.IsNullOrWhiteSpace(banner.TargetUrl) => BrowseBannerTargetKind.WebLink,
            _ => BrowseBannerTargetKind.Unknown
        };

        return new BrowseBanner(
            ImageUrl: banner.BannerImageUrl,
            TypeTitle: string.IsNullOrWhiteSpace(banner.TypeTitle) ? null : banner.TypeTitle.Trim(),
            TargetId: banner.TargetId,
            TargetKind: kind,
            TargetUrl: string.IsNullOrWhiteSpace(banner.TargetUrl) ? null : banner.TargetUrl.Trim(),
            IsExclusive: banner.IsExclusive
        );
    }
}
