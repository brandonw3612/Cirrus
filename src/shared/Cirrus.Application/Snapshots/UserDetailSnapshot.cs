using Cirrus.Application.Models;
using Cirrus.Application.Primitives;
using Cirrus.Models.Shared.User;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current state of a user's profile page.
/// </summary>
public sealed record UserDetailSnapshot(
    ulong UserId,
    bool IsPersonalProfile,
    bool IsLoading,
    UserProfile? Profile,
    int Level,
    long RegisteredDays,
    bool IsPlaybackRecordPublic,
    UserTopChartReference? TopChart,
    PlaylistReference[] MusicPreferencePlaylists,
    PlaylistReference[] ContributedPlaylists,
    PlaylistReference[] SubscribedPlaylists,
    string? ErrorMessage
) : IPageSnapshot;
