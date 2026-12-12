namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the current Last.fm scrobbling connection state.
/// </summary>
public sealed record LastFmStateSnapshot(
    bool IsAvailable,
    bool IsConfigured,
    bool IsAuthenticated,
    bool IsAuthenticating,
    string? Username
);
