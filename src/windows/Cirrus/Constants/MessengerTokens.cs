namespace Cirrus.Constants;

public static class MessengerTokens
{
    [Obsolete("Only the legacy album page and SubscribeAlbumCommand use it.", DiagnosticId = LegacyApi.DiagnosticId)]
    public static string AlbumSubscriptionStatusChanged => nameof(AlbumSubscriptionStatusChanged);
    public static string PlaylistSubscriptionStatusChanged => nameof(PlaylistSubscriptionStatusChanged);
    public static string PlaylistDeleted => nameof(PlaylistDeleted);
    public static string ThemeChanged => nameof(ThemeChanged);
}