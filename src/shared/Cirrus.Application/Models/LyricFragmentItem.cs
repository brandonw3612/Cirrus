namespace Cirrus.Application.Models;

/// <summary>
/// A timed word/syllable fragment within a lyric line.
/// </summary>
public sealed record LyricFragmentItem(
    double StartMilliseconds,
    double DurationMilliseconds,
    string Text
);
