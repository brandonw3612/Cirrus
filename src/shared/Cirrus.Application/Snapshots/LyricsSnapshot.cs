using Cirrus.Application.Models;
using Cirrus.Application.Primitives;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the resolved lyrics state for the tracked track.
/// </summary>
public sealed record LyricsSnapshot(
    ulong? TrackId,
    bool IsLoading,
    bool HasLyrics,
    bool HasTranslation,
    bool HasWordByWordLyrics,
    LyricLineItem[] Lines,
    string? AdditionalContent,
    string? SyncedLyricsContributor,
    string? TranslationContributor,
    string? ErrorMessage
) : IPageSnapshot;
