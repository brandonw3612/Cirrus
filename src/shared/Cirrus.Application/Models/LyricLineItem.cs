namespace Cirrus.Application.Models;

/// <summary>
/// A single timed lyric line, including optional translation and beat-to-beat (word-by-word) fragments.
/// </summary>
public sealed record LyricLineItem(
    double StartMilliseconds,
    double DurationMilliseconds,
    string Text,
    string Translation,
    LyricFragmentItem[] Fragments
)
{
    public bool Equals(LyricLineItem? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return StartMilliseconds.Equals(other.StartMilliseconds)
            && DurationMilliseconds.Equals(other.DurationMilliseconds)
            && Text == other.Text
            && Translation == other.Translation
            && Fragments.SequenceEqual(other.Fragments);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(StartMilliseconds);
        hash.Add(DurationMilliseconds);
        hash.Add(Text);
        hash.Add(Translation);
        foreach (var fragment in Fragments)
        {
            hash.Add(fragment);
        }
        return hash.ToHashCode();
    }
}
