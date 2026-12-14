using System.Globalization;
using System.Text.RegularExpressions;
using Cirrus.Application.Models;
using Cirrus.Models.Business.Lyrics;
using Cirrus.Models.Network.Response.Track;

namespace Cirrus.Application.Sessions;

/// <summary>
/// Parses NetEase LRC, translated LRC, and beat-to-beat (YRC) payloads into <see cref="TrackLyrics"/>
/// for local caching and converts them into immutable <see cref="LyricLineItem"/> arrays for UI snapshots.
/// </summary>
internal static partial class LyricsParser
{
    private sealed record ParsedLine(TimeSpan LineStart, string Content);
    private sealed record ParsingResult(List<ParsedLine> Parsed, List<string> Unparsed);
    private sealed record B2BLyricLine(TimeSpan Start, TimeSpan Duration, List<LyricFragment> Fragments);

    [GeneratedRegex(@"\[[0-9,:,\.]*\]")]
    private static partial Regex BracketTimestampRegex();

    [GeneratedRegex(@"^\d+:\d+([:.]\d+)?$")]
    private static partial Regex TimestampValueRegex();

    [GeneratedRegex(@"^\[\d+,\d+\]")]
    private static partial Regex B2BLineMarkRegex();

    [GeneratedRegex(@"\(\d+,\d+,\d+\)")]
    private static partial Regex B2BFragmentMarkRegex();

    internal static TrackLyrics Parse(LyricsApiResponse resp, TimeSpan trackDuration)
    {
        TrackLyrics local = new()
        {
            SyncedLyricsContributor = resp.SyncedLyricsContributor,
            TranslationContributor = resp.TranslationContributor
        };

        try
        {
            var rawParsed = ParseLrc(resp.OriginalLyrics?.Content ?? string.Empty);
            var pieces = rawParsed.Parsed
                .Where(static l => l.Content.Trim().Length > 0)
                .Select(static l => new LyricLine
                {
                    Start = l.LineStart,
                    FallbackText = l.Content
                })
                .ToList();
            pieces.Sort();

            // Fill in line durations.
            for (var i = 0; i < pieces.Count; i++)
            {
                var nextStart = i < pieces.Count - 1 ? pieces[i + 1].Start : trackDuration;
                var duration = nextStart - pieces[i].Start;
                pieces[i].Duration = duration > TimeSpan.Zero ? duration : TimeSpan.Zero;
            }

            // Preserve unparsed metadata lines as fallback additional content.
            if (rawParsed.Unparsed.Count > 0)
            {
                local.FallbackAdditionalContent = string.Join('\n', rawParsed.Unparsed);
            }

            // Merge translated lyrics by matching line timestamp.
            if (pieces.Count > 0 && resp.TranslatedLyrics?.Content is { Length: > 0 } trans)
            {
                var transParsed = ParseLrc(trans);
                foreach (var parsedLine in transParsed.Parsed)
                {
                    var match = pieces.FirstOrDefault(p => p.Start == parsedLine.LineStart);
                    if (match is { } mergedPiece && mergedPiece.FallbackText != parsedLine.Content)
                    {
                        mergedPiece.Translation = parsedLine.Content;
                    }
                }
            }

            // Merge beat-to-beat (word-by-word) fragments.
            if (pieces.Count > 0 && resp.B2BLyrics?.Content is { Length: > 0 } b2b)
            {
                var b2BLines = ParseB2B(b2b).OrderBy(static l => l.Start).ToList();
                var lastMatch = -1;
                foreach (var line in b2BLines)
                {
                    var initial = pieces.FindIndex(lastMatch + 1, p => B2BMatchByTime(p, line));
                    if (initial == -1) continue;
                    var trailing = pieces.FindIndex(initial, p => !B2BMatchByTime(p, line));
                    if (trailing == -1) trailing = pieces.Count;
                    int iterator;
                    for (iterator = initial; iterator < trailing; iterator++)
                    {
                        if (B2BMatchByContent(pieces[iterator], line)) break;
                    }
                    if (iterator < trailing) lastMatch = iterator;
                }
            }

            local.Lines = pieces;
            return local;
        }
        catch
        {
            return local;
        }
    }

