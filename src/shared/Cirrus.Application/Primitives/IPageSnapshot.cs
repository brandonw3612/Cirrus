namespace Cirrus.Application.Primitives;

/// <summary>
/// State shared by every snapshot a <see cref="PageSession{TSnapshot}"/> publishes,
/// so UI layers can handle loading and error state without knowing the page type.
/// </summary>
public interface IPageSnapshot
{
    /// <summary>
    /// Whether a load is in progress.
    /// </summary>
    bool IsLoading { get; }

    /// <summary>
    /// Message of the latest failed load, or <see langword="null"/> if it succeeded.
    /// </summary>
    string? ErrorMessage { get; }
}
