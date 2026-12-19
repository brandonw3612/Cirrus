using Cirrus.Application.Controllers;
using Cirrus.Application.Sessions;
using Cirrus.Base.Services.Abstract;
using Cirrus.Playback.Darwin.SystemMediaControls;
using DotSwift.Attributes;

[assembly: SwiftProtocol(typeof(ILocalizationService))]
[assembly: SwiftProtocol(typeof(ISystemMediaControlsBridge))]

[assembly: SwiftObject(typeof(SystemMediaCommandDispatcher))]

[assembly: SwiftObject(typeof(AccountController), Exclude = [
    nameof(AccountController.VerifyCredentialsAsync),
    nameof(AccountController.RestoreCachedSessionAsync)
])]
// The playback entry points take .NET track objects and queue providers, which have no Swift representation.
// Swift starts playback through the page sessions instead.
[assembly: SwiftObject(typeof(PlaybackController), Exclude = [
    nameof(PlaybackController.PlayTracks),
    nameof(PlaybackController.PlayQueue),
    nameof(PlaybackController.EnqueueNextAsync),
    nameof(PlaybackController.EnqueueLastAsync)
])]
[assembly: SwiftObject(typeof(LibraryController))]
[assembly: SwiftObject(typeof(LastFmController))]
[assembly: SwiftObject(typeof(SettingsController))]

[assembly: SwiftObject(typeof(AlbumDetailSession))]
[assembly: SwiftObject(typeof(ArtistDetailSession))]
[assembly: SwiftObject(typeof(BrowseSession))]
[assembly: SwiftObject(typeof(CloudDriveSession))]
[assembly: SwiftObject(typeof(ForYouSession))]
[assembly: SwiftObject(typeof(LibrarySession))]
[assembly: SwiftObject(typeof(LyricsSession))]
[assembly: SwiftObject(typeof(PlaylistDetailSession))]
[assembly: SwiftObject(typeof(SearchResultSession))]
[assembly: SwiftObject(typeof(SearchSession))]
[assembly: SwiftObject(typeof(UserDetailSession))]
[assembly: SwiftObject(typeof(UserPlaybackChartSession))]