    internal static LyricLineItem[] ToLineItems(TrackLyrics? lyrics)
    {
        if (lyrics is null || lyrics.Lines.Count == 0)
        {
            return [];
        }

        var result = new LyricLineItem[lyrics.Lines.Count];
        for (var i = 0; i < lyrics.Lines.Count; i++)
        {
            var line = lyrics.Lines[i];
            LyricFragmentItem[] fragments;
            if (line.B2BLyrics is { Count: > 0 } b2b)
            {
                fragments = new LyricFragmentItem[b2b.Count];
                for (var j = 0; j < b2b.Count; j++)
                {
                    var fragment = b2b[j];
                    fragments[j] = new LyricFragmentItem(
                        StartMilliseconds: fragment.Start.TotalMilliseconds,
                        DurationMilliseconds: fragment.Duration.TotalMilliseconds,
                        Text: fragment.Text ?? string.Empty
                    );
                }
            }
            else
            {
                fragments = [];
            }

            result[i] = new LyricLineItem(
                StartMilliseconds: line.Start.TotalMilliseconds,
                DurationMilliseconds: line.Duration.TotalMilliseconds,
                Text: line.FallbackText ?? string.Empty,
                Translation: line.Translation ?? string.Empty,
                Fragments: fragments
            );
        }

        return result;
    }

    private static ParsingResult ParseLrc(string lrc)
    {
        if (lrc.Length == 0) return new([], []);

        List<ParsedLine> parsed = [];
        List<string> unparsed = [];
        var formatReg = BracketTimestampRegex();
        var timestampReg = TimestampValueRegex();

        foreach (var line in lrc.Split('\n'))
        {
            if (formatReg.Matches(line) is { Count: > 0 } matches)
            {
                var lyric = formatReg.Replace(line, string.Empty).Trim();
                foreach (Match match in matches)
                {
                    var timestamp = match.Value[1..^1];
                    if (timestampReg.IsMatch(timestamp))
                    {
                        parsed.Add(new(ParseTimeSpan(timestamp), lyric));
                    }
                }
            }
            else
            {
                unparsed.Add(line);
            }
        }

        return new(parsed, unparsed);
    }

    private static List<B2BLyricLine> ParseB2B(string lrc)
    {
        List<B2BLyricLine> result = [];
        if (lrc.Length == 0) return result;

        var lineMarkRegex = B2BLineMarkRegex();
        var fragmentMarkRegex = B2BFragmentMarkRegex();

        foreach (var line in lrc.Split('\n'))
        {
            var lineMarkMatch = lineMarkRegex.Match(line);
            if (!lineMarkMatch.Success) continue;

            var lineTimeInfo = lineMarkMatch.Value[1..^1].Split(',');
            var lineStart = TimeSpan.FromMilliseconds(double.Parse(lineTimeInfo[0], CultureInfo.InvariantCulture));
            var lineDuration = TimeSpan.FromMilliseconds(double.Parse(lineTimeInfo[1], CultureInfo.InvariantCulture));
            var fragsStr = lineMarkRegex.Replace(line, string.Empty).Trim();

            List<LyricFragment> fragments = [];
            var fragmentMatches = fragmentMarkRegex.Matches(fragsStr);
            for (var i = 0; i < fragmentMatches.Count; i++)
            {
                var marks = fragmentMatches[i].Value[1..^1].Split(',');
                var fragStart = TimeSpan.FromMilliseconds(double.Parse(marks[0], CultureInfo.InvariantCulture));
                var fragDuration = TimeSpan.FromMilliseconds(double.Parse(marks[1], CultureInfo.InvariantCulture));
                var fragTextStart = fragmentMatches[i].Index + fragmentMatches[i].Length;
                var fragTextEnd = i < fragmentMatches.Count - 1 ? fragmentMatches[i + 1].Index : fragsStr.Length;
                var fragText = fragsStr[fragTextStart..fragTextEnd];
                fragments.Add(new()
                {
                    Start = fragStart,
                    Duration = fragDuration,
                    Text = fragText
                });
            }

            if (fragments.Count > 0)
            {
                result.Add(new(lineStart, lineDuration, fragments));
            }
        }

        return result;
    }

