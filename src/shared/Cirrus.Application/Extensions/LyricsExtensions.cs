using Cirrus.Application.Models;

namespace Cirrus.Application.Extensions;

/// <summary>
/// Pure timeline matching helpers over <see cref="LyricLineItem"/> lists.
/// </summary>
public static class LyricsExtensions
{
    /// <summary>
    /// Matches a playback position (in milliseconds) against ordered lyric lines.
    /// Returns <see langword="true"/> when one or more lines are active at <paramref name="positionMilliseconds"/>;
    /// otherwise returns <see langword="false"/> and outputs an interpolated gap index (e.g. <c>-0.5f</c> before the first line).
    /// </summary>
    public static bool MatchPosition(
        this IReadOnlyList<LyricLineItem> lines,
        double positionMilliseconds,
        out float[] matches)
    {
        if (lines.Count == 0)
        {
            matches = [-0.5f];
            return false;
        }

        List<float> active = [];
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (positionMilliseconds >= line.StartMilliseconds
                && positionMilliseconds < line.StartMilliseconds + line.DurationMilliseconds)
            {
                active.Add(i);
            }
        }

        if (active.Count == 0)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (positionMilliseconds >= lines[i].StartMilliseconds) continue;
                matches = [i - 0.5f];
                return false;
            }
            matches = [lines.Count - 0.5f];
            return false;
        }

        matches = active.ToArray();
        return true;
    }
}