    private static bool B2BMatchByTime(LyricLine line, B2BLyricLine b2BLine)
    {
        var start = Math.Max(line.Start.TotalMilliseconds, b2BLine.Start.TotalMilliseconds);
        var end = Math.Min(
            (line.Start + line.Duration).TotalMilliseconds,
            (b2BLine.Start + b2BLine.Duration).TotalMilliseconds
        );
        var range = end - start;
        if (range <= 0) return false;

        var lineDurationMs = line.Duration.TotalMilliseconds;
        var b2bDurationMs = b2BLine.Duration.TotalMilliseconds;
        return (lineDurationMs > 0 && range / lineDurationMs >= 0.5)
            || (b2bDurationMs > 0 && range / b2bDurationMs >= 0.5);
    }

    private static bool B2BMatchByContent(LyricLine line, B2BLyricLine b2BLine)
    {
        var lineText = line.FallbackText;
        List<LyricFragment> corrected = [];
        var empty = 0;

        foreach (var f in b2BLine.Fragments)
        {
            if (f.Text.Trim().Length == 0)
            {
                empty++;
                continue;
            }

            if (!ApproximatelyEquals(
                    lineText.Trim(),
                    f.Text.Trim(),
                    3,
                    out var matchPosition,
                    out var matchLength))
            {
                continue;
            }

            if (matchPosition > 0)
            {
                if (corrected.LastOrDefault() is { } last)
                {
                    last.Text += lineText[..matchPosition];
                }
                else
                {
                    matchLength += matchPosition;
                    matchPosition = 0;
                }
            }

            corrected.Add(new()
            {
                Start = f.Start,
                Duration = f.Duration,
                Text = lineText.Substring(matchPosition, matchLength)
            });
            lineText = lineText.Substring(matchPosition + matchLength);
        }

        if (corrected.Count == 0 || corrected.Count + empty < b2BLine.Fragments.Count * 0.75d)
        {
            return false;
        }

        if (lineText.Length > 0)
        {
            corrected.Last().Text += lineText;
        }

        line.Start = TimeSpan.FromMilliseconds(Math.Min(
            line.Start.TotalMilliseconds,
            corrected.First().Start.TotalMilliseconds
        ));
        line.Duration = corrected.Last().Start + corrected.Last().Duration - line.Start;
        line.B2BLyrics = corrected;
        return true;
    }

    private static bool ApproximatelyEquals(string main, string pattern, int tolerance, out int position, out int length)
    {
        position = length = 0;
        if (pattern.Length == 0 || main.Length == 0) return false;

        var error = 0;
        int mainPos = -1, tempMainPos = main.IndexOf(pattern[0]);
        if (tempMainPos == -1) return false;

        foreach (var t in pattern)
        {
            while (tempMainPos < main.Length
                   && !main[tempMainPos].ToString().Equals(t.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                tempMainPos++;
                error++;
                if (error > tolerance) return false;
            }
            if (tempMainPos == main.Length) return false;
            if (mainPos == -1) mainPos = tempMainPos;
            tempMainPos++;
        }

        position = mainPos;
        length = tempMainPos - mainPos;
        return true;
    }

    private static TimeSpan ParseTimeSpan(string str)
    {
        var colons = str.Count(':');
        if (colons > 2)
        {
            var lastColon = str.LastIndexOf(':');
            str = str[..lastColon] + '.' + str[(lastColon + 1)..];
        }

        var segments = str.Split(':');
        var timeBase = 1d;
        var result = TimeSpan.Zero;
        for (var i = segments.Length - 1; i >= 0; i--)
        {
            result += TimeSpan.FromSeconds(timeBase * double.Parse(segments[i], CultureInfo.InvariantCulture));
            timeBase *= 60;
        }
        return result;
    }
}
